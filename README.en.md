# Gift

**Select an area, record a GIF and paste it into chat.** Capture stays on your PC. Supports multiple displays, light and dark themes, and 16 language options.

[Download standalone](https://github.com/hiNISAL/gift/releases/download/v0.2.0/Gift-v0.2.0-win-x64-standalone.exe) · [Download with CLI](https://github.com/hiNISAL/gift/releases/download/v0.2.0/Gift-v0.2.0-win-x64-with-cli.zip) · [All releases](https://github.com/hiNISAL/gift/releases) · [简体中文](README.md)

![Gift in dark mode](.github/images/main-en.png)

**Windows x64** · Press `Ctrl + Alt + G` to select an area or click a window. Press `Enter` to record and the shortcut again to stop. Copy the GIF with `Ctrl + C` or save it with `Ctrl + S`.

## Command line

Extract the CLI bundle and open PowerShell in that folder. Record a 640 × 360 area for five seconds.

```powershell
.\gift-cli.exe record --region "100,100,640,360" --duration 5 --output demo.gif
```

Control the same recording from separate commands.

```powershell
.\gift-cli.exe start --monitor 1
.\gift-cli.exe status --json
.\gift-cli.exe stop --output clip.gif --copy
```

Use `monitors` to list displays, `config` to see settings and `--help` for all commands. Recording requires an interactive Windows desktop. Without `--output`, the GIF is temporary.
