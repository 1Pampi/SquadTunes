"""The window and the phone remote: one page, and commands that need a secret key. Nothing is ever sent to the internet.

The window's server answers only this computer. The phone's server is off until the user turns it on,
answers only the home network, and does not know the commands that read or change files.
"""
import base64
import hmac
import ipaddress
import json
import secrets
import socket
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlsplit

import qr
import store

PORT = 47800
MOST_BODY = store.LONGEST * store.RATE * 2
HOME = [ipaddress.ip_network(n) for n in ("10.0.0.0/8", "127.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")]
SAFE = {"Cache-Control": "no-store", "X-Content-Type-Options": "nosniff", "X-Frame-Options": "DENY", "Referrer-Policy": "no-referrer",
        "Content-Security-Policy": "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src data: blob:; media-src blob:"}


def is_home(address):
    try:
        return any(ipaddress.ip_address(address) in n for n in HOME)
    except ValueError:
        return False


def home_address():
    """This computer's address in the home network, or None. Nothing is sent."""
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
        try:
            s.connect(("192.0.2.1", 9))
            a = s.getsockname()[0]
        except OSError:
            return None
    return a if is_home(a) and not a.startswith("127.") else None


class Server(ThreadingHTTPServer):
    daemon_threads = True
    request_queue_size = 16

    def __init__(self, address, port, key, app, phone):
        self.key, self.app, self.phone = key, app, phone
        self.room = threading.BoundedSemaphore(8)
        super().__init__((address, port), Handler)
        self.host = "%s:%d" % (address, self.server_address[1])
        self.link = "http://%s/#%s" % (self.host, key)
        threading.Thread(target=self.serve_forever, daemon=True).start()

    def server_bind(self):
        # Without the base class's search for this computer's name, which can take long.
        self.socket.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        self.socket.bind(self.server_address)
        self.server_address = self.socket.getsockname()
        self.server_name, self.server_port = self.server_address

    def process_request(self, request, address):
        if not is_home(address[0]) or not self.room.acquire(blocking=False):
            self.shutdown_request(request)
            return
        super().process_request(request, address)

    def process_request_thread(self, request, address):
        try:
            super().process_request_thread(request, address)
        finally:
            self.room.release()

    def handle_error(self, request, address):
        pass  # a phone that left in the middle

    def stop(self):
        self.shutdown()
        self.server_close()


class Handler(BaseHTTPRequestHandler):
    timeout = 8

    def log_message(self, *_):
        pass

    def _send(self, code, kind="text/plain", body=b""):
        self.send_response(code)
        for k, v in dict(SAFE, **{"Content-Type": kind, "Content-Length": str(len(body)), "Connection": "close"}).items():
            self.send_header(k, v)
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        self._serve("GET")

    def do_POST(self):
        self._serve("POST")

    def _serve(self, method):
        server, at = self.server, urlsplit(self.path)
        # Another name for this address means that some web site is trying to reach us through the browser.
        if self.headers.get("Host") != server.host:
            return self._send(403)
        if method == "GET" and at.path == "/":
            return self._send(200, "text/html; charset=utf-8", server.app.page())
        if at.path != "/do" or method != "POST":
            return self._send(404)
        if not hmac.compare_digest((self.headers.get("X-Key") or "").encode("utf-8", "replace"), server.key.encode()):
            time.sleep(0.3)
            return self._send(403)
        try:
            size = int(self.headers.get("Content-Length") or 0)
        except ValueError:
            return self._send(400)
        if not 0 <= size <= (0 if server.phone else MOST_BODY):
            return self._send(413)
        body = self.rfile.read(size) if size else b""
        if len(body) != size:
            return self._send(400)
        q = {k: v[0] for k, v in parse_qs(at.query).items()}
        answer = server.app.command(q.get("a", ""), q.get("v", ""), q.get("n", ""), body, server.phone)
        if answer is None:
            return self._send(400)
        if isinstance(answer, bytes):
            return self._send(200, "application/octet-stream", answer)
        self._send(200, "application/json; charset=utf-8", json.dumps(answer).encode())


