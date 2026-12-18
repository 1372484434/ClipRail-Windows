# ClipRail Windows 版选型

**选择 Pegline 作为首版基础。** 用户在提交问题时，可能先截到报错，再补拍入口和操作步骤。用户需要按讲解顺序点选卡片，把三张独立原图导出成一组编号文件，同时保留日常的单击复制和拖放。Pegline 已有卡片标识、可选的剪贴板收集、截图标注和悬停预览测试，新增工作可以集中在选图和导出上。

本次只比较四份固定提交中的 Windows 源码、构建脚本和项目说明。下方链接可定位到对应版本。两个 PR 编号均来自 Tendedero 主仓库，列入候选不代表已合并。未对四个版本进行同机实测，启动速度、常驻内存和兼容性不参与排名。

## 四个方案的取舍

| 候选版本 | 能直接利用的能力 | 对首版的影响 |
| --- | --- | --- |
| [Pegline · c26706b](https://github.com/2829632740/Pegline/tree/c26706b3855d61bcabbbdf416adcb8b5c20475ec) | C# 和 WPF，使用 .NET Framework 4.8 的编译器。[构建脚本](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/build.ps1#L1-L26)直接引用框架组件。[标注工具](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/src/ImageEditor.cs#L78-L104)包括箭头、矩形、文字和马赛克。 | 能沿用现有 WPF 界面和[预览窗口测试](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/tests/PreviewTests.cs#L103-L149)。原有[复制操作](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/src/Line.cs#L254-L277)处理单张卡片，需另外维护选择顺序。 |
| [Clothesline · 6e58ae8](https://github.com/quaner1234-cmd/clothesline/tree/6e58ae82ad323ea37fc15d006740c64a311aa4a5) | 同为 WPF，目标为 [.NET 10](https://github.com/quaner1234-cmd/clothesline/blob/6e58ae82ad323ea37fc15d006740c64a311aa4a5/Clothesline.csproj#L1-L14)。收集文件和剪贴板图片，[比较相邻缩略图的哈希](https://github.com/quaner1234-cmd/clothesline/blob/6e58ae82ad323ea37fc15d006740c64a311aa4a5/LineWindow.xaml.cs#L243-L291)减少重复卡片。 | [项目说明](https://github.com/quaner1234-cmd/clothesline/blob/6e58ae82ad323ea37fc15d006740c64a311aa4a5/README.zh-CN.md#L29-L41)注明只在主屏展示、界面为英文。要覆盖副屏截图和中文交互还需扩展。可借鉴[全屏时抑制自动弹出](https://github.com/quaner1234-cmd/clothesline/blob/6e58ae82ad323ea37fc15d006740c64a311aa4a5/LineWindow.xaml.cs#L384-L399)的处理。 |
| [Rust · PR #41](https://github.com/alejandrobujan/tendedero/pull/41) · [f41a796](https://github.com/The-Coaxys/tendedero/tree/f41a796aba724f97d4f9c8e8b2d51b31678f8517/windows) | Rust 和 Win32。[后台线程用 WIC 解码](https://github.com/The-Coaxys/tendedero/blob/f41a796aba724f97d4f9c8e8b2d51b31678f8517/windows/src/thumb.rs#L17-L54)，缩略图长边限制为 480 像素。[复制](https://github.com/The-Coaxys/tendedero/blob/f41a796aba724f97d4f9c8e8b2d51b31678f8517/windows/src/shell.rs#L105-L141)支持位图和文件列表。 | [截图入口依赖文件落盘](https://github.com/The-Coaxys/tendedero/blob/f41a796aba724f97d4f9c8e8b2d51b31678f8517/windows/README.md#L47-L60)。当系统截图工具关闭自动保存时，只进剪贴板的截图不会上绳。需要增补剪贴板收集和应用内标注。 |
| [C++ · PR #107](https://github.com/alejandrobujan/tendedero/pull/107) · [f5e84f9](https://github.com/Chamidu0423/tendedero/tree/f5e84f954c58684285be4aede9fe80ec6c4ccca4/windows) | [C++17、Win32 和 GDI+](https://github.com/Chamidu0423/tendedero/blob/f5e84f954c58684285be4aede9fe80ec6c4ccca4/windows/build.sh#L5-L12)，可监听[多个目录](https://github.com/Chamidu0423/tendedero/blob/f5e84f954c58684285be4aede9fe80ec6c4ccca4/windows/src/Watchers.cpp#L212-L233)和剪贴板。 | [注册剪贴板监听](https://github.com/Chamidu0423/tendedero/blob/f5e84f954c58684285be4aede9fe80ec6c4ccca4/windows/src/main.cpp#L155-L172)和[写入 PNG](https://github.com/Chamidu0423/tendedero/blob/f5e84f954c58684285be4aede9fe80ec6c4ccca4/windows/src/Watchers.cpp#L300-L352)这条路径未见收集开关判断。需核验拒绝接管后是否仍有文件写入。[作者也注明](https://github.com/Chamidu0423/tendedero/blob/f5e84f954c58684285be4aede9fe80ec6c4ccca4/windows/README-WINDOWS.md#L35-L47)该版本未在真实 Windows 硬件上验证。 |

## 采用 Pegline 后要解决的问题

1. **选择顺序不能依赖卡片位置。** [每张卡片有独立 ID](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/src/Line.cs#L14-L39)，但[卡片满时会移除最早的一张](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/src/Line.cs#L113-L129)。按点击顺序记录 ID，导出前核对对应文件。新图到来、取消选择或原图失效时，不能悄悄换成另一张。
2. **收集与分享分开。** 原有[剪贴板事件判断](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/src/Watchers.cs#L235-L261)区分持续收集与用户主动截图后的短时监听。[图像过滤](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/src/Watchers.cs#L316-L333)会排除同时含网页、文字或文件列表的内容。测试时关闭持续收集，等主动截图的监听窗口结束，再复制普通图片，检查是否有新增文件。另行验证主动截图和已有卡片导出仍可用。
3. **文件名表达顺序，原件保持不变。** [步骤包导出](../src/StepExport.cs)逐字节复制，保留扩展名，遇到重名目录另取名称。[测试](../tests/StepExportTests.cs)覆盖同名原图、并发导出和中途失败。编号会替换原文件名，原图中可见的内容和嵌入的元数据仍会保留。

实机验收时，可在缩放比例不同的两块屏幕上按第三、第一、第二张的顺序选图，再截第四张。按文件名排序核对导出结果，同时检查单击复制、拖放和悬停预览是否仍然可用。更多场景见[需求调研](industry-research.zh-CN.md)。

## 来源与署名

采用的 Pegline 快照保留了 [Tendedero 和 Pegline 的版权声明](https://github.com/2829632740/Pegline/blob/c26706b3855d61bcabbbdf416adcb8b5c20475ec/LICENSE#L1-L28)。本项目保留相应[许可文本](../LICENSE)，使用 ClipRail 名称和独立图标。[Tendedero 对名称与图标的说明](https://github.com/The-Coaxys/tendedero/blob/f41a796aba724f97d4f9c8e8b2d51b31678f8517/LICENSE#L25-L34)可在候选提交中核对。
