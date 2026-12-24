#!/bin/bash
# Presses the buttons of the real window, listens to what friends get, and takes pictures into mac/build. Only for a temporary test machine.
# window.sh first: only the picture of the message before BlackHole is installed.
set -u
[ "${CI:-}" = true ] || { echo "Only for a temporary test machine."; exit 1; }
cd "$(dirname "$0")/.."; T=$(mktemp -d); W=build/tool/tool; APP=build/SquadTunes.app; FAILED=0
. tests/common.sh
if [ "${1:-}" = first ]; then start he; picture missing; exit 0; fi

cp $W "$T/player"; $W usual "BlackHole 16ch" "BlackHole 64ch"
for s in "duck -bool false" "volume -float 0.5" "mine -float 1" "remote -bool false" "onlyFriends -bool false"; do defaults write io.github.1pampi.squadtunes $s; done; defaults delete io.github.1pampi.squadtunes programs 2> /dev/null
$W tone "BlackHole 16ch" 700 0.1 90 & "$T/player" tone "BlackHole 64ch" 1000 0.2 90 &
start en
A=$(pgrep -x SquadTunes); check "nobody listens: it waits, and the microphone is closed" "$([[ "$(texts)" == *"Ready to share"* ]] && echo 1 || echo 0)" "$(texts | cut -c1-60)"
C0=$(ps -o time= -p "$A"); sleep 5; echo "COST waiting: $C0 -> $(ps -o time= -p "$A") in 5 seconds, $(($(ps -o rss= -p "$A") / 1024)) MB"
$W rec "BlackHole 2ch" "$T/friends.raw" 50 & R1=$!; $W rec "BlackHole 64ch" "$T/ears.raw" 50 & R2=$!; recording
sleep 3; VOICE=$(now); sleep 2; SAYS=$(texts)
P1=$(press player); P2=$(press "Start sharing"); sleep 3; SHARE=$(now); sleep 2; SENDS=$(texts); picture sharing
C0=$(ps -o time= -p "$A"); sleep 4; echo "COST sharing: $C0 -> $(ps -o time= -p "$A") in 4 seconds, $(($(ps -o rss= -p "$A") / 1024)) MB"
P3=$(press "Only friends"); sleep 2; ONLY=$(now); sleep 2
events -e 'click (first button of window 1 whose subrole is "AXCloseButton")' > /dev/null; sleep 1; CLOSED=$(now); sleep 2; open $APP; sleep 1
P4=$(press "Stop sharing"); sleep 2; STOPPED=$(now); sleep 2
events -e 'set frontmost to true' -e 'keystroke "q" using command down' > /dev/null; sleep 1; P5=$(press Stay); sleep 1; STAYS=$(pgrep -x SquadTunes | wc -l | tr -d ' ')
wait $R1 $R2; sleep 3
events -e 'set frontmost to true' -e 'keystroke "q" using command down' > /dev/null; sleep 2; LEFT=$(pgrep -x SquadTunes | wc -l | tr -d ' ')
echo "buttons: $P1, $P2, $P3, $P4, $P5"
V=$(level friends "$VOICE" 700); M=$(level friends "$VOICE" 1000); check "before sharing friends hear only the voice" "$(($(near "$V" 0.1) * $(none "$M")))" "voice $V music $M, $(echo "$SAYS" | cut -c1-60)"
V=$(level friends "$SHARE" 700); M=$(level friends "$SHARE" 1000); E=$(level ears "$SHARE" 1000)
check "the button shares the chosen program" "$(($(near "$V" 0.1) * $(near "$M" 0.1) * $(near "$E" 0.2)))" "voice $V music $M me $E"
check "the window says so" "$([[ "$SENDS" == *"Friends hear you in tool"* ]] && echo 1 || echo 0)" "$(echo "$SENDS" | cut -c1-60)"
M=$(level friends "$ONLY" 1000); E=$(level ears "$ONLY" 1000); check "only friends: they hear, I do not" "$(($(near "$M" 0.1) * $(none "$E")))" "friends $M me $E"
V=$(level friends "$CLOSED" 700); M=$(level friends "$CLOSED" 1000); check "a closed window changes nothing" "$(($(near "$V" 0.1) * $(near "$M" 0.1)))" "voice $V music $M"
V=$(level friends "$STOPPED" 700); M=$(level friends "$STOPPED" 1000); E=$(level ears "$STOPPED" 1000); check "stop: only the voice, and I hear the music" "$(($(near "$V" 0.1) * $(none "$M") * $(near "$E" 0.2)))" "voice $V music $M me $E"
check "quitting in a call asks first" "$([ "$STAYS" = 1 ] && [ "$P5" = pressed ] && echo 1 || echo 0)" "$STAYS $P5"
check "quitting after the call just quits" "$([ "$LEFT" = 0 ] && echo 1 || echo 0)" "$LEFT"
# The picture for the instructions: pretend programs with well-known names, and clips with names.
cp $W "$T/Music"; cp $W "$T/Discord"; pkill -x player; "$T/Music" tone "BlackHole 64ch" 1000 0.2 110 & "$T/Discord" rec "BlackHole 2ch" "$T/d.raw" 110 > /dev/null &
python3 - "$HOME/Library/Application Support/SquadTunes/board/board.json" <<'P'
import json, os, sys
if os.path.exists(sys.argv[1]):
    b = json.load(open(sys.argv[1]))
    for c, name in zip(b, ["ניצחון!", "צחוק", "בום"]): c["name"] = name
    json.dump(b, open(sys.argv[1], "w"))
