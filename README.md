# ClipRail for Windows

[![Windows](https://github.com/1372484434/ClipRail-Windows/actions/workflows/windows.yml/badge.svg)](https://github.com/1372484434/ClipRail-Windows/actions/workflows/windows.yml)

把截图和便签挂在屏幕上方，按讲解顺序整理成一组可以直接发送的图片。

[下载 Windows 开发版](https://github.com/1372484434/ClipRail-Windows/releases) · [macOS 版](https://github.com/1372484434/ClipRail) · [项目选型](docs/selection.zh-CN.md) · [同类工具与用户反馈](docs/industry-research.zh-CN.md)

## 0.2.0 新功能

- **新建便签**。按 Ctrl + Alt + T 展开顶部栏，点右侧 **＋** 或按 Ctrl + Alt + Shift + N。输入后按 Ctrl + Enter 保存，还可选纸张颜色。单击便签复制全文。单独一条 HTTP 或 HTTPS 网址可以双击打开。
- **挂载原文件**。把本机文件拖到右侧回形针，或在托盘菜单选「挂载原文件」。支持 TXT、Markdown、图片、PDF 和普通 DOCX、XLSX、PPTX。卡片显示关联标记。打开卡片可用原应用继续工作，取下只会解除关联。文件移动或改名后可能要重新挂载。
- **关联记事本文件**。先在记事本将原文保存为本地 TXT。用托盘菜单「关联记事本文件」选中它，或选择已有的 .md / .markdown 文件。右键卡片编辑，按 Ctrl + S 保存到原路径，卡片会刷新。编辑会写入原文件。没有保存的记事本标签页不会被读取。建议使用不超过 4 MiB 的 UTF-8 文本或带 BOM 的 Unicode 文本。
- **搜索和收集**。Ctrl + Alt + F 按文字、链接和文件名搜索当前卡片，按回车复制。托盘的「自动保存复制的文字和链接」需单独开启，会把复制的内容保存为本地文件，可能包含敏感信息。未开启时，仍可用 Ctrl + Alt + N 手动挂上复制的文字。

## 先试一次「按步骤分享」

假设你先截到了报错，又回头截了入口和操作过程。你可以这样把问题讲清楚。

1. 在 Windows 上解压发行包，双击 **ClipRail.exe**。右键打开通知区域的 ClipRail 菜单，选择 **按步骤分享**。首次询问是否保存剪贴板图片时，选「否」也能用这个功能。
2. 点 **添加图片**，依次点选「入口」「操作」「报错」。图片左上角会出现编号。点错了再点一次，后面的编号自动补齐。也可以从某张截图的右键菜单开始，这张图会排在第一步。
3. 点 **导出 3 张**，选一个位置。ClipRail 会创建独立的文件夹，按顺序放入 `01.png`、`02.png`、`03.png`。点 **打开文件夹** 查看结果，或点 **复制文件**，粘贴到支持多文件的应用。

每组最多 99 张。支持 PNG、JPEG、BMP、GIF 和 TIFF，保留各自格式。导出逐字节复制，原文件和原名不变。副本使用编号，**画面里的信息及文件内嵌的元数据仍然存在**。如果检测到某张图的修改时间与预览时不同，程序会中止这组导出，请重新添加该图并确认顺序。发送前请自己检查。接收方按文件名排序即可还原步骤，部分聊天软件可能重排图片或不接受文件列表。

## 日常操作

| 想做什么 | 操作 |
| --- | --- |
| 展开或收起 | 鼠标停在屏幕顶边，或按 Ctrl + Alt + T |
| 截图并标注 | 按 Ctrl + Alt + S 后框选区域，可加箭头、矩形、文字和马赛克 |
| 把文字挂成便签 | 先复制一段文字，再按 Ctrl + Alt + N |
| 复用截图 | 悬停看大图，单击复制，拖出复制文件，右键打开更多操作 |
| 暂停自动收集 | 右键托盘图标，勾选「暂停自动收集」。恢复时取消勾选 |
| 退出 | 右键托盘图标，选择「退出 ClipRail」 |

截图和便签快捷键可在托盘菜单调整。若快捷键被其他程序占用，直接用菜单操作。界面跟随系统语言，支持中文、英文和西班牙文。

## 哪些数据会保存在电脑上

- 默认留意系统截图目录的新图片。剪贴板图片自动保存默认关闭，开启后也可能保存从其他软件复制的纯图片。暂停自动收集会停止这两个来源，不影响手动操作，也不会清除已经收集的内容。
- 主动使用内置截图命令时，会等待至多 60 秒以读取下一张纯剪贴板图片。取消 Windows 截图后，在此期间复制的图片也可能进入标注窗口。可用「暂停自动收集」取消已有的等待。
- ClipRail 自存的图片和便签位于 %LOCALAPPDATA%\ClipRail\Screenshots 与 %LOCALAPPDATA%\ClipRail\Notes。已关联文件路径使用当前 Windows 用户的 DPAPI 保护，便签正文仍是可读的文本文件。设置和卡片记录位于 %APPDATA%\ClipRail。请将这些目录留给应用使用。程序按专用目录、文件名和类型判断哪些文件由它管理。
- 点叉或「取下」只移除卡片。系统目录原图标注时另存副本。清理自存截图会先请求确认，便签和其他目录的原图不在清理范围内。自存文件和导出文件没有定时清理功能。
- 程序没有内置上传或遥测。导出到同步盘时，所在目录仍受你的同步设置影响。网络路径和部分 OneDrive 占位文件会被跳过，建议选普通本地文件。

## 运行和构建

面向 Windows 10 / 11，使用 .NET Framework 4.8 和 WPF。便携开发版，无需安装，无需管理员权限。程序尚未进行代码签名，Windows 可能提示未知发布者。可在 PowerShell 中用 `Get-FileHash .\ClipRail-Windows-0.2.0.zip -Algorithm SHA256` 对照发布页的 SHA256SUMS.txt。请保留系统安全防护。

在 Windows PowerShell 的仓库根目录执行以下命令。使用系统 .NET Framework 的 C# 编译器，无需另装 NuGet 包。

```powershell
.\build.ps1
.\test.ps1
.\package.ps1
```

打包脚本会重新编译、运行测试，成功后在 dist 目录生成压缩包和校验文件。自动测试覆盖便签、原件关联和恢复、图像预览、选图窗口、暂停与恢复、原图保护和文件导出。GitHub 托管的 Windows 环境还会解压并启动发行包检查首次运行。快捷键冲突、真实多屏缩放、拖放到不同软件和中文输入法仍需实机验证。此版未实现 macOS 版的本地 OCR 搜索。

## 来源与许可

由 MotionXian 基于 [Pegline](https://github.com/2829632740/Pegline/tree/c26706b3855d61bcabbbdf416adcb8b5c20475ec) 独立开发。感谢 liuqitao 的 Windows 实现与 Alejandro Buján 的 [Tendedero](https://github.com/alejandrobujan/tendedero)。保留上游 [MIT 许可和版权声明](LICENSE)。ClipRail 使用自己的名称和图标，与两款上游软件的官方发行相互独立。
