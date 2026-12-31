<div align="center">
  <img src="QA/Wait/new-0.png" width="176" alt="洛茜抱着红色手账">
  <h1>洛茜 · Rossi</h1>
  <p><strong>桌宠 2.7.0 · 截图与本地识字 · 录屏 1.3.0</strong></p>
  <p>A Windows companion for Codex and a standalone MP4 screen recorder.</p>
  <p><a href="https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest">最新版本 · Download</a> · <a href="更新指南.md">如何更新</a> · <a href="项目说明.md">桌宠</a> · <a href="Recorder/README.md">录屏</a> · <a href="重新构建.txt">开发与测试</a></p>
</div>

## 下载 Windows 11 x64 版

| 选择 | 下载 ZIP | 解压后怎么打开 |
| --- | --- | --- |
| 两款一起用 | [Rossi-Suite-Windows.zip](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest/download/Rossi-Suite-Windows.zip) | 运行 `Rossi.exe`，右键点洛茜，点设置齿轮左侧的红色录屏键 |
| 只用桌宠和截图 | [Rossi-Windows.zip](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest/download/Rossi-Windows.zip) | 运行 `Rossi.exe` |
| 只用录屏 | [Rossi-Recorder-Windows.zip](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest/download/Rossi-Recorder-Windows.zip) | 运行 `Rossi.Recorder.exe`，无需桌宠或 Codex |

## 桌面图标、开机自启和更新

**首次使用**　将 ZIP 全部解压到固定文件夹，再双击 EXE。首次运行自动创建桌面快捷方式，集成版会创建两个。删除图标后，下次启动不会再添加。

**以后更新**　右键托盘里的洛茜，选「外观 → 启动与更新」，或右键录屏托盘图标选「启动与更新」。点 **检查更新**，确认后程序会自动下载、核对 SHA-256、备份并替换本目录的旧程序。保存工作，从托盘退出已更新的程序，再双击原图标即可。两个程序在同一目录时，检查一次即可。

**开机自启动**　同一窗口可分别勾选桌宠和录屏，默认都关闭。登录后录屏只显示托盘图标，不会开始录制。取消勾选即可关闭自启。

**从桌宠 2.6.4、录屏 1.2.0 或更早版本升级**　旧版没有检查更新按钮。保存草稿和回录、停止录像，分别退出两个程序，备份 `%LOCALAPPDATA%\RossiCompanion`，手动下载上方 ZIP 并解压启动一次。同一 Windows 账户沿用原资料。[更新、备份与回滚步骤](更新指南.md)

## 录屏不要求 RTX 4060 Ti

<img src="Recorder/预览/game.png" width="300" align="right" alt="录屏主面板，开始录制下方可选择编码方式">

选全屏、窗口或区域，确认保存位置和声音来源。按 **Ctrl + Alt + R** 开始或停止，**Ctrl + Alt + P** 暂停或继续。开启游戏回录后按 **Ctrl + Alt + G** 保存最近一段。默认保存到「视频 → 洛茜录屏」。

**H.264 自动**优先用可用的硬件编码器，启动或首次提交画面失败时尝试 Windows 软件编码。没有硬件编码器或遇到驱动问题，点「开始录制」下方的编码栏，选 **H.264 · CPU 兼容**，先试 **720p、30 fps**。两套预设分别记忆。旧版选过 H.265 的用户也可在这里改回 H.264。

桌宠、截图和本地识字无需指定显卡。录屏需要 Windows 图形捕获和系统媒体组件。H.265 仍需硬件编码器。高分辨率和高帧率取决于机器性能。[录屏说明和兼容性测试](Recorder/README.md)

<br clear="right">

## 等 Codex 的时候，可以去做别的事

洛茜会在打字、思考、等待确认和任务完成时切换动作。点一下她，就能看哪些对话正在进行、哪些需要你处理。点卡片回到对应的 Codex 对话。

<table>
<tr><th>对话进度</th><th>今天</th><th>自定义番茄钟</th></tr>
<tr>
<td valign="top"><img src="QA/Buttons/chat-inbox.png" width="276" alt="未读回复与执行中的对话"></td>
<td valign="top"><img src="QA/ink-today.png" width="256" alt="今天的任务与快捷操作"></td>
<td valign="top"><img src="QA/Buttons/mist-custom.png" width="288" alt="专注、短休息和长休息设置"></td>
</tr>
</table>

- **多对话**　按屏幕高度展开，放不下时可滚动。点 ✓ 收起已读结果，点「最近」找回旧对话。
- **窗口避让**　最大化普通窗口时收起桌宠，收到新结果短暂提醒。Codex 和分屏仍可见。识别到全屏视频后暂缓提醒。浏览器的媒体状态可能误报或缺失。
- **专注与休息**　自定义 1–180 分钟，可选自动轮换、长休息和暂停恢复。
- **日常工具**　提示词、便签、日历和任务清单都在本地。没有 Codex 也可以使用这些工具。

## 截图、识字和贴图

