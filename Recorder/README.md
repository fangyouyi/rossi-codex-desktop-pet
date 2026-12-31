# 洛茜录屏 1.3.0

在 Windows 11 x64 上录制屏幕、窗口或选定区域，保存为 MP4。可独立运行，也可从洛茜桌宠启动。**不要求 RTX 4060 Ti 或特定品牌的显卡**。录制需要可用的 Windows Graphics Capture（Windows 图形捕获）和系统媒体组件。

## 下载和更新

在 [GitHub 最新发行版](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest) 的 **Assets** 下选择所需的 ZIP。第一次使用请完整解压，再双击对应程序。

| 想使用的功能 | 下载文件 | 启动方式 |
| --- | --- | --- |
| 只录屏 | [Rossi-Recorder-Windows.zip](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest/download/Rossi-Recorder-Windows.zip) | 双击 `Rossi.Recorder.exe` |
| 桌宠和录屏 | [Rossi-Suite-Windows.zip](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest/download/Rossi-Suite-Windows.zip) | 双击 `Rossi.exe`，右键点洛茜，在提示词窗口点设置齿轮左边的红色录屏键 |
| 只用桌宠和截图 | [Rossi-Windows.zip](https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/latest/download/Rossi-Windows.zip) | 双击 `Rossi.exe` |

**图标与开机自启**　首次运行自动创建桌面图标。点面板齿轮或右键托盘图标，进入「启动与更新」，可重新添加图标或勾选「开机自启动」。默认不自启，开启后登录时只进托盘，不会录制。

**从 1.3.0 起更新**　结束录像或回录后，在「启动与更新」里点「检查更新」并确认。程序自动下载、校验、备份和原地替换。退出并重新启动后生效。同一目录的桌宠可以一起更新。

**从旧版升级或手动安装**

