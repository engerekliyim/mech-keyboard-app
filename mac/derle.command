#!/bin/bash
# Tuş Sesi'ni bu Mac'te derler ve Uygulamalar klasörüne kurar.
# --yalniz-derle: kurmadan, build klasöründe bırakır (GitHub Actions bunu kullanır).
set -e
cd "$(dirname "$0")"

if ! xcrun --find swiftc >/dev/null 2>&1; then
  echo "Önce Apple'ın derleme araçları gerekiyor. Açılan pencerede Yükle'ye bas,"
  echo "kurulum bitince bu komutu yeniden çalıştır."
  xcode-select --install || true
  exit 1
fi

APP="build/Tuş Sesi.app"
rm -rf build
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
for arch in arm64 x86_64; do
  xcrun swiftc -swift-version 5 -O -target "$arch-apple-macos11.0" *.swift -o "build/TusSesi-$arch"
done
lipo -create build/TusSesi-arm64 build/TusSesi-x86_64 -output "$APP/Contents/MacOS/TusSesi"
cp click.f32 menu.png kart.jpg TusSesi.icns "$APP/Contents/Resources/"
cat > "$APP/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleExecutable</key><string>TusSesi</string>
  <key>CFBundleIdentifier</key><string>local.tussesi</string>
  <key>CFBundleName</key><string>Tuş Sesi</string>
  <key>CFBundleIconFile</key><string>TusSesi</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>2.0</string>
  <key>CFBundleVersion</key><string>2</string>
  <key>LSMinimumSystemVersion</key><string>11.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST
codesign --force --sign - "$APP"

if [ "$1" = "--yalniz-derle" ]; then
  echo "Derlendi: mac/$APP"
  exit 0
fi

DEST="/Applications"
[ -w "$DEST" ] || { DEST="$HOME/Applications"; mkdir -p "$DEST"; }
pkill -x TusSesi || true
rm -rf "$DEST/Tuş Sesi.app"
cp -R "$APP" "$DEST/"
open "$DEST/Tuş Sesi.app"
echo "Kuruldu: $DEST/Tuş Sesi.app"