按 **Ctrl + Alt + S** 截图，指向目标，直接按 **Ctrl + C**。红框和亮区会跟着鼠标平滑切换。看到整行只想要文件名，就向下滚一格。想要整个列表，就向上滚。按住 **Ctrl** 向上滚直达整窗，向下滚直达当前最小范围。按 **Tab** 可只选窗口。[查看选区演示](Guide/rows.webp)。

单击锁定，或拖动框选。按 **O** 在原图上选字，按 **Shift + O** 直接识别并复制。中文、英文和日文共用本机识别模型，支持规则竖排日文和缩放后贴图的原图识字。右键托盘图标进入「截图」，可以修改快捷键或使用 3 秒延时。

![洛茜截图工具栏和标注](Guide/annotation.png)

选框旁边可以调圆角。序号、无底色文字、渐宽箭头和笔画可单独设置颜色与大小。按 **V** 选中已有标注继续修改。按 **Ctrl + T** 贴到桌面，单击图片即可删除。[查看 12 秒操作演示](Guide/selection.webp)。

按 **F1** 查看快捷键。另有隐私遮挡、取色以及可手动或自动滚动的长截图。AI 翻译默认关闭，只有配置服务并在预览里确认后才会发送文字。详见[截图使用指南](截图使用指南.md)、[性能和识别效果实测](截图验收.md)及[模型许可](assets/OCR/NOTICE.txt)。

## 运行

程序使用 .NET Framework 4.8，未签名。可用发布页的 SHA256SUMS.txt 核对下载文件。集成版请保留两个 EXE 在同一目录。只更新其中一款也可以继续使用另一款。

左键查看对话，右键打开工具，Ctrl 加右键打开设置。分享屏幕前可在「设置 → Codex」关闭标题和首行预览。

洛茜通过本机 Codex 会话记录判断进度，依赖客户端的日志格式和写盘时机。直接在 Codex 内查看不一定会同步已读。审批和答复由你在 Codex 中完成。个人设置、便签等以明文保存在当前用户的本机目录，请勿存放密钥。洛茜是独立社区项目，与 OpenAI 无官方关联。

## 从源码构建

在 Windows 上的 PowerShell 7 中打开项目根目录。常规编译和核心测试使用仓库内的素材，无需下载预览视频。

```powershell
.\Build.ps1
.\build\Rossi.exe
```

单独编译录屏用 `.\Recorder\Build.ps1`。运行 `.\Recorder\Build.ps1 -WithRossi` 可在 `build\Recorder\Together` 得到配套的两个程序。详见[录屏构建与验证](Recorder/README.md)。

需要测试、离线预览或完整打包时，按需执行下面的命令。

```powershell
.\Build.ps1 -Test -WindowTests
.\Recorder\Build.ps1 -WithRossi -Test -Cases unit,cpu,cpulimits,cpureplay,cpusession,warpwindow
.\Recorder\CheckRelease.ps1 -Pair .\build\Recorder\Together
.\Restore-Media.ps1
.\Restore-Media.ps1 -CheckOnly
python -B .\tools\PackRelease.py --recorder
```

构建结果在 `build`。常规测试使用独立临时目录并在结束时清理。预览和验收媒体由 `media.json` 记录，可从相应版本完整包恢复，已有文件与清单不一致时会停止。打开 `Preview/buttons.html` 查看本地示例。打包结果写入项目同级的 `Rossi-Releases/<版本号>`。

[构建手册](重新构建.txt) · [架构评估](架构评估.md) · [素材说明](Art/素材说明.md)

## English

Download the suite or either standalone ZIP from [Releases](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases). On Windows 11 x64, extract it and run `Rossi.exe` for the pet or `Rossi.Recorder.exe` for recording. Keep both in the same folder for the toolbar shortcut. The interface is in Chinese. Click the pet for conversations, right-click for tools, or Ctrl + right-click for settings. Rossi reads local Codex session logs. Notifications depend on what the desktop client writes to disk.

First launch adds desktop shortcuts. Sign-in startup is optional for each app. Open **启动与更新** from the pet’s Appearance tab or the recorder tray menu, choose **检查更新**, confirm, then quit and reopen the updated apps. Older versions require one manual ZIP upgrade. H.264 supports Windows software encoding. Select **CPU 兼容** below the record button and try 720p at 30 fps if needed. Windows Graphics Capture and media components are required. HEVC encoding still needs hardware support.

Press Ctrl + Alt + S, point at a row and press Ctrl + C to copy it. Scroll up to select its panel or window, scroll down to return to a row, or press Tab for window selection. Click to annotate or drag to select an area. Use O to select text locally in Chinese, English or Japanese, Ctrl + T to pin an image, or G to scroll and stitch. Translation is optional and sends only the text you confirm to a service you configure.

To build locally, run `.\Build.ps1` in PowerShell 7 on Windows 11 x64. Use `.\Restore-Media.ps1` only for the offline gallery or the full distribution. Source artwork and build inputs are already included.
