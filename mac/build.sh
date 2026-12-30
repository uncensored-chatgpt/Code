#!/bin/bash
# Builds "NoFilterGPT Code.app" on a Mac (Apple chips). Needs the .NET 10 SDK and Xcode's command line tools.
#   ./build.sh                                     the app, signed only for this Mac
#   SIGN="Developer ID Application: …" ./build.sh  signed with your own Apple certificate
set -euo pipefail
cd "$(dirname "$0")"
SIGN="${SIGN:--}"
OUT="$PWD/out"
APP="$OUT/NoFilterGPT Code.app"
ENGINE=b13417
ENGINE_SHA=036034906f08a70be2ea4317ed4fb08ad172307652226e653e794169238912f4
rm -rf "$OUT" && mkdir -p "$OUT/native" "$OUT/engine"
step() { echo "== $* ($(( SECONDS )) s)"; }

step "shared sources"
python3 sync.py

step "engine"
CACHE="${ENGINE_CACHE:-$HOME/.cache/nofiltergpt}/llama-$ENGINE.tar.gz"
mkdir -p "$(dirname "$CACHE")"
[ -f "$CACHE" ] || { curl -fsSL --retry 3 -o "$CACHE.part" "https://github.com/ggml-org/llama.cpp/releases/download/$ENGINE/llama-$ENGINE-bin-macos-arm64.tar.gz" && mv "$CACHE.part" "$CACHE"; }
echo "$ENGINE_SHA  $CACHE" | shasum -a 256 -c -
tar -xzf "$CACHE" -C "$OUT/engine"

step "native parts"
FLAGS=(-arch arm64 -mmacosx-version-min=14.0 -O2 -Wall -Werror=implicit-function-declaration -Werror=incompatible-pointer-types)
clang "${FLAGS[@]}" native/fence.c -o "$OUT/native/fence"
clang "${FLAGS[@]}" -fobjc-arc -fvisibility=hidden -dynamiclib -install_name @rpath/libnfg.dylib native/nfg.m native/web.m -o "$OUT/native/libnfg.dylib" \
  -framework AppKit -framework WebKit -framework Network -framework ImageIO -framework CoreGraphics -framework QuickLookThumbnailing -framework AVFoundation -framework UserNotifications

step "app"
dotnet publish App/App.csproj -nologo -v q -c Release -f net10.0-desktop -r osx-arm64 --self-contained true -p:PackageFormat=app -o "$OUT/publish"
mv "$OUT/publish/NoFilterGPT Code.app" "$APP"

step "the rest of the bundle"
RES="$APP/Contents/Resources"
cp "$OUT/native/fence" "$OUT/native/libnfg.dylib" "$APP/Contents/MacOS/"
# Never read by Uno's starter, and Apple's signature allows only programs in this folder.
rm -f "$APP/Contents/MacOS/"*.json "$APP/Contents/MacOS/libhostfxr.dylib" "$APP/Contents/MacOS/libhostpolicy.dylib"
mkdir -p "$RES/engine"
# Only the server and what it loads; the other tools of the engine are not used.
SERVER=$(find "$OUT/engine" -name llama-server -type f | head -1)
cp "$SERVER" "$RES/engine/"
find "$(dirname "$SERVER")" -name "*.dylib" -exec cp -a {} "$RES/engine/" \;
find "$OUT/engine" -iname "LICENSE*" -exec cp {} "$RES/engine/" \;
cp ../config.example.json "$RES/"
mkdir -p "$OUT/AppIcon.iconset"
for s in 16 32 128 256 512; do
  sips -z $s $s App/Icons/icon.png --out "$OUT/AppIcon.iconset/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) App/Icons/icon.png --out "$OUT/AppIcon.iconset/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$OUT/AppIcon.iconset" -o "$RES/AppIcon.icns"
# Uno writes the app's Info.plist; ours adds what is not in it. Without the text for the microphone macOS closes the app
# as soon as somebody presses that button, so the build stops when it is missing.
python3 - "$APP/Contents/Info.plist" package/Info.plist <<'PLIST'
import plistlib, sys
made, ours = (plistlib.load(open(p, "rb")) for p in sys.argv[1:])
plistlib.dump({**ours, **made}, open(sys.argv[1], "wb"))
PLIST
plutil -extract NSMicrophoneUsageDescription raw "$APP/Contents/Info.plist" >/dev/null || { echo "no text for the microphone in Info.plist"; exit 1; }

# Nothing private may be inside.
if find "$APP" \( -name "config.json*" -o -name ".env*" -o -name "*.p8" -o -name "*.pem" -o -name "*.p12" \) | grep .; then echo "private files in the app"; exit 1; fi

step "signature"
STAMP=--timestamp; [ "$SIGN" = "-" ] && STAMP=--timestamp=none
sign() { codesign --force --options runtime $STAMP -s "$SIGN" "$@" 2>&1 | { grep -v "replacing existing signature" || true; }; }
xattr -cr "$APP"
# From the inside out: libraries, helper programs, then the app itself.
find "$APP" -type f | while IFS= read -r f; do
  case "$(file -b "$f")" in *Mach-O*)
    [ "$f" = "$APP/Contents/MacOS/NoFilterGPT Code" ] && continue
    sign "$f" ;;
  esac
done
sign --entitlements package/app.entitlements "$APP"
codesign --verify --deep --strict "$APP"
du -sh "$APP"
step "done"
