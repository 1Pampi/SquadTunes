#!/bin/bash
# Is the sound weaker all the time, or cut? Two paths do not pass through the app at all: the pretend microphone and the headphones.
set -u
cd "$(dirname "$0")/.."; T=$(mktemp -d); W=build/tool/tool
trap 'kill $(jobs -p) 2>/dev/null; wait 2>/dev/null; rm -rf "$T"' EXIT
now() { perl -MTime::HiRes=time -e 'print time'; }
shape() { echo "shape $4, $1 $3: $($W shape "$T/$1.raw" "$(echo "$2 - $(cat "$T/$1.raw.at")" | bc)" 10 "$3")"; }
all() { shape mic "$1" 700 "$2: without the app"; shape ears "$1" 1000 "$2: without the app"; shape friends "$1" 700 "$2: through the app"; shape friends "$1" 1000 "$2: through the app"; }
busy() { for i in $(seq 1 "$1"); do yes > /dev/null & echo $! >> "$T/busy"; done; }
CORES=$(sysctl -n hw.ncpu); cp $W "$T/player"; $W usual "BlackHole 16ch" "BlackHole 2ch"
echo "shape: $CORES processors, load $(sysctl -n vm.loadavg)"
$W tone "BlackHole 16ch" 700 0.1 56 > "$T/1.log" & "$T/player" tone "BlackHole 2ch" 1000 0.2 56 > "$T/2.log" & sleep 1
$W rec "BlackHole 16ch" "$T/mic.raw" 50 > "$T/3.log" & R1=$!; $W rec "BlackHole 2ch" "$T/ears.raw" 50 > "$T/4.log" & R2=$!; $W rec "BlackHole 64ch" "$T/friends.raw" 50 > "$T/5.log" & R3=$!
until [ -s "$T/mic.raw.at" ] && [ -s "$T/ears.raw.at" ] && [ -s "$T/friends.raw.at" ]; do sleep 0.1; done
build/SquadTunes.app/Contents/MacOS/SquadTunes --to "BlackHole 64ch" player --volume 0.5 > "$T/app.log" 2>&1 & sleep 5
CALM=$(now); sleep 11; L1=$(sysctl -n vm.loadavg)
busy "$CORES"; sleep 2; FULL=$(now); sleep 11; L2=$(sysctl -n vm.loadavg)
busy $((CORES * 3)); sleep 2; OVER=$(now); sleep 11; L3=$(sysctl -n vm.loadavg); kill $(cat "$T/busy")
wait $R1 $R2 $R3; sleep 5
echo "shape: load $L1 $L2 $L3"
all "$CALM" calm; all "$FULL" busy; all "$OVER" "four times too busy"
cat "$T"/[1-5].log; grep skips "$T/app.log" | tail -3
