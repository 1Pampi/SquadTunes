"""The settings, the sound board, the two web servers and the QR code, with a pretend engine."""
import http.client
import json
import os
import sys
import tempfile
import unittest
from urllib.parse import quote

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import qr
import sound
import store
import web

SECOND = b"\x01\x02" * 48000


class Pretend:
    nice, state, names = staticmethod(sound.nice), "sending", ["Discord"]

    def __init__(self):
        self.done = []

    def programs(self): return [("spotify", True), ("a <b>", False)]
    def voices(self): return [("Discord", True)]
    def playing(self): return set()
    def play(self, *a): self.done.append(a)
    def stop_clips(self): self.done.append("stop")
    def last(self): return SECOND
    def wake(self): pass
    def hearing(self): return ""
    def check(self): self.done.append("check"); return self.state == "sending"
    def cue(self, up): self.done.append(("cue", up))


class Disk(unittest.TestCase):
    def setUp(self):
        self.t = tempfile.TemporaryDirectory()
        self.addCleanup(self.t.cleanup)

    def file(self, name): return os.path.join(self.t.name, name)

    def test_settings_stay(self):
        s = store.Settings(self.file("s.json"))
        s.programs, s.mine, s.targets, s.live, s.keep = ["spotify"], 0.3, {"cs2": False}, True, False
        s.save()
        n = store.Settings(self.file("s.json"))
        self.assertEqual((n.programs, n.mine, n.targets, n.keep), (["spotify"], 0.3, {"cs2": False}, False))
        self.assertFalse(n.live)  # never shares by itself
        n.auto_live = True
        n.save()
        self.assertTrue(store.Settings(self.file("s.json")).live)  # unless the user asked for it
        n.programs = []
        n.save()
        self.assertFalse(store.Settings(self.file("s.json")).live)

    def test_open_with_the_computer(self):
        s = store.Startup("/home/x y/squadtunes")
        s.path = self.file("autostart/squadtunes.desktop")
        self.assertFalse(s.on())
        s.set(True)
        with open(s.path) as f:
            self.assertIn('Exec="/home/x y/squadtunes" --hidden', f.read())
        s.set(False)
        s.set(False)
        self.assertFalse(s.on())

    def test_broken_settings(self):
        for text in ("", "[]", "{", '{"mine": "x", "programs": [1, "a"], "clip_who": 9, "theirs": 7, "targets": null, "look": 7, "keep": 1}'):
            with open(self.file("s.json"), "w") as f:
                f.write(text)
            s = store.Settings(self.file("s.json"))
            self.assertEqual((s.mine, s.clip_who, s.look, s.keep), (1.0, 0, 0, True))
        self.assertEqual((s.programs, s.theirs), (["a"], 1.0))

    def test_board(self):
        b = store.Board(self.file("c"))
        a = b.put("", "  one\n two ", SECOND)
        self.assertEqual((a["name"], a["seconds"]), ("one two", 1.0))
        z = b.put("", "", SECOND)
        self.assertTrue(b.set_picture(a["id"], b"\xff\xd8\xff123"))
        self.assertFalse(b.set_picture(a["id"], b"<svg>"))
        b.put(a["id"], "new", b"")
        b.move(a["id"], 1)
        n = store.Board(self.file("c"))
        self.assertEqual([c["name"] for c in n.list], [z["name"], "new"])
        self.assertEqual(n.picture(a["id"]), b"\xff\xd8\xff123")
        self.assertEqual((n.named("NEW"), n.named("1")["id"], n.named("3")), (n.list[1], z["id"], None))
        self.assertTrue(n.remove(a["id"]))
        self.assertEqual(sorted(os.listdir(self.file("c"))), sorted(["board.json", z["id"] + ".wav"]))

    def test_board_limits(self):
        b = store.Board(self.file("c"))
        self.assertIsNone(b.put("", "x", SECOND * 61))
        self.assertIsNone(b.put("", "x", b"12"))
        self.assertIsNone(b.put("../../x", "x", SECOND))
        for _ in range(store.MOST_CLIPS):
            self.assertTrue(b.put("", "x", SECOND[:9600]))
        self.assertIsNone(b.put("", "x", SECOND))


