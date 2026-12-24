#!/usr/bin/env python3
"""SquadTunes for Linux: friends hear a program next to your voice, on the microphone and headphones you already use."""
import argparse
import http.client
import json
import os
import re
import secrets
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time
import webbrowser
from urllib.parse import quote

import sound
import store
import update
import web

VERSION, TRIAL = "1.9.0", 4  # the number of the release: linux-trial-4
HERE = os.path.dirname(os.path.realpath(__file__))
FILES = ("squadtunes.py", "sound.py", "store.py", "web.py", "qr.py", "update.py", "window.html", "squadtunes.png")
TOOLS = {"pw-dump": "pipewire", "pw-link": "pipewire", "pw-loopback": "pipewire", "pw-play": "pipewire", "pw-record": "pipewire", "pw-cli": "pipewire",
         "setpriv": "util-linux", "stdbuf": "coreutils"}


def running_folder():
    base = os.environ.get("XDG_RUNTIME_DIR")
    path = os.path.join(base, "squadtunes") if base else os.path.join(tempfile.gettempdir(), "squadtunes-%d" % os.getuid())
    os.makedirs(path, mode=0o700, exist_ok=True)
    if os.stat(path).st_uid != os.getuid():
        sys.exit("SquadTunes: %s belongs to someone else." % path)
    return path


def ask(note, action, value="", timeout=6, shortcut=False):
    """Sends a command to the SquadTunes that is already open. Returns its answer, or None when none is open."""
    try:
        with open(note, encoding="utf-8") as f:
            n = json.load(f)
        c = http.client.HTTPConnection("127.0.0.1", n["port"], timeout=timeout)
        c.request("POST", "/do?a=%s&v=%s%s" % (action, quote(value), "&n=key" if shortcut else ""), headers={"X-Key": n["key"]})
        r = c.getresponse()
        body = r.read()
        return json.loads(body) if r.status == 200 else {}
    except (OSError, ValueError, KeyError, http.client.HTTPException):
        return None


