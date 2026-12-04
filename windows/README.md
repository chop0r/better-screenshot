# Better Screenshot for Windows

Run the Windows Setup EXE and start Better Screenshot from the Start menu or the final setup page. The app lives in the notification area.

- Win+Shift+S opens the capture overlay. Ctrl+Alt+S and the tray menu are fallbacks. Disable Win replacement in Settings to use the native Windows shortcut.
- The capture overlay uses a solid black-and-white crosshair with a precise center. It stays visible on light and dark backgrounds and is excluded from the saved screenshot. Drag to capture an area. Press W and click for a window, or S and click for a monitor. Esc cancels. Window selection crops the visible desktop, including any overlapping windows. Protected surfaces can appear blank.
- Screenshots are copied as PNG. Click the preview to open the editor. The editor supports pen, arrow, rectangle, text, mosaic and crop. Straighten shapes recognizes lines, rectangles and ovals. Ctrl+Z undoes, Ctrl+C copies the result, and Ctrl+S saves a PNG.
- Text recognition copies recognized text using Windows OCR. Choose a language from the Windows profile, English, or Russian in Settings. Recognition requires the corresponding Windows OCR language to be installed.
- Screen recording saves MP4 and offers GIF export. Recording uses FFmpeg, which Setup does not bundle. The app looks for FFmpeg alongside the executable, in its encoder cache, or on PATH, and can download it on first use. Optional microphone capture needs a DirectShow input.
- Better Clipboard is optional. Its **Edit image** action can open an image in a separately installed Better Screenshot when using a current Better Clipboard installer. Editing and copying an image sends it back through the Windows clipboard.

The installer and application are unsigned unless signed separately for distribution. Mixed-DPI and RDP capture can vary by session.

## Build the installer

Use Windows PowerShell, the .NET Framework compiler, and Inno Setup 6.

    .\windows\build-installer.ps1

The installer reads the root VERSION. A checkout without this file can pass -Version explicitly.
The Setup EXE in windows/dist installs for the current user, registers Better Screenshot
in Installed Apps, and adds a Start menu shortcut. The final page offers to launch the app.
The checkbox starts unchecked, and silent Setup skips the launch. Uninstall preserves settings and recordings.
