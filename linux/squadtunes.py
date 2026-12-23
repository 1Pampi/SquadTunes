#!/usr/bin/env python3
"""SquadTunes for Linux (PipeWire), first proof.

Friends hear a program next to your voice, on the microphone you already use.
The program's sound is linked straight into the voice programs' recording
streams, where PipeWire adds it to the microphone. No device is created,
nothing is installed, and no setting of the computer changes. When this
program ends, every link it made disappears with it.
"""
import argparse
import json
import os
import signal
import subprocess
import sys
import time

NAME = "squadtunes"
IN, OUT = NAME + "-in", NAME + "-out"


class Graph:
    """What is playing, recording and linked right now, from `pw-dump`."""

    def __init__(self, objects):
        self.nodes, self.ports, self.links = {}, {}, {}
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
        # Some programs give their name only once, for all their streams.
        for n, props in list(self.nodes.items()):
            self.nodes[n] = dict(clients.get(props.get("client.id"), {}), **props)

    def program(self, node):
        p = self.nodes[node]
        return p.get("application.process.binary") or p.get("application.name") or p.get("node.name") or ""

    def find(self, name):
        return [n for n, p in self.nodes.items() if p.get("node.name") == name]

    def _streams(self, kind):
        return [n for n, p in sorted(self.nodes.items())
                if p.get("media.class") == kind and p.get("node.name") not in (IN, OUT)]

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


def plan(graph, programs, targets):
    """The links that should exist. targets: names, or None for every program that records a microphone."""
    wanted = set()
    middle_in, middle_out = graph.find(IN), graph.find(OUT)
    if not middle_in or not middle_out:
        return wanted
    for n in graph.players():
        if same(graph.program(n), programs):
            wanted |= graph.pairs(n, middle_in[0])
    for n in graph.listeners():
        name = graph.program(n)
        # A program on both sides would send friends their own voices back.
        if (targets is None or same(name, targets)) and not same(name, programs):
            wanted |= graph.pairs(middle_out[0], n)
    return wanted


def ours(graph):
    """Links that touch our own two streams. Nobody else's link is ever removed."""
    mine = set(graph.find(IN) + graph.find(OUT))
    return {l for l in graph.links if any(graph.ports.get(p, {}).get("node.id") in mine for p in l)}


def read_graph():
    r = subprocess.run(["pw-dump"], capture_output=True, text=True, timeout=10, check=True)
    return Graph(json.loads(r.stdout))


def set_volume(node, volume):
    """Left and right are added up on the way in, so half of it is the full loudness."""
    r = subprocess.run(["pw-cli", "set-param", str(node), "Props", '{ "channelVolumes": [ %.4f ] }' % (volume / 2)],
                       capture_output=True, timeout=5)
    return r.returncode == 0


def start_middle():
    """One stream in, one stream out: gives friends a volume of their own.

    One channel, so that every voice program gets the same loudness.

    The kernel stops it when this program dies in any way, and its links go with it.
    """
    def props(name):
        return json.dumps({"node.name": name, "node.description": "SquadTunes", "application.name": "SquadTunes",
                           "node.autoconnect": False, "node.dont-reconnect": True, "state.restore-props": False})
    return subprocess.Popen(["setpriv", "--pdeathsig", "TERM", "pw-loopback", "-c", "1", "-m", "[ MONO ]", "-l", "20",
                             "--capture-props", props(IN),
                             "--playback-props", props(OUT)])


def apply(graph, wanted):
    now = ours(graph)
    for o, i in now - wanted:
        subprocess.run(["pw-link", "-d", str(o), str(i)], capture_output=True, timeout=5)
    for o, i in wanted - now:
        # Refused when the program closed meanwhile; the next look settles it.
        subprocess.run(["pw-link", str(o), str(i)], capture_output=True, timeout=5)
    return len(wanted - now), len(now - wanted)


def share(programs, targets, volume):
    stop = []
    for s in (signal.SIGINT, signal.SIGTERM):
        signal.signal(s, lambda *_: stop.append(1))
    middle = start_middle()
    shown = ready = None
    try:
        while not stop:
            if middle.poll() is not None:
                middle = start_middle()  # the sound server was restarted
            try:
                g = read_graph()
                end = g.find(OUT)
                if end and end[0] != ready and set_volume(end[0], volume):
                    ready = end[0]
                # Nobody is connected before the volume is right.
                wanted = plan(g, programs, targets) if end and end[0] == ready else set()
                apply(g, wanted)
                out = set(g.channels(g.find(OUT)[0], "output").values()) if g.find(OUT) else set()
                hears = sorted({g.program(g.ports[i]["node.id"]) for o, i in wanted if o in out})
                plays = any(o not in out for o, _ in wanted)
                state = ("sharing with " + ", ".join(hears)) if plays and hears else \
                    "waiting for a voice program" if plays else "waiting for " + ", ".join(programs)
            except (subprocess.SubprocessError, ValueError) as e:
                state = "the sound server does not answer: %s" % type(e).__name__
            if state != shown:
                shown = state
                print(state, flush=True)
            for _ in range(10):
                if not stop:
                    time.sleep(0.1)
    finally:
        middle.terminate()
        middle.wait(timeout=5)


def main():
    a = argparse.ArgumentParser(prog=NAME, description="Friends hear a program next to your voice.")
    a.add_argument("program", nargs="*", help="what friends hear, as shown by --list")
    a.add_argument("--to", action="append", help="only this voice program (default: every one that uses a microphone)")
    a.add_argument("--volume", type=float, default=0.5, help="for friends, 0 to 1")
    a.add_argument("--list", action="store_true", help="show what plays and who listens")
    o = a.parse_args()
    if not 0 <= o.volume <= 1:
        a.error("--volume is from 0 to 1")
    try:
        if o.list or not o.program:
            g = read_graph()
            print("Playing:  ", ", ".join(sorted({g.program(n) for n in g.players()})) or "-")
            print("Listening:", ", ".join(sorted({g.program(n) for n in g.listeners()})) or "-")
            return 0
        share(o.program, o.to, o.volume)
    except FileNotFoundError as e:
        print("Missing: %s. SquadTunes needs PipeWire and its tools (pw-dump, pw-link, pw-loopback)." % e.filename, file=sys.stderr)
        return 1
    except subprocess.SubprocessError:
        print("PipeWire does not answer. Is it running?", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
