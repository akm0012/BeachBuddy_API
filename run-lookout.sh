#!/bin/sh
# Build the local-only, ad hoc signed Mac app. Never publish or launch the normal API.
set -eu
cd "$(dirname "$0")"
case "$#" in
    0) launch=yes ;;
    1) [ "$1" = --build-only ] || { echo "Usage: $0 [--build-only]" >&2; exit 2; }; launch=no ;;
    *) echo "Usage: $0 [--build-only]" >&2; exit 2 ;;
esac
if [ "$(uname)" != Darwin ]; then echo "Lookout requires macOS." >&2; exit 1; fi
if [ -x "$HOME/.dotnet/beachbuddy-10/dotnet" ]; then
    export DOTNET_ROOT="$HOME/.dotnet/beachbuddy-10"
    export PATH="$DOTNET_ROOT:$PATH"
fi

mkdir -p artifacts
dest="$PWD/artifacts/Beach Buddy Lookout.app"
if [ -e "$dest" ]; then
    if [ "$(plutil -extract CFBundleIdentifier raw "$dest/Contents/Info.plist")" != dev.beachbuddy.lookout ]; then
        echo "Another app occupies $dest. Move it before building." >&2
        exit 1
    fi
    if pgrep -x Lookout >/dev/null; then
        echo "Quit Lookout before rebuilding. The current sandbox will be discarded on quit." >&2
        exit 1
    fi
fi
stage=$(mktemp -d "$PWD/artifacts/.lookout.XXXXXXXX")
trap 'rm -rf "$stage"' EXIT
export LLVM_PROFILE_FILE="$stage/lookout-%p.profraw"
app="$stage/Beach Buddy Lookout.app"
resources="$app/Contents/Resources"
local="$resources/Local"
mkdir -p "$app/Contents/MacOS" "$local/MyStaticFiles/images" "$stage/Lookout.iconset"

# Use an independent output tree. The standard Test build continues to include migration tests.
dotnet build tests/BeachBuddy.Local -c Test --artifacts-path "$stage/build" \
    -p:LookoutBundle=true -p:UseAppHost=false -p:DebugType=None --nologo
out="$stage/build/bin/BeachBuddy.Local/test"
cp "$out/"*.dll "$out/BeachBuddy.Local.deps.json" "$out/BeachBuddy.Local.runtimeconfig.json" "$local/"
cp -R "$out/Examples" "$local/"
cp "$out/MyStaticFiles/images/test-avatar.jpeg" "$local/MyStaticFiles/images/"
for arch in osx-arm64 osx-x64; do
    mkdir -p "$local/runtimes/$arch/native"
    cp "$out/runtimes/$arch/native/libe_sqlite3.dylib" "$local/runtimes/$arch/native/"
done

src=tools/Lookout
swift build --package-path "$src" -c release
bin=$(swift build --package-path "$src" -c release --show-bin-path)
cp "$bin/Lookout" "$app/Contents/MacOS/"
cp "$src/Resources/Info.plist" "$app/Contents/"
swiftc -parse-as-library "$src/Sources/Lookout/BeachArt.swift" "$src/Resources/DrawIcon.swift" -o "$stage/icon"
"$stage/icon" "$stage/Lookout.iconset"
iconutil -c icns "$stage/Lookout.iconset" -o "$resources/Lookout.icns"

codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
if [ -e "$dest" ]; then mv "$dest" "$stage/old.app"; fi
mv "$app" "$dest"
echo "Built $dest"
if [ "$launch" = yes ]; then open "$dest"; fi
