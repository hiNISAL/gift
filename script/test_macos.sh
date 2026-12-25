#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

# Standalone Command Line Tools can ship Swift Testing without exposing its macros to SwiftPM.
plugins="$(xcode-select -p)/usr/lib/swift/host/plugins/testing"
if [[ -f "$plugins/libTestingMacros.dylib" ]]; then
    exec swift test --disable-xctest -Xswiftc -plugin-path -Xswiftc "$plugins" "$@"
fi
exec swift test "$@"
