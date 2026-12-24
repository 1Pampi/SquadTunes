"""The sound side: what plays, who listens, and the links between them.

A program's sound is linked straight into the voice programs' recording streams,
where PipeWire adds it to the microphone. No device is created and no setting of
the computer changes. When the app ends, everything it made disappears with it.
"""
import array
import json
import math
import os
import queue
import subprocess
import sys
import threading
import time
import wave
from concurrent.futures import Future

PREFIX = "squadtunes-"
IN, OUT = PREFIX + "in", PREFIX + "out"
MINE_IN, MINE_OUT = PREFIX + "mine-in", PREFIX + "mine-out"
KEEP, CLIP, EAR, HEAR = PREFIX + "keep-", PREFIX + "clip-", PREFIX + "ear-", PREFIX + "hear-"
DUCK = 0.35         # the music, while a clip plays or the user speaks
KEEP_SECONDS = 30
HEAR_SECONDS = 5     # of what friends hear, for the user to check
RATE = 48000

NICE = {"chrome": "Chrome", "chromium": "Chromium", "chromium-browser": "Chromium", "firefox": "Firefox", "firefox-bin": "Firefox", "brave": "Brave",
        "msedge": "Edge", "opera": "Opera", "vivaldi-bin": "Vivaldi", "spotify": "Spotify", "vlc": "VLC", "mpv": "mpv", "cs2": "CS2", "hl2_linux": "CS2",
        "vesktop": "Vesktop", "discordcanary": "Discord Canary", "ts3client_linux_amd64": "TeamSpeak"}
# They open the microphone for calls and recordings that have nothing to do with the game, so they are off until chosen.
QUIET = {"chrome", "chromium", "chromium-browser", "firefox", "firefox-bin", "brave", "msedge", "opera", "vivaldi-bin", "obs", "audacity",
         "gnome-sound-recorder", "zoom", "teams", "teams-for-linux", "slack", "skypeforlinux"}


def nice(program):  # the name people know
    return NICE.get(program.lower()) or program[:1].upper() + program[1:]


class Graph:
    """What is playing, recording and linked right now, from `pw-dump`."""

    def __init__(self, objects):
        self.nodes, self.ports, self.links, self.default = {}, {}, {}, None
        clients = {}
        for o in objects:
            kind = o.get("type", "").rsplit(":", 1)[-1]
            info = o.get("info") or {}
            props = info.get("props") or {}
            if kind == "Client":
                clients[o["id"]] = props
            elif kind == "Node":
                self.nodes[o["id"]] = props
            elif kind == "Port":
                self.ports[o["id"]] = dict(props, direction=info.get("direction", ""))
            elif kind == "Link":
                self.links[(info.get("output-port-id"), info.get("input-port-id"))] = o["id"]
            elif kind == "Metadata":
                for m in o.get("metadata") or []:
                    if m.get("key") == "default.audio.sink" and isinstance(m.get("value"), dict):
                        self.default = m["value"].get("name")
        # Some programs give their name only once, for all their streams.
        for n, props in list(self.nodes.items()):
            self.nodes[n] = dict(clients.get(props.get("client.id"), {}), **props)

    def program(self, node):
        p = self.nodes[node]
        binary = p.get("application.process.binary") or ""
        name = p.get("application.name") or p.get("node.name") or ""
        if str(p.get("node.name", "")).startswith("bluez_"):  # a phone that plays through this computer
            return p.get("node.description") or "Bluetooth"
        # Under Wine and Proton every game has the same file name.
        return name if name and (not binary or binary.lower().startswith("wine")) else binary

    def find(self, name):
        return [n for n, p in self.nodes.items() if p.get("node.name") == name]

    def named(self, start):
        return [n for n, p in self.nodes.items() if str(p.get("node.name", "")).startswith(start)]

    def _streams(self, kind):
        return [n for n, p in sorted(self.nodes.items())
                if p.get("media.class") == kind and not str(p.get("node.name", "")).startswith(PREFIX)]

    def players(self):
        return self._streams("Stream/Output/Audio")

    def listeners(self):
        """Programs that record a microphone, without those that record the speakers or only draw a meter.

        A filter on the microphone (noise or echo removal) is left out too: the program behind it
        would hear everything twice, and the filter would cut the music.
        """
        def microphone(p):
            return "node.link-group" not in p and not any(str(p.get(k, "")).lower() == "true" for k in ("stream.capture.sink", "stream.monitor"))
        return [n for n in self._streams("Stream/Input/Audio") if microphone(self.nodes[n])]

    def is_sink(self, node):
        return str(self.nodes.get(node, {}).get("media.class", "")).startswith("Audio/Sink")

    def speaker(self):
        """The headphones or speakers the computer uses now."""
        sinks = [n for n in self.nodes if self.is_sink(n)]
        chosen = [n for n in sinks if self.nodes[n].get("node.name") == self.default]
        return (chosen or sinks or [None])[0]

    def owner(self, port):
        return self.ports.get(port, {}).get("node.id")

    def to_speakers(self, node):
        return {l for l in self.links if self.owner(l[0]) == node and self.is_sink(self.owner(l[1]))}

    def channels(self, node, direction):
        return {p.get("audio.channel", "?"): i for i, p in sorted(self.ports.items(), reverse=True)
                if p.get("node.id") == node and p["direction"] == direction and str(p.get("port.monitor", "")).lower() != "true"}

    def pairs(self, source, target):
        """Left to left and right to right; a single channel is joined with both."""
        outs, ins = self.channels(source, "output"), self.channels(target, "input")
        if not outs or not ins:
            return set()
        if len(outs) == 1 or len(ins) == 1:
            return {(o, i) for o in outs.values() for i in ins.values()}
        return {(outs[c], ins[c]) for c in outs if c in ins}


