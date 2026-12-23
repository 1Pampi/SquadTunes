#!/bin/bash
# Builds everything into mac/build. Needs only Apple's command line tools.
set -eu
cd "$(dirname "$0")"; mkdir -p build
swiftc -O -target "$(uname -m)-apple-macos14.4" audio.swift engine.swift main.swift -o build/squadtunes -Xlinker -sectcreate -Xlinker __TEXT -Xlinker __info_plist -Xlinker Info.plist
mkdir -p build/tool; cp tests/tool.swift build/tool/main.swift
swiftc -O -target "$(uname -m)-apple-macos14.4" audio.swift build/tool/main.swift -o build/tool/tool -Xlinker -sectcreate -Xlinker __TEXT -Xlinker __info_plist -Xlinker Info.plist
codesign -s - -f build/squadtunes build/tool/tool