P
defaults write io.github.1pampi.squadtunes programs -array Music; defaults write io.github.1pampi.squadtunes onlyFriends -bool false; defaults write io.github.1pampi.squadtunes clipWho -int 0; sleep 1
start he; press "התחל שידור" > /dev/null; sleep 3; MOST=56000 picture hebrew; press "אפשרויות" > /dev/null; sleep 1; picture choices
press "סגור" > /dev/null; sleep 1; LOST=0
for i in $(seq 12); do [ $((i % 2)) = 1 ] && press "רק החברים" > /dev/null || press "כולם שומעים" > /dev/null; sleep 2.4; [[ "$(texts)" == *"שומעים אותך"* ]] || LOST=$((LOST + 1)); done
check "changing who hears, again and again: the music goes on" "$([ "$LOST" = 0 ] && echo 1 || echo 0)" "lost $LOST of 12, repaired $(grep -c 'starting again' "$T/said.txt")"
# Any size, as split screen makes it, and light or dark together with the Mac.
size() { events -e "set size of window 1 to {$1, $2}" > /dev/null; sleep 1; events -e 'set s to size of window 1' -e 'return ((item 1 of s) as text) & " " & (item 2 of s)'; }
mode() { osascript -e "tell application \"System Events\" to tell appearance preferences to set dark mode to $1" 2>&1; sleep 3; picture mode > /dev/null; sips -z 1 1 -s format bmp "$T/mode.png" --out "$T/mode.bmp" > /dev/null; python3 -c "import struct,sys; b=open(sys.argv[1],'rb').read(); print(sum(b[struct.unpack('<I', b[10:14])[0]:][:3]) // 3)" "$T/mode.bmp"; }
DARK=$(mode true); LIGHT=$(mode false); check "light and dark together with the Mac, at once" "$([ "$DARK" -lt 90 ] && [ "$LIGHT" -gt 170 ] && echo 1 || echo 0)" "dark $DARK light $LIGHT"
HALF=$(size 430 700); HAS=$(texts); check "half a screen" "$([ "$HALF" = "430 700" ] && [[ "$HAS" == *"עצור שידור"* && "$HAS" == *"Music"* && "$HAS" == *"לוח צלילים"* ]] && echo 1 || echo 0)" "$HALF"; MOST=21000 picture half
LEAST=$(size 100 100); check "never too small to use" "$([ "${LEAST% *}" = 400 ] && echo 1 || echo 0)" "$LEAST"
WIDE=$(size 1000 700); check "wide again" "$([ "$WIDE" = "1000 700" ] && echo 1 || echo 0)" "$WIDE"
size 430 420 > /dev/null; TALL=$(osascript -e 'tell application "Finder" to get item 4 of (get bounds of window of desktop)' 2>&1); events -e 'set position of window 1 to {20, 340}' > /dev/null; press "איך משתמשים?" > /dev/null; sleep 2
SHEET=$(events -e 'set p to position of sheet 1 of window 1' -e 'set s to size of sheet 1 of window 1' -e 'return ((item 2 of p) + (item 2 of s)) as text'); check "the help stays on the screen" "$([ "$SHEET" -le "$TALL" ] && echo 1 || echo 0)" "$SHEET of $TALL"
press "סגור" > /dev/null; sleep 1; PLACE=$(size 520 610); events -e 'set frontmost to true' -e 'keystroke "q" using command down' > /dev/null; sleep 1; press "לצאת" > /dev/null; sleep 2; start he
AGAIN=$(events -e 'set s to size of window 1' -e 'return ((item 1 of s) as text) & " " & (item 2 of s)'); check "opens in the size it had" "$([ "$AGAIN" = "$PLACE" ] && echo 1 || echo 0)" "$PLACE -> $AGAIN"; alive "the end of the window test"
exit $FAILED