def open_window(link):
    for b in ("chromium", "chromium-browser", "google-chrome", "google-chrome-stable", "brave-browser", "microsoft-edge", "vivaldi"):
        if shutil.which(b):
            subprocess.Popen([b, "--app=" + link, "--window-size=1000,860"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, start_new_session=True)
            return
    webbrowser.open(link)


def places():
    home = os.path.expanduser("~")
    data = os.environ.get("XDG_DATA_HOME") or os.path.join(home, ".local/share")
    return os.path.join(data, "squadtunes", "app"), os.path.join(home, ".local/bin/squadtunes"), os.path.join(data, "applications/squadtunes.desktop")


def install():
    app, command, entry = places()
    os.makedirs(app, exist_ok=True)
    if HERE != os.path.realpath(app):
        # First all of them beside the old ones, so that a full disk breaks nothing.
        for f in FILES:
            shutil.copyfile(os.path.join(HERE, f), os.path.join(app, f + ".new"))
        for f in FILES:
            os.replace(os.path.join(app, f + ".new"), os.path.join(app, f))
    os.chmod(os.path.join(app, "squadtunes.py"), 0o755)
    for f in (command, entry):
        os.makedirs(os.path.dirname(f), exist_ok=True)
    if os.path.lexists(command):
        os.remove(command)
    os.symlink(os.path.join(app, "squadtunes.py"), command)
    with open(entry, "w", encoding="utf-8") as f:
        f.write("[Desktop Entry]\nType=Application\nName=SquadTunes\nComment=Friends hear your music in Discord and in games\nComment[he]=החברים שומעים את המוזיקה בדיסקורד ובמשחק\n"
                'Exec="%s"\nIcon=%s\nTerminal=false\nCategories=AudioVideo;Audio;\n' % (command, os.path.join(app, "squadtunes.png")))
    print("SquadTunes is in the menu of your programs. To remove it: %s --uninstall" % command)


def uninstall():
    app, command, entry = places()
    for f in (command, entry, store.Startup(command).path):
        if os.path.lexists(f):
            os.remove(f)
    for f in FILES:
        if os.path.exists(os.path.join(app, f)):
            os.remove(os.path.join(app, f))
    shutil.rmtree(os.path.join(app, "__pycache__"), ignore_errors=True)
    if os.path.isdir(app) and not os.listdir(app):
        os.rmdir(app)
    print("Removed. Your sound board and settings are still there: %s, %s" % (store.folder("XDG_DATA_HOME", ".local/share"), store.folder("XDG_CONFIG_HOME", ".config")))


def problem():
    missing = [t for t in TOOLS if not shutil.which(t)]
    if missing:
        return "Missing: %s. Install the package with your system's software center: %s." % (", ".join(missing), ", ".join(sorted({TOOLS[t] for t in missing})))
    out = subprocess.run(["pw-cli", "--version"], capture_output=True, text=True).stdout
    v = re.search(r"(\d+)\.(\d+)\.(\d+)", out)
    if v and tuple(map(int, v.groups())) < (0, 3, 65):
        return "PipeWire %s is too old. SquadTunes needs 0.3.65 or newer (Ubuntu 23.04, Debian 12, Fedora 38 and later)." % v.group()
    if subprocess.run(["pw-cli", "info", "0"], capture_output=True, timeout=10).returncode:
        return "PipeWire does not answer. Is it running?"
    return ""


def main():
    a = argparse.ArgumentParser(prog="squadtunes", description="Friends hear a program next to your voice. Without options, opens the window. "
                                "The commands below work while it is open; give them keys in your system's keyboard settings.")
    a.add_argument("--toggle", action="store_true", help="start or stop sharing")
    a.add_argument("--who", action="store_true", help="switch between everyone and only friends")
    a.add_argument("--louder", action="store_true", help="the music is louder for friends")
    a.add_argument("--quieter", action="store_true", help="the music is quieter for friends")
    a.add_argument("--clip", metavar="NAME", help="play or stop a clip, by its name or its place on the board (1, 2, 3...)")
    a.add_argument("--stop", action="store_true", help="stop all clips")
    a.add_argument("--keep", action="store_true", help="keep the last 30 seconds as a clip")
    a.add_argument("--quit", action="store_true", help="close SquadTunes")
    a.add_argument("--hidden", action="store_true", help="start without opening the window")
    a.add_argument("--install", action="store_true", help="add SquadTunes to the menu of your programs")
    a.add_argument("--uninstall", action="store_true", help="remove it from there")
    a.add_argument("--version", action="version", version="SquadTunes %s, trial %d" % (VERSION, TRIAL))
    a.add_argument("--guard", action="store_true", help=argparse.SUPPRESS)
    o = a.parse_args()
    if o.guard:
        return sound.guard()
    if os.getuid() == 0 and not os.environ.get("SQUADTUNES_TEST"):
        return "SquadTunes does not need root. Run it as yourself."
    if o.install:
        return install()
    if o.uninstall:
        return uninstall()

    folder = running_folder()
    note = os.path.join(folder, "open.json")
    asked = [("live", "toggle")] * o.toggle + [("who", "switch")] * o.who + [("theirs", "up")] * o.louder + [("theirs", "down")] * o.quieter + ([("clip", o.clip)] if o.clip is not None else []) + [("clipstop", "")] * o.stop + \
        [("clipsave", "")] * o.keep + [("quit", "")] * o.quit
    for action, value in asked:
        r = ask(note, action, value, shortcut=True)
        if r is None:
            return "SquadTunes is not open."
        if not r or r.get("saved") == "":
            return "Nothing was played yet." if action == "clipsave" else "There is no such clip."
    if asked:
        return 0
    if ask(note, "state"):
        with open(note, encoding="utf-8") as f:
            n = json.load(f)
        if not o.hidden:
            open_window("http://127.0.0.1:%d/#%s" % (n["port"], n["key"]))
        return 0

    p = problem()
    for _ in range(20 if o.hidden else 0):  # opened together with the computer, maybe before the sound
        if not p:
            break
        time.sleep(1)
        p = problem()
    if p:
        return p
    settings = store.Settings(os.path.join(store.folder("XDG_CONFIG_HOME", ".config"), "settings.json"))
    board = store.Board(os.path.join(store.folder("XDG_DATA_HOME", ".local/share"), "clips"))
    # After an update the same window goes on, and so does the sharing.
    try:
        port, key, live = json.loads(os.environ.pop("SQUADTUNES_AGAIN", ""))
        settings.live = bool(live) and bool(settings.programs)
    except (ValueError, TypeError):
        port, key = 0, secrets.token_hex(16)
    engine = sound.Engine(settings, folder, os.path.join(HERE, "squadtunes.py"))
    engine.start()
    over, again = threading.Event(), threading.Event()
    for s in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
        signal.signal(s, lambda *_: over.set())
    with open(os.path.join(HERE, "window.html"), "rb") as f:
        page = f.read()
    command = places()[1] if os.path.exists(places()[1]) else os.path.join(HERE, "squadtunes.py")
    app = web.App(settings, board, engine, page, over.set, command, update.Updater(TRIAL, lambda: (again.set(), over.set())))
    try:
        window = web.Server("127.0.0.1", port, key, app, False)
    except OSError:
        window = web.Server("127.0.0.1", 0, key, app, False)
    store.write(note, json.dumps({"port": window.server_port, "key": window.key}).encode())
    if settings.remote:
        app.keep_remote()
    if not o.hidden:
        open_window(window.link)
    try:
        while not over.wait(3600):
            pass
    finally:
        live = settings.live
        os.remove(note)
        app.close()
        engine.close()
        window.stop()
    if again.is_set():
        os.environ["SQUADTUNES_AGAIN"] = json.dumps([window.server_port, window.key, live])
        os.execv(sys.executable, [sys.executable, os.path.join(places()[0], "squadtunes.py"), "--hidden"])
    return 0


if __name__ == "__main__":
    sys.exit(main())
