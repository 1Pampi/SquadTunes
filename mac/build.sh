#!/bin/bash
# Builds mac/build/SquadTunes.app, for Apple and Intel processors. Needs only Apple's command line tools.
set -eu
cd "$(dirname "$0")"; mkdir -p build/tool
A=build/SquadTunes.app/Contents; rm -rf build/SquadTunes.app; mkdir -p $A/MacOS $A/Resources build/icon.iconset
for c in arm64 x86_64; do
  swiftc -O -swift-version 5 -target $c-apple-macos14.4 audio.swift engine.swift window.swift board.swift remote.swift keys.swift options.swift update.swift main.swift -o build/squadtunes-$c -Xlinker -sectcreate -Xlinker __TEXT -Xlinker __info_plist -Xlinker Info.plist &
done
cp tests/tool.swift build/tool/main.swift
swiftc -O -swift-version 5 -target "$(uname -m)-apple-macos14.4" audio.swift build/tool/main.swift -o build/tool/tool -Xlinker -sectcreate -Xlinker __TEXT -Xlinker __info_plist -Xlinker Info.plist
for job in $(jobs -p); do wait "$job"; done
lipo -create build/squadtunes-arm64 build/squadtunes-x86_64 -output $A/MacOS/SquadTunes
for s in 16 32 128 256; do
  sips -z $s $s ../docs/logo.png --out build/icon.iconset/icon_${s}x$s.png > /dev/null
  sips -z $((s * 2)) $((s * 2)) ../docs/logo.png --out build/icon.iconset/icon_${s}x$s@2x.png > /dev/null
done
iconutil -c icns build/icon.iconset -o $A/Resources/SquadTunes.icns
mkdir -p $A/Resources/en.lproj $A/Resources/he.lproj
cp he.strings $A/Resources/he.lproj/InfoPlist.strings; touch $A/Resources/en.lproj/InfoPlist.strings
cp Info.plist $A/; cp ../LICENSE ../linux/window.html $A/Resources/
codesign -s - -f build/SquadTunes.app; codesign -s - -f build/tool/tool
