"""The decisions, without a sound server."""
import os
import sys
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import sound as st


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
        self.assertEqual(st.plan(st.Graph(WORLD), ["spotify"], {}), MUSIC | {(31, 41), (32, 41), (31, 51), (32, 52)})

    def test_only_the_chosen_one(self):
        self.assertEqual(st.plan(st.Graph(WORLD), ["Spotify"], {"discord": True, "CS2": False}), MUSIC | {(31, 41), (32, 41)})

    def test_no_echo(self):
        self.assertFalse({i for _, i in st.plan(st.Graph(WORLD), ["discord"], {})} & {41})

    def test_only_our_links_are_ours(self):
        g = st.Graph(WORLD + [link(100, 31, 41), link(101, 11, 21)])
        self.assertEqual(st.ours(g), {(31, 41), (11, 21)})  # the microphone's own link stays out

    def test_not_ready(self):
        self.assertEqual(st.plan(st.Graph(WORLD[:3]), ["spotify"], {}), set())

    def test_name_from_the_client(self):
        g = st.Graph([{"id": 5, "type": "PipeWire:Interface:Client", "info": {"props": {"application.process.binary": "firefox"}}},
                      node(1, PLAY, "AudioStream", **{"client.id": 5}), {"id": 7, "type": "PipeWire:Interface:Node", "info": None}])
        self.assertEqual(g.program(1), "firefox")


class Window(unittest.TestCase):
    """The parts that came with the window: a volume of my own, clips, and what is on by default."""
    MORE = [node(200, "Audio/Sink", "speaker"), port(201, 200, "input", "FL"), port(202, 200, "input", "FR"), link(203, 11, 201), link(204, 12, 202),
            node(210, REC, st.MINE_IN), port(211, 210, "input", "FL"), port(212, 210, "input", "FR"),
            node(220, PLAY, st.CLIP + "1"), port(221, 220, "output", "MONO"),
            node(230, REC, "RecordStream", "firefox"), port(231, 230, "input", "MONO")]
    CLIP_FRIENDS, CLIP_ME = {(221, 41), (221, 51), (221, 52)}, {(221, 201), (221, 202)}

    def setUp(self):
        self.g = st.Graph(WORLD + self.MORE)

    def test_my_own_volume(self):
        self.assertLessEqual({(11, 211), (12, 212)}, st.plan(self.g, ["spotify"], {}, mine=True))
        self.assertFalse({(11, 211), (12, 212)} & st.plan(self.g, ["spotify"], {}))

    def test_who_hears_a_clip(self):
        clip = [{l for l in st.plan(self.g, [], {}, live=False, clip_who=w) if l[0] == 221} for w in (0, 1, 2)]
        self.assertEqual(clip, [self.CLIP_FRIENDS | self.CLIP_ME, self.CLIP_FRIENDS, self.CLIP_ME])

    def test_nothing_goes_out_before_the_press(self):
        self.assertFalse({l for l in st.plan(self.g, ["spotify"], {}, live=False) if l[0] != 221})

    def test_browser_calls_only_when_chosen(self):
        self.assertFalse(st.heard_in("firefox", {}))
        self.assertTrue(st.heard_in("firefox", {"Firefox": True}))

    def test_direct_way_comes_back(self):
        away = st.Graph([o for o in WORLD + self.MORE if o["id"] not in (203, 204)])
        self.assertEqual(st.give_back(away, {(11, 201), (12, 202)}), {(11, 201), (12, 202)})
        self.assertEqual(st.give_back(away, {(11, 999), (12, 998)}), {(11, 201), (12, 202)})  # other headphones meanwhile
        self.assertEqual(st.give_back(self.g, {(11, 201)}), set())                             # it is already back
        self.assertEqual(st.give_back(away, {(777, 201)}), set())                              # the program was closed

    def test_the_ear_hears_only_the_microphone(self):
        g = st.Graph(WORLD + self.MORE + [node(400, REC, st.EAR + "1"), port(401, 400, "input", "MONO"), link(402, 31, 41), link(403, 221, 51)])
        self.assertEqual({l for l in st.plan(g, ["spotify"], {}) if l[1] == 401}, {(81, 401)})

    def test_hears_what_friends_hear(self):
        g = st.Graph(WORLD + [link(95, 31, 41), node(30, REC, st.HEAR + "1"), port(301, 30, "input", "FL"), port(302, 30, "input", "FR")])
        self.assertEqual({l for l in st.plan(g, ["spotify"], {}) if l[1] in (301, 302)}, {(o, i) for o in (81, 31) for i in (301, 302)})

    def test_a_phone_by_its_own_name(self):
        g = st.Graph([node(1, PLAY, "bluez_input.AA.2", **{"node.description": "My phone"})])
        self.assertEqual((g.program(1), g.players()), ("My phone", [1]))

    def test_cue(self):
        s = st.cue(True)
        self.assertEqual(len(s), 2 * 3360 * 2)
        self.assertNotEqual(s, st.cue(False))

    def test_speech(self):
        s, quiet, voice = st.Speech(), [30, -30] * 240, [2000, -2000] * 240
        self.assertFalse([s.hear(quiet, 0.06) for _ in range(50)][-1] or s.on)
        self.assertTrue(s.hear(voice, 0.06) and s.on)
        self.assertTrue([s.hear(quiet, 0.06) for _ in range(5)] and s.on)       # a breath between words
        self.assertTrue([s.hear(quiet, 0.06) for _ in range(6)] and not s.on)

    def test_wine_games_by_their_own_name(self):
        g = st.Graph([node(1, REC, "x", "wine64-preloader", **{"application.name": "Game.exe"})])
        self.assertEqual(g.program(1), "Game.exe")

    def test_the_chosen_headphones(self):
        g = st.Graph(self.MORE + [node(300, "Audio/Sink", "headset"), {"id": 301, "type": "PipeWire:Interface:Metadata", "metadata": [{"subject": 0, "key": "default.audio.sink", "value": {"name": "headset"}}]}])
        self.assertEqual(g.speaker(), 300)


if __name__ == "__main__":
    unittest.main()
