"""The decisions, without a sound server."""
import os
import sys
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import squadtunes as st


def node(i, cls, name, binary=None, **more):
    p = {"media.class": cls, "node.name": name}
    if binary:
        p["application.process.binary"] = binary
    p.update(more)
    return {"id": i, "type": "PipeWire:Interface:Node", "info": {"props": p}}


def port(i, n, direction, channel, **more):
    return {"id": i, "type": "PipeWire:Interface:Port", "info": {"direction": direction, "props": dict({"node.id": n, "audio.channel": channel}, **more)}}


def link(i, o, n):
    return {"id": i, "type": "PipeWire:Interface:Link", "info": {"output-port-id": o, "input-port-id": n}}


PLAY, REC = "Stream/Output/Audio", "Stream/Input/Audio"
WORLD = [
    node(1, PLAY, "Spotify", "spotify"), port(11, 1, "output", "FL"), port(12, 1, "output", "FR"),
    node(2, REC, st.IN), port(21, 2, "input", "FL"), port(22, 2, "input", "FR"), port(23, 2, "output", "FL", **{"port.monitor": True}),
    node(3, PLAY, st.OUT), port(31, 3, "output", "FL"), port(32, 3, "output", "FR"),
    node(4, REC, "WEBRTC VoiceEngine", "Discord"), port(41, 4, "input", "MONO"),
    node(5, REC, "game", "cs2"), port(51, 5, "input", "FL"), port(52, 5, "input", "FR"),
    node(6, REC, "meter", "pavucontrol", **{"stream.monitor": "true"}), port(61, 6, "input", "MONO"),
    node(7, REC, "obs", "obs", **{"stream.capture.sink": True}), port(71, 7, "input", "FL"),
    node(10, REC, "rnnoise", "pipewire", **{"node.link-group": "filter-1"}), port(110, 10, "input", "MONO"),
    node(8, "Audio/Source", "mic"), port(81, 8, "output", "MONO"), link(90, 81, 41),
    node(9, PLAY, "Discord", "Discord"), port(91, 9, "output", "FL"), port(92, 9, "output", "FR"),
]
MUSIC = {(11, 21), (12, 22)}


class Plan(unittest.TestCase):
    def test_everyone_who_uses_a_microphone(self):
        self.assertEqual(st.plan(st.Graph(WORLD), ["spotify"], None), MUSIC | {(31, 41), (32, 41), (31, 51), (32, 52)})

    def test_only_the_chosen_one(self):
        self.assertEqual(st.plan(st.Graph(WORLD), ["Spotify"], ["discord"]), MUSIC | {(31, 41), (32, 41)})

    def test_no_echo(self):
        self.assertFalse({i for _, i in st.plan(st.Graph(WORLD), ["discord"], None)} & {41})

    def test_only_our_links_are_ours(self):
        g = st.Graph(WORLD + [link(100, 31, 41), link(101, 11, 21)])
        self.assertEqual(st.ours(g), {(31, 41), (11, 21)})  # the microphone's own link stays out

    def test_not_ready(self):
        self.assertEqual(st.plan(st.Graph(WORLD[:3]), ["spotify"], None), set())

    def test_name_from_the_client(self):
        g = st.Graph([{"id": 5, "type": "PipeWire:Interface:Client", "info": {"props": {"application.process.binary": "firefox"}}},
                      node(1, PLAY, "AudioStream", **{"client.id": 5}), {"id": 7, "type": "PipeWire:Interface:Node", "info": None}])
        self.assertEqual(g.program(1), "firefox")


if __name__ == "__main__":
    unittest.main()
