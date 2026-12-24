# For window.sh and board.sh.
trap 'pkill -9 -x SquadTunes; kill $(jobs -p) 2>/dev/null; wait 2>/dev/null; rm -rf "$T"' EXIT
check() { if [ "$2" = 1 ]; then echo "PASS $1  [$3]"; else echo "FAIL $1  [$3]"; FAILED=1; fi; }
near() { awk -v a="$1" -v b="$2" 'BEGIN{print (a + 0 == a && b > 0 && a / b > 0.9 && a / b < 1.1) ? 1 : 0}'; }
none() { awk -v a="$1" 'BEGIN{print (a + 0 == a && a < 0.002) ? 1 : 0}'; }
now() { perl -MTime::HiRes=time -e 'print time'; }
level() { $W level "$T/$1.raw" "$(echo "$2 - $(cat "$T/$1.raw.at")" | bc)" 1.5 "$3"; }
recording() { until [ -s "$T/friends.raw.at" ] && [ -s "$T/ears.raw.at" ]; do sleep 0.1; done; } # both have begun
events() { osascript -e 'tell application "System Events" to tell process "SquadTunes"' "$@" -e 'end tell' 2>&1; }
texts() { $W texts "$(pgrep -x SquadTunes | head -1)"; }
press() { $W press "$(pgrep -x SquadTunes | head -1)" "$1"; }
# Is it still open? If not: why. The second try is without the system in between, and says its last words.
alive() {
  pgrep -x SquadTunes > /dev/null && { echo "PASS still open: $1"; return; }
  echo "FAIL still open: $1"; FAILED=1; tail -5 "$T/said.txt" | cut -c1-280 | sed 's/^/error? said: /'; python3 tests/crash.py
  if [ -n "${2:-}" ]; then # again, inside the debugger
    lldb -b -o run -k bt -k quit -- $APP/Contents/MacOS/SquadTunes -language en > "$T/debug.txt" 2>&1 & sleep 12; open -a "$PWD/$APP" "$2"; sleep 8
    grep -vE "^\(lldb\)|^$" "$T/debug.txt" | tail -22 | cut -c1-250 | sed 's/^/crash? /'; pkill -9 -x lldb; pkill -9 -x SquadTunes; sleep 1
  fi
  $APP/Contents/MacOS/SquadTunes -language en > "$T/words.txt" 2>&1 & sleep 5
  pgrep -x SquadTunes > /dev/null && echo "error? opened directly it stays open"; tail -5 "$T/words.txt" | cut -c1-280 | sed 's/^/error? says: /'
}
picture() {
  events -e 'set position of window 1 to {20, 40}' > /dev/null; sleep 0.5 # all of it on the screen
  set -- "$1" $(events -e 'set p to position of window 1' -e 'set s to size of window 1' -e 'return ((item 1 of p) as text) & " " & (item 2 of p) & " " & (item 1 of s) & " " & (item 2 of s)')
  sudo killall UserNotificationCenter 2> /dev/null; sleep 0.5 # a question of the system must not hide the window
  screencapture -x -R "$2,$3,$4,$5" "$T/$1.png"
  for q in "900 70" "900 50" "900 35" "800 35" "700 35" "600 35"; do sips -Z ${q% *} -s format jpeg -s formatOptions ${q#* } "$T/$1.png" --out "build/$1.jpg" > /dev/null; [ "$(stat -f %z "build/$1.jpg")" -lt "${MOST:-28000}" ] && break; done
  echo "picture $1: window $2 $3 $4 $5, $(stat -f %z "build/$1.jpg") bytes"
}
start() { open -n --stderr "$T/said.txt" $APP --args -language "$1"; for i in 1 2 3 4 5 6 7 8 9 10; do sleep 0.5; [ "$(events -e 'return count of windows')" = 1 ] && break; done; sleep 1; }