def same(program, wanted):
    return any(program.lower() == w.lower() for w in wanted)


def heard_in(program, targets):
    """targets: what the user chose, by name. Everyone else is on, unless it is a browser, a recorder or an office call."""
    for name, on in targets.items():
        if name.lower() == program.lower():
            return on
    return program.lower() not in QUIET


def friends(graph, programs, targets):
    # A program on both sides would send friends their own voices back.
    return [n for n in graph.listeners() if heard_in(graph.program(n), targets) and not same(graph.program(n), programs)]


def plan(graph, programs, targets, live=True, clip_who=0, mine=False):
    """The links of ours that should exist. mine: the user hears the music through a volume of their own."""
    wanted = set()
    players = [n for n in graph.players() if same(graph.program(n), programs)]
    listeners = friends(graph, programs, targets)
    start, end, own = graph.find(IN), graph.find(OUT), graph.find(MINE_IN)
    for n in players:
        if live and start and end:
            wanted |= graph.pairs(n, start[0])
        if live and mine and own:
            wanted |= graph.pairs(n, own[0])
        for k in graph.named(KEEP):
            wanted |= graph.pairs(n, k)
    for n in listeners:
        if live and start and end:
            wanted |= graph.pairs(end[0], n)
    for e in graph.named(EAR):
        # What the voice programs themselves get, so a noise filter is respected.
        for o in {l[0] for l in graph.links if graph.owner(l[1]) in listeners}:
            if not str(graph.nodes.get(graph.owner(o), {}).get("node.name", PREFIX)).startswith(PREFIX):
                wanted |= {(o, i) for i in graph.channels(e, "input").values()}
    for h in graph.named(HEAR):
        # Exactly what one voice program gets, on the same sides.
        ins = graph.channels(h, "input")
        for o, i in graph.links:
            if listeners and graph.owner(i) == listeners[0]:
                side = graph.ports[i].get("audio.channel", "?")
                wanted |= {(o, ins[side])} if side in ins else {(o, x) for x in ins.values()}
    for c in graph.named(CLIP):
        if clip_who != 2:
            for n in friends(graph, [], targets):
                wanted |= graph.pairs(c, n)
        if clip_who != 1 and graph.speaker():
            wanted |= graph.pairs(c, graph.speaker())
    return wanted


