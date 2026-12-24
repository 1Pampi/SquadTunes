#!/bin/bash
# The whole app on a real PipeWire, with a pretend microphone (700 Hz), player (1000 Hz), headphones, and voice programs that record.
# Needs: pipewire, wireplumber, sox. Uses a sound server of its own, never the one of the desktop.
set -u
SELF=$(realpath "$0"); cd "$(dirname "$SELF")/.."
# a sound server needs a message bus of its own
if [ -z "${ST_BUS:-}" ]; then ST_BUS=1 exec dbus-run-session -- bash "$SELF"; fi
T=$(mktemp -d); export XDG_RUNTIME_DIR=$T/run HOME=$T/home XDG_STATE_HOME=$T/state XDG_CONFIG_HOME=$T/config XDG_DATA_HOME=$T/data PIPEWIRE_LATENCY=480/48000 SQUADTUNES_TEST=1 PYTHONDONTWRITEBYTECODE=1
unset PIPEWIRE_REMOTE WAYLAND_DISPLAY DISPLAY; mkdir -p "$XDG_RUNTIME_DIR" "$HOME" "$XDG_CONFIG_HOME/squadtunes" "$XDG_DATA_HOME"; chmod 700 "$XDG_RUNTIME_DIR"
FAILED=0
check() { if [ "$2" = 1 ]; then echo "PASS $1  [$3]"; else echo "FAIL $1  [$3]"; FAILED=1; fi; }
level() { sox "$1" -n trim "$2" "$3" remix - sinc -n 4096 "$(($4 - 60))-$(($4 + 60))" stat 2>&1 | awk '/RMS.*amplitude/{print $3}'; }
over() { awk -v a="$1" -v b="$2" 'BEGIN{print (a > b) ? 1 : 0}'; }
near() { awk -v a="$1" -v b="$2" 'BEGIN{print (b > 0 && a / b > 0.9 && a / b < 1.1) ? 1 : 0}'; }
now() { date +%s.%N; }
since() { awk -v a="$1" -v b="$2" -v c="${3:-0}" 'BEGIN{print a - b + c}'; }
app() { python3 squadtunes.py "$@"; }
tell() { python3 -c 'import os, sys, squadtunes as s; r = s.ask(os.environ["XDG_RUNTIME_DIR"] + "/squadtunes/open.json", *sys.argv[1:]); print(r["status"], r["names"]) if r else sys.exit(1)' "$@"; }
update() { python3 -c 'import os, sys, squadtunes as s; r = s.ask(os.environ["XDG_RUNTIME_DIR"] + "/squadtunes/open.json", *sys.argv[1:]); print(r["update"]["mine"], r["update"]["phase"], r["live"]) if r else print("closed")' "$@"; }
port() { python3 -c 'import json, os; print(json.load(open(os.environ["XDG_RUNTIME_DIR"] + "/squadtunes/open.json")))'; }
trap 'kill $(jobs -p) 2>/dev/null; wait 2>/dev/null; rm -rf "$T"' EXIT

pipewire > "$T/pw.log" 2>&1 & sleep 1; wireplumber > "$T/wp.log" 2>&1 & sleep 2
pw-cli --version | tail -1
pw-loopback --capture-props '{ "media.class": "Audio/Sink", "node.name": "speaker" }' --playback-props '{ "node.name": "speaker-end", "node.autoconnect": false }' &
pw-loopback --capture-props '{ "node.name": "voice-in", "node.autoconnect": false }' --playback-props '{ "media.class": "Audio/Source", "node.name": "microphone", "audio.position": [ MONO ] }' &
sox -n -r 48000 -c 2 "$T/voice.wav" synth 170 sine 700 vol 0.1; sox -n -r 48000 -c 2 "$T/music.wav" synth 170 sine 1000 vol 0.2
sox -n -r 48000 -c 1 -b 16 "$T/boom.wav" synth 1 sine 1500 vol 0.5
python3 - "$T/boom.wav" <<'P'
import json, os, sys, store, wave
b = store.Board(os.path.join(store.folder("XDG_DATA_HOME", ""), "clips"))
b.put("", "boom", wave.open(sys.argv[1]).readframes(48000))
open(os.path.join(store.folder("XDG_CONFIG_HOME", ""), "settings.json"), "w").write(json.dumps({"programs": ["player"], "english": True, "duck": False}))
P
sleep 1
pw-play --target 0 -P '{ "node.name": "voice" }' "$T/voice.wav" & VOICE=$!; sleep 1
pw-link voice:output_FL voice-in:input_FL; pw-link voice:output_FR voice-in:input_FR
pw-play --target speaker -P '{ "node.name": "music", "application.process.binary": "player" }' "$T/music.wav" &
pw-record --target 0 --channels 1 -P '{ "node.name": "ears", "stream.monitor": true }' "$T/ears.wav" & EARS=$!
sleep 1; pw-link speaker-end:output_FL ears:input_MONO; pw-link speaker-end:output_FR ears:input_MONO; E0=$(now)
pw-record --target microphone --channels 1 -P '{ "node.name": "discord", "application.process.binary": "Discord" }' "$T/discord.wav" & DISCORD=$!; D0=$(now)
sleep 2.5
d() { level "$T/discord.wav" "$(since "$1" "$D0" "$2")" "$3" "$4"; }
e() { level "$T/ears.wav" "$(since "$1" "$E0" "$2")" "$3" "$4"; }
ticks() { cat $(pgrep -f 'squadtunes|pw-dump|pw-record --target 0 --rate' | sed 's|.*|/proc/&/stat|') 2>/dev/null | awk '{s += $14 + $15} END{print s}'; }

