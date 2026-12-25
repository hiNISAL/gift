# Gift

[简体中文](README.md) · Windows x64

Press `Ctrl + Alt + G`, select an area and press `Enter` to record a GIF. Stop recording to preview, copy or save the file. Screen capture and GIF encoding run locally.

![Gift in dark mode](.github/images/main-en.png)

## Download

Visit [GitHub Releases](https://github.com/hiNISAL/gift/releases/latest) and choose one executable for Windows 10 version 2004 or later, x64.

| File ending | When to use it |
| --- | --- |
| `win-x64-standalone.exe` | Recommended. Includes the runtime. |
| `win-x64-framework-dependent.exe` | Smaller download. Requires the [.NET 10 Desktop Runtime for x64](https://dotnet.microsoft.com/download/dotnet/10.0). |
| `SHA256SUMS.txt` | SHA-256 checksums for both files. Compare with `Get-FileHash` in PowerShell. |
| `MD5SUMS.txt` | For compatibility with MD5 tools. Use `Get-FileHash -Algorithm MD5` in PowerShell. Prefer SHA-256 for verification. |

Closing the main window leaves Gift in the system tray. Before updating, right-click the tray icon and choose **Quit Gift**.

## Record a GIF

1. Choose **Select area** or press `Ctrl + Alt + G`. Drag a rectangle or click a window or display. The recording stays at the selected screen coordinates even if the window moves.
2. Drag the selection or resize it at the edges. Use the arrow keys to move by one pixel, or hold `Shift` for ten pixels. Right-click to clear the selection or press `Esc` to cancel.
3. Press `Enter`, double-click the selection or choose **Start recording**. Click **Stop** or press the shortcut again to finish. The trash button discards the recording immediately.
4. In the preview, press `Ctrl + C` or `Enter` to copy the GIF file. Press `Ctrl + S` to save a copy. Choose **Record again** to pick a new area or press `Esc` to close the preview.

The clipboard points to a file in `%TEMP%\Gift`. Paste into an app that accepts files. On startup, Gift cleans up files matching its recording name pattern that are more than a day old. Save recordings you want to keep in a different folder.

## Language and appearance

Click the globe in the main window to change language. The adjacent button cycles through system, light and dark themes. Both choices take effect immediately and persist between launches.

Gift follows the Windows display language by default and falls back to US English. Available languages include Simplified and Traditional Chinese, US and UK English, Japanese, Korean, Indonesian, German, Spanish, French, Italian, Brazilian Portuguese, Russian, Thai, Turkish and Vietnamese.

## Settings

Quit Gift from the tray before editing `%APPDATA%\Gift\settings.json`. Gift creates the file when you change the language or theme, or save a GIF.

| Key | Default | Meaning |
| --- | --- | --- |
| `FrameRate` | `15` | Target frames per second, from 1 to 50 |
| `CaptureCursor` | `true` | Include the mouse pointer |
| `MaxColors` | `256` | Palette size, from 2 to 256, including transparency when used |
| `Theme` | `System` | `System`, `Light` or `Dark` |
| `Language` | `System` | `System` or a [language file](src/Gift/Languages) name without the extension, e.g. `en-GB` |
| `LastSaveFolder` | `null` | Last directory selected in the save dialog |
