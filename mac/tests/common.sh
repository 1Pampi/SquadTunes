# For window.sh and board.sh.
trap 'pkill -9 -x SquadTunes; kill $(jobs -p) 2>/dev/null; wait 2>/dev/null; rm -rf "$T"' EXIT
check() { if [ "$2" = 1 ]; then echo "PASS $1  [$3]"; else echo "FAIL $1  [$3]"; FAILED=1; fi; }
near() { awk -v a="$1" -v b="$2" 'BEGIN{print (a + 0 == a && b > 0 && a / b > 0.9 && a / b < 1.1) ? 1 : 0}'; }
none() { awk -v a="$1" 'BEGIN{print (a + 0 == a && a < 0.002) ? 1 : 0}'; }
now() { perl -MTime::HiRes=time -e 'print time'; }
level() { $W level "$T/$1.raw" "$(echo "$2 - $T0" | bc)" 1.5 "$3"; }
events() { osascript -e 'tell application "System Events" to tell process "SquadTunes"' "$@" -e 'end tell' 2>&1; }
# The list is kept first: walking over "entire contents" itself gives references that do not answer.
texts() { events -e 'set r to ""' -e 'set all to entire contents of window 1' -e 'repeat with e in all' -e 'try' -e 'set r to r & (value of e as text) & "|"' -e 'end try' -e 'try' -e 'set r to r & (name of e as text) & "|"' -e 'end try' -e 'end repeat' -e 'return r' | sed 's/missing value|//g'; }
press() { events -e 'repeat with n from 1 to count of windows' -e 'set all to entire contents of window n' -e 'repeat with e in all' -e 'try' -e 'if role of e is "AXButton" then' -e 'set t to {}' -e 'try' -e 'set end of t to name of e' -e 'end try' -e 'try' -e 'set end of t to description of e' -e 'end try' -e "if t contains \"$1\" then" -e 'perform action "AXPress" of e' -e 'return "pressed"' -e 'end if' -e 'end if' -e 'end try' -e 'end repeat' -e 'end repeat' -e 'return "no button"'; }
picture() {
  set -- "$1" $(events -e 'set p to position of window 1' -e 'set s to size of window 1' -e 'return ((item 1 of p) as text) & " " & (item 2 of p) & " " & (item 1 of s) & " " & (item 2 of s)')
  sudo killall UserNotificationCenter 2> /dev/null; sleep 0.5 # a question of the system must not hide the window
  screencapture -x -R "$2,$3,$4,$5" "$T/$1.png"
  for q in 70 50 35 25 15; do sips -Z 900 -s format jpeg -s formatOptions $q "$T/$1.png" --out "build/$1.jpg" > /dev/null; [ "$(stat -f %z "build/$1.jpg")" -lt 28000 ] && break; done
  echo "picture $1: window $2 $3 $4 $5, $(stat -f %z "build/$1.jpg") bytes"
}
start() { open -n $APP --args -language "$1"; for i in 1 2 3 4 5 6 7 8 9 10; do sleep 0.5; [ "$(events -e 'return count of windows')" = 1 ] && break; done; sleep 1; }
