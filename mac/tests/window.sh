#!/bin/bash
# Presses the buttons of the real window, listens to what friends get, and takes pictures into mac/build. Only for a temporary test machine.
# window.sh first: only the picture of the message before BlackHole is installed.
set -u
[ "${CI:-}" = true ] || { echo "Only for a temporary test machine."; exit 1; }
cd "$(dirname "$0")/.."; T=$(mktemp -d); W=build/tool/tool; APP=build/SquadTunes.app; FAILED=0
trap 'pkill -9 -x SquadTunes; kill $(jobs -p) 2>/dev/null; wait 2>/dev/null; rm -rf "$T"' EXIT
check() { if [ "$2" = 1 ]; then echo "PASS $1  [$3]"; else echo "FAIL $1  [$3]"; FAILED=1; fi; }
near() { awk -v a="$1" -v b="$2" 'BEGIN{print (a + 0 == a && b > 0 && a / b > 0.9 && a / b < 1.1) ? 1 : 0}'; }
none() { awk -v a="$1" 'BEGIN{print (a + 0 == a && a < 0.002) ? 1 : 0}'; }
now() { perl -MTime::HiRes=time -e 'print time'; }
level() { $W level "$T/$1.raw" "$(echo "$2 - $T0" | bc)" 1.5 "$3"; }
events() { osascript -e 'tell application "System Events" to tell process "SquadTunes"' "$@" -e 'end tell' 2>&1; }
texts() { events -e 'set r to ""' -e 'repeat with e in (entire contents of window 1)' -e 'try' -e 'set r to r & (value of e as text) & "|"' -e 'end try' -e 'end repeat' -e 'return r'; }
press() { events -e 'repeat with w in windows' -e 'repeat with e in (entire contents of w)' -e 'try' -e "if role of e is \"AXButton\" and (name of e is \"$1\" or description of e is \"$1\") then" -e 'click e' -e 'return "pressed"' -e 'end if' -e 'end try' -e 'end repeat' -e 'end repeat' -e 'return "no button"'; }
picture() {
  set -- "$1" $(events -e 'set p to position of window 1' -e 'set s to size of window 1' -e 'return ((item 1 of p) as text) & " " & (item 2 of p) & " " & (item 1 of s) & " " & (item 2 of s)')
  screencapture -x -R "$2,$3,$4,$5" "$T/$1.png" && sips -Z 700 -s format jpeg -s formatOptions 50 "$T/$1.png" --out "build/$1.jpg" > /dev/null; echo "picture $1: window $2 $3 $4 $5, $(stat -f %z "build/$1.jpg") bytes"
}
start() { open -n $APP --args -language "$1"; for i in 1 2 3 4 5 6 7 8 9 10; do sleep 0.5; [ "$(events -e 'return count of windows')" = 1 ] && break; done; sleep 1; }
if [ "${1:-}" = first ]; then start he; picture missing; exit 0; fi

cp $W "$T/player"; $W usual "BlackHole 16ch" "BlackHole 64ch"
defaults write io.github.1pampi.squadtunes volume -float 0.5; defaults delete io.github.1pampi.squadtunes programs 2> /dev/null
$W tone "BlackHole 16ch" 700 0.1 90 & "$T/player" tone "BlackHole 64ch" 1000 0.2 90 &
start en
A=$(pgrep -x SquadTunes); check "nobody listens: it waits, and the microphone is closed" "$([[ "$(texts)" == *"Ready to share"* ]] && echo 1 || echo 0)" "$(texts | cut -c1-60)"
C0=$(ps -o time= -p "$A"); sleep 5; echo "COST waiting: $C0 -> $(ps -o time= -p "$A") in 5 seconds, $(($(ps -o rss= -p "$A") / 1024)) MB"
$W rec "BlackHole 2ch" "$T/friends.raw" 45 & R1=$!; $W rec "BlackHole 64ch" "$T/ears.raw" 45 & R2=$!; T0=$(now)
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
start he; press player > /dev/null; sleep 1; picture hebrew
exit $FAILED