python3 squadtunes.py --hidden > "$T/app.log" 2>&1 & APP=$!
sleep 2; app --toggle; sleep 3; echo "state: $(tell state)"; SHARE=$(now); C0=$(ticks); sleep 5; C1=$(ticks); pw-link -l > "$T/during"
pw-record --target microphone --channels 2 -P '{ "node.name": "game", "application.process.binary": "cs2" }' "$T/game.wav" & GAME=$!; sleep 3; echo "state: $(tell state)"
tell who friends > /dev/null; sleep 2; ONLY=$(now); timeout 3 pw-dump --monitor | grep -c '^\]' > "$T/reports"; pw-link -l > "$T/only"
tell who everyone > /dev/null; tell mine 30 > /dev/null; sleep 2; LOW=$(now); sleep 2
app --clip boom; HIT=$(now); sleep 3; app --keep; echo "keep: $?"; tell who friends > /dev/null; sleep 2
MEMORY=$(cat $(pgrep -f 'squadtunes' | sed 's|.*|/proc/&/smaps_rollup|') 2>/dev/null | awk '/^Pss:/{s += $2} END{print int(s / 1024)}')
kill -9 $APP; sleep 2; DEAD=$(now); pw-link -l > "$T/after"; LEFT=$(pw-dump | grep -c '"squadtunes-'); sleep 2
# a pretend newer version, on this computer
mkdir -p "$T/site/pack"; cp -r . "$T/site/pack/SquadTunes-linux"; sed -i 's/^\(VERSION, TRIAL = "[^"]*"\), [0-9]*/\1, 99/' "$T/site/pack/SquadTunes-linux/squadtunes.py"
tar -czf "$T/site/99.tar.gz" -C "$T/site/pack" SquadTunes-linux
echo "[{\"tag_name\": \"linux-trial-99\", \"draft\": false, \"assets\": [{\"name\": \"SquadTunes-linux.tar.gz\", \"digest\": \"sha256:$(sha256sum "$T/site/99.tar.gz" | cut -d' ' -f1)\"}]}]" > "$T/site/list"
python3 -m http.server 8099 --bind 127.0.0.1 -d "$T/site" > /dev/null 2>&1 &
python3 -c 'import sys, update, squadtunes; update.LIST, update.FILE = "http://127.0.0.1:8099/list", "http://127.0.0.1:8099/%d.tar.gz"; sys.argv[1:] = ["--hidden"]; sys.exit(squadtunes.main())' > "$T/app2.log" 2>&1 & APP=$!
sleep 2; app --toggle; sleep 2; AGAIN=$(now); sleep 1.5; tell check > /dev/null; HEAR=$(now); sleep 12
tell duck 1 > /dev/null; sleep 2; TALK=$(now); C2=$(ticks); sleep 2; C3=$(ticks); kill $VOICE; HUSH=$(now); sleep 3
P0=$(port); update update; sleep 1; U1=$(update state); update update > /dev/null; sleep 6; U2=$(update state); P1=$(port); NEW=$(now); sleep 2; app --quit; wait $APP; QUIT=$?; sleep 1.5; CLOSED=$(now); LEFT2=$(pw-dump | grep -c '"squadtunes-'); sleep 2
kill -INT $DISCORD $GAME $EARS; wait $DISCORD $GAME $EARS 2>/dev/null
cat "$T/app.log" "$T/app2.log"

