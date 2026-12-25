# Gift

[English](README.en.md) · Windows x64

按 `Ctrl + Alt + G`，选择一块屏幕区域，再按 `Enter` 就能录制 GIF。停止后可以预览、复制文件或另存为。录制和编码都在本机完成。

![Gift 浅色主窗口](.github/images/main-zh.png)

## 下载和运行

前往 [GitHub Releases](https://github.com/hiNISAL/gift/releases/latest) 下载最新版本。Gift 面向 Windows 10 2004 及以上的 x64 系统。

| 文件名后缀 | 适用情况 |
| --- | --- |
| `win-x64-standalone.exe` | 推荐。内含运行时，下载后直接打开。 |
| `win-x64-framework-dependent.exe` | 文件更小，需要先安装 [.NET 10 桌面运行时 x64](https://dotnet.microsoft.com/download/dotnet/10.0)。 |
| `SHA256SUMS.txt` | 推荐使用 SHA-256 核对下载文件。用 PowerShell 的 `Get-FileHash` 计算后，与同名文件的校验值比较。 |
| `MD5SUMS.txt` | 供使用 MD5 的工具核对文件。PowerShell 命令为 `Get-FileHash -Algorithm MD5 文件路径`。 |

更新前，先右键单击系统托盘里的 Gift 图标，选择“退出 Gift”。直接关闭主窗口会让程序留在托盘。

## 录制

1. **选择区域**。点击主窗口或托盘菜单的“选择录制区域”，也可以按 `Ctrl + Alt + G`。桌面冻结后，拖动画框，或单击选中窗口或屏幕。开始录制后，选区固定在屏幕上，不会跟随窗口移动。
2. **调整范围**。拖动框内移动选区，拖动边缘或手柄调整大小。方向键每次移动 1 像素，按住 `Shift` 时每次移动 10 像素。右键清除选区，`Esc` 退出。
3. **开始和停止**。按 `Enter`、双击选区或点击“开始录制”。点击工具条的“停止”或再次按快捷键即可生成 GIF。垃圾桶按钮会直接丢弃本次录制。
4. **复制或保存**。按 `Ctrl + C` 或 `Enter` 复制 GIF 文件，按 `Ctrl + S` 另存为。点击“重新录制”可以重新选区，按 `Esc` 关闭预览。

复制后，支持文件粘贴的聊天应用和文件夹可以接收动图。粘贴依赖 `%TEMP%\Gift` 下的临时文件。启动时，Gift 会清理该目录中符合录制命名规则且超过一天的 GIF。需要长期保留的文件请另存到其他目录。

## 界面语言和外观

点击主窗口右上角的地球图标切换语言，旁边的图标依次切换跟随系统、浅色和深色。选择立即生效，Gift 会记住偏好。

Gift 提供 16 种语言和地区选项。默认按 Windows 显示语言选择，找不到匹配项时使用美式英语。

| 语言 | 可选版本 |
| --- | --- |
| 中文 | 简体中文、繁体中文 |
| 英语 | 美式英语、英式英语 |
| 其他 | 日语、韩语、印度尼西亚语、泰语、越南语、德语、西班牙语、法语、意大利语、巴西葡萄牙语、俄语、土耳其语 |

## 录制设置

从系统托盘退出 Gift 后，编辑 `%APPDATA%\Gift\settings.json`，再启动程序。首次切换主题、选择语言或另存为时，Gift 会创建这个文件。

| 字段 | 默认值 | 说明 |
| --- | --- | --- |
| `FrameRate` | `15` | 目标帧率，每秒 1 到 50 帧 |
| `CaptureCursor` | `true` | 是否录制鼠标指针 |
| `MaxColors` | `256` | 每帧调色板上限，范围为 2 到 256，包含可能使用的透明色 |
| `Theme` | `System` | 可选 `System`、`Light`、`Dark` |
| `Language` | `System` | 也可填[语言文件](src/Gift/Languages)的文件名，不带扩展名，如 `zh-Hant` 或 `en-GB` |
| `LastSaveFolder` | `null` | 上次另存为的目录 |
