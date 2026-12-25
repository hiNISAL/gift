#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."
mode="${1:-run}"
configuration="${CONFIGURATION:-debug}"
out="$PWD/artifacts/macos"
build_args=(-c "$configuration")

case "$mode" in
  --package)
    version="$(plutil -extract CFBundleShortVersionString raw src/Gift.Mac/Info.plist)"
    release="$PWD/artifacts/release/v$version"
    mkdir -p "$release"
    out="$(mktemp -d "$release/package.XXXXXXXX")"
    trap 'rm -rf "$out"' EXIT
    build_args=(-c release --arch arm64 --arch x86_64 --scratch-path .build/universal) ;;
  --build-only) ;;
  run|--verify|--debug|--logs|--telemetry)
    # Only stop a previous development build from this checkout.
    pkill -fx "$out/Gift.app/Contents/MacOS/Gift" 2>/dev/null || true ;;
  *) echo "Usage: $0 [--build-only|--package|--verify|--debug|--logs|--telemetry]" >&2; exit 2 ;;
esac

app="$out/Gift.app"
binary="$app/Contents/MacOS/Gift"
resources="$app/Contents/Resources"
swift build "${build_args[@]}"
bin="$(swift build "${build_args[@]}" --show-bin-path)"
mkdir -p "$app/Contents/MacOS" "$resources/Languages"
install -m 755 "$bin/Gift" "$binary"
install -m 755 "$bin/gift-cli" "$out/gift-cli"
if [[ "$mode" == --package || "$configuration" == release ]]; then
  # SwiftPM's debug map includes absolute paths to the build machine.
  for executable in "$binary" "$out/gift-cli"; do
    strip -S -x "$executable"
    if LC_ALL=C grep -aFq -e "$PWD/" -e "$HOME/" "$executable"; then
      echo "Release binary still contains a local path." >&2
      exit 1
    fi
  done
  codesign --force --sign - "$out/gift-cli"
fi
cp src/Gift/Languages/*.xaml "$resources/Languages/"
sips -s format icns src/Gift/Assets/gift.ico --out "$resources/Gift.icns" >/dev/null
cp src/Gift.Mac/Info.plist "$app/Contents/Info.plist"
codesign --force --sign - "$app"
codesign --verify --strict --all-architectures "$app"
echo "Built $app and $out/gift-cli"

case "$mode" in
  --package)
    codesign --verify --strict --all-architectures "$out/gift-cli"
    for arch in arm64 x86_64; do
      lipo "$binary" -verify_arch "$arch"
      lipo "$out/gift-cli" -verify_arch "$arch"
    done
    "$out/gift-cli" --help
    archive="$release/Gift-v$version-macos-universal.zip"
    # Package only the app and CLI, without extended attributes or Finder metadata.
    (cd "$out" && zip -q -X -r bundle.zip Gift.app gift-cli)
    unzip -tq "$out/bundle.zip"
    mv "$out/bundle.zip" "$archive"
    echo "Packaged $archive"
    exit 0 ;;
  --build-only) exit 0 ;;
  --debug) exec lldb -- "$binary" ;;
esac
open -n "$app"
case "$mode" in
  --verify) sleep 2; pgrep -fx "$binary" >/dev/null ;;
  --logs) exec /usr/bin/log stream --info --style compact --predicate 'process == "Gift"' ;;
  --telemetry) exec /usr/bin/log stream --info --style compact --predicate 'subsystem == "io.github.hinisal.Gift"' ;;
esac
