# Gift

**免安装，框选屏幕就能录成 GIF，直接粘贴到聊天窗口。** Windows 独立版双击即可运行，macOS 通用版解压即可使用。全程本地录制，支持多屏、深浅色和 16 种语言。

[English](README.en.md) · [所有版本](https://github.com/hiNISAL/gift/releases) · [v0.3.0 校验值](https://github.com/hiNISAL/gift/releases/download/v0.3.0/SHA256SUMS.txt)

| 平台 | 下载 v0.3.0 |
| --- | --- |
| Windows x64 | [独立版 EXE](https://github.com/hiNISAL/gift/releases/download/v0.3.0/Gift-v0.3.0-win-x64-standalone.exe) · [独立版 + CLI](https://github.com/hiNISAL/gift/releases/download/v0.3.0/Gift-v0.3.0-win-x64-with-cli.zip) |
| macOS 13 及以上，支持 Apple Silicon 和 Intel | [通用版 App + CLI](https://github.com/hiNISAL/gift/releases/download/v0.3.0/Gift-v0.3.0-macos-universal.zip) |

![Gift 主窗口（Windows）](.github/images/main-zh.png)

## 开始录制

- **Windows** 直接打开独立版。升级前请从系统托盘退出旧版 Gift。
- **macOS** 解压后直接打开 `Gift.app`，也可以把它拖入“应用程序”。本版使用临时签名，未经 Apple 公证，系统可能阻止首次打开。录制前，请在“系统设置 → 隐私与安全性”中允许 Gift 录制屏幕。如果系统提示重新打开应用，请按提示操作。

| 操作 | Windows | macOS |
| --- | --- | --- |
| 选择范围或停止录制 | `Ctrl + Alt + G` | `Control + Option + G` |
| 确认选区并开始录制 | `Enter` | `Return` |
| 取消选择 | `Esc` | `Esc` |
| 复制 GIF | `Ctrl + C` | `Command + C` |
| 另存为 | `Ctrl + S` | `Command + S` |

按录制快捷键后，单击高亮的窗口，或在一台显示器内拖动框选区域。调整好选框后，点击“开始录制”。再按一次录制快捷键即可停止并预览 GIF。

**自定义快捷键** 在主窗口点击快捷键旁的铅笔，再按新组合。设置立即生效，重启后仍然有效。按 `Esc` 取消修改，点击回转箭头恢复默认值。如果系统拒绝注册新组合，原来的快捷键仍然有效。

## macOS 命令行

通用版 ZIP 自带 `gift-cli`。在解压后的目录打开终端，先查看显示器编号，再录制指定区域或整块屏幕。终端可能需要单独的屏幕录制权限。

```sh
./gift-cli monitors --json
./gift-cli record --region "100,100,640,360" --duration 5 --output demo.gif
./gift-cli record --monitor 1 --duration 3 --fps 15 --cursor off --output screen.gif --copy
```

`--region` 依次指定左上角的横坐标、纵坐标、宽度和高度。坐标以主屏幕左上角为原点，单位为屏幕点。选区必须位于同一台显示器内。每个点输出一个 GIF 像素。

macOS 支持定时录制，暂不支持用 `start`、`status` 和 `stop` 分步控制录制。用 `./gift-cli --help` 查看全部选项。省略 `--output` 时，GIF 保存在临时目录。指定的文件已存在时，命令会报错并保留原文件。

## Windows 命令行

解压带 CLI 的 ZIP，将 `Gift.exe` 和 `gift-cli.exe` 放在同一目录。在该目录打开 PowerShell，录制指定区域 5 秒。

```powershell
.\gift-cli.exe record --region "100,100,640,360" --duration 5 --output demo.gif
```

也可以分步控制正在运行的 Gift。

```powershell
.\gift-cli.exe start --monitor 1
.\gift-cli.exe status --json
.\gift-cli.exe stop --output clip.gif --copy
```

用 `monitors` 查看屏幕编号，`config` 查看设置，`--help` 查看所有命令。录制需要已登录的 Windows 桌面。未指定输出路径时，GIF 保存在临时目录。

## 从源码构建 macOS 版

在 macOS 13 或更高版本上，安装带 Swift 6 的 Xcode 或 Command Line Tools。在项目根目录运行 `./script/build_and_run.sh`，脚本会在 `artifacts/macos/` 生成 `Gift.app` 和 `gift-cli`，然后打开应用。

- `./script/build_and_run.sh --package` 构建通用版 ZIP，保存在 `artifacts/release/`。
- `./script/test_macos.sh` 测试编码、选区、快捷键和界面，无需录屏权限。
- 在 macOS 14.4 或更高版本上，`GIFT_TEST_WINDOW=1 ./script/test_macos.sh` 还会录制两秒钟的测试窗口，检查动图是否持续更新。
