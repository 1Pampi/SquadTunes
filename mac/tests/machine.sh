#!/bin/bash
# Prepares a temporary test machine (GitHub or Codemagic) and runs the proof. Never run it on your own Mac:
# it replaces the usual devices, and gives by itself the permission that a person gives in a dialog.
set -u
[ "${CI:-}" = true ] || { echo "Only for a temporary test machine."; exit 1; }
cd "$(dirname "$0")/../.."
sw_vers -productVersion
bash mac/build.sh || exit 1
bash mac/tests/window.sh first
defaults write com.apple.dock autohide -bool true; killall Dock # not in front of the pictures
brew install --cask blackhole-2ch blackhole-16ch blackhole-64ch 2>&1 | tail -4
sudo killall coreaudiod; sleep 3
T=mac/build/tool/tool
hears() { # is there a permission to listen? 700 Hz goes into the pretend microphone and must come out of it
  $T tone "BlackHole 16ch" 700 0.1 5 & sleep 1; $T rec "BlackHole 16ch" "$TMPDIR/hears.raw" 2; wait $!
  echo "the pretend microphone gives $($T level "$TMPDIR/hears.raw" 0.5 1 700)"; [ "$($T level "$TMPDIR/hears.raw" 0.5 1 700)" != 0.00000 ]
}
hears
# The programs that started this script, because the system asks about them and not about the script.
P=$$; WHO=/usr/libexec/sshd-keygen-wrapper; while [ "$P" -gt 1 ]; do WHO="$WHO $(ps -o comm= -p "$P" | tr ' ' '?')"; P=$(ps -o ppid= -p "$P" | tr -d ' '); done
WHO="$WHO $PWD/$T $PWD/mac/build/SquadTunes.app/Contents/MacOS/SquadTunes $PWD/mac/build/apps/SquadTunes.app/Contents/MacOS/SquadTunes"
for db in "$HOME/Library/Application Support/com.apple.TCC/TCC.db" "/Library/Application Support/com.apple.TCC/TCC.db"; do
  for w in $WHO; do case $w in /*) for s in kTCCServiceMicrophone kTCCServiceAudioCapture kTCCServiceAccessibility; do
    sudo sqlite3 -cmd ".timeout 8000" "$db" "insert or replace into access (service, client, client_type, auth_value, auth_reason, auth_version, indirect_object_identifier_type, indirect_object_identifier, flags) values ('$s', '$w', 1, 2, 4, 1, 0, 'UNUSED', 0);"
  done;; esac; done
  for s in kTCCServiceMicrophone kTCCServiceAudioCapture; do
    sudo sqlite3 -cmd ".timeout 8000" "$db" "insert or replace into access (service, client, client_type, auth_value, auth_reason, auth_version, indirect_object_identifier_type, indirect_object_identifier, flags) values ('$s', 'io.github.1pampi.squadtunes', 0, 2, 4, 1, 0, 'UNUSED', 0);"
  done
  sudo sqlite3 -cmd ".timeout 8000" "$db" "create temp table t as select * from access where service='kTCCServiceMicrophone'; update t set service='kTCCServiceAudioCapture'; insert or replace into access select * from t; update t set service='kTCCServiceAccessibility', indirect_object_identifier='UNUSED'; insert or replace into access select * from t;"
done
sudo killall tccd; sudo killall UserNotificationCenter 2> /dev/null; sleep 1 # and close the questions that were already answered above
if ! hears && { sudo killall tccd coreaudiod; sleep 5; ! hears; }; then # a slow machine sometimes needs a second try
  echo "No permission to listen on this machine."
  sudo log show --last 1m --style compact --predicate 'subsystem == "com.apple.TCC"' 2>/dev/null | grep -iE "tool|responsible|microphone" | cut -c1-600 | tail -25
  exit 1
fi
if ! $T texts "$$" > "$TMPDIR/may" 2>&1 && grep -q "no permission" "$TMPDIR/may"; then
  echo "No permission to press buttons on this machine."
  sudo log show --last 1m --style compact --predicate 'subsystem == "com.apple.TCC"' 2>/dev/null | grep -i accessibility | cut -c1-500 | tail -8
fi
code=0
bash mac/tests/reopen.sh || code=1
bash mac/tests/weak.sh
bash mac/tests/board.sh || code=1
bash mac/tests/window.sh || code=1
bash mac/tests/more.sh || code=1
bash mac/tests/real.sh "BlackHole 2ch" "BlackHole 64ch" || code=1
bash mac/tests/real.sh "BlackHole 64ch" "BlackHole 2ch" || code=1
exit $code
