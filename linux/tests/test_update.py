"""Updating, with pretend releases on this computer. Nothing here uses the internet."""
import hashlib
import io
import json
import os
import sys
import tarfile
import tempfile
import threading
import time
import unittest
from http.server import BaseHTTPRequestHandler, HTTPServer

HERE = os.path.dirname(os.path.realpath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
import update


def release(tag, data=b"", **more):
    return dict({"tag_name": tag, "draft": False, "assets": [{"name": update.NAME, "digest": "sha256:" + hashlib.sha256(data).hexdigest()}]}, **more)


def pack(files):
    out = io.BytesIO()
    with tarfile.open(fileobj=out, mode="w:gz") as t:
        for name, data in files.items():
            i = tarfile.TarInfo(name)
            if data is None:
                i.type, i.linkname = tarfile.SYMTYPE, "/etc/passwd"
            else:
                i.size = len(data)
            t.addfile(i, io.BytesIO(data) if data is not None else None)
    return out.getvalue()


class Server(HTTPServer):
    files = {}

    class Handler(BaseHTTPRequestHandler):
        def do_GET(self):
            data = self.server.files.get(self.path.split("?")[0])
            self.send_response(200 if data is not None else 404)
            self.end_headers()
            self.wfile.write(data or b"")

        def log_message(self, *a):
            pass


class Update(unittest.TestCase):
    def setUp(self):
        self.t = tempfile.TemporaryDirectory()
        self.addCleanup(self.t.cleanup)
        self.server = Server(("127.0.0.1", 0), Server.Handler)
        self.addCleanup(self.server.server_close)
        self.addCleanup(self.server.shutdown)
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        base = "http://127.0.0.1:%d" % self.server.server_port
        old = update.LIST, update.FILE
        update.LIST, update.FILE = base + "/list?x=1", base + "/file-%d"
        self.addCleanup(lambda: (setattr(update, "LIST", old[0]), setattr(update, "FILE", old[1])))

    def wait(self, u, phase):
        for _ in range(300):
            if u.phase == phase:
                return
            time.sleep(0.05)
        self.fail("%s instead of %s" % (u.phase, phase))

    def test_newest(self):
        self.assertEqual(update.newest("[]"), (0, ""))
        many = [release("v1.8.0"), release("linux-trial-2"), release("mac-trial-40"), release("linux-trial-10", b"x"), release("linux-trial-11", draft=True),
                release("linux-trial-12", assets=[{"name": update.NAME, "digest": None}]), release("linux-trial-13", assets=[]), release("linux-trial-9x")]
        self.assertEqual(update.newest(json.dumps(many)), (10, hashlib.sha256(b"x").hexdigest()))

    def test_unpack(self):
        data = pack({"SquadTunes-linux/a.py": b"1", "SquadTunes-linux/tests/b.py": b"2", "SquadTunes-linux/../../evil": b"3", "/evil": b"4", "SquadTunes-linux/link": None, "other/c": b"5"})
        inside = os.path.join(self.t.name, "in")
        os.mkdir(inside)
        self.assertRaises(update.Damaged, update.unpack, data, "0" * 64, inside)
        self.assertEqual(os.listdir(inside), [])
        update.unpack(data, hashlib.sha256(data).hexdigest(), inside)
        self.assertEqual(sorted(os.listdir(inside)), ["a.py", "tests"])
        self.assertEqual(os.listdir(self.t.name), ["in"])
        cut = data[:len(data) // 2]
        self.assertRaises(update.Damaged, update.unpack, cut, hashlib.sha256(cut).hexdigest(), inside)

    def test_press(self):
        done = []
        u = update.Updater(3, lambda: done.append(1))
        u.press()
        self.wait(u, "offline")  # the list is not there
        self.server.files["/list"] = b"<html>"
        u.press()
        self.wait(u, "damaged")
        self.server.files["/list"] = json.dumps([release("linux-trial-3")]).encode()
        u.press()
        self.wait(u, "newest")
        # A new version that does not open is not installed.
        bad = pack({"SquadTunes-linux/squadtunes.py": b"import nothing_like_this"})
        self.server.files.update({"/list": json.dumps([release("linux-trial-4", bad)]).encode(), "/file-4": bad})
        u.press()
        self.wait(u, "found")
        self.assertEqual(u.state(), {"mine": 3, "phase": "found", "number": 4})
        u.press()
        self.wait(u, "damaged")
        self.assertEqual(done, [])
        # A changed file is not installed either.
        self.server.files["/file-4"] = bad + b"x"
        u.press()
        self.wait(u, "found")
        u.press()
        self.wait(u, "damaged")
        good = pack({"SquadTunes-linux/squadtunes.py": b"import sys\nif '--version' in sys.argv: print('SquadTunes 1.8.0, trial 4')\nelse: open(%r, 'w').close()" % os.path.join(self.t.name, "installed")})
        self.server.files.update({"/list": json.dumps([release("linux-trial-4", good)]).encode(), "/file-4": good})
        u.press()
        self.wait(u, "found")
        u.press()
        self.wait(u, "restart")
        time.sleep(0.1)
        self.assertEqual((done, os.path.exists(os.path.join(self.t.name, "installed"))), ([1], True))


if __name__ == "__main__":
    unittest.main()
