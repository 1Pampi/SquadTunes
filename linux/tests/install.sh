#!/bin/bash
# Installing for one user, using the command, and removing. Touches only a temporary home.
set -eu
cd "$(dirname "$(realpath "$0")")/.."
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
export HOME=$T XDG_RUNTIME_DIR=$T/run SQUADTUNES_TEST=1; unset XDG_DATA_HOME XDG_CONFIG_HOME; mkdir -p "$T/run"
python3 squadtunes.py --install > /dev/null; python3 squadtunes.py --install > /dev/null
"$T/.local/bin/squadtunes" --version | grep -q SquadTunes
"$T/.local/bin/squadtunes" --toggle 2>&1 | grep -q "not open"
grep -q "^Exec=\"$T/.local/bin/squadtunes\"" "$T/.local/share/applications/squadtunes.desktop"
"$T/.local/bin/squadtunes" --install > /dev/null # from its own place
"$T/.local/bin/squadtunes" --uninstall > /dev/null
[ -z "$(find "$T" \( -type f -o -type l \))" ] || { find "$T" -type f; exit 1; }
echo "PASS install, command, menu, uninstall"