V0=$(level "$T/discord.wav" 0.7 1 700); M0=$(level "$T/discord.wav" 0.7 1 1000); S0=$(level "$T/ears.wav" 0.8 1.5 1000)
check "before: only the voice" "$(($(over "$V0" 0.03) * $(over 0.001 "$M0") * $(over "$S0" 0.1)))" "voice $V0 music $M0 speaker $S0"
M=$(d "$SHARE" 1 3 1000); V=$(d "$SHARE" 1 3 700); S=$(e "$SHARE" 1 3 1000); G=$(level "$T/game.wav" 1.5 1 1000)
# 0.2 loud, at half volume: 0.1, which is 0.0707 as RMS
check "sharing: the music arrives at the chosen volume, the same for both" "$(($(near "$M" 0.0707) * $(near "$G" 0.0707)))" "$M $G"
check "sharing: the voice is unchanged" "$(near "$V" "$V0")" "$V0 $V"
check "sharing: I hear the same" "$(near "$S" "$S0")" "$S0 $S"
M=$(d "$ONLY" 0.5 2 1000); S=$(e "$ONLY" 0.5 2 1000)
check "only friends: they hear, I do not" "$(($(near "$M" 0.0707) * $(over 0.001 "$S")))" "friends $M me $S"
check "only friends: nothing goes on moving" "$(over 4 "$(cat "$T/reports")")" "$(cat "$T/reports") reports in 3 seconds"
M=$(d "$LOW" 0.3 1.4 1000); S=$(e "$LOW" 0.3 1.4 1000)
check "my own volume: 30% for me, the same for friends" "$(($(near "$M" 0.0707) * $(near "$S" "$(awk -v s="$S0" 'BEGIN{print s * 0.3}')")))" "friends $M me $S"
M=$(d "$HIT" -0.5 3 1500); S=$(e "$HIT" -0.5 3 1500)
# one second of 0.5 * 0.7 inside three seconds; the headphones' two channels are added in this test
check "clip: arrives whole, to friends and to me" "$(($(near "$M" 0.1429) * $(near "$S" 0.2858)))" "friends $M me $S"
K=$(ls -t "$XDG_DATA_HOME"/squadtunes/clips/*.wav | head -1); KL=$(soxi -D "$K"); K=$(level "$K" 1 5 1000)
check "keep: the last seconds became a clip" "$(($(near "$K" 0.1414) * $(over "$KL" 10)))" "$K, $KL seconds"
M=$(d "$DEAD" 0 1.5 1000); V=$(d "$DEAD" 0 1.5 700); S=$(e "$DEAD" 0 1.5 1000)
check "killed: friends hear only the voice" "$(($(over 0.001 "$M") * $(near "$V" "$V0")))" "music $M voice $V"
check "killed: I hear the music directly again" "$(near "$S" "$S0")" "$S"
check "killed: nothing is left behind" "$([ "$LEFT" = 0 ] && echo 1 || echo 0)" "$LEFT"
M=$(d "$AGAIN" 0 1.2 1000); S=$(e "$AGAIN" 0 1.2 1000)
check "opened again: remembers only friends" "$(($(near "$M" 0.0707) * $(over 0.001 "$S")))" "friends $M me $S"
S=$(e "$HEAR" 7 1.5 1000); V=$(e "$HEAR" 7 1.5 700); M=$(d "$HEAR" 7 1.5 1000)
# both sides of the headphones are added in this test
check "what friends hear: played to me, and not to them again" "$(($(near "$S" 0.1414) * $(near "$V" "$(awk -v v="$V0" 'BEGIN{print v * 2}')") * $(near "$M" 0.0707)))" "me: music $S voice $V, friends $M"
M=$(d "$TALK" 0 1.5 1000); S=$(d "$HUSH" 1.5 1.2 1000)
check "speaking: the music steps back, and returns" "$(($(near "$M" 0.02475) * $(near "$S" 0.0707)))" "speaking $M quiet $S"
M=$(d "$NEW" 0 1.5 1000)
check "update: the new version goes on sharing, in the same window" "$([ "$U1" = "$(python3 -c "import squadtunes; print(squadtunes.TRIAL)") found True" ] && [ "$U2" = "99  True" ] && [ "$P0" = "$P1" ] && [ "$(near "$M" 0.0707)" = 1 ] && echo 1 || echo 0)" "$U1 / $U2 / friends $M"
M=$(d "$CLOSED" 0 1.5 1000); S=$(e "$CLOSED" 0 1.5 1000)
check "closed: everything is as before" "$([ "$LEFT2" = 0 ] && [ "$QUIT" = 0 ] && [ "$(over 0.001 "$M")" = 1 ] && [ "$(near "$S" "$S0")" = 1 ] && echo 1 || echo 0)" "friends $M me $S left $LEFT2 code $QUIT"
echo "COST with speech: $(awk -v a="$C2" -v b="$C3" -v h="$(getconf CLK_TCK)" 'BEGIN{print (b - a) / h / 2 * 100}')% of one core"
echo "COST while sharing: $(awk -v a="$C0" -v b="$C1" -v h="$(getconf CLK_TCK)" 'BEGIN{print (b - a) / h / 5 * 100}')% of one core, $MEMORY MB"
if [ $FAILED != 0 ]; then for f in during only after pw.log; do echo "--- $f"; tail -45 "$T/$f"; done; fi
exit $FAILED
