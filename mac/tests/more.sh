#!/bin/bash
# Shortcuts, speech, "what do friends hear?", and updating from pretend releases on this machine. Only for a temporary test machine.
set -u
[ "${CI:-}" = true ] || { echo "Only for a temporary test machine."; exit 1; }
cd "$(dirname "$0")/.."; T=$(mktemp -d); W=$PWD/build/tool/tool; FAILED=0; APP=$PWD/build/apps/SquadTunes.app; mkdir -p build/apps; ditto build/SquadTunes.app "$APP"
. tests/common.sh
echo "== more"
D="defaults write io.github.1pampi.squadtunes"; $D programs -array player; $D volume -float 0.5; $D onlyFriends -bool false; $D mine -float 1; $D remote -bool false; $D duck -bool true; $D clipWho -int 0
number() { /usr/libexec/PlistBuddy -c "Print :CFBundleVersion" "$APP/Contents/Info.plist"; }
# The same app as version 99, and a list of releases that offers it.
P=$APP/Contents/Info.plist; for a in "SquadTunesReleases file://$T/list" "SquadTunesFile file://$T/NUMBER.zip"; do /usr/libexec/PlistBuddy -c "Set :$a" "$P"; done
mkdir "$T/new"; ditto "$APP" "$T/new/SquadTunes.app"; /usr/libexec/PlistBuddy -c "Set :CFBundleVersion 99" "$T/new/SquadTunes.app/Contents/Info.plist"
# The permission belongs to one signature. Here, and only here, both versions are signed so that the system sees one program.
one() { codesign -s - -f -r='designated => identifier "io.github.1pampi.squadtunes"' "$1" 2>&1 | grep -v replacing; }
codesign -s - -f "$APP" 2> /dev/null; one "$T/new/SquadTunes.app"; ditto -c -k --keepParent "$T/new/SquadTunes.app" "$T/99.zip"
list() { echo "[{\"tag_name\": \"v9.0.0\", \"assets\": []}, {\"tag_name\": \"mac-trial-99\", \"draft\": false, \"assets\": [{\"name\": \"SquadTunes-mac.zip\", \"digest\": \"sha256:$1\"}]}]" > "$T/list"; }
list "$(printf '0%.0s' $(seq 64))"
cp "$W" "$T/player"; $W usual "BlackHole 16ch" "BlackHole 64ch"
$W tone "BlackHole 16ch" 700 0.1 140 & "$T/player" tone "BlackHole 64ch" 1000 0.2 140 &
# First as after a real update: another signature, so the system asks again, and the window must not freeze meanwhile.
start en; sleep 2; ASKS=$(texts); check "the window works while macOS asks about the microphone" "$([[ "$ASKS" == *"Options"* ]] && echo 1 || echo 0)" "$(echo "$ASKS" | cut -c1-150)"
[ -n "$ASKS" ] || { sample "$(pgrep -x SquadTunes | head -1)" 1 -file "$T/sample.txt" > /dev/null 2>&1; grep -A45 "com.apple.main-thread" "$T/sample.txt" | cut -c1-200 | sed 's/^/error? waits: /' | tail -32; }
pkill -9 -x SquadTunes; sudo killall UserNotificationCenter 2> /dev/null; one "$APP"
for db in "$HOME/Library/Application Support/com.apple.TCC/TCC.db" "/Library/Application Support/com.apple.TCC/TCC.db"; do for s in kTCCServiceMicrophone kTCCServiceAudioCapture; do
  sudo sqlite3 -cmd ".timeout 8000" "$db" "insert or replace into access (service, client, client_type, auth_value, auth_reason, auth_version, indirect_object_identifier_type, indirect_object_identifier, flags) values ('$s', 'io.github.1pampi.squadtunes', 0, 2, 4, 1, 0, 'UNUSED', 0);"
done; done; sudo killall tccd; sleep 2
start en; OLD=$(number)
$W rec "BlackHole 2ch" "$T/friends.raw" 45 & R1=$!; $W rec "BlackHole 64ch" "$T/ears.raw" 45 & R2=$!; recording
sleep 2; key() { osascript -e "tell application \"System Events\" to key code $1 using {control down, option down}" 2>&1; }
key 35; sleep 3; SHARE=$(now); sleep 2; SAYS=$(texts)
key 24; key 24; sleep 1; LOUD=$(defaults read io.github.1pampi.squadtunes volume); key 27; key 27; sleep 1
key 31; sleep 2; ONLY=$(now); sleep 2; P1=$(press "What do friends hear?"); HEAR=$(now); sleep 12
key 31; sleep 1; P2=$(press "How to use?"); sleep 1; HELP=$(texts); picture help; press Close > /dev/null; sleep 1
P3=$(press "Options"); sleep 1; picture options; P4=$(press "Check for an update"); sleep 2; FOUND=$(texts); P5=$(press "Update now"); sleep 1; CALL=$(texts)
wait $R1 $R2; sleep 3
P6=$(press "Update now"); sleep 3; BAD=$(texts); N1=$(number)
list "$(shasum -a 256 "$T/99.zip" | cut -d' ' -f1)"; press "Check for an update" > /dev/null; sleep 2; P7=$(press "Update now"); sleep 6; for i in $(seq 30); do [ "$(number)" = 99 ] && pgrep -x SquadTunes > /dev/null && break; sleep 1; done; sleep 6; N2=$(number); alive "after the update"; NEW=$(texts)
echo; echo "buttons: $P1, $P2, $P3, $P4, $P5, $P6, $P7"
M=$(level friends "$SHARE" 1000); V=$(level friends "$SHARE" 700); check "a shortcut starts the sharing, and the music steps back while I speak" "$(($(near "$M" 0.035) * $(near "$V" 0.1)))" "music $M voice $V, $(echo "$SAYS" | cut -c1-60)"
check "a shortcut makes it louder" "$(near "$LOUD" 0.6)" "$LOUD"
M=$(level friends "$ONLY" 1000); E=$(level ears "$ONLY" 1000); check "a shortcut chooses who hears" "$(($(near "$M" 0.035) * $(none "$E")))" "friends $M me $E"
AT=$(echo "$HEAR + 7" | bc); V=$(level ears "$AT" 700); M=$(level ears "$AT" 1000); F=$(level friends "$AT" 700); check "what friends hear: played to me, and not to them again" "$(($(near "$V" 0.1) * $(near "$M" 0.035) * $(near "$F" 0.1)))" "me: voice $V music $M, friends' voice $F"
check "the help knows what is done" "$([[ "$HELP" == *"Sharing is on"* && "$HELP" == *"Playing now: player"* ]] && echo 1 || echo 0)" "$(echo "$HELP" | tail -c 700 | head -c 300)"
check "update: finds it, and does not cut a call" "$([[ "$FOUND" == *"new version: 99"* && "$CALL" == *"Finish the call first"* ]] && echo 1 || echo 0)" "$(echo "$CALL" | grep -o 'Finish the call[^|]*')"
check "update: a damaged file changes nothing" "$([[ "$BAD" == *"damaged"* ]] && [ "$N1" = "$OLD" ] && echo 1 || echo 0)" "$N1 $(echo "$BAD" | grep -o 'The file is[^|]*')"
check "update: the new version opens and goes on sharing" "$([ "$N2" = 99 ] && [[ "$NEW" == *"top sharing"* || "$NEW" == *"עצור שידור"* ]] && echo 1 || echo 0)" "$OLD -> $N2, $(echo "$NEW" | cut -c1-120)"
exit $FAILED
