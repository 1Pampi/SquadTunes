#!/bin/bash
# Prepares a temporary test machine (GitHub or Codemagic) and runs the proof. Never run it on your own Mac:
# it replaces the usual devices, and gives by itself the permission that a person gives in a dialog.
set -u
[ "${CI:-}" = true ] || { echo "Only for a temporary test machine."; exit 1; }
cd "$(dirname "$0")/../.."
bash mac/build.sh || exit 1
brew install --cask blackhole-2ch blackhole-16ch blackhole-64ch 2>&1 | tail -4
sudo killall coreaudiod; sleep 3
csrutil status
for db in "$HOME/Library/Application Support/com.apple.TCC/TCC.db" "/Library/Application Support/com.apple.TCC/TCC.db"; do
  sudo sqlite3 "$db" "create temp table t as select * from access where service='kTCCServiceMicrophone'; update t set service='kTCCServiceAudioCapture'; insert or replace into access select * from t; select client, auth_value from access where service='kTCCServiceAudioCapture';"
done
sudo killall tccd; sleep 1
code=0
bash mac/tests/real.sh "BlackHole 2ch" "BlackHole 64ch" || code=1
bash mac/tests/real.sh "BlackHole 64ch" "BlackHole 2ch" || code=1
exit $code