1. 保存需要的回录片段，停止录制并等到保存完成。从托盘右键菜单选「退出录屏」。同时更新桌宠时，先保存草稿和贴图，再从托盘退出桌宠。两款程序需要分别退出。
2. 保留旧程序，并备份 `%LOCALAPPDATA%\RossiCompanion`。录屏设置在这里的 `recorder.json`，录像默认保存在「视频」下的「洛茜录屏」文件夹。自定义保存位置可在录屏首页查看。
3. 核对发行页 `SHA256SUMS.txt` 中对应 ZIP 的校验值，将新版解压到新文件夹。用新版程序启动，确认快捷方式指向新版。使用同一 Windows 账户时会沿用原有设置，窗口和区域需要重新选择。
4. 右键点程序文件，打开「属性 → 详细信息」核对文件版本。试录十秒并播放，确认画面、声音和目录。需要回退时先退出新版，再运行保留的旧版。使用安装脚本的桌宠用户请参阅[更新指南](https://github.com/fangyouyi/rossi-codex-desktop-pet/blob/main/更新指南.md)。

桌宠 2.7.0 内置录屏入口。只要 `Rossi.Recorder.exe` 和 `Rossi.exe` 位于同一文件夹，重新启动桌宠就会显示录屏键。按钮和直接双击共用同一个录屏实例。下载包内的「使用指南.html」附带操作图示，请保留旁边的「预览」文件夹。

## 没有独立显卡，怎样录屏？

先选「游戏流畅」或「高清视频」，再点「开始录制」下方的 **MP4 · H.264 自动** 编码栏。两套预设分别记忆选择，升级前选过 H.265 的用户可以在这里改回 H.264。

| 编码选项 | 适用场景 |
| --- | --- |
| H.264 · 自动（硬件优先） | 默认选择。优先使用可用的显卡编码器，硬件编码启动失败时尝试 Windows 自带的 H.264 软件编码器。 |
| H.264 · CPU 兼容 | 无硬件编码器或遇到驱动问题时手动选择。建议先用 **720p、30 fps**，回放流畅后再提高规格。 |
| H.265 · 需硬件编码和 HEVC 播放 | 需要显卡支持 H.265 硬件编码，播放器也需能解码 HEVC。无法启动时手动改选 H.264。 |

CPU 兼容模式仍需系统能捕获画面。若录制中途发生错误，请检查已保存的片段，再切换模式重新录制。回录开启期间会持续采集和编码，结束前请先保存需要的片段。

## 从源码构建

在 Windows 11 x64 上用 PowerShell 7 打开仓库根目录。编译使用 .NET Framework 4.8 系列编译器、WPF 和 WinMetadata。录屏与桌宠共用部分界面源文件，请保留根目录下的 src 和 Recorder。无需 FFmpeg。

~~~powershell
.\Recorder\Build.ps1
.\build\Recorder\Rossi.Recorder.exe
~~~

要构建集成版并检查两个程序的启动入口，可运行以下命令。生成文件位于 `build\Recorder\Together`。需要一起运行桌宠回归测试时，在第一条命令后加 `-HostChecks`。

~~~powershell
.\Recorder\Build.ps1 -WithRossi
.\Recorder\CheckRelease.ps1 -Pair '.\build\Recorder\Together'
~~~

CheckRelease.ps1 核对两个程序的 SHA-256，并在临时目录测试桌宠工具栏和同目录启动路径。测试替身接收启动请求，再单独载入实际的录屏程序检查面板。测试期间不会启动录制。

## 录制链路

- CaptureSource.cs 用 Windows Graphics Capture 获取显示器或指定 HWND 的纹理。录制区域只用同一显示器的选区。窗口缩放时校验实际纹理尺寸，等比放入开录时的输出画布。窗口最小化自动暂停，关闭则收尾。
- 硬件路径通过 D3D11 裁剪、缩放并转换为 SDR BT.709 NV12，再提交给 Media Foundation 硬件编码器。实际驱动可以忽略可选的[质量与速度提示](https://learn.microsoft.com/en-us/windows/win32/codecapi/avenccommonqualityvsspeed-property)。CPU 路径由 SoftwareScaler.cs 读取捕获纹理，执行缩放和格式转换，再交给系统 H.264 软件编码器。
- RecorderSession.cs 用单调时钟驱动有限队列。只在当前帧还有余量时等待合成器。严重过载时保留真实时间轴，避免积累排队延迟。可选的保持亮屏请求只属于采集线程，在每次暂停和停止时释放。其行为遵循 [Windows 的线程执行状态规则](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-setthreadexecutionstate)。
- 系统声或应用进程树音频与可选麦克风在本地混合成 48 kHz 双声道 AAC。仅应用模式不会切换到全局录音，进程树可能包含其他浏览器标签页。见[微软应用音频回环示例](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/)。
- Movie.cs 实现混合 MP4，录制中按片段落盘，完成时追加常规索引与 64 位偏移。收尾时只读取小型样本表，避免复制整个视频。异常退出有机会保留已写完的片段。该思路与 [OBS 的混合 MP4](https://obsproject.com/kb/hybrid-mp4) 类似。FAT32 的单文件上限见[微软文件系统对比](https://learn.microsoft.com/en-us/windows/win32/fileio/filesystem-functionality-comparison)，录屏会给索引和待输出帧预留空间。
- ReplayBuffer.cs 按关键帧和时间戳回收压缩页面。循环缓存最多 64 MiB，导出时只允许一个额外快照。页面读完即可释放，极慢磁盘下两代压缩页面合计最多 128 MiB。指标不包含程序、显卡、编码器和 MP4 工作缓冲区。
- App.cs 管理单实例，DesktopRecorder.cs 管理托盘和快捷键，Panel.cs 等复用洛茜的玻璃材质与主题。全局键通过 RegisterHotKey 注册，无键盘钩子。配置存放在 %LocalAppData%\RossiCompanion\recorder.json，窗口标题、句柄和选区不会写入配置。第一次录制默认保存在「视频」下面的「洛茜录屏」目录。

## 测试与打包

在可交互的 Windows 桌面会话中运行。下列命令可分别检查 CPU 编码、回录和实际窗口录制，以及主程序和界面操作。测试输出位于控制台打印的 Check 子目录内。

~~~powershell
.\Recorder\Build.ps1 -Test -Cases unit,cpu,cpulimits,cpureplay,cpusession,warpwindow
.\Recorder\Build.ps1 -OnlyTests -Cases host,ui
~~~

以下是按需运行的专项用例。H.265、4K 和高帧率测试对编码器和性能有额外要求。请依次运行高负载测试。

~~~powershell
$test = '.\build\Recorder\RecorderTests.exe'
& $test gpu hevcgpu audio device appaudio signal movie hevc large quality crops limits limits265 replay replay265 replaymute replayslow
& $test monitorinit window livehost liveclips session doublepause closed resize minimized recycle instant discard lowspace lowreplay game fast uhd uhdplay uhd60 timed
& $test glass keys
& $test cost costuhd costvideo cost120
& $test sample
& $test gameplay
& $test soak
& $test hour
~~~

- device 只查询系统输出格式。appaudio 与 signal 只捕获测试进程自身。signal 会向本进程播放流写入极低幅度的校验信号，不更改系统音量。monitorinit 只配置显示器对象，未启动显示器捕获。window 等动态测试只录制专用图案窗口。
- glass 在屏幕外验证明暗两种玻璃面板并导出预览。keys 临时使用 Ctrl + Alt + Shift + F11 核验冲突与释放。sample 录制 10 秒自绘运动场景并从解码画面读取逐帧标记。uhdplay 使用 60 Hz 的 4K 测试源，uhd60 使用 30 Hz 画面测试 60 帧输出。
- gameplay 为十分钟 1080p60，循环绘制列车场景，加入合成校准音。除了编码时刻，还会用 Windows 解码器检查逐帧编号，统计相邻重复、间隔和最长连续重复长度。运行前需预留 4 GiB 空间。
- soak 为半小时 1080p，hour 为一小时 4K HEVC。这两项的图案刷新频率刻意低于输出帧率，验证长录和音轨连续性。large 用稀疏文件验证跨 4 GiB 的偏移与寻址。测试文件均保存在运行时打印的 Check 子目录下。

打包需要 Python 3 和完整预览媒体。发行包使用 Recorder/预览 里的六张图片。界面变更时，可用 glass 和 landscape 生成示例，检查后再更新该目录。

~~~powershell
.\Recorder\Build.ps1 -WithRossi -Test -Cases glass,landscape
.\Recorder\CheckRelease.ps1 -Pair .\build\Recorder\Together
.\Restore-Media.ps1
python -B .\tools\PackRelease.py --recorder
~~~

## 兼容性验证

1.3.0 在 Windows 11 x64 上通过 WARP 软件图形设备验证无硬件视频管理器时的 H.264 自动回退。测试包含合成窗口捕获、720p 片段逐帧解码、色彩与裁剪、暂停恢复和带音频的回录导出。同一台电脑还验证了 RTX 4060 Ti 的 H.264 与 H.265 硬件编码。尚未在 Intel 或 AMD 实机逐一验证。

## 运行边界

仅提供 SDR 8 位输出。原画长边限制在 4096 像素，NV12 需要偶数像素。高帧率是否能实时完成取决于硬件、驱动、片源和剩余资源。系统和应用的受保护内容、独占全屏游戏、HDR 及不同显卡组合需单独验证。回录默认关闭，未保存内容在结束时清空。录屏程序退出不会关闭桌宠，退出桌宠也不会强制终止录屏。
