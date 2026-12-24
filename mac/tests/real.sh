#!/bin/bash
# real.sh [headphones] [friends]. The proof on a real Mac, with three virtual devices: 16ch is a pretend microphone (700 Hz), one is the headphones
# (the program plays 1000 Hz), and one is what friends hear.
# Changes the usual devices, so run it only on a test machine.
set -u
EARS=${1:-BlackHole 2ch}; FRIENDS=${2:-BlackHole 64ch}; echo "== headphones: $EARS, friends: $FRIENDS"
cd "$(dirname "$0")/.."; T=$(mktemp -d); W=build/tool/tool; FAILED=0
trap 'kill $(jobs -p) 2>/dev/null; wait 2>/dev/null; rm -rf "$T"' EXIT
check() { if [ "$2" = 1 ]; then echo "PASS $1  [$3]"; else echo "FAIL $1  [$3]"; FAILED=1; fi; }
near() { awk -v a="$1" -v b="$2" 'BEGIN{print (a + 0 == a && b > 0 && a / b > 0.9 && a / b < 1.1) ? 1 : 0}'; }
none() { awk -v a="$1" 'BEGIN{print (a + 0 == a && a < 0.002) ? 1 : 0}'; }
now() { perl -MTime::HiRes=time -e 'print time'; }
d() { $W level "$T/friends.raw" "$(echo "$1 - $(cat "$T/friends.raw.at") + $2" | bc)" "$3" "$4" ${5:-}; }
e() { $W level "$T/ears.raw" "$(echo "$1 - $(cat "$T/ears.raw.at") + $2" | bc)" "$3" "$4"; }
sw_vers -productVersion; cp $W "$T/player"; cp $W "$T/second"
$W usual "BlackHole 16ch" "$EARS"
$W tone "BlackHole 16ch" 700 0.1 60 & "$T/player" tone "$EARS" 1000 0.2 60 &
sleep 1; build/SquadTunes.app/Contents/MacOS/SquadTunes --list
$W rec "$FRIENDS" "$T/friends.raw" 42 & R1=$!; $W rec "$EARS" "$T/ears.raw" 42 & R2=$!
until [ -s "$T/friends.raw.at" ] && [ -s "$T/ears.raw.at" ]; do sleep 0.1; done; T0=$(now)
sleep 2; build/SquadTunes.app/Contents/MacOS/SquadTunes --to "$FRIENDS" player second --volume 0.5 > "$T/a.log" 2>&1 & 
sleep 4.5; SHARE=$(now); A=$(pgrep -f 'build/SquadTunes.app/Contents/MacOS/SquadTunes --to'); C0=$(ps -o time= -p "$A"); sleep 5; C1=$(ps -o time= -p "$A"); RAM=$(ps -o rss= -p "$A")
JOIN=$(now); "$T/second" tone "$EARS" 1500 0.2 60 & sleep 3; SECOND=$(now); sleep 2
kill -9 "$A"; sleep 1; DEAD=$(now); sleep 2
build/SquadTunes.app/Contents/MacOS/SquadTunes --to "$FRIENDS" player --volume 0.5 --only-friends > "$T/b.log" 2>&1 & sleep 6; ONLY=$(now); sleep 3
kill "$(pgrep -f 'build/SquadTunes.app/Contents/MacOS/SquadTunes --to')"; sleep 1; CLOSED=$(now); sleep 2
wait $R1 $R2; cat "$T/a.log" "$T/b.log" | grep -v ^sharing
S0=$(e "$T0" 0.5 1 1000); check "before: the program is heard in the headphones" "$(near "$S0" 0.2)" "$S0"
M=$(d "$SHARE" 0 3 1000); V=$(d "$SHARE" 0 3 700); S=$(e "$SHARE" 0 3 1000)
check "sharing: the voice arrives unchanged" "$(near "$V" 0.1)" "$V"
check "sharing: the music arrives at the chosen volume" "$(near "$M" 0.1)" "$M"
check "sharing: I hear the same" "$(near "$S" "$S0")" "$S"
M=$(d "$SECOND" 0 1.5 1500); check "a program that opens later is heard" "$(near "$M" 0.1)" "$M"
V=$(d "$JOIN" 0 3 700 0.15); check "and the voice did not stop for it" "$(near "$V" 0.1)" "$V"
S=$(e "$DEAD" 0 1.5 1000); V=$(d "$DEAD" 0 1.5 700); check "killed: I hear the music as usual, friends hear silence" "$(($(near "$S" "$S0") * $(none "$V")))" "me $S friends' voice $V"
M=$(d "$ONLY" 0 2 1000); V=$(d "$ONLY" 0 2 700); S=$(e "$ONLY" 0 2 1000)
check "only friends: they hear, I do not" "$(($(near "$M" 0.1) * $(near "$V" 0.1) * $(none "$S")))" "friends $M voice $V me $S"
S=$(e "$CLOSED" 0 1.5 1000); check "closed: I hear the music again" "$(near "$S" "$S0")" "$S"
LEFT=$(build/SquadTunes.app/Contents/MacOS/SquadTunes --list | grep -c "device: SquadTunes"); check "nothing is left behind" "$([ "$LEFT" = 0 ] && echo 1 || echo 0)" "$LEFT"
echo "COST: processor time $C0 -> $C1 in 5 seconds, $((RAM / 1024)) MB"
exit $FAILED
