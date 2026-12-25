# Gift

**Record a GIF and paste it into chat. No installation required.** Run the standalone EXE on Windows or extract the universal ZIP on macOS. Recording stays on your computer. Gift supports multiple displays, light and dark themes, and 16 languages.

[简体中文](README.md) · [All releases](https://github.com/hiNISAL/gift/releases) · [v0.3.0 checksums](https://github.com/hiNISAL/gift/releases/download/v0.3.0/SHA256SUMS.txt)

| Platform | Download v0.3.0 |
| --- | --- |
| Windows x64 | [Standalone EXE](https://github.com/hiNISAL/gift/releases/download/v0.3.0/Gift-v0.3.0-win-x64-standalone.exe) · [Standalone + CLI](https://github.com/hiNISAL/gift/releases/download/v0.3.0/Gift-v0.3.0-win-x64-with-cli.zip) |
| macOS 13 or later, Apple Silicon and Intel | [Universal app + CLI](https://github.com/hiNISAL/gift/releases/download/v0.3.0/Gift-v0.3.0-macos-universal.zip) |

![Gift on Windows in dark mode](.github/images/main-en.png)

## Record a GIF

- **Windows** Open the standalone EXE. When upgrading, quit the previous version of Gift from the system tray first.
- **macOS** Extract the ZIP and open `Gift.app` directly. Moving it to Applications is optional. This build uses an ad hoc signature and has not been notarized by Apple. macOS may block the first launch. Allow Gift to record the screen in System Settings → Privacy & Security. Reopen Gift if prompted.

| Action | Windows | macOS |
| --- | --- | --- |
| Select an area or stop recording | `Ctrl + Alt + G` | `Control + Option + G` |
| Confirm the selection and start recording | `Enter` | `Return` |
| Cancel selection | `Esc` | `Esc` |
| Copy GIF | `Ctrl + C` | `Command + C` |
| Save as | `Ctrl + S` | `Command + S` |

Press the recording shortcut, then click a highlighted window or drag to select an area within one display. Adjust the selection and click **Start recording**. Press the shortcut again to stop and preview the GIF.

**Customize the shortcut** by clicking the pencil next to it in the main window and pressing the new keys. The change takes effect immediately and persists across restarts. Press `Esc` to cancel or click the curved arrow to restore the default. If the system rejects the new combination, the previous shortcut stays active.

## macOS command line

The universal ZIP includes `gift-cli`. Open Terminal in the extracted folder to list displays and record an area or a whole display. Your terminal may need separate screen recording permission.

```sh
./gift-cli monitors --json
./gift-cli record --region "100,100,640,360" --duration 5 --output demo.gif
./gift-cli record --monitor 1 --duration 3 --fps 15 --cursor off --output screen.gif --copy
```

`--region` takes the left and top coordinates, width and height in screen points. Coordinates start at the top left of the primary display. The region must fit on one display. Each point produces one GIF pixel.

The macOS CLI supports timed recordings. Separate `start`, `status` and `stop` commands are currently available only on Windows. Use `./gift-cli --help` for all options. Without `--output`, Gift saves a temporary GIF. If the destination already exists, the command fails and preserves the original file.

## Windows command line

Extract the ZIP with the CLI and keep `Gift.exe` and `gift-cli.exe` together. Open PowerShell in that folder to record a 640 × 360 area for five seconds.

```powershell
.\gift-cli.exe record --region "100,100,640,360" --duration 5 --output demo.gif
```

You can also control a running session from separate commands.

```powershell
.\gift-cli.exe start --monitor 1
.\gift-cli.exe status --json
.\gift-cli.exe stop --output clip.gif --copy
```

Use `monitors` to list displays, `config` to see settings and `--help` for all commands. Recording requires an interactive Windows desktop. Without `--output`, Gift saves a temporary GIF.

## Build for macOS

On macOS 13 or later, install Xcode or Command Line Tools with Swift 6. Run `./script/build_and_run.sh` from the repository root to build `Gift.app` and `gift-cli` in `artifacts/macos/` and open the app.

- `./script/build_and_run.sh --package` builds the universal ZIP in `artifacts/release/`.
- `./script/test_macos.sh` tests encoding, selection, shortcuts and the interface without recording the desktop.
- On macOS 14.4 or later, `GIFT_TEST_WINDOW=1 ./script/test_macos.sh` also records a test window for two seconds and checks that the GIF keeps updating.
