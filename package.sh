#!/bin/bash
# Builds a universal (Apple Silicon + Intel) Better Screenshot.app and wraps it into a .dmg installer.
set -euo pipefail
cd "$(dirname "$0")"
VERSION="${1:-$(cat VERSION)}"
source ./tools/macos-version.sh "$VERSION"
swift build -c release --arch arm64 --arch x86_64
APP="Better Screenshot.app"
rm -rf "$APP" dist/stage
mkdir -p "$APP/Contents/MacOS" dist/stage
cp "$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)/Snappy" "$APP/Contents/MacOS/Snappy"
mkdir -p "$APP/Contents/Resources"; cp Resources/AppIcon.icns "$APP/Contents/Resources/"
cat > "$APP/Contents/Info.plist" <<PL
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Better Screenshot</string>
<key>CFBundleDisplayName</key><string>Better Screenshot</string>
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
rm -rf dist/pkg-root
mkdir -p dist/pkg-root/Applications
cp -R "$APP" dist/pkg-root/Applications/
pkgbuild --analyze --root dist/pkg-root dist/components.plist
/usr/libexec/PlistBuddy -c 'Add :0:BundleIsRelocatable bool false' dist/components.plist
pkgbuild --root dist/pkg-root --component-plist dist/components.plist \
  --identifier com.chopor.betterscreenshot.installer --version "$BUILD_VERSION" \
  --install-location / "dist/Better-Screenshot-$VERSION.pkg"
./tools/build-installer-app.sh "dist/Better-Screenshot-$VERSION.pkg" "Better Screenshot" \
  com.chopor.snappy "$VERSION" false Resources/AppIcon.icns "dist/stage/Install Better Screenshot.app"
cat > dist/stage/INSTALL.txt <<TXT
Better Screenshot $VERSION
Open Install Better Screenshot.app. The standard macOS package installs in /Applications.
Administrator approval is requested by macOS. Existing settings and recordings are preserved.
After successful installation, choose Launch Better Screenshot and click Finish.
Uncheck it or close the installer to leave the app closed.
The app/installer are ad-hoc signed, without Developer ID signing/notarization.
Screen capture/microphone permissions are requested by the app, not granted by installation.
TXT
hdiutil create -volname "Better Screenshot" -srcfolder dist/stage -ov -format UDZO "dist/Better-Screenshot-$VERSION.dmg"
rm -rf dist/stage dist/pkg-root dist/components.plist
echo "Готово: $(pwd)/dist/Better-Screenshot-$VERSION.dmg"
