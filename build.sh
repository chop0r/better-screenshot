#!/bin/bash
# Builds Snappy.app (menu-bar app, no Dock icon) next to this script.
set -e
cd "$(dirname "$0")"
VERSION="$(cat VERSION)"
source ./tools/macos-version.sh "$VERSION"
swift build -c release
APP="Better Screenshot.app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS"
cp .build/release/Snappy "$APP/Contents/MacOS/Snappy"
mkdir -p "$APP/Contents/Resources"; cp Resources/AppIcon.icns "$APP/Contents/Resources/"
cat > "$APP/Contents/Info.plist" <<PL
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Better Screenshot</string><key>CFBundleDisplayName</key><string>Better Screenshot</string>
<key>CFBundleExecutable</key><string>Snappy</string>
<key>CFBundleIdentifier</key><string>com.chopor.snappy</string>
<key>CFBundleVersion</key><string>$BUILD_VERSION</string>
<key>CFBundleShortVersionString</key><string>$BUNDLE_VERSION</string>
<key>BCReleaseVersion</key><string>$VERSION</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>LSMinimumSystemVersion</key><string>15.0</string>
<key>LSUIElement</key><true/>
<key>NSMicrophoneUsageDescription</key><string>Better Screenshot records your voice only when the microphone is switched on during a screen recording.</string>
<key>NSScreenCaptureUsageDescription</key><string>Better Screenshot captures screenshots of your screen.</string>
<key>CFBundleDocumentTypes</key><array><dict>
<key>CFBundleTypeName</key><string>Image</string><key>CFBundleTypeRole</key><string>Editor</string><key>LSHandlerRank</key><string>Alternate</string>
<key>LSItemContentTypes</key><array><string>public.png</string><string>public.jpeg</string><string>public.tiff</string></array>
</dict></array>
</dict></plist>
PL
codesign --force --sign - "$APP"
echo "Готово: $(pwd)/$APP"
