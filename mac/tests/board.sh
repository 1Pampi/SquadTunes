#!/bin/bash
# The sound board and the phone remote of the real window. Only for a temporary test machine.
set -u
[ "${CI:-}" = true ] || { echo "Only for a temporary test machine."; exit 1; }
cd "$(dirname "$0")/.."; T=$(mktemp -d); W=build/tool/tool; APP=build/SquadTunes.app; FAILED=0
. tests/common.sh
D="defaults write io.github.1pampi.squadtunes"; KEPT="$HOME/Library/Application Support/SquadTunes/board/board.json"
echo "== board and phone"
$D duck -bool false; $D programs -array player; $D clips -float 0.5; $D clipWho -int 0; $D volume -float 0.5; $D onlyFriends -bool false; $D mine -float 1; $D remote -bool true
python3 - "$T/beep.wav" <<'P'
import math, struct, sys, wave
with wave.open(sys.argv[1], "wb") as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(44100)
    w.writeframes(b"".join(struct.pack("<hh", *[int(6553 * math.sin(2 * math.pi * 880 * i / 44100))] * 2) for i in range(4 * 44100)))
P
afconvert -f m4af -d aac "$T/beep.wav" "$T/beep.m4a"
cp $W "$T/player"; $W usual "BlackHole 16ch" "BlackHole 64ch"
$W tone "BlackHole 16ch" 700 0.1 200 & "$T/player" tone "BlackHole 64ch" 1000 0.2 200 &
start en; alive "with the phone remote on"
open -a "$PWD/$APP" "$T/beep.m4a"; sleep 3; alive "after a music file" "$T/beep.m4a"; picture editor; P1=$(press Save); sleep 1
check "a music file gets onto the board" "$(grep -q '"name":"beep"' "$KEPT" && echo 1 || echo 0)" "$(cut -c1-120 "$KEPT")"
ID=$(python3 -c "import json, sys; print(json.load(open(sys.argv[1]))[0]['id'])" "$KEPT")
$W rec "BlackHole 2ch" "$T/friends.raw" 62 & R1=$!; $W rec "BlackHole 64ch" "$T/ears.raw" 62 & R2=$!; recording
sleep 3; P2=$(press beep); sleep 0.7; BOTH=$(now); sleep 0.5; picture board; sleep 4
P3=$(press "Friends only"); P4=$(press beep); sleep 0.7; THEM=$(now); sleep 2; P5=$(press "Stop all"); sleep 0.5; STOP=$(now); sleep 2
IP=$(ipconfig getifaddr en0); KEY=$(defaults read io.github.1pampi.squadtunes remoteKey); U="http://$IP:47800"
ask() { curl -s -m 5 -X POST -H "X-Key: $KEY" -H "Content-Length: 0" "$U/do?a=$1&v=${2:-}"; }
code() { curl -s -m 5 -o /dev/null -w '%{http_code}' "$@"; }
CODES="$(code "$U/") $(code -X POST "$U/do?a=state") $(code -X POST -H "X-Key: ${KEY}0" "$U/do?a=state") $(code -H 'Host: evil.example' "$U/") $(code -X POST -H "X-Key: $KEY" -d body "$U/do?a=state") $(code -X POST -H "X-Key: $KEY" "$U/do?a=quit") $(code -X POST -H "X-Key: $KEY" "$U/do?a=put&n=x") $(code -m 2 http://127.0.0.1:47800/)"
STATE=$(ask live 1); sleep 2; SHARE=$(now); sleep 2; ask clip "$ID" > /dev/null; sleep 0.7; PHONE=$(now); sleep 0.5; SAYS=$(ask state)
"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" --headless --disable-gpu --user-data-dir="$T/chrome" --lang=he --window-size=500,1000 --virtual-time-budget=4000 --screenshot="$T/phone.png" "$U/#$KEY" > /dev/null 2>&1 &
CHROME=$!; sleep 4; SAVED=$(ask clipsave)
ask mine 30 > /dev/null; sleep 2; QUIET=$(now); sleep 2; ask mine 100 > /dev/null; sleep 1.5; FULL=$(now); sleep 2; ask mine 30 > /dev/null; sleep 2; ask live 0 > /dev/null; sleep 1; OFF=$(now); sleep 2
wait $R1 $R2; sleep 1; kill $CHROME 2> /dev/null; sips -s format jpeg -s formatOptions 30 -Z 800 "$T/phone.png" --out build/phone.jpg > /dev/null
echo "buttons: $P1, $P2, $P3, $P4, $P5"
F=$(level friends "$BOTH" 880); E=$(level ears "$BOTH" 880); V=$(level friends "$BOTH" 700)
check "a clip for everyone: friends and I hear it, next to the voice" "$(($(near "$F" 0.127) * $(near "$E" 0.127) * $(near "$V" 0.1)))" "friends $F me $E voice $V"
F=$(level friends "$THEM" 880); E=$(level ears "$THEM" 880); check "a clip for friends only" "$(($(near "$F" 0.127) * $(none "$E")))" "friends $F me $E"
F=$(level friends "$STOP" 880); check "stop all" "$(none "$F")" "$F"
check "phone: needs the key and this address, and has no other commands" "$([ "$CODES" = "200 403 403 403 413 400 400 000" ] && echo 1 || echo 0)" "$CODES"
M=$(level friends "$SHARE" 1000); check "phone: starts the sharing" "$(near "$M" 0.1)" "$M"
F=$(level friends "$PHONE" 880); check "phone: plays a clip, and knows that friends hear" "$(($(near "$F" 0.127) * $(echo "$SAYS" | grep -c '"status":"sending"')))" "$F $(echo "$SAYS" | cut -c1-200)"
sleep 1; COUNT=$(python3 -c "import json, sys; b = json.load(open(sys.argv[1])); print(len(b), b[-1]['seconds'] > 3)" "$KEPT")
check "phone: keeps the last seconds as a clip" "$([ "$COUNT" = "2 True" ] && echo 1 || echo 0)" "$COUNT"
F=$(level friends "$QUIET" 1000); E=$(level ears "$QUIET" 1000); V=$(level friends "$QUIET" 700); check "my own volume: weaker for me, the same for friends" "$(($(near "$F" 0.1) * $(near "$E" 0.06) * $(near "$V" 0.1)))" "friends $F me $E voice $V"
F=$(level friends "$FULL" 1000); E=$(level ears "$FULL" 1000); check "back to 100%" "$(($(near "$F" 0.1) * $(near "$E" 0.2)))" "friends $F me $E"
E=$(level ears "$OFF" 1000); check "sharing stopped: the program is heard as usual" "$(near "$E" 0.2)" "$E"
press "Phone remote" > /dev/null; sleep 1; picture code
echo "COST with everything: $(($(ps -o rss= -p "$(pgrep -x SquadTunes)") / 1024)) MB"
rm -f "$T/ears.raw.at"; $W rec "BlackHole 64ch" "$T/ears.raw" 9 & R1=$!; until [ -s "$T/ears.raw.at" ]; do sleep 0.1; done; ask live 1 > /dev/null; sleep 2; QUIET=$(now); sleep 2; pkill -9 -x SquadTunes; sleep 1; DEAD=$(now); wait $R1
S=$(level ears "$QUIET" 1000); E=$(level ears "$DEAD" 1000); check "no call and my own volume, and then a crash: the program is heard as usual" "$(($(near "$S" 0.06) * $(near "$E" 0.2)))" "before $S after $E"
exit $FAILED
