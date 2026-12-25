# Gift

**框选屏幕，录成 GIF，直接粘贴到聊天窗口。** 全程本地录制，支持多屏、深浅色和 16 种语言。

[下载独立版](https://github.com/hiNISAL/gift/releases/download/v0.2.0/Gift-v0.2.0-win-x64-standalone.exe) · [下载带 CLI 的 ZIP](https://github.com/hiNISAL/gift/releases/download/v0.2.0/Gift-v0.2.0-win-x64-with-cli.zip) · [所有版本](https://github.com/hiNISAL/gift/releases) · [English](README.en.md)

![Gift 主窗口](.github/images/main-zh.png)

**Windows x64** · 按 `Ctrl + Alt + G` 框选区域或单击窗口，按 `Enter` 开录。再按一次快捷键停止，`Ctrl + C` 复制动图，`Ctrl + S` 另存为。

## 命令行

解压 CLI 版，在同一目录打开 PowerShell。录制指定区域 5 秒，保存为 `demo.gif`。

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
