# Better Screenshot for Windows — Alpha

Unpack the complete Windows alpha ZIP into one folder and start both EXEs. Better Screenshot runs from the notification area. Better Clipboard is optional for capture and required for screenshot history.

- Win+Shift+S opens the capture overlay. Ctrl+Alt+S and the tray menu are fallbacks. Disable Win replacement from the tray if you need the native Windows shortcut.
- Drag to capture an area. Press W and click for a window, or S and click for a monitor. Esc cancels.
- The PNG goes to the Windows clipboard immediately. Click the preview to open the editor.
- The editor supports pen, arrow, rectangle, text, mosaic and crop. Straighten shapes recognizes lines, rectangles and ovals. Ctrl+Z undoes, Ctrl+C copies the result, and Ctrl+S saves a PNG.
- From Better Clipboard, select an image and click Edit image. Both executables must be in the same folder. Edited images copied back appear in history.

Window selection crops the visible desktop. An overlapping window will appear in the capture. OCR, video, audio and GIF are pending. Protected surfaces can be blank. Mixed-DPI monitors and RDP are test targets for this alpha.

The portable build is unsigned and targets Windows 11 with .NET Framework 4.x.
