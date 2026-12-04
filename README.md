# Better Screenshot

Free, open-source screenshots and editing for **macOS and Windows**. **0.6.1-beta.1** provides native installers with an optional launch step. Capture an area, window or screen, annotate it and copy it back to Better Clipboard. Recording and OCR depend on the platform; see the table below.

**English** | [Русский](#русская-версия)

![macOS editor with arrows, highlights and mosaic](docs/screenshots/macos-editor-annotations.png)

| | |
|---|---|
| ![Capture: area / window / screen](docs/screenshots/capture.jpg) | ![Thumbnail in the corner](docs/screenshots/thumbnail.jpg) |
| ![Settings](docs/screenshots/settings.png) | ![Recording controls](docs/screenshots/macos-recording-controls.png) |

<a id="macos-recording-preview"></a>
<details>
<summary>Recording preview and GIF export · Просмотр записи и экспорт GIF</summary>

![macOS recording player with Copy File and Save as GIF](docs/screenshots/macos-recording-preview.png)

</details>

## Current interface and installation

![Current native macOS editor with demonstration content](docs/screenshots/current-editor.png)

![Launch choice after successful Mac installation — preview](docs/screenshots/installer-finish.png)

These native UI images use synthetic content. The installer image previews its successful-completion page; it does not show a live installation of a user's app.

| Feature | macOS15+ | Windows11 |
| --- | --- | --- |
| Area / window / screen | Native capture | Visible-desktop capture; overlapping windows may appear |
| Editor | Pen, highlighter, shapes, text, mosaic, crop | Pen, arrow, rectangle, text, mosaic, crop |
| OCR | On-device Apple Vision; QR/bar codes | Windows OCR; matching language pack required |
| Recording / GIF | Native MP4, microphone/system audio, GIF export | FFmpeg-dependent MP4/GIF; optional DirectShow microphone |
| Better Clipboard | Open a history image in the editor | Current Clipboard finds the separately installed editor |

Windows encoder downloads are initiated by recording/export actions, not by the installer. Read [Windows requirements and shortcuts](windows/README.md). [Clipboard pairing and shared text/PNG guide](https://github.com/chop0r/better-clipboard/blob/main/docs/PAIRING.md) belongs to Better Clipboard; Screenshot itself does not pair devices.

## Features (macOS)


- Global hotkey (default **⇧⌘S**, configurable in Settings).
- Capture modes: **area**, **window**, **full screen** (keys 1 / 2 / 3, Esc to cancel).
- The screenshot goes to the clipboard immediately; a thumbnail appears in a screen corner (corner and duration are configurable). Click it to open the editor.
- Editor: pencil, highlighter, line, arrow, rectangle, oval, **text** (⌥/⌘/⇧ + Enter for a new line, double-click to edit), step numbers, **mosaic** (hide passwords and other secrets) and crop.
- **Shape straightening**: a hand-drawn circle, rectangle, line or arrow becomes a clean one. ⌘Z brings back exactly what you drew.
- Hold **Shift** while drawing for straight lines (15° steps) and squares / circles.
- **Copy** (to the clipboard, closes the editor) and **Save…** (PNG) buttons.
- **Text recognition (OCR)**: switch the picker to **Text** (or press **T**), choose an area, window or screen, and the text in it goes to the clipboard. Works on-device (Apple Vision) with no internet; supports English, Russian, Ukrainian, German, French, Spanish, Chinese and Japanese. QR codes and bar codes are decoded too.
- **Screen recording**: switch **Screenshot | Record** in the same picker (or press **R**), choose the area, and recording starts. A floating panel shows the timer and lets you toggle the **microphone** and **system sound** at any time; the same hotkey stops the recording. The MP4 is saved to `~/Movies/Better Screenshot/` and copied to the clipboard; click the thumbnail to preview it, reveal it in Finder or export a **GIF**.
- **Opens images from [Better Clipboard](https://github.com/chop0r/better-clipboard)** (free clipboard history): edit any old screenshot from your history in this editor. Also available via *Open With* for PNG / JPEG / TIFF files, and from the menu: **Edit image from clipboard**.
- **About** window in the menu with links to this repository and the author.
- **Launch at login** (on by default after the first run, can be turned off in Settings).
- **Languages**: English (default), Русский, Українська, Deutsch, Français, Español, 简体中文, 日本語 — pick one in Settings. Translations were made with AI; corrections are welcome.

## Install

1. Download **Better-Screenshot-0.6.1-beta.1-macOS.dmg** or **Better-Screenshot-0.6.1-beta.1-Windows-Setup.exe** from [Releases](https://github.com/chop0r/better-screenshot/releases/tag/v0.6.1-beta.1).
2. **Mac:** open the DMG → **Install Better Screenshot.app**. The native wizard uses the standard macOS package installer with administrator approval. After success, choose **Launch Better Screenshot** and click **Finish**, or leave the checkbox off. The app installs in Applications.
3. **Windows:** run Setup.exe. It installs per user, creates a Start menu entry and supports removal through Installed apps. Its final page offers to launch Screenshot; silent Setup skips launch.
4. On Mac, allow Screen Recording when the app requests it, and Microphone only if using voice recording. Installer completion does not grant capture/microphone permissions. Restart the app after changing permissions if macOS requires it.

Both installers preserve preferences and recordings. macOS apps/installers are ad-hoc signed, without Developer ID signing/notarization; Windows Setup is not Authenticode signed. OS confirmation may be required. Beta remains in the version/title even when GitHub lists this as a regular Release.

The app lives in the menu bar (camera icon) and has no Dock icon.

## Build from source

macOS needs Swift5.9+ (Command Line Tools). Windows needs the .NET Framework compiler and Inno Setup6; see [windows/README.md](windows/README.md).

```bash
./build.sh              # builds "Better Screenshot.app"
./package.sh 0.6.1-beta.1      # universal .dmg installer in dist/
```

## Support the author

The app is free. If it is useful to you and you want to say thanks: [DonationAlerts](https://www.donationalerts.com/r/chopor). Thank you!

## Made with AI

This project was created with the help of an AI assistant (Claude by Anthropic) under the author's direction. As with any software, read the code and test it before relying on it.

## License

[MIT](LICENSE) — use it freely.

---

<a id="русская-версия"></a>

# Русская версия

[↑ English](#better-screenshot)

![Редактор macOS со стрелкой, маркером и мозаикой](docs/screenshots/macos-editor-annotations.png)

Бесплатные скриншоты и редактор для **macOS и Windows**. Версия **0.6.1-beta.1** получила полноценные установщики и предложение запустить приложение после установки. Возможности OCR/записи различаются по платформам — сравнительная таблица и новые экраны выше.

Из истории Better Clipboard можно открыть изображение в редакторе и скопировать результат обратно. [Инструкция по сопряжению компьютеров и общему буферу](https://github.com/chop0r/better-clipboard/blob/main/docs/PAIRING.md) относится к Better Clipboard; Screenshot сам устройства не связывает.

[Просмотр записи и экспорт GIF](#macos-recording-preview)

## Возможности

- Глобальная горячая клавиша (по умолчанию **⇧⌘S**, меняется в настройках).
- Режимы: **область**, **окно**, **весь экран** (клавиши 1 / 2 / 3, Esc — отмена).
- Снимок сразу попадает в буфер обмена; миниатюра появляется в углу экрана (угол и время показа настраиваются). Клик по ней открывает редактор.
- Редактор: карандаш, маркер, линия, стрелка, прямоугольник, овал, **текст** (⌥/⌘/⇧ + Enter — новая строка, двойной клик — правка), нумерация шагов, **мозаика** (скрыть пароли и другие секреты) и обрезка.
- **Выпрямление фигур**: нарисованные от руки круг, прямоугольник, линия и стрелка становятся ровными. ⌘Z возвращает штрих как был нарисован.
- **Shift** при рисовании — ровные линии (шаг 15°), квадраты и круги.
- Кнопки **«Копировать»** (в буфер, редактор закрывается) и **«Сохранить…»** (PNG).
- **Распознавание текста (OCR)**: переключите выбор на **Текст** (или нажмите **T**), выберите область, окно или экран — и текст из него окажется в буфере. Работает на самом Mac (Apple Vision), без интернета; понимает английский, русский, украинский, немецкий, французский, испанский, китайский и японский. QR-коды и штрихкоды тоже читаются.
- **Запись экрана**: в том же выборе переключатель **Скриншот | Запись** (или клавиша **R**), выбираете область — и запись идёт. Плавающая панель показывает таймер и позволяет в любой момент включать и выключать **микрофон** и **звук системы**; то же сочетание останавливает запись. MP4 сохраняется в `~/Movies/Better Screenshot/` и копируется в буфер; клик по миниатюре открывает просмотр, показ в Finder и экспорт в **GIF**.
- **Открывает изображения из [Better Clipboard](https://github.com/chop0r/better-clipboard)** (бесплатная история буфера): любой старый скриншот из истории можно править в этом редакторе. Также доступно через «Открыть в программе» для файлов PNG / JPEG / TIFF и из меню: **«Править изображение из буфера»**.
- Окно **«О программе»** в меню со ссылками на репозиторий и автора.
- **Автозапуск при входе** (после первого запуска включён, выключается в настройках).
- **Языки**: English (по умолчанию), Русский, Українська, Deutsch, Français, Español, 简体中文, 日本語 — выбираются в настройках. Переводы сделаны нейросетью, исправления приветствуются.

## Установка

1. Скачайте **macOS.dmg** или **Windows-Setup.exe** из [релиза0.6.1-beta.1](https://github.com/chop0r/better-screenshot/releases/tag/v0.6.1-beta.1).
2. **На Mac:** DMG → **Install Better Screenshot.app** → системное подтверждение администратора. После успеха выберите «Запустить Better Screenshot» и нажмите «Готово», либо снимите галочку. Приложение устанавливается в «Программы».
3. **На Windows:** запустите Setup.exe. Приложение появится в меню «Пуск» и «Установленных приложениях». На финальной странице предлагается запуск; тихая установка ничего не запускает.
4. Разрешение macOS на запись экрана выдаётся при запуске приложения; микрофон нужен только для записи голоса. Установщик эти разрешения не выдаёт. После изменения доступа macOS может потребовать перезапуск.

Настройки и записи сохраняются. Установщики пока без сертификатов Apple/Microsoft и нотариализации. На Windows для OCR нужны языковые пакеты, а для записи/GIF — FFmpeg; это описано в [Windows README](windows/README.md). Полная проверка записи/микрофона на новом Windows-установщике не выполнена, Intel runtime и разные DPI/RDP также требуют тестирования.

Приложение живёт в строке меню (иконка камеры), значка в Dock нет.

## Сборка из исходников

Нужен Swift 5.9+ (хватит Command Line Tools).

```bash
./build.sh              # собирает "Better Screenshot.app"
./package.sh 0.6.1-beta.1      # универсальный .dmg в dist/
```

## Поддержать автора

Приложение бесплатное. Если оно вам пригодилось и хочется сказать спасибо: [DonationAlerts](https://www.donationalerts.com/r/chopor). Спасибо!

## Создано с помощью нейросети

Проект создан с помощью нейросети (Claude от Anthropic) под руководством автора. Как и любое другое ПО, прочитайте код и проверьте его, прежде чем на него полагаться.

## Лицензия

[MIT](LICENSE) — используйте свободно.