def ours(graph):
    """Links that touch our own streams. Nobody else's link is touched, except the one of `detach`."""
    mine = set(graph.find(IN) + graph.find(OUT) + graph.find(MINE_IN) + graph.named(KEEP) + graph.named(CLIP) + graph.named(EAR) + graph.named(HEAR))
    return {l for l in graph.links if graph.owner(l[0]) in mine or graph.owner(l[1]) in mine}


def give_back(graph, detached):
    """The links that let the user hear the programs directly again. detached: (from, to) links that were taken away."""
    wanted = set()
    for n in {graph.owner(o) for o, _ in detached} - {None}:
        if graph.to_speakers(n):
            continue
        old = {(o, i) for o, i in detached if graph.owner(o) == n and graph.is_sink(graph.owner(i))}
        wanted |= old or (graph.pairs(n, graph.speaker()) if graph.speaker() else set())
    return wanted


def read_graph():
    r = subprocess.run(["pw-dump"], capture_output=True, text=True, timeout=10, check=True)
    return Graph(json.loads(r.stdout))


def link(o, i, off=False):
    # Refused when a program closed meanwhile; the next look settles it.
    subprocess.run(["pw-link"] + (["-d"] if off else []) + [str(o), str(i)], capture_output=True, timeout=5)


def spawn(args, **more):
    """The kernel stops it when this program dies in any way. Only the engine's own thread may call this: the kernel watches the thread."""
    return subprocess.Popen(["setpriv", "--pdeathsig", "TERM"] + args, **more)


def props(name, **more):
    return json.dumps(dict({"node.name": name, "node.description": "SquadTunes", "application.name": "SquadTunes",
                            "node.dont-reconnect": True, "state.restore-props": False}, **more))


def middle(first, last, channels, connect):
    names = "[ MONO ]" if channels == 1 else "[ FL FR ]"
    return spawn(["pw-loopback", "-c", str(channels), "-m", names, "-l", "20", "--capture-props", props(first, **{"node.autoconnect": False}),
                  "--playback-props", props(last, **({"node.dont-reconnect": False} if connect else {"node.autoconnect": False}))])


def set_volume(node, values):
    r = subprocess.run(["pw-cli", "set-param", str(node), "Props", '{ "channelVolumes": [ %s ] }' % ", ".join("%.4f" % v for v in values)],
                       capture_output=True, timeout=5)
    return r.returncode == 0


def guard():
    """A second small process. If the app dies in the middle, the user hears the music directly again."""
    detached = []
    for line in sys.stdin:
        detached = [tuple(l) for l in json.loads(line)]
    if detached:
        time.sleep(0.2)
        for o, i in give_back(read_graph(), detached):
            link(o, i)


class Monitor:
    """Follows PipeWire's own reports, so nothing runs while nothing changes."""

    def __init__(self, changed):
        self.objects, self.lock, self.changed = {}, threading.Lock(), changed
        self.process = spawn(["stdbuf", "-oL", "pw-dump", "--monitor"], stdout=subprocess.PIPE, text=True, errors="replace")
        threading.Thread(target=self._read, daemon=True).start()

    def _read(self):
        lines = []
        for line in self.process.stdout:
            lines.append(line)
            if line.rstrip("\n") != "]":
                continue
            try:
                batch = json.loads("".join(lines))
            except ValueError:
                batch = []
            lines = []
            seen = False
            with self.lock:
                for o in batch:
                    kind = (o.get("type") or (self.objects.get(o["id"]) or {}).get("type", "")).rsplit(":", 1)[-1]
                    if "type" not in o or ("info" in o and o["info"] is None):
                        self.objects.pop(o["id"], None)
                    else:
                        self.objects[o["id"]] = o
                    seen |= kind in ("Node", "Port", "Link", "Metadata")
            if seen:
                self.changed()
        self.changed()

    def graph(self):
        with self.lock:
            return Graph(list(self.objects.values()))


