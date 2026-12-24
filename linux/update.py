"""Updates SquadTunes from its own GitHub releases. Uses the internet only when the user presses the button."""
import hashlib
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import threading
import urllib.request

LIST = "https://api.github.com/repos/1Pampi/SquadTunes/releases?per_page=100"
FILE = "https://github.com/1Pampi/SquadTunes/releases/download/linux-trial-%d/SquadTunes-linux.tar.gz"
NAME, MOST = "SquadTunes-linux.tar.gz", 30 << 20


class Damaged(Exception):
    pass


def get(address, most=MOST):
    with urllib.request.urlopen(urllib.request.Request(address, headers={"User-Agent": "SquadTunes"}), timeout=15) as r:
        data = r.read(most + 1)
    if len(data) > most:
        raise Damaged("too big")
    return data


def newest(text):
    """(number, fingerprint) of the newest version for Linux. A release without the file's fingerprint does not count."""
    found = (0, "")
    for r in json.loads(text):
        tag = re.fullmatch(r"linux-trial-(\d{1,6})", str(r.get("tag_name")))
        for a in r.get("assets") or []:
            print_ = re.fullmatch(r"sha256:([0-9a-f]{64})", str(a.get("digest")))
            if tag and print_ and a.get("name") == NAME and not r.get("draft"):
                found = max(found, (int(tag.group(1)), print_.group(1)))
    return found


def unpack(data, fingerprint, folder):
    """Only plain files, and only inside this folder."""
    if hashlib.sha256(data).hexdigest() != fingerprint:
        raise Damaged("fingerprint")
    try:
        with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as t:
            size = 0
            for m in t:
                parts = m.name.split("/")
                if not m.isfile() or parts[0] != "SquadTunes-linux" or len(parts) < 2 or any(p in ("", ".", "..") for p in parts):
                    continue
                size += m.size
                if size > MOST:
                    raise Damaged("too big")
                path = os.path.join(folder, *parts[1:])
                os.makedirs(os.path.dirname(path), exist_ok=True)
                with open(path, "wb") as f:
                    shutil.copyfileobj(t.extractfile(m), f)
    except (tarfile.TarError, EOFError) as e:
        raise Damaged(str(e))


def install(number, fingerprint):
    """The new version proves that it opens, and then installs itself. Until then nothing of the old one is touched."""
    data = get(FILE % number)
    with tempfile.TemporaryDirectory(prefix="squadtunes-") as folder:
        unpack(data, fingerprint, folder)
        new = [sys.executable, os.path.join(folder, "squadtunes.py")]
        r = subprocess.run(new + ["--version"], capture_output=True, text=True, timeout=20)
        if r.returncode or not r.stdout.strip().endswith("trial %d" % number):
            raise Damaged("it does not open")
        subprocess.run(new + ["--install"], stdout=subprocess.DEVNULL, check=True, timeout=30)


class Updater:
    """phase: "", checking, newest, found, loading, restart, or a problem: offline, damaged, failed."""

    def __init__(self, mine, restart):
        self.mine, self.restart = mine, restart
        self.phase, self.found = "", (0, "")

    def state(self):
        return {"mine": self.mine, "phase": self.phase, "number": self.found[0]}

    def press(self):
        """The first press looks, the second installs."""
        if self.phase in ("checking", "loading", "restart"):
            return
        work, self.phase = (self._install, "loading") if self.phase == "found" else (self._check, "checking")
        threading.Thread(target=self._try, args=(work,), daemon=True).start()

    def _try(self, work):
        try:
            work()
        except (Damaged, ValueError, AttributeError, TypeError):
            self.phase = "damaged"
        except subprocess.SubprocessError:
            self.phase = "failed"
        except OSError as e:
            self.phase = "offline" if isinstance(e, (urllib.request.URLError, TimeoutError, ConnectionError)) else "failed"

    def _check(self):
        self.found = newest(get(LIST).decode())
        self.phase = "found" if self.found[0] > self.mine else "newest"

    def _install(self):
        install(*self.found)
        self.phase = "restart"
        self.restart()
