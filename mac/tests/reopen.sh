#!/bin/bash
# After an update the app must open even if macOS refuses at first, and the old version must return if it never opens.
cd "$(dirname "$0")/.."; FAILED=0; T=$(mktemp -d)
awk '/wait.arguments = \["-c", """/{on=1; next} /""", "sh"/{on=0} on' update.swift > "$T/script"
[ -s "$T/script" ] || { echo "FAIL reopen: the script was not found"; exit 1; }
printf '#!/bin/sh\nN=$(cat "%s/n"); echo $((N - 1)) > "%s/n"; [ "$N" -le 0 ]\n' "$T" "$T" > "$T/opener"; chmod +x "$T/opener"
try() { # how many times opening fails, which version must be there at the end
  rm -rf "$T/app" "$T/side"; mkdir -p "$T/app" "$T/side/old.app"; echo new > "$T/app/v"; echo old > "$T/side/old.app/v"; echo "$1" > "$T/n"
  sh -c "$(sed 's/sleep 0.5/sleep 0.02/' "$T/script")" sh 999999 "$T/app" "$T/side" "$T/opener"
  [ "$(cat "$T/app/v")" = "$2" ] && echo "PASS reopen: refused $1 times, the $2 version is there" || { echo "FAIL reopen: refused $1 times, wanted $2"; FAILED=1; }
}
try 0 new; try 4 new; try 25 old
rm -rf "$T"; exit $FAILED
