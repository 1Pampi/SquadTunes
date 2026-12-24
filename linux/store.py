"""What is kept on the disk: the settings and the sound board."""
import json
import os
import re
import secrets
import time
import wave

RATE = 48000
MOST_CLIPS, LONGEST, MOST_PICTURE = 60, 60, 400_000


def write(path, data):
    """All or nothing, and readable only by the user."""
    part = path + ".part"
    with open(os.open(part, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600), "wb") as f:
        f.write(data)
    os.replace(part, path)


def folder(variable, usual):
    path = os.path.join(os.environ.get(variable) or os.path.join(os.path.expanduser("~"), usual), "squadtunes")
    os.makedirs(path, mode=0o700, exist_ok=True)
    return path


class Settings:
    KINDS = {"programs": list, "targets": dict, "live": bool, "only_friends": bool, "mine": float, "theirs": float, "clips": float,
             "clip_who": int, "keep": bool, "duck": bool, "cue": bool, "auto_live": bool, "english": bool, "look": int, "remote": bool, "remote_key": str}

    def __init__(self, path):
        self.path = path
        self.programs, self.targets = [], {}
        self.live = self.only_friends = self.remote = self.auto_live = False
        self.keep = self.duck = self.cue = True
        self.mine, self.theirs, self.clips, self.clip_who = 1.0, 0.5, 0.7, 0
        self.look = 0  # 0 like the computer, 1 dark, 2 light
        self.english = not (os.environ.get("LC_ALL") or os.environ.get("LC_MESSAGES") or os.environ.get("LANG") or "").startswith("he")
        self.remote_key = ""
        try:
            with open(path, encoding="utf-8") as f:
                saved = json.load(f)
        except (OSError, ValueError):
            saved = {}
        for k, kind in self.KINDS.items():
            v = saved.get(k) if isinstance(saved, dict) else None
            if kind is float and type(v) in (int, float):
                setattr(self, k, min(1.0, max(0.0, float(v))))
            elif type(v) is kind and kind is not float:
                setattr(self, k, v)
        self.programs = [p for p in self.programs if isinstance(p, str)]
        self.targets = {str(k): bool(v) for k, v in self.targets.items()}
        self.clip_who = self.clip_who if self.clip_who in (0, 1, 2) else 0
        self.look = self.look if self.look in (0, 1, 2) else 0
        self.live = self.auto_live and bool(self.programs)  # otherwise sharing always starts with a press

    def save(self):
        write(self.path, json.dumps({k: getattr(self, k) for k in self.KINDS if k != "live"}, ensure_ascii=False, indent=1).encode())


class Startup:
    """Opening together with the computer: one small file that every desktop knows."""

    def __init__(self, command):
        self.command = command
        self.path = os.path.join(os.environ.get("XDG_CONFIG_HOME") or os.path.join(os.path.expanduser("~"), ".config"), "autostart", "squadtunes.desktop")

    def on(self):
        return os.path.exists(self.path)

    def set(self, on):
        if on:
            os.makedirs(os.path.dirname(self.path), exist_ok=True)
            write(self.path, ('[Desktop Entry]\nType=Application\nName=SquadTunes\nExec="%s" --hidden\nTerminal=false\n' % self.command).encode())
        elif self.on():
            os.remove(self.path)


class Board:
    """Clips are plain sound files of one channel, with an optional picture beside them."""

    def __init__(self, path):
        self.path = path
        os.makedirs(path, mode=0o700, exist_ok=True)
        self.list = []
        try:
            with open(self._file("board", "json"), encoding="utf-8") as f:
                for c in json.load(f):
                    if re.fullmatch("[0-9a-f]{12}", c["id"]) and os.path.exists(self.sound(c["id"])):
                        self.list.append({"id": c["id"], "name": str(c["name"])[:40], "picture": int(c["picture"]), "seconds": float(c["seconds"])})
        except (OSError, ValueError, KeyError, TypeError):
            pass

    def _file(self, name, kind):
        return os.path.join(self.path, name + "." + kind)

    def _save(self):
        write(self._file("board", "json"), json.dumps(self.list, ensure_ascii=False).encode())

    def find(self, clip):
        return next((c for c in self.list if c["id"] == clip), None)

    def named(self, name):
        """By its name, or by its place on the board."""
        return next((c for c in self.list if c["name"].lower() == name.lower()), None) or \
            (self.list[int(name) - 1] if name.isdigit() and 0 < int(name) <= len(self.list) else None)

    def sound(self, clip):
        return self._file(clip, "wav")

    def put(self, clip, name, samples):
        """Adds a clip, or changes the one with this id. samples: 16 bit, one channel. Returns the clip, or None when it can't."""
        c = self.find(clip) if clip else None
        samples = samples[:len(samples) & ~1]
        if (clip and not c) or (samples and not RATE // 10 <= len(samples) <= LONGEST * RATE * 2) or (not c and (not samples or len(self.list) >= MOST_CLIPS)):
            return None
        name = " ".join(name.split())[:40]
        new = c or {"id": secrets.token_hex(6), "name": "", "picture": 0, "seconds": 0.0}
        if samples:
            part = self._file(new["id"], "part")
            with wave.open(part, "wb") as w:
                w.setnchannels(1)
                w.setsampwidth(2)
                w.setframerate(RATE)
                w.writeframes(samples)
            os.replace(part, self.sound(new["id"]))
            new["seconds"] = len(samples) / 2 / RATE
        new["name"] = name or new["name"] or "Clip %d" % (len(self.list) + 1)
        if not c:
            self.list.append(new)
        self._save()
        return new

    def set_picture(self, clip, data):
        c = self.find(clip)
        if not c or len(data) > MOST_PICTURE or (data and not data.startswith(b"\xff\xd8\xff")):
            return False
        if data:
            write(self._file(clip, "jpg"), data)
            c["picture"] = max(c["picture"] + 1, int(time.time()))
        else:
            c["picture"] = 0
        self._save()
        return True

    def picture(self, clip):
        c = self.find(clip)
        try:
            with open(self._file(clip, "jpg"), "rb") as f:
                return f.read() if c and c["picture"] else b""
        except OSError:
            return b""

    def remove(self, clip):
        c = self.find(clip)
        if not c:
            return False
        self.list.remove(c)
        self._save()
        for kind in ("wav", "jpg"):
            if os.path.exists(self._file(clip, kind)):
                os.remove(self._file(clip, kind))
        return True

    def move(self, clip, by):
        c = self.find(clip)
        if c:
            at = self.list.index(c)
            self.list.insert(max(0, min(len(self.list) - 1, at + by)), self.list.pop(at))
            self._save()
        return bool(c)