class Web(unittest.TestCase):
    def setUp(self):
        t = tempfile.TemporaryDirectory()
        self.addCleanup(t.cleanup)
        self.settings, self.board, self.engine = store.Settings(os.path.join(t.name, "s")), store.Board(os.path.join(t.name, "c")), Pretend()
        self.app = web.App(self.settings, self.board, self.engine, b"<page>", lambda: None)
        self.pc, self.phone = (web.Server("127.0.0.1", 0, k * 32, self.app, p) for k, p in (("a", False), ("b", True)))
        self.addCleanup(self.pc.stop)
        self.addCleanup(self.phone.stop)

    def ask(self, server, a, v="", n="", body=b"", key=None, method="POST", path="/do", host=None):
        c = http.client.HTTPConnection("127.0.0.1", server.server_port, timeout=5)
        self.addCleanup(c.close)
        h = {"X-Key": server.key if key is None else key}
        if host:
            h["Host"] = host
        c.request(method, "%s?a=%s&v=%s&n=%s" % (path, a, quote(v), quote(n)) if path == "/do" else path, body or None, h)
        r = c.getresponse()
        data = r.read()
        return r.status, json.loads(data) if r.headers["Content-Type"].startswith("application/json") else data

    def test_the_key_and_the_name(self):
        self.assertEqual(self.ask(self.phone, "live", "1", key="x")[0], 403)
        self.assertEqual(self.ask(self.phone, "live", "1", key=self.pc.key)[0], 403)
        self.assertEqual(self.ask(self.pc, "state", host="evil.example")[0], 403)
        self.assertEqual(self.ask(self.pc, "", method="GET", path="/", host="evil.example")[0], 403)
        self.assertEqual(self.ask(self.pc, "", method="GET", path="/"), (200, b"<page>"))
        self.assertEqual(self.ask(self.pc, "live", "1", method="GET")[0], 404)
        self.assertEqual(self.ask(self.pc, "", method="GET", path="/../store.py")[0], 404)

    def test_the_phone_does_less(self):
        c = self.board.put("", "x", SECOND)
        for a in ("put", "face", "remove", "sound", "quit", "remote", "newkey", "target", "english", "look", "keep", "clipwho", "clips", "move", "duck", "cue", "auto_live", "startup", "check", "update"):
            self.assertEqual(self.ask(self.phone, a, c["id"], "1")[0], 400, a)
        self.assertEqual(self.ask(self.phone, "state", body=b"123")[0], 413)
        s = self.ask(self.phone, "state")[1]
        self.assertFalse({"code", "command", "targets", "remote", "update", "startup"} & set(s))
        self.assertEqual(len(self.board.list), 1)

    def test_look(self):
        self.assertEqual(self.ask(self.pc, "state")[1]["look"], 0)  # like the computer, until the user chooses
        self.assertEqual(self.ask(self.pc, "look", "2")[1]["look"], 2)
        self.assertEqual(self.ask(self.pc, "look", "3")[0], 400)
        self.assertEqual(store.Settings(self.settings.path).look, 2)

    def test_control(self):
        self.assertFalse(self.ask(self.phone, "live", "1")[1]["live"])  # nothing is chosen yet
        self.ask(self.phone, "program", "spotify")
        self.assertEqual(self.ask(self.phone, "program", "unknown")[0], 400)
        self.assertTrue(self.ask(self.phone, "live", "1")[1]["live"])
        self.assertFalse(self.ask(self.pc, "live", "toggle")[1]["live"])
        self.assertEqual(self.ask(self.phone, "theirs", "30")[1]["theirs"], 30)
        for bad in ("-1", "101", "nan", "x", ""):
            self.assertEqual(self.ask(self.phone, "theirs", bad)[0], 400, bad)
        self.assertTrue(self.ask(self.phone, "who", "friends")[1]["onlyFriends"])
        self.assertFalse(self.ask(self.pc, "target", "Discord")[1]["targets"] is None)
        self.assertEqual(self.settings.targets, {"Discord": False})

    def test_shortcuts(self):
        self.settings.programs = ["spotify"]
        self.assertTrue(self.ask(self.pc, "live", "toggle", "key")[1]["live"])
        self.assertTrue(self.ask(self.pc, "who", "switch", "key")[1]["onlyFriends"])
        self.assertEqual(self.engine.done, [("cue", True), ("cue", False)])
        self.ask(self.phone, "live", "toggle", "key")
        self.settings.cue = False
        self.ask(self.pc, "live", "toggle", "key")
        self.assertEqual(len(self.engine.done), 2)  # not from the phone, and not when it is off
        self.assertEqual(self.ask(self.pc, "theirs", "up")[1]["theirs"], 55)
        self.settings.theirs = 0.02
        self.assertEqual(self.ask(self.pc, "theirs", "down")[1]["theirs"], 0)

    def test_hear_what_friends_hear(self):
        self.assertNotIn("nobody", self.ask(self.pc, "check")[1])
        self.engine.state = "noone"
        self.assertTrue(self.ask(self.pc, "check")[1]["nobody"])

    def test_clips(self):
        made = self.ask(self.pc, "put", "", "שיר", SECOND)[1]
        self.assertEqual(made["clips"][0]["name"], "שיר")
        self.assertEqual(self.ask(self.pc, "sound", made["saved"])[1][44:], SECOND)
        self.ask(self.pc, "face", made["saved"], "", b"\xff\xd8\xffabc")
        self.assertTrue(self.ask(self.phone, "picture", made["saved"])[1]["picture"].startswith("data:image/jpeg;base64,/9j/"))
        self.ask(self.phone, "clip", made["saved"])
        self.assertEqual(self.engine.done[-1][0], made["saved"])
        self.assertEqual(self.ask(self.pc, "clip", "שיר")[0], 200)
        self.assertEqual(self.ask(self.pc, "clip", "אחר")[0], 400)
        self.assertEqual(len(self.ask(self.phone, "clipsave")[1]["clips"]), 2)

    def test_too_much(self):
        """Refused by its announced size, before any of it is read."""
        c = http.client.HTTPConnection("127.0.0.1", self.pc.server_port, timeout=5)
        self.addCleanup(c.close)
        c.putrequest("POST", "/do?a=put")
        c.putheader("X-Key", self.pc.key)
        c.putheader("Content-Length", str(web.MOST_BODY + 1))
        c.endheaders()
        self.assertEqual(c.getresponse().status, 413)

    def test_home_only(self):
        for a, home in (("192.168.1.5", 1), ("10.0.0.1", 1), ("172.31.0.1", 1), ("172.32.0.1", 0), ("8.8.8.8", 0), ("::1", 0), ("x", 0)):
            self.assertEqual(web.is_home(a), bool(home), a)


class Code(unittest.TestCase):
    def test_same_as_windows(self):
        """Made by the Windows version, whose codes were read by a real phone."""
        with open(os.path.join(os.path.dirname(__file__), "qr.txt")) as f:
            text, *rows = f.read().split()
        self.assertEqual(qr.make(text), rows)
        self.assertRaises(ValueError, qr.make, "x" * 79)


if __name__ == "__main__":
    unittest.main()