class Keeper:
    """The last seconds of the music, in memory only. Two recordings take turns, so one of them is always long enough."""

    def __init__(self, folder):
        self.folder, self.running, self.count, self.started = folder, [], 0, -9.0
        for f in os.listdir(folder):
            if f.startswith("keep-"):
                os.remove(os.path.join(folder, f))

    def tick(self, on, now):
        """Returns in how many seconds it needs another look, or None."""
        self.running = [r for r in self.running if r[0].poll() is None or self._drop(r)]
        if not on:
            while self.running:
                self._drop(self.running.pop())
            return None
        turn = KEEP_SECONDS + 2
        if not self.running or now - self.running[-1][2] >= turn:
            if now - self.started < 5:
                return 5.0  # it did not hold; do not try all the time
            self.started = now
            self.count += 1
            path = os.path.join(self.folder, "keep-%d.wav" % self.count)
            p = spawn(["pw-record", "--target", "0", "--rate", str(RATE), "--channels", "1", "--format", "s16", "--volume", "0.5",
                       "-P", props(KEEP + str(self.count)), path], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            self.running.append((p, path, now))
            if len(self.running) > 2:
                self._drop(self.running.pop(0))
        return max(0.1, self.running[-1][2] + turn - now)

    def _drop(self, r):
        r[0].terminate()
        r[0].wait(timeout=5)
        if os.path.exists(r[1]):
            os.remove(r[1])
        return False

    def last(self):
        """The newest seconds, as 16 bit samples of one channel."""
        best = b""
        for _, path, _ in self.running:
            try:
                with open(path, "rb") as f:
                    f.seek(max(0, os.path.getsize(path) - KEEP_SECONDS * RATE * 2 & ~1))
                    data = f.read()
                    if f.tell() - len(data) < 200:  # the whole file: leave its header out
                        at = data.find(b"data")
                        data = data[at + 8:] if at >= 0 else b""
            except OSError:
                continue
            best = max(best, data[:len(data) & ~1], key=len)
        return best


class Speech:
    """Is the user speaking? Follows the room's background noise, so it works with quiet and loud microphones. The same rules as on Windows."""

    def __init__(self):
        self.floor, self.hold, self.on = 0.001, 0.0, False

    def hear(self, samples, seconds):
        level = (sum(s * s for s in samples) / max(1, len(samples))) ** 0.5 / 32768
        self.floor = max(level, 0.0002) if level < self.floor else min(self.floor * (1 + 0.05 * seconds), 0.02)
        self.hold = 0.5 if level > max(self.floor * 4, 0.004) else self.hold - seconds
        before, self.on = self.on, self.hold > 0
        return self.on != before


class Ear:
    """Measures the microphone's loudness while sharing. The sound stays in memory for minutes at most, and is never kept."""
    SLOW, TURN = 8000, 300

    def __init__(self, folder, changed):
        self.folder, self.changed = folder, changed
        self.process, self.path, self.started, self.count, self.speech = None, "", -9.0, 0, Speech()
        for f in os.listdir(folder):
            if f.startswith("ear-"):
                os.remove(os.path.join(folder, f))

    def tick(self, on, now):
        """Returns in how many seconds it needs another look, or None."""
        if self.process and (not on or self.process.poll() is not None or now - self.started >= self.TURN):
            p, self.process = self.process, None
            if p.poll() is None:
                p.terminate()
            p.wait(timeout=5)
            if os.path.exists(self.path):
                os.remove(self.path)
        if not on:
            self.speech = Speech()
            return None
        if not self.process:
            if now - self.started < 5:
                return 5.0
            self.started, self.count = now, self.count + 1
            self.path = os.path.join(self.folder, "ear-%d.wav" % self.count)
            self.process = spawn(["pw-record", "--target", "0", "--rate", str(self.SLOW), "--channels", "1", "--format", "s16",
                                  "-P", props(EAR + str(self.count)), self.path], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            threading.Thread(target=self._listen, args=(self.process, self.path), daemon=True).start()
        return max(0.1, self.started + self.TURN - now)

    def _listen(self, process, path):
        at = 0
        while self.process is process:
            time.sleep(0.06)
            try:
                with open(path, "rb") as f:
                    if not at:
                        head = f.read(200)
                        at = head.find(b"data") + 8 if len(head) == 200 and b"data" in head else 0
                        continue
                    f.seek(at)
                    data = f.read(self.SLOW)  # half a second at most
            except OSError:
                continue
            data = data[:len(data) & ~1]
            at += len(data)
            if data and self.speech.hear(array.array("h", data), len(data) / 2 / self.SLOW):
                self.changed()


def bare(path):
    """The samples of a sound file whose program was stopped in the middle, so that its header may be wrong."""
    try:
        with open(path, "rb") as f:
            data = f.read()
    except OSError:
        return b""
    at = data.find(b"data")
    return data[at + 8:] if at >= 0 else b""


def cue(up):
    """A small sound for a shortcut key: up for on, down for off."""
    steps = (660, 880) if up else (880, 660)
    s = array.array("h")
    for f in steps:
        s.extend(int(2600 * math.sin(2 * math.pi * f * i / RATE) * min(1, i / 240, (3360 - i) / 480)) for i in range(3360))
    return s.tobytes()


class Engine(threading.Thread):
    """Owns every helper process. Other threads ask it through `call`."""

    def __init__(self, settings, folder, program):
        super().__init__(daemon=True)
        self.settings, self.program, self.folder = settings, program, folder
        self.jobs = queue.Queue()
        self.monitor = self.music = self.mine = self.guard = self.beep = None
        self.keeper, self.ear = Keeper(folder), Ear(folder, self.wake)
        self.clips, self.count = {}, 0      # node name -> (process, clip id, end)
        self.volumes = {}                   # node id -> the volume it was given
        self.detached = set()
        self.hear = None                    # (what it does now, process, file, end)
        self.graph, self.state, self.names = Graph([]), "off", []
        self.stopping = False

    nice = staticmethod(nice)

    def call(self, work):
        """Runs work on the engine's thread and returns its answer."""
        f = Future()
        self.jobs.put((work, f))
        return f.result(timeout=5)

    def wake(self):
        self.jobs.put(None)

    def run(self):
        wait = 0.0
        while not self.stopping:
            try:
                jobs = [self.jobs.get(timeout=wait)]
                time.sleep(0.01)  # a program that opens reports many things at once
            except queue.Empty:
                jobs = []
            while not self.jobs.empty():
                jobs.append(self.jobs.get())
            for j in [j for j in jobs if j]:
                try:
                    j[1].set_result(j[0]())
                except Exception as e:  # goes to whoever asked
                    j[1].set_exception(e)
            try:
                wait = self.tick(time.monotonic())
            except (subprocess.SubprocessError, OSError, ValueError) as e:
                print("SquadTunes: %s" % e, file=sys.stderr, flush=True)
                self.state, wait = "nosound", 2.0
        self._close()

    def tick(self, now):
        s = self.settings
        if self.monitor is None or self.monitor.process.poll() is not None:
            again = self.monitor is not None
            self.monitor = Monitor(self.wake)
            self.volumes, self.detached = {}, set()
            if again:
                self.state = "nosound"
                return 2.0
        g = self.graph = self.monitor.graph()
        players = [n for n in g.players() if same(g.program(n), s.programs)]

        for name, (p, _, end) in list(self.clips.items()):
            if p.poll() is not None or now > end:
                self._end(name)

        if self.hear and (now > self.hear[3] or self.hear[1].poll() is not None):
            self._heard(now)

        self.music = self._keep(self.music, s.live, lambda: middle(IN, OUT, 1, False))
        volume = s.theirs * (DUCK if self.clips or (s.duck and self.ear.speech.on) else 1)
        end = g.find(OUT)
        # Left and right are added up on the way in, so half is the full loudness. Nobody is connected before the volume is right.
        ready = bool(end) and self._volume(end[0], [volume / 2])

        own = s.live and (s.only_friends or s.mine < 1) and bool(s.programs)
        self.mine = self._keep(self.mine, own or bool(self.detached), lambda: middle(MINE_IN, MINE_OUT, 2, True))
        out = g.find(MINE_OUT)
        own_ready = bool(out) and self._volume(out[0], [0.0 if s.only_friends else s.mine] * 2) and bool(g.to_speakers(out[0]))
        # The user keeps hearing this way until the direct way is back.
        wanted = plan(g, s.programs, s.targets, s.live and ready, s.clip_who, own_ready and (own or bool(self.detached)))
        next_keep = self.keeper.tick(s.keep and bool(players), now)
        next_ear = self.ear.tick(s.duck and s.live and bool(players) and bool(friends(g, s.programs, s.targets)), now)
        self._apply(g, wanted)
        self._detach(g, players if own and own_ready else [], wanted)
        self._describe(g, players, wanted)
        waits = [20.0] + [w for w in (next_keep, next_ear) if w] + [max(0.05, c[2] - now) for c in self.clips.values()]
        if self.hear:
            waits.append(max(0.05, self.hear[3] - now))
        return min(waits)

    @staticmethod
    def _keep(process, on, start):
        if process is not None and (not on or process.poll() is not None):
            if process.poll() is None:
                process.terminate()
            process.wait(timeout=5)
            process = None
        return start() if on and process is None else process

    def _volume(self, node, values):
        if self.volumes.get(node) != values:
            if not set_volume(node, values):
                return False
            self.volumes[node] = values
        return True

    @staticmethod
    def _apply(g, wanted):
        now = ours(g)
        for o, i in now - wanted:
            link(o, i, off=True)
        for o, i in sorted(wanted - now):
            link(o, i)

    def _detach(self, g, players, wanted):
        """Takes the direct way to the speakers from the shared programs, once their other way is linked."""
        take = set()
        for n in players:
            through = g.pairs(n, g.find(MINE_IN)[0])
            if through and through <= set(g.links):
                take |= g.to_speakers(n)
        if take - self.detached:
            self.detached |= take
            self._tell_guard()  # first, so that no moment is unprotected
        for o, i in take:
            link(o, i, off=True)
        back = {l for l in self.detached if g.owner(l[0]) not in players}
        if back:
            missing = give_back(g, back)
            for o, i in missing:
                link(o, i)
            if not missing:
                self.detached -= back
                self._tell_guard()
                self.wake()

    def _tell_guard(self):
        if self.guard is None or self.guard.poll() is not None:
            # A session of its own, so that whatever stops the app does not stop it too.
            self.guard = subprocess.Popen([sys.executable, self.program, "--guard"], stdin=subprocess.PIPE, text=True, start_new_session=True)
        self.guard.stdin.write(json.dumps(sorted(self.detached)) + "\n")
        self.guard.stdin.flush()

    def _describe(self, g, players, wanted):
        s = self.settings
        heard = sorted({g.program(n) for n in friends(g, s.programs, s.targets)}, key=str.lower)
        self.names = [nice(n) for n in heard]
        self.state = "choose" if not s.programs else "off" if not s.live else "noone" if not heard else "silent" if not players else "sending"

    def play(self, clip, path, seconds):
        """A second press stops the clip."""
        def work():
            for name, c in list(self.clips.items()):
                if c[1] == clip:
                    self._end(name)
                    return False
            g = self.graph
            if not (self.settings.clip_who != 1 and g.speaker()) and not friends(g, [], self.settings.targets):
                return False  # nobody would hear it
            self.count += 1
            name = CLIP + str(self.count)
            p = spawn(["pw-play", "--target", "0", "--volume", "%.3f" % self.settings.clips, "-P", props(name), path],
                      stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            self.clips[name] = (p, clip, time.monotonic() + seconds + 2)
            return True
        return self.call(work)

    def _end(self, name):
        p = self.clips.pop(name)[0]
        if p.poll() is None:
            p.terminate()
        p.wait(timeout=5)

    def stop_clips(self):
        self.call(lambda: [self._end(n) for n in list(self.clips)] and None)

    def playing(self):
        return {c[1] for c in list(self.clips.values())}

    def last(self):
        return self.call(self.keeper.last)

    def check(self):
        """Records what friends hear for a few seconds, and then plays it to the user. A second press stops. False: nobody listens."""
        def work():
            if self.hear:
                self._stop_hearing()
                return True
            if not friends(self.graph, self.settings.programs, self.settings.targets):
                return False
            self.count += 1
            path = os.path.join(self.folder, "hear.wav")
            p = spawn(["pw-record", "--target", "0", "--rate", str(RATE), "--channels", "2", "--format", "s16", "-P", props(HEAR + str(self.count)), path],
                      stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            self.hear = ("record", p, path, time.monotonic() + HEAR_SECONDS + 0.5)
            return True
        return self.call(work)

    def _stop_hearing(self):
        _, p, path, _ = self.hear
        self.hear = None
        if p.poll() is None:
            p.terminate()
        p.wait(timeout=5)
        if os.path.exists(path):
            os.remove(path)

    def _heard(self, now):
        doing, p, path, _ = self.hear
        if doing == "record":
            if p.poll() is None:
                p.terminate()
            p.wait(timeout=5)
            data = bare(path)
            data = data[:len(data) & ~3]
            if data:
                with wave.open(path, "wb") as w:
                    w.setparams((2, 2, RATE, 0, "NONE", ""))
                    w.writeframes(data)
                self.hear = ("play", self._to_me(path), path, now + len(data) / 4 / RATE + 1)
                return
        self._stop_hearing()

    @staticmethod
    def _to_me(path):
        return spawn(["pw-play", "-P", props(PREFIX + "to-me"), path], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    def hearing(self):
        h = self.hear
        return h[0] if h else ""

    def cue(self, up):
        def work():
            path = os.path.join(self.folder, "cue-%d.wav" % up)
            with wave.open(path, "wb") as w:
                w.setparams((1, 2, RATE, 0, "NONE", ""))
                w.writeframes(cue(up))
            if self.beep:
                self.beep.kill()
                self.beep.wait(timeout=5)
            self.beep = self._to_me(path)
        self.call(work)

    def programs(self):
        """Everything that can be shared: what plays now, and what was chosen before."""
        g = self.graph
        now = {g.program(n) for n in g.players()} - {""}
        names = {n.lower(): n for n in list(self.settings.programs) + sorted(now)}
        return [(n, k in {x.lower() for x in now}) for k, n in sorted(names.items())]

    def voices(self):
        g = self.graph
        names = {n.lower(): n for n in list(self.settings.targets) + sorted({g.program(x) for x in g.listeners()} - {""})}
        return [(n, heard_in(n, self.settings.targets)) for _, n in sorted(names.items())]

    def close(self):
        self.stopping = True
        self.wake()
        self.join(timeout=8)

    def _close(self):
        try:
            if self.detached:
                for o, i in give_back(self.monitor.graph(), self.detached):
                    link(o, i)
                self.detached = set()
                self._tell_guard()
            for name in list(self.clips):
                self._end(name)
            self.keeper.tick(False, 0)
            self.ear.tick(False, 0)
            if self.hear:
                self._stop_hearing()
        finally:
            for p in (self.beep, self.mine, self.music, self.monitor and self.monitor.process):
                if p is not None and p.poll() is None:
                    p.terminate()
                    p.wait(timeout=5)
