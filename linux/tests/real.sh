#!/bin/bash
# The proof on a real PipeWire: a pretend microphone (700 Hz), a pretend player (1000 Hz) and pretend voice programs that record.
# Needs: pipewire, wireplumber, sox. Uses a sound server of its own, never the one of the desktop.
set -u
SELF=$(realpath "$0"); cd "$(dirname "$SELF")/.."
# a sound server needs a message bus of its own
if [ -z "${ST_BUS:-}" ]; then ST_BUS=1 exec dbus-run-session -- bash "$SELF"; fi
T=$(mktemp -d); export XDG_RUNTIME_DIR=$T/run HOME=$T/home XDG_STATE_HOME=$T/state XDG_CONFIG_HOME=$T/config PIPEWIRE_LATENCY=480/48000
unset PIPEWIRE_REMOTE WAYLAND_DISPLAY DISPLAY; mkdir -p "$XDG_RUNTIME_DIR" "$HOME"; chmod 700 "$XDG_RUNTIME_DIR"
FAILED=0
check() { if [ "$2" = 1 ]; then echo "PASS $1  [$3]"; else echo "FAIL $1  [$3]"; FAILED=1; fi; }
level() { sox "$1" -n trim "$2" "$3" remix - sinc -n 4096 "$(($4 - 60))-$(($4 + 60))" stat 2>&1 | awk '/RMS.*amplitude/{print $3}'; }
over() { awk -v a="$1" -v b="$2" 'BEGIN{print (a > b) ? 1 : 0}'; }
near() { awk -v a="$1" -v b="$2" 'BEGIN{print (b > 0 && a / b > 0.9 && a / b < 1.1) ? 1 : 0}'; }
trap 'kill $(jobs -p) 2>/dev/null; wait 2>/dev/null; rm -rf "$T"' EXIT

pipewire > "$T/pw.log" 2>&1 & sleep 1; wireplumber > "$T/wp.log" 2>&1 & sleep 2
pw-cli --version | tail -1
pw-loopback --capture-props '{ "media.class": "Audio/Sink", "node.name": "speaker" }' --playback-props '{ "node.name": "speaker-end", "node.autoconnect": false }' &
pw-loopback --capture-props '{ "node.name": "voice-in", "node.autoconnect": false }' --playback-props '{ "media.class": "Audio/Source", "node.name": "microphone", "audio.position": [ MONO ] }' &
sox -n -r 48000 -c 2 "$T/voice.wav" synth 90 sine 700 vol 0.1; sox -n -r 48000 -c 2 "$T/music.wav" synth 90 sine 1000 vol 0.2
sleep 1
pw-play --target 0 -P '{ "node.name": "voice" }' "$T/voice.wav" & sleep 1
pw-link voice:output_FL voice-in:input_FL; pw-link voice:output_FR voice-in:input_FR
pw-play --target speaker -P '{ "node.name": "music", "application.process.binary": "player" }' "$T/music.wav" &
pw-record --target microphone --channels 1 -P '{ "node.name": "discord", "application.process.binary": "Discord" }' "$T/discord.wav" & DISCORD=$!
sleep 2; pw-link -l > "$T/before"
python3 squadtunes.py --list
python3 squadtunes.py player --volume 0.5 > "$T/app.log" & APP=$!
sleep 6; pw-link -l > "$T/during"
pw-record --target microphone --channels 2 -P '{ "node.name": "game", "application.process.binary": "cs2" }' "$T/game.wav" & GAME=$!
sleep 5; kill -9 $APP; sleep 2; pw-link -l > "$T/after"; LEFT=$(pw-dump | grep -c squadtunes-); sleep 3
kill -INT $DISCORD $GAME; wait $DISCORD $GAME 2>/dev/null
cat "$T/app.log"
V0=$(level "$T/discord.wav" 0.5 1 700); V1=$(level "$T/discord.wav" 5 2 700); M0=$(level "$T/discord.wav" 0.5 1 1000); M1=$(level "$T/discord.wav" 5 2 1000)
GM=$(level "$T/game.wav" 2.5 2 1000); GV=$(level "$T/game.wav" 2.5 2 700)
LAST=$(soxi -D "$T/discord.wav" | awk '{print $1 - 1.5}'); M2=$(level "$T/discord.wav" "$LAST" 1 1000); V2=$(level "$T/discord.wav" "$LAST" 1 700)
check "before: only the voice" "$(($(over "$V0" 0.03) * $(over 0.001 "$M0")))" "voice $V0 music $M0"
check "sharing: the music arrives" "$(over "$M1" 0.03)" "$M1"
# 0.2 loud, at half volume: 0.1, which is 0.0707 as RMS
check "sharing: at the chosen volume, the same for both" "$(($(near "$M1" 0.0707) * $(near "$GM" 0.0707)))" "$M1 $GM"
check "sharing: the voice is unchanged" "$(near "$V1" "$V0")" "$V0 $V1"
check "a game that opens later hears both" "$(($(over "$GM" 0.03) * $(over "$GV" 0.03)))" "music $GM voice $GV"
check "killed: the music is gone, the voice stays" "$(($(over 0.001 "$M2") * $(near "$V2" "$V0")))" "music $M2 voice $V2"
check "killed: nothing is left behind" "$([ "$LEFT" = 0 ] && echo 1 || echo 0)" "$LEFT"
check "the player still plays in the speaker" "$(grep -A4 'music:output_FL' "$T/during" | grep -c speaker | sed 's/^[1-9].*/1/')" ""
if [ $FAILED = 1 ]; then for f in before during after wp.log pw.log; do echo "--- $f"; tail -60 "$T/$f"; done; fi
exit $FAILED
