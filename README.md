<div align="center">
  <img src="QA/Wait/new-0.png" width="176" alt="洛茜抱着红色手账">
  <h1>洛茜 · Rossi</h1>
  <p><strong>一只会告诉你 Codex 什么时候忙完的 Windows 桌宠</strong></p>
  <p>A Windows desktop pet for Codex with live conversation status, reply alerts and a Pomodoro timer.</p>
  <p><a href="https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest">下载 Windows 版 · Download</a> · <a href="项目说明.md">使用说明</a> · <a href="重新构建.txt">开发与测试</a></p>
</div>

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

## 运行

在 Windows 11 x64 上下载 [Rossi-Windows.zip](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest/download/Rossi-Windows.zip)，解压后双击 `Rossi.exe`。程序使用 .NET Framework 4.8，未签名。可用发布页的 SHA256SUMS.txt 核对下载文件。

左键查看对话，右键打开工具，Ctrl 加右键打开设置。分享屏幕前可在「设置 → Codex」关闭标题和首行预览。

洛茜通过本机 Codex 会话记录判断进度，依赖客户端的日志格式和写盘时机。直接在 Codex 内查看不一定会同步已读。审批和答复由你在 Codex 中完成。个人设置、便签等以明文保存在当前用户的本机目录，请勿存放密钥。洛茜是独立社区项目，与 OpenAI 无官方关联。

## 从源码构建

在 Windows 上的 PowerShell 7 中打开项目根目录。常规编译和核心测试使用仓库内的素材，无需下载预览视频。

```powershell
.\Build.ps1
.\build\Rossi.exe
```

需要测试、离线预览或完整打包时，按需执行下面的命令。

```powershell
.\Build.ps1 -Test -WindowTests
.\Restore-Media.ps1
.\Restore-Media.ps1 -CheckOnly
python -B .\tools\PackRelease.py
```

构建结果在 `build`。常规测试使用独立临时目录并在结束时清理。预览和验收媒体由 `media.json` 记录，可从相应版本完整包恢复，已有文件与清单不一致时会停止。打开 `Preview/buttons.html` 查看本地示例。打包结果写入项目同级的 `Rossi-Releases/<版本号>`。

[构建手册](重新构建.txt) · [架构评估](架构评估.md) · [素材说明](Art/素材说明.md)

## English

Download the Windows ZIP from [Releases](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases), extract it and run `Rossi.exe`. The interface is in Chinese. Click the pet for conversations, right-click for tools, or Ctrl + right-click for settings. Rossi reads local Codex session logs. Notifications depend on what the desktop client writes to disk.

To build locally, run `.\Build.ps1` in PowerShell 7 on Windows 11 x64. Use `.\Restore-Media.ps1` only for the offline gallery or the full distribution. Source artwork and build inputs are already included.