class App:
    """What the window, the phone and the command line can ask for."""
    FROM_PHONE = {"state", "live", "who", "mine", "theirs", "program", "clip", "clipstop", "clipsave", "picture"}

    def __init__(self, settings, board, engine, page, quit, command_line="squadtunes", updater=None):
        self.settings, self.board, self.engine, self._page, self._quit = settings, board, engine, page, quit
        self.command_line, self.updater, self.startup = command_line, updater, store.Startup(command_line)
        self.lock = threading.Lock()
        self.remote, self.remote_problem = None, ""

    def page(self):
        return self._page

    def keep_remote(self):
        """Starts, stops or moves the phone's server."""
        s = self.settings
        address = home_address() if s.remote else None
        if self.remote and (self.remote.server_address[0] != address or self.remote.key != s.remote_key):
            # From another thread, since the phone itself may have asked.
            self.remote.stop()
            self.remote = None
        self.remote_problem = "network" if s.remote and not address else ""
        if address and not self.remote:
            if len(s.remote_key) != 32:
                s.remote_key = secrets.token_hex(16)
                s.save()
            try:
                self.remote = Server(address, PORT, s.remote_key, self, True)
            except OSError:
                self.remote_problem = "port"

    def command(self, action, value, name, body, phone):
        if phone and action not in self.FROM_PHONE:
            return None
        with self.lock:
            return self._command(action, value, name, body, phone)

    def _command(self, action, value, name, body, phone):
        s, board, engine = self.settings, self.board, self.engine
        try:
            number = float(value)
            number = number / 100 if 0 <= number <= 100 else None
        except ValueError:
            number = None
        on = value == "1"
        shortcut = name == "key" and not phone  # it came from a shortcut key
        if action == "state":
            if s.remote and not phone:
                self.keep_remote()
            return self.state(phone)
        if action == "live":
            s.live = (not s.live if value == "toggle" else on) and bool(s.programs)
        elif action == "who":
            s.only_friends = not s.only_friends if value == "switch" else value == "friends"
        elif action == "theirs" and value in ("up", "down"):
            s.theirs = round(min(1.0, max(0.0, s.theirs + (0.05 if value == "up" else -0.05))), 2)
        elif action in ("mine", "theirs", "clips"):
            if number is None or (phone and action == "mine" and number < 0.05):
                return None
            setattr(s, action, number)
        elif action == "program":
            known = [p for p, _ in engine.programs()]
            if value not in known:
                return None
            s.programs = [p for p in s.programs if p != value] if value in s.programs else s.programs + [value]
            s.live = s.live and bool(s.programs)
        elif action == "clip":
            c = board.find(value) or (not phone and board.named(value))
            if not c:
                return None
            engine.play(c["id"], board.sound(c["id"]), c["seconds"])
        elif action == "clipstop":
            engine.stop_clips()
        elif action == "clipsave":
            samples = engine.last()
            c = board.put("", ("קטע %d" if not s.english else "Clip %d") % (len(board.list) + 1), samples) if samples else None
            if shortcut and s.cue:
                engine.cue(bool(c))
            return dict(self.state(phone), saved=c["id"] if c else "")
        elif action == "picture":
            data = board.picture(value)
            return {"picture": "data:image/jpeg;base64," + base64.b64encode(data).decode() if data else ""}
        # From here on, only for this computer.
        elif action == "sound":
            c = board.find(value)
            if not c:
                return None
            with open(board.sound(value), "rb") as f:
                return f.read()
        elif action == "put":
            engine.stop_clips()
            c = board.put(value, name, body)
            return dict(self.state(phone), saved=c["id"]) if c else None
        elif action == "face":
            if not board.set_picture(value, body):
                return None
        elif action == "remove":
            engine.stop_clips()
            if not board.remove(value):
                return None
        elif action == "move":
            if name not in ("1", "-1") or not board.move(value, int(name)):
                return None
        elif action == "target":
            s.targets = dict(s.targets, **{value: not dict(engine.voices()).get(value, True)})
        elif action == "clipwho":
            if value not in ("0", "1", "2"):
                return None
            s.clip_who = int(value)
        elif action == "look":
            if value not in ("0", "1", "2"):
                return None
            s.look = int(value)
        elif action in ("keep", "duck", "cue", "auto_live"):
            setattr(s, action, on)
        elif action == "startup":
            self.startup.set(on)
        elif action == "check":
            if not engine.check():
                return dict(self.state(phone), nobody=True)
        elif action == "update":
            if self.updater:
                self.updater.press()
        elif action == "english":
            s.english = on
        elif action == "remote":
            s.remote = on
            self.keep_remote()
        elif action == "newkey":
            s.remote_key = ""
            self.keep_remote()
        elif action == "quit":
            threading.Timer(0.2, self._quit).start()
        else:
            return None
        if action not in ("clip", "clipstop", "face", "move", "remove", "quit", "check", "update", "startup"):
            s.save()
        if shortcut and s.cue and action in ("live", "who"):
            engine.cue(s.live if action == "live" else not s.only_friends)
        engine.wake()
        return self.state(phone)

    def state(self, phone):
        s, e = self.settings, self.engine
        playing = e.playing()
        r = {"english": s.english, "live": s.live, "status": "off" if not s.live and s.programs and e.state != "nosound" else e.state, "names": e.names,
             "onlyFriends": s.only_friends, "mine": round(s.mine * 100), "theirs": round(s.theirs * 100), "keep": s.keep,
             "programs": [{"exe": p, "name": e.nice(p), "playing": now, "on": p in s.programs} for p, now in e.programs()],
             "clips": [{"id": c["id"], "name": c["name"], "picture": c["picture"], "seconds": c["seconds"], "playing": c["id"] in playing} for c in self.board.list]}
        if not phone:
            r.update(pc=True, duck=s.duck, cue=s.cue, auto_live=s.auto_live, startup=self.startup.on(), check=e.hearing(), update=self.updater.state() if self.updater else None,
                     clipVolume=round(s.clips * 100), clipWho=s.clip_who, look=s.look, command=self.command_line,
                     targets=[{"exe": t, "name": e.nice(t), "on": on} for t, on in e.voices()],
                     remote=s.remote, remoteProblem=self.remote_problem, code=qr.make(self.remote.link) if self.remote else [])
        return r

    def close(self):
        if self.remote:
            self.remote.stop()
