<div align="center">

# 🌀 桌面转盘 · DesktopTurntable

**长按桌面文件夹 0.5 秒，把文件夹变成围绕图标展开的环形转盘；长按桌面空白处进入“转盘空间”；灰幕背景支持多种动态特效与插件扩展**

[![Windows 11](https://img.shields.io/badge/Windows-11-0078D4?logo=windows11&logoColor=white)](#)
[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?logo=dotnet&logoColor=white)](#)
[![C# 5.0](https://img.shields.io/badge/C%23-5.0-239120?logo=csharp&logoColor=white)](#)
[![EXE 392 KB](https://img.shields.io/badge/EXE-392%20KB-22c55e)](#)
[![License MIT](https://img.shields.io/badge/License-MIT-yellow)](LICENSE)

![桌面转盘动图：长按文件夹图标展开转盘，按住拖向子文件夹时金色高亮](docs/gifs/wheel-hero.gif)

</div>

> 一个常驻系统托盘的 Windows 11 桌面小工具。
> 在桌面**文件夹图标**（或指向文件夹的**快捷方式**）上按住鼠标左键 **0.5 秒**，全屏灰幕淡入，文件夹内容围绕该图标向外展开成 1–3 层环形转盘；**按住拖到某个项目上松开**即可启动，在空白处 / 原地松开，或按 Esc / 点右键即退出。
> 转盘展开期间，把鼠标停在任意**子文件夹 / 文件夹快捷方式**上 0.5 秒，就会在鼠标所在位置展开下一层；在空白处停 1 秒则退回上一层，层数不限。
> 在桌面**空白处**长按 0.5 秒则进入**转盘空间**：第一层是最多 6 个常用文件夹/应用/网址（网址松开即用默认浏览器或你指定的浏览器打开），可继续展开文件夹；第二层是当前已打开的应用窗口，拖上去松开即可切换；鼠标停在某个窗口上 0.5 秒会按软件展开**转盘拓展**的第二层（随程序发布的 Chrome / Edge 标签页与收藏夹、资源管理器文件夹窗口、QQ 音乐插件，其它软件可用 DLL 插件定制，见 [docs/expansions.md](docs/expansions.md)）。灰幕背景、转盘空间、开机自启动、快捷方式小箭头与插件管理全部集中在托盘右键「打开控制面板…」里，背景与拓展都支持 DLL 插件扩展。

## 🤖 AI Agent 一句话安装

把下面这一整句复制给 **Codex、DeepSeek Harness、WorkBuddy** 等能执行终端命令的 AI Agent，它会自动从 GitHub 下载并装配「桌面转盘」：

```text
请帮我在 Windows 上下载并装配 GitHub 仓库 https://github.com/MoXiaobai1412/DesktopTurntable 的「桌面转盘 DesktopTurntable」：先用 git clone 获取仓库，若没有 git 就下载并解压 https://github.com/MoXiaobai1412/DesktopTurntable/archive/refs/heads/main.zip；然后在仓库根目录运行 powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1，把预编译主程序和随附拓展 DLL 安装到当前用户目录、创建桌面快捷方式并启动程序；最后确认托盘图标已出现，并告诉我安装目录和运行状态。
```

**自动下载与装配流程**（由仓库根目录的 [install.ps1](install.ps1) 完成，也可照着手动执行）：

1. **下载仓库**：执行 `git clone https://github.com/MoXiaobai1412/DesktopTurntable.git`；没有 Git 时下载并解压 [main 分支 ZIP](https://github.com/MoXiaobai1412/DesktopTurntable/archive/refs/heads/main.zip)。进入仓库目录后，`dist\` 里已包含可直接运行的 `DesktopTurntable.exe` 和 4 个随附拓展 DLL，**不需要安装 .NET SDK，也不需要自己编译**。
2. **装配主程序**：把 `dist\DesktopTurntable.exe` 复制到 `%LOCALAPPDATA%\Programs\DesktopTurntable\DesktopTurntable.exe`；如果覆盖正在运行的旧版本，脚本只结束目标目录中的旧进程。
3. **装配随附拓展**：把 `dist\*.dll` 复制到 `%LOCALAPPDATA%\DesktopTurntable\expansions\`，程序启动后会自动加载。内容相同的文件跳过；同名旧文件先备份为 `*.backup-时间戳` 再更新。
4. **创建快捷方式并启动**：在桌面创建 `DesktopTurntable.lnk`，目标指向刚安装的 exe，然后启动程序。见到右下角托盘图标后，右键它即可「打开控制面板…」；首次启动会自动注册右键菜单。
5. **验证结果**：脚本最后打印安装目录、exe 是否更新、复制/跳过/备份的插件数量、快捷方式路径以及启动的进程 PID；也可以用 `Get-Process DesktopTurntable` 确认程序正在运行。

> 适用于 Windows 11，只依赖系统自带的 .NET Framework 4.8 和 Windows PowerShell 5.1。安装到当前用户目录，**无需管理员权限 / UAC**，不会开启开机自启动，也不会改动已有的 `space.txt`、控制面板设置、自定义图标或其它插件文件。脚本可重复运行；再次运行只会升级有变化的主程序或 DLL。

## ✨ 特性

- **长按触发，圆心跟随**：0.5 秒长按判定，转盘圆心就是当前文件夹图标在桌面上的位置，而不是屏幕中心。
- **多层深入（不限层数）**：第 1 层里把鼠标停在子文件夹或指向文件夹的快捷方式上 0.5 秒 → 以当前鼠标位置为圆心展开该文件夹，上一层自动隐入灰幕之下；在空白处停 1 秒退回上一层；每层都能独立翻页。
- **位置自适应**：圆心在屏幕中心时每页最多 **48** 个槽位（8 + 16 + 24）；贴边约剩一半（约 27），角落约剩 1/4（约 16），自动裁掉会出屏或压住标题/提示的槽位。
- **单层最多 3 层环，滚轮翻页**：本页 ≤ 8 项 1 环、≤ 24 项 2 环、超过则 3 环；放不下的项目用**鼠标滚轮 / PageUp / PageDown** 翻页。
- **图标 + 名称**：每个图标下方显示名称（自动去掉 `.lnk`、`.url`、`.docx` 等扩展名，过长自动省略），悬停项带约 0.17 秒的丝滑渐变（圆框与图标平滑放大、描边与名称渐变为金色），底部显示完整名称。
- **.url 快捷方式图标**：自动读取 `.url` 里的 `IconFile` / `IconIndex` 并显示对应程序图标，取不到时回退系统图标。
- **桌面对象自定义图标（SVG）**：右键桌面文件夹、`.lnk` 快捷方式或 `.url` 网页快捷方式 →「更改图标」，在重新设计的现代编辑器中粘贴 SVG 代码或选择 `.svg` 文件，右侧大图实时预览；保存后**该桌面对象的实际图标和转盘里的图标会一起替换**，随时可「恢复默认图标」。`.lnk` 的目标不会被改动，`.url` 可逐字节还原。窗口会在任务栏显示独立按钮，并支持 `Ctrl+S` 保存。
- **常用项自定义名称与图标**：转盘空间内环的每个常用项（文件夹、应用、网址）点「编辑」即可改成自己的显示名称（最多 32 个字符），或上传 SVG 图标、直接从「图标库」挑选已有图标；第一层立即使用新名称与新图标，未绑定时仍显示原来的默认图标，保存失败或图标文件丢失也会自动回退默认图标，移除常用项时自动清理其自定义配置。
- **自定义图标仓库 → 绑定到任意文件**：控制面板「自定义图标」页以卡片网格展示所有已上传的 SVG 图标仓库（带名称、使用次数）以及桌面文件夹 / 快捷方式正在使用的自定义图标。**两类卡片都有始终可见的「绑定」「删除」按钮**：点「绑定」会打开「将图标绑定到文件」窗口，选择任意文件夹、`.lnk` / `.url` 快捷方式或普通文件（也可用「选择文件或快捷方式…」自定义范围）。文件夹改写 `desktop.ini`，`.lnk` 只改自己的图标位置并保留目标，`.url` 写入 `IconFile` / `IconIndex` 并保留原内容备份；普通文件受 Windows 限制不能单独换图标，确认后会**在桌面创建以该文件为目标的带图标快捷方式**，原文件不移动、不改名、不改内容。图标和文件夹改动可随时在右键「更改图标」或本页点「删除」恢复。页面还支持一次导入多个 SVG、一键打开图标文件夹、访问阿里巴巴矢量图标库，并内置「找图标 → 复制 SVG 代码 → 粘贴或绑定」三步教程。在「更改图标」保存的 SVG 也会自动收录到仓库中。
- **转盘空间（桌面空白长按）**：在桌面空白处按住 0.5 秒，**以鼠标按下位置为圆心**展开“转盘空间”（靠近屏幕边缘时只保留放得下的槽位；第一层空间不足时只显示能放得下的前几个常用项，而不会整环消失）：**第一层（内环）**是最多 6 个常用文件夹（含文件夹快捷方式）、应用或网址（在托盘右键「打开控制面板…」→「转盘空间」页设置，支持把文件/文件夹/快捷方式拖进列表、点「添加网址」加入网页，也可以在桌面图标上右键「固定到转盘」一键加入）；停在文件夹上 0.5 秒可继续多层展开，拖到应用上松开即启动，拖到网址上松开即用系统默认浏览器打开（也可在控制面板指定浏览器）。**第二层（外环）**展示当前已打开的应用窗口（按应用去重，每页最多 18 个、共最多保留 48 个），拖到图标上松开即可切换到该窗口（最小化窗口会还原），相当于把任务栏换成圆环。鼠标停到某个窗口图标上时，图标左上角会弹出一个小 **×**，移到 × 上松开即可关闭该窗口/应用。在窗口图标上停留 0.5 秒会查找**转盘拓展**：Chrome / Edge 窗口展开该浏览器的所有**标签页**（图标优先用网页 favicon，没有则浏览器默认图标）和一个可多层展开的「收藏夹」书签树；资源管理器窗口展开所有已打开的文件资源管理器窗口及任意多层子文件夹；QQ 音乐窗口展开播放控制。拖到某一项上松开即执行。窗口多时用**滚轮 / PageUp / PageDown 翻页，翻页只切换第二层，第一层的常用项保持不变**；中心不显示圆形图标，两层间距更紧凑。
- **灰幕背景特效（可扩展）**：默认「深空渐变」，内置 8 种静态/动态特效——经典灰幕、深空渐变、极光流彩、星尘夜空、水波涟漪、透视网格、静谧夜雨、流光光斑；在托盘右键「打开控制面板…」→「外观与灰幕」页随时切换。另附 4 个**可直接安装的插件示例**：星云幻境、仲夏流萤、深海潮汐、**太阳系仪**（五个行星、中央发光恒星、渐隐轨道与刻度环的实时动画），优化了动态绘制时的画笔/渐变复用、帧间零分配与缓存，避免给桌面和内存带来负担。源码在 `examples\effects\`，运行 `examples\effects\build.ps1` 即可编译安装，控制面板「更新与下载」里也能从 GitHub 商店一键安装。想要自己的特效：实现 `DesktopTurntable.BackdropEffect` 编译成 DLL 放进 `%LOCALAPPDATA%\DesktopTurntable\effects`，在「外观与灰幕」页点「重新加载特效」即可（完整指南见 [`docs/effects-guide.md`](docs/effects-guide.md)，含 API 契约、最小模板、生命周期、性能优化、调试、FAQ 与上架商店流程）。
- **控制面板**：托盘右键「打开控制面板…」（或双击托盘图标）。独立的现代风窗口，左侧导航分为**概览 / 转盘空间 / 外观与灰幕 / 插件管理 / 自定义图标 / 更新与下载 / 使用说明**：概览集中开关长按转盘、开机自启动、隐藏快捷方式小箭头并一键切换灰幕特效；转盘空间页可添加/拖入文件夹或应用、添加网址、调整常用项顺序，点「编辑」可自定义常用项名称与 SVG 图标或从图标库选择，并可为网址选择系统默认浏览器或指定的浏览器程序；外观与灰幕页可预览并切换全部背景特效与查看特效插件；插件管理页按插件文件分组展示已识别的转盘拓展和灰幕特效插件，每张卡片都可通过开关启用/停用，并可点「删除」移除插件文件，页面同时提供重新加载和打开插件文件夹；自定义图标页集中展示 SVG 图标仓库与桌面自定义图标，支持导入 SVG、打开图标文件夹、把图标绑定到任意文件/快捷方式/文件夹或删除图标（两类卡片均可操作；使用中的仓库图标会先确认是否解除常用项引用，删除桌面自定义图标会恢复桌面默认图标），附阿里巴巴图标库入口与三步绑定教程；使用说明页以图文卡片讲解三步上手、多层文件夹、翻页、转盘空间、外观与插件等玩法，底部四个「快速设置」卡片可点击直达对应页面。控制面板是全部设置的统一入口，修改立即生效。
- **版本更新与插件商店**：控制面板「更新与下载」页（v1.5.0 起）显示当前版本与 GitHub 最新正式版，手动「检查更新」后可用「下载并安装」获取新版，下载会校验 SHA-256，确认后自动退出、替换并重启完成更新（升级失败可打开 Releases 手动下载）。默认开启**启动时静默检查应用更新**，默认关闭**发现新版后自动下载并安装**，两个开关可随时在页面修改；应用更新只针对主程序，与拓展/特效插件版本互不绑定。页面下方的 **GitHub 插件与特效商店**从仓库 [marketplace/catalog.json](marketplace/catalog.json) 自动拉取插件列表，勾选后点「安装所选」即可一键下载并校验 SHA-256 安装到对应插件目录，随后自动重新加载；也支持重新拉取与打开插件目录。具体发行包、校验文件与目录维护方式见 [docs/marketplace.md](docs/marketplace.md)。

![更新与下载页面：版本卡片、更新开关与 GitHub 插件和特效商店](docs/screenshots/update-center.png)
- **隐藏快捷方式小箭头**：在控制面板「概览」或「外观与灰幕」开启后，桌面、开始菜单和转盘内的快捷方式左下角小箭头都会隐藏；关闭即恢复系统原来的样式。切换时会短暂重启资源管理器以刷新图标（已打开的文件窗口会被关闭）；隐藏期间若自动重启失败，面板会提示手动重启资源管理器或注销后生效。
- **丝滑简约**：灰幕约 0.26 秒淡入（逐渐变暗），退出时整个覆盖层约 0.26 秒淡出（逐渐变亮回桌面）；项目从文件夹图标中心由内环到外环依次扩散到位（约 0.32 秒缓出）；背景静态层只绘制缓存一次并通过 GDI 快速贴图，动态特效使用 GDI 合成，仅在转盘展开时约 30 fps 播放；灰幕与转盘始终保持最顶层并每 0.4 秒重申一次置顶。动态特效热路径复用画笔/画刷与渐变、避免逐帧分配大对象；按当前显示器边界绘制，避免额外创建整屏离屏位图。
- **极轻量**：单文件 exe 约 **400 KB**，只依赖系统自带的 .NET Framework 4.8；空闲常驻内存约 **34 MB**，转盘只在按住期间显示，退出或退回上一层即释放相应图标位图与背景缓存。
- **安全克制**：不安装驱动、不需要管理员权限。应用默认会在启动时静默访问 GitHub Releases 检查新版本（可在「更新与下载」关闭），也只在打开商店或点击更新/浏览器链接时联网；不启用 Token 或上传任何遥测数据。插件下载后校验 SHA-256、不自动执行 DLL，请只安装可信仓库内容；读取或启动失败只写本地日志并气泡提示，不崩溃。

## 🎛️ 控制面板

![控制面板动图：依次展示概览、转盘空间、外观与灰幕、插件管理、自定义图标仓库、使用说明六个页面](docs/gifs/control-panel.gif)

> 🎥 循环演示六个页面：**概览**集中开关长按转盘、开机自启动、隐藏快捷方式小箭头并快速查看当前背景；**转盘空间**配置常用项，演示为自定义名称与 SVG 图标的常用项；**外观与灰幕**挑选背景特效；**插件管理**启用、停用或删除转盘拓展与灰幕特效插件；**自定义图标**展示 SVG 图标仓库、绑定/删除按钮与内置的三步绑定教程；**使用说明**通过图文卡片讲解玩法并可点击卡片直达对应页面。

## 📥 下载与运行

1. 下载 [`dist/DesktopTurntable.exe`](dist/DesktopTurntable.exe)（或从 [Releases](../../releases) 下载）。
2. 双击运行，托盘出现转盘图标即已就绪（首次启动会有气泡提示；同时自动注册右键菜单「更改图标」与「固定到转盘」）。
3. 右键托盘图标选择「打开控制面板…」（或直接双击托盘图标），即可集中管理全部设置。

> 系统要求：Windows 11（自带 .NET Framework 4.8，无需安装 .NET SDK / 运行时）。

## 🎮 使用方法

1. 在桌面任意**真实文件夹**或**指向文件夹的快捷方式（.lnk）**上按住鼠标左键**不拖动**约 0.5 秒：
   - 快捷方式仅在**目标本身是文件夹**时触发并展开该文件夹（支持指向 .lnk 的链式快捷方式）；指向文件、程序、文档、网址的快捷方式不会触发，长按不影响正常双击；
   - 出现全屏灰幕，项目从图标中心扩散到位，顶部标题显示「文件夹名 · 第 p/P 页 · 总项数 · 层数」。
2. **按住不松**，把鼠标拖到目标图标或它的名称上：
   - 目标出现金色高亮，底部显示完整名称与「松开启动」；
   - 在图标或名称上松开左键 → 用系统默认方式打开该项目（文件 / 文件夹 / 快捷方式 / 程序）。
3. 在空白处松开、在原文件夹图标位置原地松开、按 **Esc** 或点**右键** → 退出灰幕，不打开任何东西。
4. 转盘打开后可用 **鼠标滚轮 / PageUp / PageDown** 翻页（每一层独立翻页）。
5. **多层展开**：保持按住，把鼠标移到某个子文件夹或指向文件夹的快捷方式图标/名称上停住 **0.5 秒** → 以当前鼠标位置为圆心展开这个子文件夹；重复即可无限深入。展开后如果鼠标不动（停在新的圆心/中心图标处）就直接松开左键，会打开刚刚展开的那个文件夹（或文件夹快捷方式），而不是白白退出；移开后在空白处松开则退出。把鼠标移到空白处停 **1 秒** → 退回上一层（恢复到离开时的页码），继续在空白处停 1 秒可继续退回；回到第 1 层后不会自动退出，仍需松开左键才会结束手势。
6. 按下 0.5 秒之前移动鼠标（超过约 4 像素）或松开左键不会触发转盘，正常桌面操作不受影响。
7. **更改图标**：右键桌面上的文件夹或文件夹快捷方式 → **更改图标**（Windows 11 默认右键菜单里在「显示更多选项」下）→ 在重新设计的现代编辑窗口中粘贴 SVG 代码、点「选择 SVG 文件…」或「填入示例图标」，右侧大图实时预览，状态栏显示预览是否已更新；点「保存并应用」（或 `Ctrl+S`）。保存后桌面上显示的图标和转盘里的图标都会换成新图标，该 SVG 也会收录到控制面板「自定义图标」页的图标仓库；窗口会在任务栏显示单独按钮并自动切到前台。文件夹的桌面图标会被资源管理器缓存，保存/恢复后程序会询问是否立即重启资源管理器刷新（会关闭已打开的文件夹窗口）；快捷方式图标会立刻更新。再次打开可修改或「恢复默认图标」（同时还原桌面图标）。
8. **转盘空间**：在桌面**空白处**（不是图标上）按住左键约 0.5 秒，**以鼠标所在位置为圆心**展开转盘空间（贴边/角落时自动裁掉放不下的槽位）：
   - **第一层**是最多 6 个常用文件夹（含文件夹快捷方式）、应用或网址，在托盘右键「打开控制面板…」→「转盘空间」页设置（可点「添加文件夹」「添加应用」「添加网址」选择，也可把文件夹/程序/快捷方式直接拖进列表，支持上移/下移/移除），或者直接在桌面图标上右键 → **固定到转盘** 一键加入；点每一行的「编辑」还可以把显示名称改成自己喜欢的文字（最多 32 个字符），并从默认系统图标出发上传专属 SVG 图标；
   - 停在某个常用文件夹上 0.5 秒 → 展开该文件夹的转盘，可继续多层展开；在空白处停 1 秒退回转盘空间；拖到常用文件夹上松开则打开该文件夹，拖到应用上松开则启动；
   - **网址常用项**：点「添加网址」输入 `example.com` 或 `https://example.com`（不写协议自动补全 `https://`，仅支持 http/https；无效地址会在输入框下方提示）。网址以圆角渐变地球图标显示（颜色由域名确定性生成，同一域名颜色固定），标签取规范化后的域名；松开左键即用**系统默认浏览器**打开。觉得默认地球图标太普通，同样可以点该行的「编辑」给它起一个专属名称并上传 SVG 图标，例如把 GitHub 网址显示为带代码图标的「GitHub 仓库」。内环所有常用项合计最多 6 个，可和文件夹、应用混排并一起排序。在转盘空间页底部的「网址打开方式」可点「选择浏览器…」指定程序（如 Chrome.exe、msedge.exe），或点「使用系统默认」恢复默认；该设置只影响网址常用项。
   - **第二层**（外环）列出当前已打开的应用窗口（例如浏览器、编辑器、文件夹等有标题的窗口，按应用去重，每页最多 18 个、总共最多 48 个），拖到窗口图标上松开即切换到该窗口（最小化的会还原）；窗口多时用**滚轮 / PageUp / PageDown 翻页，翻页只切换第二层窗口，第一层常用项保持不变**；中心不再显示圆形图标，两层间距更紧凑；悬停与取消方式和普通转盘一致。
   - **关闭窗口**：鼠标停在某个窗口图标上时，图标左上角会出现一个小 ×（悬停高亮为红色）；把鼠标移到 × 上松开左键即可关闭该应用窗口（发送 WM_CLOSE，应用可能弹出保存确认）。
   - **转盘拓展（第二层，按软件定制）**：把鼠标停在任意窗口图标上 **0.5 秒**，程序会询问所有拓展“是否负责这个窗口”（按进程名/路径/窗口标题等）并选用优先级最高的一个，在鼠标位置展开它的**第二层项目**；拖到某一项上松开即执行该拓展的选中动作，在圆心处松开会切回原来的窗口，空白处停 1 秒退回转盘空间。如果某个软件的拓展返回了空列表，会直接退回转盘空间而不显示空环。**Chrome / Edge 插件**（`chrome-tabs-bookmarks` / `edge-tabs-bookmarks`）：展开该浏览器的全部**标签页**（汇总同一浏览器所有已打开窗口的标签，标题取自 UI Automation）以及一个可继续展开的「**收藏夹**」——收藏夹栏、其他收藏夹、同步的收藏以及每个书签文件夹都能逐层下钻（鼠标停在上面 0.5 秒），文件夹与网页都按真实书签树显示，超过一页用滚轮 / PageUp / PageDown 翻页；标签页与书签项优先显示网页 favicon（取自浏览器 Favicons 缓存），取不到时回退到 Edge / Chrome 的默认图标。**资源管理器插件**（`explorer-folders`）：第二层列出本机所有已打开的文件资源管理器窗口，之后每层是该文件夹的子目录，可无限多层展开与翻页；松开文件夹项会切回对应窗口或在资源管理器中打开该路径。**QQ 音乐插件**（`qqmusic-control`）提供歌词开关、上一首、播放/暂停、下一首等控制。想加自己的软件：把 DLL 放进 `%LOCALAPPDATA%\DesktopTurntable\expansions`，再在控制面板「插件管理」页点「重新加载拓展」即可，详见 [docs/expansions.md](docs/expansions.md) 与示例 `examples\MyExpansion.cs`。
9. **灰幕背景特效**：托盘右键「打开控制面板…」→「外观与灰幕」页选择喜欢的背景（静态或动态）。动态特效只在转盘/转盘空间展开期间播放，不影响平时桌面。想自己写特效见下方「灰幕背景特效与插件扩展」。

| 操作 | 效果 |
| --- | --- |
| 长按桌面文件夹 / 文件夹快捷方式 0.5 秒 | 进入转盘模式（第 1 层） |
| 按住拖到图标或名称上松开 | 启动高亮项目 |
| 在空白处或原地松开 | 退出，不启动 |
| 悬停在子文件夹 / 文件夹快捷方式上 0.5 秒 | 在鼠标位置展开下一层（层数不限） |
| 悬停在空白处 1 秒 | 退回上一层（第 1 层不退出） |
| Esc / 右键 | 退出，不启动 |
| 滚轮 / PageUp / PageDown | 当前层上一页 / 下一页 |
| 转盘打开前移动或松开 | 取消触发，按普通桌面操作处理 |
| 长按桌面空白处 0.5 秒 | 以鼠标位置为圆心进入“转盘空间”（第一层常用项 + 第二层已打开窗口） |
| 在桌面图标上右键 → 固定到转盘 | 把该文件夹/快捷方式/应用加入转盘空间第一层（最多 6 个） |
| 转盘空间：滚轮 / PageUp / PageDown | 只切换第二层窗口（第一层常用项固定不变） |
| 转盘空间：停在常用文件夹上 0.5 秒 | 展开该文件夹的转盘（可多层） |
| 转盘空间：拖到已打开窗口图标上松开 | 切换到该窗口 |
| 转盘空间：窗口图标左上角 × 上松开 | 关闭该应用窗口（WM_CLOSE） |
| 转盘空间：窗口图标上停留 0.5 秒 | 若该软件有匹配的转盘拓展（Chrome / Edge 标签页与收藏夹、资源管理器文件夹窗口、QQ 音乐或其它 DLL 插件），展开它的第二层项目；没有匹配则无动作 |
| 转盘空间：拓展层里停在可展开的项（收藏夹文件夹、书签文件夹、资源管理器子目录）上 0.5 秒 | 在鼠标位置展开下一层（再多层亦可）；返回空或停在空白处 1 秒退回上一层 |
| 转盘空间：第二层（拓展）项目上松开 | 执行该拓展的选中动作（如切换到某个浏览器标签页、打开某个文件夹…） |
| 转盘空间：拖到常用应用上松开 | 启动该应用 |
| 转盘空间：拖到常用网址上松开 | 用系统默认浏览器或你在控制面板指定的浏览器打开该网址 |
| 转盘空间页 →「添加网址」 | 输入 `https://example.com` 或 `example.com`（自动补 https://），把网址加入内环常用项 |
| 转盘空间页 →「选择浏览器…」/「使用系统默认」 | 指定或恢复仅用于打开网址常用项的浏览器；指定的程序之后缺失或无效时自动回退系统默认 |
| 托盘右键 → 打开控制面板… | 统一管理长按转盘、开机自启动、转盘空间常用项、快捷方式小箭头、灰幕背景与插件 |
| 右键文件夹 / 文件夹快捷方式 → 更改图标 | 用 SVG 代码或 SVG 文件自定义桌面图标与转盘图标 |

### 展开动效

| 单环 + 悬停高亮 | 从图标中心扩散（中间帧） | 多环多页（125 项） | 圆心在角落（约 1/4 区域） |
| :-: | :-: | :-: | :-: |
| ![单环悬停](docs/screenshots/hover.png) | ![展开中间帧](docs/screenshots/reveal.png) | ![多环多页](docs/screenshots/preview.png) | ![角落布局](docs/screenshots/corner.png) |

> 以上截图由离屏渲染生成（2560×1600 @150%）。

## 🌀 圆心、层数与分页

- 单层转盘**最多 3 环**，环容量分别为 **8 / 16 / 24** 个槽位：
  - 本页项目 ≤ 8 → 1 环；≤ 24 → 2 环；> 24 → 3 环。
- **圆心 = 文件夹图标中心**（第 1 层）或**展开时鼠标所在位置**（第 2 层起）；转盘半径固定，屏幕边缘只保留能完整放下「图标 + 名称」的槽位。
- 容量随位置变化（以 2560×1600 @150% 为例，其他分辨率按比例自适应）：

| 圆心位置 | 每页槽位 | 125 项时页数 |
| --- | --- | --- |
| 屏幕中心 / 桌面中部（如小说、需求文档） | 48（8 + 16 + 24） | 3 页 |
| 靠近屏幕左右/上下边缘 | 约 27 | 5 页 |
| 屏幕角落 | 约 16 | 8 页 |

- 一页放不下的项目通过**滚轮 / PageUp / PageDown** 分页浏览，标题显示「第 p / P 页」，末页为剩余项目；退出重进或翻页后悬停停留计时会重新开始。
- 为避免遮挡，可见槽位会避开顶部标题胶囊和底部提示胶囊区域；边角处中央圆盘也会自动收小，保证完整显示在屏内。
- 展开下一层后，上一层保持原页码暂存在内存中，退回时立即恢复（不再播放入场动画）。

## 🖼 自定义图标、常用项名称与图标仓库

**常用项专属名称与图标**

![自定义常用项窗口：把“项目资料库”常用项的名称保存为自定义文字，并从默认系统图标的基础上传蓝底四宫格 SVG 图标](docs/screenshots/pin-editor.png)

- 在控制面板「转盘空间」页，每个常用项的右边都有「编辑」按钮（上移、下移、移除仍在）。点击打开「自定义常用项」窗口：左侧是图标的大图实时预览，右侧可以修改**显示名称**（最多 32 个字符），点「上传 SVG 图标…」选择新的 `.svg` 文件，点「从图标库选择…」直接复用仓库里已有的 SVG，也可点「恢复默认图标」回到系统图标。
- **显示名称**：留空保存即恢复默认名称——文件夹/应用取自动去扩展名后的文件名或目录名，网址显示去 `www.` 的域名；自定义名称只影响转盘里的显示，不重命名你的文件，也不改变启动/打开目标。内环第一层立即使用新名称，悬停提示也使用新的显示名称。
- **自定义图标**：上传的 SVG 进入控制面板的「自定义图标」仓库（内容去重、≤ 800 KB、带友好名称），当前常用项以该 SVG 在深色圆角徽章上居中渲染，尺寸与默认图标一致；未上传时沿用原来的默认图标。若之后图标文件丢失或已从仓库删除，会自动回退到默认图标，不会导致这个常用项消失。
- 点「保存修改」才会同时写入名称和图标；「恢复默认图标」只清除当前常用项的自定义图标，仍需点「保存修改」提交。按 `Esc` 或点「取消」放弃修改。移除常用项时会顺带清理它的自定义配置，但不会删除仓库里可能被其他项共用的 SVG 文件。

**从图标库选择（常用项）**

![从图标库选择弹窗：以两列卡片显示 GitHub 图标、工作台、设计素材、云端备份，每张卡片注明已绑定数量与“点击选用”，当前图标有蓝色边框](docs/screenshots/icon-library-picker.png)

- 在「自定义常用项」窗口点「从图标库选择…」，会弹出上述图标选择器：每张卡片显示图标预览、名称、当前被几个常用项使用；点选任意一个即回到编辑窗口并立即更新大图预览，再点「保存修改」即完成绑定。预览后按 `Esc` 或点「取消」不会改变当前绑定。

**把图标绑定到任意文件（控制面板「自定义图标」→「绑定」）**

![将 GitHub 图标绑定到文件窗口：左侧是待应用的图标大预览，右侧列出文件夹、.lnk 快捷方式、.url 网页快捷方式和普通文件四种目标的说明，下方有“选择文件或快捷方式…”“选择文件夹…”与“取消”按钮](docs/screenshots/icon-bind-target.png)

- 在控制面板「自定义图标」页点任意仓库图标或桌面自定义图标卡片右侧的「绑定」，会打开「将图标绑定到文件」窗口。点「选择文件或快捷方式…」可以挑选**任意普通文件、`.lnk` 快捷方式、`.url` 网页快捷方式或 `.exe`**；点「选择文件夹…」可以直接选一个文件夹。选中后立即应用，不需要再把该文件固定到转盘。
- **文件夹**：写入文件夹自己的 `desktop.ini` 并加只读属性（与右键「更改图标」相同）；资源管理器桌面可能需要重启才会刷新文件夹图标。
- **`.lnk` 快捷方式**：只修改这个快捷方式自己的图标位置，**原目标程序/文件/文件夹保持不变**，原图标位置会备份，可随时恢复。
- **`.url` 网页快捷方式**：写入 `IconFile` / `IconIndex` 并保留同文件的其他字段与原内容备份，不改动它指向的网页。
- **普通文件**：Windows 不支持给单个普通文件写独立图标，确认后会在桌面创建名为「文件名 - 图标名.lnk」的带图标快捷方式（重名自动加序号），**快捷方式指向原文件，原文件不移动、不改名、不改内容**。这类文件通过桌面快捷方式使用新图标。
- 桌面自定义图标卡片的「绑定」同样作用于任意文件：会先把该图标的原始 SVG 自动收录到可复用仓库（按内容去重），再把这份 SVG 应用到所选目标，而不是去修改转盘常用项。想给转盘空间常用项换图标，请到「转盘空间」页点该项的「编辑」→「从图标库选择…」。

**自定义图标仓库（控制面板）**

![控制面板“自定义图标”页：渐变统计头显示全部 6 个、SVG 图标仓库 4 个、桌面自定义 2 个，下方卡片显示 GitHub 图标、工作台、设计素材、云端备份及两个桌面自定义图标，每张卡片右侧都有“绑定”和“删除”按钮，顶部有阿里巴巴图标库入口和三步教程](docs/screenshots/icon-repository.png)

- 左侧导航的「自定义图标」页顶部渐变横幅实时统计图标总数、SVG 图标仓库数量、桌面自定义图标数量；下方卡片网格统一展示两类图标：**SVG 图标仓库**（按内容 SHA-1 去重保存的可复用 SVG，带友好名称、使用次数）和**桌面自定义图标**（通过「更改图标」替换过、目前仍应用于桌面文件夹 / 快捷方式的图标，标注原路径与对应 SVG）。**每一张卡片（无论 SVG 图标仓库还是桌面自定义图标）右侧都始终显示「绑定」「删除」两个按钮**。
- **删除仓库图标**：「删除」并确认后，从仓库和磁盘移除对应 SVG 与名称记录。如果它还被转盘空间的常用项引用，确认框会列出数量：这些常用项解除图标绑定并恢复默认图标（保留自定义显示名称），不会留下指向空文件的图标。**已经通过「绑定」应用到桌面文件夹、快捷方式或文件的图标是独立副本，删除仓库原图不会影响它们，也不会恢复那些桌面图标**。
- **删除桌面自定义图标**：确认后调用与「恢复默认图标」相同的还原流程：文件夹恢复原 `desktop.ini` 与属性，`.lnk` / `.url` 快捷方式恢复原图标位置，并清理该桌面路径的 `.svg` / `.ico`；如果桌面印记已不存在，则清理孤立的图标残留。它只恢复该桌面对象，不会删除可复用仓库副本，也不会恢复其它已经绑定了该图标的文件。
- 点「导入 SVG 到仓库」可一次选择多个 `.svg` 加入图标库，之后在常用项的「编辑」里上传同一份 SVG 时会按内容自动复用这个条目，不会重复保存；点「打开图标文件夹」可在资源管理器中查看本地仓库文件。
- 通过桌面文件夹/快捷方式的「更改图标」窗口保存的 SVG 也会自动收录到仓库中，因此不必为同一张图重复上传；仓库里保存的是原样的 SVG 源码，方便备份、复用和迁移。

**内置图标绑定教程**

- 教程常驻在「自定义图标」页下方的图标卡片区域（向下滚动即可看到），不需要跳转外部文档：**01 找图标**——打开 [阿里巴巴矢量图标库 iconfont.cn](https://www.iconfont.cn/) 搜索并下载 SVG，也可在「自定义图标」页直接导入自己的 SVG；**02 复制 SVG 代码**——用记事本或 VS Code 打开下载的 `.svg`，全选复制 `<svg …>…</svg>`，或直接保存该文件用于上传；**03 粘贴或绑定到文件**——在桌面图标「右键 → 更改图标」左侧编辑框粘贴 SVG 代码，或在常用项「编辑」里点「从图标库选择」，或直接点仓库卡片「绑定」后选择任意文件夹、快捷方式或文件。
- 页面顶部的「阿里巴巴图标库 ↗」按钮会调用系统默认浏览器打开 [https://www.iconfont.cn/](https://www.iconfont.cn/)；找到喜欢的图标后下载 SVG 回到本页即可使用。iconfont 的部分作者图标需要登录或授权，请留意素材许可。

**桌面文件夹 / 快捷方式图标**

![重新设计的“更改图标”窗口：顶部渐变横幅，左侧是 SVG 代码编辑器，右侧是深色圆角实时预览、状态提示及选择 SVG 文件/填入示例图标按钮，底部为恢复默认、取消和保存并应用](docs/screenshots/icon-editor.png)

- **固定到转盘**：右键桌面文件夹或快捷方式（.lnk，含应用快捷方式）→「固定到转盘」（注册在 `HKCU\Software\Classes\Directory` 与 `lnkfile` 的 `shell\DesktopTurntablePinSpace`，不写入自定义 Icon，避免资源管理器加载菜单图标时卡顿；旧版本注册在 `*`、`InternetShortcut` 的动词会在启动时自动清理），命令行 `--pin-space "%1"`；主程序未运行时直接写入 `space.txt`，运行中由主程序更新并弹气泡提示。普通文件可在控制面板「转盘空间」页添加，或拖拽加入。
- 入口：右键桌面文件夹、`.lnk` 快捷方式或 `.url` 网页快捷方式 →「更改图标」。普通文件受 Windows 限制不能直接设置独立图标，会提示改用「自定义图标 → 绑定」为它创建一个带图标的桌面快捷方式。编辑窗口固定显示在任务栏（独立按钮）并在打开时自动切到前台。
- 窗口使用与控制面板一致的圆角卡片、蓝青渐变头图和自绘按钮，按系统 DPI 缩放。左侧代码编辑器（等宽字体）可直接粘贴 SVG 代码（`<svg …>…</svg>`）、点「选择 SVG 文件…」载入 `.svg` 文件（≤ 800 KB），或点「填入示例图标」体验；右侧深色预览卡实时渲染大图，状态栏提示预览是否已更新、可保存或需要修正，支持 `Ctrl+S` 保存并应用、`Esc` 取消。
- 保存时会同时做四件事：① 保存 SVG 供桌面图标与转盘渲染，并把同一份 SVG 收录到控制面板的自定义图标仓库；② 生成包含 16 / 20 / 24 / 32 / 40 / 48 / 64 / 128 / 256 px 九种尺寸的 `.ico`；③ 应用到真实桌面图标：
  - **真实文件夹**：在其 `desktop.ini` 的 `[.ShellClassInfo]` 中写入 `IconResource=<图标路径>,0`（保留其余条目），并给文件夹加上「只读」属性——这是资源管理器识别自定义文件夹图标所必需的；`desktop.ini` 按隐藏 + 系统 + 存档属性保存。写入后会轻微触碰该文件夹以让资源管理器重新读取 `desktop.ini`。
  - **快捷方式 (.lnk)**：改写该 `.lnk` 自己的图标位置（`IShellLinkW.SetIconLocation` 指向生成的 `.ico`），原目标路径保持不变并会备份原图标位置。
  - **网页快捷方式 (.url)**：更新 `[InternetShortcut]` 的 `IconFile` / `IconIndex` 指向生成的 `.ico`，原始文件字节完整备份以便还原。
  - 最后通过 `SHChangeNotify` 通知外壳刷新。实测资源管理器**不会**因外部修改 `desktop.ini` 而立即刷新文件夹桌面图标（通知、F5、刷新桌面消息均无效），因此保存/恢复文件夹图标后，窗口会询问是否立即重启 `explorer.exe` 让新图标马上生效；选「否」则会在下次登录/资源管理器重启后生效。快捷方式图标会立即刷新。
- 恢复默认图标：还原应用前的状态——文件夹恢复原来的 `desktop.ini`（若原本没有则删除）与原始文件夹属性；`.lnk` 恢复原来的图标位置；`.url` 写回原始字节；同时删除该桌面路径生成的 `.ico` 与 SVG。已收录进控制面板“自定义图标”仓库的 SVG 不会被一并删除，可在该页点「删除」清理；若该图标正被常用项使用，确认后会一并解除绑定并回退默认图标。也可以直接在控制面板「自定义图标」页的对应桌面图标卡片上点「删除」，效果与这里的恢复默认相同；而卡片上的「绑定」会把这份 SVG 收录为可复用仓库图标并应用到你所选的任意文件、快捷方式或文件夹。
- 图标独立保存：真实文件夹按文件夹路径保存；通过快捷方式修改时按快捷方式（`.lnk` / `.url`）路径单独保存，不改动目标文件夹或目标文件本身。
- 存储位置：桌面自定义图标在 `%LOCALAPPDATA%\DesktopTurntable\icons\<SHA1(路径)>.svg`、同哈希的 `.ico` 及保存原图标状态的 `.restore` / `.desktop.ini` 备份文件；可复用的 SVG 图标仓库在 `%LOCALAPPDATA%\DesktopTurntable\icons\library\<SHA1(SVG内容)>.svg`，友好名称与元数据在 `library\names.tsv`。常用项的自定义名称与图标引用单独保存在 `%LOCALAPPDATA%\DesktopTurntable\space.txt.meta`，**不会改写** `space.txt` 的路径/网址列表，旧数据可直接沿用。直接删除桌面图标文件不会自动还原桌面图标，请使用窗口里的「恢复默认图标」。
- 渲染为内置的轻量 SVG 光栅化器（无第三方库，离线运行）：支持常见形状（path / rect / circle / ellipse / line / polyline / polygon，含紧凑 arc 参数）、`<g>` 分组、`<use>`/`<symbol>`、嵌套 `<svg>` 的 `viewBox`、`transform`、填充/描边/透明度/虚线/`fill-rule=evenodd`、线性/径向渐变（`url(#id)` 与 `url('#id')`）、`style` 属性与 `<style>` CSS（标签/类/ID 复合选择器、后代与 `>` 子选择器，按 specificity 覆盖 presentation 属性）、`clip-path`、`<image>` 的 `data:` 内嵌图片（位图与 SVG）、以及 `currentColor`。为了在深色转盘里可见，**未指定 `fill` 或使用 `currentColor` 的图形会以浅色（默认白色）渲染**，设置 `color` 属性可改变 `currentColor`。**不支持** `<text>` 文字、滤镜、`mask`、`pattern`、动画、外部图片/字体引用；无法识别的填充会回退为当前颜色而不是消失。SVG 在 8–256 px 下按正方形渲染，透明背景。
- 修改或删除 SVG 后无需重启程序：下次展开转盘（或重新加载该页）时重新读取并渲染。

## 🌌 转盘空间

![转盘空间动图：内环是自定义名称与 SVG 图标的 3 个常用文件夹和 3 个网址，外环是已打开窗口；先悬停自定义为“GitHub 仓库”的网址显示浏览器打开提示，再悬停窗口显示关闭按钮](docs/gifs/wheel-space.gif)

> 🎥 桌面空白处长按后：内环是 3 个常用文件夹与 3 个网址混排，外环是当前已打开的 8 个应用窗口。动图里的内环演示了常用项自定义——「项目资料库」「灵感设计」和网址「GitHub 仓库」使用了自己上传的蓝色四宫格、橙粉星与靛蓝代码图标，其余项仍是默认图标。先悬停自定义为「GitHub 仓库」的网址，展示金色高亮与「松开用浏览器打开网址」提示；随后悬停窗口，展示左上角可关闭窗口的 ×。动图使用合成的夹具名称、公开示例网址与演示图标，不包含个人文件或真实窗口标题。

![转盘空间控制面板：常用项中混排文件夹与 github.com、docs.python.org、bilibili.com 等网址，部分项显示自定义名称和 SVG 图标，每行有编辑按钮，底部可选系统默认或指定浏览器](docs/screenshots/space-urls.png)

- **入口**：在桌面空白处按住左键 0.5 秒（不移动、不按在桌面图标上）。转盘空间**以鼠标按下位置为圆心**展开；靠近屏幕边缘/角落时只保留能完整显示的槽位（第一层放不下的固定项会被裁掉，第二层按可见槽位分页）。按在图标上仍是文件夹转盘，按在普通文件图标上不会触发。
- **第一层（内环，最多 6 个，固定不翻页）**：常用文件夹（含文件夹快捷方式）、应用或网址。设置位置：托盘右键 →「打开控制面板…」→「转盘空间」页，或在桌面图标上右键 →「固定到转盘」（通过命令行 `--pin-space "路径"` 交给运行中的程序处理并弹气泡提示；最多 6 个，重复/已满会提示）。
  - 支持「添加文件夹…」「添加应用…」（可多选 `.exe` / `.lnk` / `.url` / `.bat` / `.cmd`）、「添加网址」、把文件/文件夹/快捷方式直接拖进列表、移除、上移、下移；最多 6 个，保存到 `%LOCALAPPDATA%\DesktopTurntable\space.txt`（每行一个路径或规范化后的网址，例如 `https://www.bilibili.com`）。
  - **自定义显示名称与图标**：每一行都有「编辑」按钮，点开「自定义常用项」窗口；可输入最多 32 字符的显示名称，点「上传 SVG 图标…」选择一份 ≤ 800 KB 的 SVG 在深色圆角预览徽章中实时预览，或点「从图标库选择…」直接选用仓库里已有的图标，再点「保存修改」。第一层会优先使用该 SVG 与自定义名称，其余没有自定义的项仍按默认图标与名称显示。名称与图标引用保存在 `%LOCALAPPDATA%\DesktopTurntable\space.txt.meta`（base64 编码的 TSV sidecar），不改写原来的 `space.txt`；SVG 内容按 SHA-1 去重保存在 `icons\library` 并可跨常用项复用。点「恢复默认图标」或清空名称后保存即可回退，控制面板的「自定义图标」页仍保留已上传的仓库 SVG，可另行点「绑定」选用或点「删除」清理。
  - 文件夹或指向文件夹的 `.lnk`：停 0.5 秒会展开它的转盘（与普通文件夹转盘一致，可继续多层展开、分页；空白 1 秒逐层退回，退到转盘空间为止）；在其上直接松开则用资源管理器打开该文件夹。
  - 应用（`.exe` / 指向程序的 `.lnk` / `.url` 等）：松开即用系统默认方式启动；指向不存在路径的项会被自动跳过。
  - **网址**：支持 `http://` / `https://` 链接，裸域名会自动补全 `https://`；也可以带路径、查询参数和锚点。列表中以圆角渐变地球图标显示（颜色由域名确定性生成，同一域名颜色固定），标签显示域名（如 `bilibili.com`）。松开后默认用系统默认浏览器打开；在转盘空间页底部的「网址打开方式」可点「选择浏览器…」指定任意 `.exe` 浏览器（仅对网址常用项生效），点「使用系统默认」清除指定。指定路径保存在 `HKCU\Software\DesktopTurntable` 的 `PreferredBrowser` 值；文件之后不存在或不是可用程序时会自动回退系统默认。添加时会自动规范化并去重（规范域名、省略默认端口等）。
- **第二层（外环，每页最多 18 个，总共最多 48 个）**：当前已打开的应用窗口。枚举可见的顶层窗口（有标题、非工具窗口、非被 DWM 隐藏的窗口），跳过桌面/任务栏等外壳窗口与本程序自身；同一程序只保留最前面的一个窗口（UWP 窗口按窗口区分），按 Z 序取前 48 个、每页显示放得下的窗口。图标取程序图标（取不到时回退窗口类图标），名称取窗口标题。**滚轮 / PageUp / PageDown 翻页只切换第二层**，第一层常用项每页都相同。
  - 拖到窗口图标上松开：若窗口最小化则还原，并把它切到前台。
  - 中心不显示圆形图标（保持空心，视觉更通透）；两层半径都按「相邻槽位弦长 = 一个完整占位宽度（图标 + 名称标签，150% 缩放下约 140px）」计算：内环 6 个常用项相隔 60°，半径就是 140px；外环 18 个窗口槽位相隔 20°，半径 = 140 / (2·sin10°) ≈ 403px（约为内环的 2.88 倍），窗口之间、外环与内环之间都不再挤在一起。鼠标移到图标上时圆框、图标与名称在约 0.17 秒内平滑渐变高亮；移开后旧项淡出而不是瞬间消失。
- **边角时的第一层**：常用项在空间不足时改用固定的 6 个槽位，把能放下的前几个常用项摆上去（例如角落只剩 1 个可见槽时只显示第 1 个常用项），不会因为某个常用项的等分位置被裁掉就整环消失。标题胶囊在需要翻页时显示「第 p/P 页 · 常用 N 个 · 运行中 M 个」；没有常用项也没有打开窗口时显示空状态提示。
- 转盘空间与普通转盘共用同一手势：按住不放 → 拖动 → 松开；Esc / 右键 / 原地或空白处松开均取消。

## 🧩 转盘拓展（按软件定制第二层）

> 完整开发文档（API 参考、线程模型、加载规则、日志与限制）见 **[docs/expansions.md](docs/expansions.md)**。

- **是什么**：转盘空间外环的每个窗口槽位都可以带一个“拓展”。鼠标停在窗口上 **0.5 秒** → 在鼠标位置展开该拓展的**第二层**（和文件夹转盘的子文件夹展开是同一套层级/悬停/翻页/退回操作）→ 拖到其中一项上松开，由拓展自己处理这次选择。**每个拓展自己决定它负责哪些软件**（看窗口进程名、进程路径、窗口标题等），所以同一个入口就能为不同软件提供完全不同的内容。
- **随程序发布的插件**：`chrome-tabs-bookmarks`（Chrome 标签页 + 收藏夹）、`edge-tabs-bookmarks`（Edge 标签页 + 收藏夹）、`explorer-folders`（所有资源管理器文件夹窗口 + 任意多层子目录）、`qqmusic-control`（QQ 音乐播放控制）。程序本身**没有内置拓展**，以上都是放在 `examples\`、编译成 DLL 后装进拓展目录的普通插件，可直接当范例。没有匹配的窗口保持原样（拖上去仍是切换窗口）；匹配但 `Expand` 返回空列表时会直接退回转盘空间，不会卡在空环。
- **自己写一个**：编译一个 .NET Framework 4.x 类库 DLL，其中至少一个 `public` 类继承 `DesktopTurntable.WheelExpansion` 并实现：

```csharp
public abstract class WheelExpansion
{
    public abstract string Id { get; }              // 唯一 id，如 "my-app-recent"（不区分大小写）
    public abstract string DisplayName { get; }     // 控制面板/文档里的名字
    public virtual int Priority { get { return 0; } } // 多个拓展都匹配同一窗口时，优先级高者生效
    public abstract bool Matches(WheelExpansionContext context);                 // 认领软件/窗口（后台线程，要快）
    public abstract IList<WheelExpansionItem> Expand(WheelExpansionContext context); // 生成第二层项目（后台线程）
    public virtual IList<WheelExpansionItem> ExpandItem(WheelExpansionContext context, WheelExpansionItem item) { return null; } // 可选：Expandable 项的下钻
    public virtual void Activate(WheelExpansionContext context, WheelExpansionItem item) { } // 松开某项时做什么（后台线程）
}
// context: WindowHandle / ProcessId / ProcessPath / ProcessName / WindowTitle / DpiScale / IconPx（只读）
// WheelExpansionItem: Title(string) / IconPath(string，可空则用窗口程序图标) / IconSvg(string，自绘 SVG) / IconPng(byte[]，PNG 字节) / HoverActivate(bool，悬停 0.5 秒即激活) / Expandable(bool，悬停 0.5 秒展开下一层) / Data(object 自定负载，Activate 原样拿回)
```

  示例插件 [`examples\MyExpansion.cs`](examples/MyExpansion.cs) 针对资源管理器窗口展开本机磁盘列表：在仓库根目录执行（编译命令与特效插件一样使用系统 csc）：

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:library /reference:dist\DesktopTurntable.exe /out:MyExpansion.dll examples\MyExpansion.cs
# 把 MyExpansion.dll 复制到 %LOCALAPPDATA%\DesktopTurntable\expansions
# 然后在控制面板「插件管理」页点「重新加载拓展」，再进入转盘空间悬停在资源管理器窗口上 0.5 秒
```

- **安装与管理**：把 DLL 放进 `%LOCALAPPDATA%\DesktopTurntable\expansions`，再在控制面板「插件管理」页点「重新加载拓展」。该页按 DLL 分组展示当前已识别的转盘拓展与灰幕特效插件，每张卡片都有启用/停用开关与删除按钮；停用后立即不再匹配/显示，随时可重新开启；删除会立刻从当前会话移除，若 DLL 正被占用则会在下次启动时自动删除文件。说明和示例源码见 [docs/expansions.md](docs/expansions.md)。
- **QQ 音乐播放控制插件**（真实软件示例）：[`examples\QqMusicExpansion.cs`](examples\QqMusicExpansion.cs) 针对 `QQMusic.exe` 窗口展开第二层，共 5 个自绘 SVG 图标按钮：正上「桌面歌词」开关（蓝色滑块靠右=显示中，灰色靠左=已隐藏）、正右「下一首」、正下「播放／暂停」单按钮、正左「上一首」、左上「显示 QQ 音乐」。已编译为 `dist\QqMusicExpansion.dll` 并装到 `%LOCALAPPDATA%\DesktopTurntable\expansions\`。编译命令见 [docs/expansions.md](docs/expansions.md) 第 2 节；自绘图标用 `WheelExpansionItem.IconSvg`。
- **Chrome / Edge 标签页与收藏夹插件**：[`examples\ChromeExpansion.cs`](examples/ChromeExpansion.cs)、[`examples\EdgeExpansion.cs`](examples/EdgeExpansion.cs) 与共用文件 [`examples\BrowserExpansionCommon.cs`](examples/BrowserExpansionCommon.cs)。第二层列出该浏览器所有窗口的标签页（favicon 优先，没有则浏览器默认图标），外加可展开的「收藏夹」；收藏夹根下是收藏夹栏 / 其他收藏夹 / 同步的收藏等文件夹，可逐层展开，书签文件夹（`Expandable=true`）继续下钻、网页显示 favicon 拖到即打开。可创建空文件 `%LOCALAPPDATA%\DesktopTurntable\browser-bookmarks.off` 只保留标签页（删除恢复）。产物：`dist\ChromeExpansion.dll`、`dist\EdgeExpansion.dll`。
- **资源管理器文件夹窗口插件**：[`examples\ExplorerFoldersExpansion.cs`](examples/ExplorerFoldersExpansion.cs)（`explorer-folders`，`Priority=10`）。对 `explorer.exe` 的文件夹窗口展开「所有已打开的文件资源管理器窗口」，之后每层是该文件夹的子目录（可无限多层展开、自动翻页）；松开文件夹项会切到对应窗口，否则用资源管理器打开该路径。产物：`dist\ExplorerFoldersExpansion.dll`。
- **加载规则**：扫描目录里的 `*.dll`（按文件名排序），每个程序集里所有非抽象、带公开无参构造的 `WheelExpansion` 子类都会被注册；坏 DLL / 构造失败的类只写日志并跳过，不影响其它插件。Id 不许重复（先加载者优先）；`Reload` 只发现新 DLL，不重读已加载的文件（替换同名 DLL 请重启托盘程序）；所有插件与程序同进程、同权限运行，只安装可信 DLL；`Expand`/`ExpandItem`/`Activate` 都在后台线程，不要直接操作 UI 控件。
- **测试**：`tests\ExpansionTests.cs`（35 条：发现、坏 DLL、优先级、重名 Id、Expand/Activate、Expandable / IconPng / ExpandItem）与 `tests\SpaceTests.cs` 的 `Scenario_WindowExpansion`（完整手势：悬停窗口 → 第二层 → 松开激活、空结果退回）。运行方式见下方「测试」。

## 🎨 灰幕背景特效与插件扩展

![灰幕背景动态特效节选动图：星尘夜空、水波涟漪、透视网格、静谧夜雨依次演示](docs/gifs/backdrop-effects.gif)

> 🎥 动态特效节选：**星尘夜空 → 水波涟漪 → 透视网格 → 静谧夜雨**，每段演示一轮后平滑切换。全部 8 种内置特效及切换方式见下表，仓库还附带 4 个可直接编译安装的示例特效插件；实际显示时特效只在转盘 / 转盘空间展开期间播放。

- 托盘右键 →「打开控制面板…」→「外观与灰幕」页：

| Id | 名称 | 类型 | 说明 |
| --- | --- | --- | --- |
| `classic` | 经典灰幕 | 静态 | 原来的纯色深灰 `#1C1E22` |
| `gradient` | 深空渐变（默认） | 静态 | 深蓝灰纵向渐变 + 两团柔和冷/紫光晕与中心微光 |
| `aurora` | 极光流彩 | 动态 | 青绿/紫/蓝/暖色柔光团缓慢漂移 |
| `stars` | 星尘夜空 | 动态 | 深蓝夜空 + 140 颗闪烁并缓慢下移的星尘（部分带光晕） |
| `ripples` | 水波涟漪 | 动态 | 从中心向外扩散并淡出的同心水波 |
| `grid` | 透视网格 | 动态 | 地平线透视地面网格，网格缓慢滚动 |
| `rain` | 静谧夜雨 | 动态 | 90 条带轻微斜度的细雨丝下落 |
| `bokeh` | 流光光斑 | 动态 | 14 个暖/冷色柔光光斑缓慢上浮、明暗呼吸 |

**随仓库附带的 4 个示例特效插件**（效果预览为桌面转盘真实渲染器绘制的合成图）：

![四个示例特效插件预览：左上星云幻境、右上仲夏流萤、左下深海潮汐、右下太阳系仪](docs/screenshots/example-effects.png)

| 插件 Id | 名称 | 类型 | 效果 |
| --- | --- | --- | --- |
| `example-nebula` | 星云幻境 | 动态 | 紫、蓝、玫红与暖金光雾缓慢漂移，星点轻轻闪烁 |
| `example-fireflies` | 仲夏流萤 | 动态 | 青黑夜色中数十只暖金、青绿萤火虫游走，明灭呼吸 |
| `example-tides` | 深海潮汐 | 动态 | 月夜海面多层波浪起伏，月光倒影与潮水碎光缓缓流动 |
| `example-orrery` | 太阳系仪 | 动态 | 五颗渐变行星沿各自轨道公转，带发光尾迹、渐隐轨道、刻度环与三层扫掠校准弧 |

四份源码都在 [`examples/effects/`](examples/effects/)，每个文件就是一个独立可编译的插件，既是现成特效也是编写教程；完整说明见 **[灰幕特效插件制作指南](docs/effects-guide.md)**（含从零模板、API 契约、性能技巧、排查 FAQ、发布与商店上架）。在仓库根目录构建并安装全部示例：

```powershell
powershell -ExecutionPolicy Bypass -File .\examples\effects\build.ps1
# 可指定输出目录：... -File .\examples\effects\build.ps1 -OutputDir D:\MyEffects
```

脚本会先编译 `dist\DesktopTurntable.exe`（先运行 `build.ps1`），再调用系统 C# 编译器把四份源码分别编译成 `.dll` 并放入 `%LOCALAPPDATA%\DesktopTurntable\effects`。之后打开控制面板「外观与灰幕」页点「重新加载特效」，或重启程序；新特效会出现在背景列表并标注为动态。更新已加载的插件前请先从托盘退出程序。示例源码只引用 `DesktopTurntable.BackdropEffect`、`System`、`System.Drawing` 与 `System.Drawing.Drawing2D`，可以直接作为你自己特效的起点。

- 当前选择保存在 `HKCU\Software\DesktopTurntable\BackdropEffect`；找不到已保存的 Id 时自动回退到 `gradient`。
- **性能**：静态层（`PaintStatic`）只在窗口尺寸/DPI/特效变化时绘制一次并缓存为位图，之后每帧只是贴图；动态层（`PaintFrame`）仅对动态特效、仅在转盘展开期间约 30 fps 绘制，闭合灰幕后释放背景缓存。
- **插件扩展**：在 `%LOCALAPPDATA%\DesktopTurntable\effects` 放入 `.dll`，每个非抽象类继承 `DesktopTurntable.BackdropEffect` 并实现：

```csharp
public abstract class BackdropEffect
{
    public abstract string Id { get; }            // 唯一 id，例如 "my-effect"
    public abstract string DisplayName { get; }   // 菜单里显示的名字
    public virtual bool Animated { get { return false; } }
    public abstract void PaintStatic(Graphics g, Rectangle bounds, float dpiScale); // 必须不透明地铺满 bounds
    public virtual void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds) { } // 动态层
}
```

示例插件源码见 `examples\MyBackdropEffect.cs`，编译方式（在仓库根目录）：

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:library /reference:dist\DesktopTurntable.exe /out:MyEffect.dll examples\MyBackdropEffect.cs
# 把 MyEffect.dll 复制到 %LOCALAPPDATA%\DesktopTurntable\effects，然后在控制面板「外观与灰幕」页点「重新加载特效」
```

- 插件在程序进程内运行：只放入你信任的 DLL；加载失败的 DLL 会写入 `log.txt` 并被忽略，不影响其他特效。已加载的 DLL 不会热替换（重新编译同名插件请重启程序）；新加入的 DLL 可用控制面板「外观与灰幕」页的「重新加载特效」发现。也可以在控制面板「插件管理」页按插件文件启用/停用或删除灰幕特效插件；停用当前正在使用的特效时会自动切换到可用的背景。
- 控制面板里的「打开特效文件夹」会创建并打开 `%LOCALAPPDATA%\DesktopTurntable\effects`。

## 🧰 托盘菜单与右键菜单

![托盘右键菜单](docs/screenshots/tray-menu.png)

右键托盘图标（保留常用开关与两个入口）：

- **打开控制面板…**：打开可视化控制面板（概览 / 转盘空间 / 外观与灰幕 / 插件管理 / 自定义图标 / 使用说明）。双击托盘图标同效；使用说明已从托盘移入控制面板左侧导航。
- **开机自启动**：勾选项，点击即可设置或取消登录 Windows 后自动运行桌面转盘，与概览页的开关使用同一设置。
- **转盘空间**：勾选项，点击即可开启或关闭「桌面空白处长按 0.5 秒进入转盘空间」，与转盘空间页的开关使用同一设置。
- **退出**：结束程序并释放鼠标 / 键盘钩子。

控制面板仍是全部设置的统一入口；此前散落在托盘菜单里的长按转盘开关、灰幕背景特效、转盘空间常用项、转盘拓展已收进控制面板，托盘只保留「开机自启动」「转盘空间」两个高频开关。设置位置：启用状态保存在 `HKCU\Software\DesktopTurntable\Enabled`；转盘空间开关保存在 `HKCU\Software\DesktopTurntable\WheelSpaceEnabled`；开机自启动写入/移除 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 的 `DesktopTurntable` 值；背景特效保存在 `HKCU\Software\DesktopTurntable\BackdropEffect`，动态特效只在转盘展开时播放。

右键桌面文件夹 / `.lnk` 或 `.url` 快捷方式：

- 在「显示更多选项」（或 Shift+F10）里可见 **更改图标**：运行 `DesktopTurntable.exe --change-icon "<路径>"` 打开图标编辑窗口。
- 注册表位置（仅当前用户，退出程序不会自动删除；无需时可在注册表中删除这两个键）：
  - `HKCU\Software\Classes\Directory\shell\DesktopTurntableChangeIcon`
  - `HKCU\Software\Classes\lnkfile\shell\DesktopTurntableChangeIcon`

## 📌 范围与限制

- 仅对桌面（当前用户桌面与公共桌面）上**直接放置的真实文件夹**与**指向文件夹的快捷方式（.lnk）**生效；普通文件、回收站 / 此电脑等虚拟图标、以及指向文件/程序/网址的快捷方式不触发。
- 只展示文件夹的**顶层项目**；更深层需要把鼠标悬停在子文件夹上 0.5 秒按需展开，不会一次性递归读取；隐藏 / 系统项目（如 `desktop.ini`）会被跳过。
- 转盘里展示名称时去掉扩展名；启动仍使用完整路径，不会影响打开行为。
- 空文件夹也会进入灰幕，提示「空文件夹，松开退出」，松开即退出；读取失败的层可松开退出，不会自动退回上一层。
- 仅支持 Windows 11（依赖 .NET Framework 4.8、资源管理器桌面列表视图和系统图像列表接口）。
- 多显示器时，灰幕和每一层转盘显示在鼠标所在的那块显示器上。
- 鼠标 / 键盘监听使用低级钩子，仅用于判定长按与转盘手势；转盘处于展开状态时不会阻止鼠标移动。
- .url 图标取决于文件内 `IconFile` 指向的程序/图标是否存在；缺失时显示系统默认图标。
- 转盘空间的“已打开窗口”只包含当前桌面上可见的顶层窗口（有标题）；部分全屏/被 DWM 隐藏的窗口、UAC 提权窗口可能取不到图标（以首字母占位）或无法切换；切换窗口依赖系统 `SwitchToThisWindow` / `SetForegroundWindow`，个别程序可能拒绝被切到前台。
- 常用项最多 6 个；打开窗口总共最多保留 48 个，每页最多 18 个（按可见槽位分页）；靠近屏幕边缘时第一层放不下的常用项会被裁掉。
- 关闭窗口发送的是 WM_CLOSE，应用可能弹出“是否保存”等确认；被 UAC 提权或拒绝消息的窗口可能无法被关闭。
- 转盘拓展只作用于转盘空间外环的窗口槽位；每个窗口同时只采用一个拓展（`Priority` 最高者）。`Expand` 的结果是本次手势的快照，最多显示 60 项；返回空列表时进入该层的尝试会被取消并退回转盘空间，同一手势内不会对同一窗口反复重试。拓展插件与程序同进程、同权限运行，不联网、不自动下载，请只安装可信来源的 DLL；更新/删除已加载的 DLL 前需要先退出托盘程序。
- Chrome / Edge 插件依赖 Windows UI Automation 读取标签页标题（仅匹配 `chrome.exe` / `msedge.exe`），会汇总同一浏览器可执行文件的所有可见窗口标签，若浏览器未暴露标签页则只显示可获得的项目；标签页与书签的 favicon 来自浏览器本地 Favicons/History 数据库的临时只读副本（不锁浏览器文件，找不到则回退浏览器默认图标）；收藏夹读取各 profile 的 `Bookmarks` JSON 并合并显示。资源管理器插件只列出有路径的文件夹窗口，子目录超过 60 项自动分页，隐藏/系统目录可能不出现。拓展层里每个项目最多 60 项/层，可无限多层。
- 独占全屏（DirectX 全屏）游戏可能覆盖置顶窗口，这是系统限制。
- 特效插件在程序进程内以当前用户权限运行，不联网、不自动下载；请只安装可信来源的 DLL。
- 隐藏快捷方式小箭头通过当前用户的 `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons` 的 `29` 值指向一张本地生成的透明 `.ico` 实现，并在 `HKCU\Software\DesktopTurntable\ShortcutArrowBackup` 备份原值；关闭时还原原值并清理备份，不会改动其它图标设置。它只影响当前用户，部分系统更新、系统优化工具或主题软件可能重写该键值；需要重启资源管理器（或注销/重启）才会刷新已显示的图标。该开关默认关闭。
- 从终端 / IDE 启动本程序时，父进程可能带有 `ELECTRON_RUN_AS_NODE=1` 等环境变量；程序启动时会清除 `ELECTRON_RUN_AS_NODE`，避免由转盘拉起的 Electron 应用（如作家助手、Typora）被当成 Node 运行而静默退出。

## 🔨 从源码构建

要求：Windows 11 自带的 .NET Framework 4.x（使用系统自带的 C# 5 编译器 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，**无需安装 .NET SDK**）。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

输出 `dist\DesktopTurntable.exe`（`/target:winexe /platform:anycpu /optimize+ /debug-`，引用 `System.Xml.dll`，PerMonitorV2 DPI 感知，嵌入图标与清单）。

- 修改图标：运行 `powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1` 重新生成 `assets\app.ico`。
- 构建前请先退出正在运行的旧版程序（托盘右键 → 退出），否则 csc 会因 exe 被占用而失败（CS0016）。

## 📁 项目结构

```
DesktopTurntable/
├─ dist/DesktopTurntable.exe    可直接运行的成品
├─ build.ps1                    一键构建脚本
├─ install.ps1                  AI Agent / 命令行一句话安装脚本（当前用户目录，无需管理员）
├─ assets/app.ico               应用图标
├─ tools/make-icon.ps1          图标生成脚本
├─ tools/DemoGifFrames.cs       README 动图帧：用真实转盘渲染器与合成夹具生成转盘/空间/特效帧
├─ tools/RenderPanelFrames.ps1  控制面板七页离屏捕获（支持隔离演示目录、SpacePins.OverrideFile 与 CustomIcons.RootOverride）
├─ tools/render_readme_gifs.py  README 动图合成：加转场、量化调色板并输出优化 GIF（Python 3 + Pillow）
├─ docs/screenshots/            README 静态截图
├─ docs/gifs/                   README 动图（900×562 循环 GIF）
├─ docs/expansions.md          转盘拓展（Wheel Expansion）开发文档
├─ docs/marketplace.md         主程序自动更新与 GitHub 插件商店维护说明
├─ docs/effects-guide.md       灰幕特效插件制作指南（API、模板、优化、调试、FAQ、商店）
├─ src/
│  ├─ Program.cs                入口（含 --change-icon 模式）、单实例互斥、异常兜底、右键菜单注册
│  ├─ TrayContext.cs            托盘图标与菜单（打开控制面板 / 开机自启动 / 转盘空间 / 退出）、气泡提示
│  ├─ WheelController.cs        独立转盘线程：低级钩子、长按判定、多层悬停展开/空白退回、翻页、后台加载、启动
│  ├─ DesktopListView.cs        定位桌面 SysListView32、跨进程读取命中项文本与图标中心、解析桌面文件夹/快捷方式/源路径
│  ├─ ShortcutResolver.cs       解析 .lnk 目标：仅目标本身是文件夹（含链式）时返回该文件夹
│  ├─ WheelLayout.cs            纯几何：圆心、1–3 环、按位置裁剪槽位、分页容量、命中测试
│  ├─ FolderLoader.cs           目录枚举/排序、名称去扩展名、.url 图标解析、自定义图标优先、系统 JUMBO 图标与精灵缓存
│  ├─ WheelForm.cs              GDI+ 渲染：灰幕、引导环、精灵、展开动画、多层切换、悬停高亮、标题/提示胶囊
│  ├─ BackdropEffects.cs        灰幕背景特效基类/注册表/插件加载 + 8 个内置静态/动态特效
│  ├─ WheelSpace.cs             转盘空间：常用项存储、已打开窗口枚举、页面构建、窗口切换
│  ├─ PinCustomization.cs       常用项名称与图标 sidecar、可复用 SVG 图标库、图标仓库聚合并支持桌面图标绑定/删除
│  ├─ PinEditDialog.cs          「自定义常用项」窗口（改名、上传/预览 SVG、从图标库选择）与绑定/选择弹窗
│  ├─ BrowserTabs.cs            浏览器标签页枚举与切换（Windows UI Automation）
│  ├─ WheelExpansions.cs        转盘拓展：基类/上下文/项目（含 ExpandItem/Expandable/IconPng）、注册表与插件发现（无内置拓展）
│  ├─ ControlPanelForm.cs       控制面板窗口：六个页面、交互逻辑、即时生效设置
│  ├─ PanelUi.cs                控制面板自绘控件：开关、卡片、侧栏、特效/插件/常用项列表等
│  ├─ IconRepositoryPage.cs     控制面板「自定义图标」页：统计头、图标仓库网格、导入、绑定/删除、三步教程
│  ├─ UpdateHubPage.cs          控制面板「更新与下载」页：检查/下载更新、更新设置、商店勾选安装
│  ├─ AppUpdate.cs              版本语义比较、GitHub Releases 查询、SHA-256 校验、更新助手与商店目录解析
│  ├─ HelpPage.cs               控制面板「使用说明」页：上手步骤、核心玩法、快速设置入口与细节提示
│  ├─ SpaceDialog.cs            旧版「转盘空间常用项…」编辑窗口（当前未使用，控制面板已取代其界面）
│  ├─ SvgRenderer.cs            纯 C# 轻量 SVG 光栅化器
│  ├─ CustomIcons.cs            自定义 SVG 图标的存取（%LOCALAPPDATA%\DesktopTurntable\icons）
│  ├─ DesktopIconApplier.cs     生成多尺寸 .ico 并应用到真实桌面图标（desktop.ini / .lnk / .url），支持备份与恢复、桌面图标库卡片还原
│  ├─ ShortcutArrowManager.cs   隐藏/恢复快捷方式小箭头：透明 ICO、注册表设置与备份、刷新资源管理器
│  ├─ IconDialog.cs             现代「更改图标」窗口：渐变头图、分栏 SVG 编辑器与大图实时预览、保存/恢复默认，任务栏可见
│  ├─ ShellIntegration.cs       写入 HKCU 文件夹与 .lnk 的「更改图标」上下文菜单
│  ├─ Native.cs                 Win32 P/Invoke、ExtractIconEx、COM 图像列表接口、结构体
│  ├─ AppLog.cs / AppSettings.cs 日志与注册表设置
│  └─ app.manifest              PerMonitorV2 DPI 感知、Win10/11 兼容标记
├─ examples/MyBackdropEffect.cs 最小特效插件示例（不参与构建）
├─ examples/effects/            四个可直接编译的示例特效（星云幻境 / 仲夏流萤 / 深海潮汐 / 太阳系仪）、build.ps1 与开发指南
├─ marketplace/catalog.json     GitHub 插件与特效商店目录（DLL + SHA-256 + 版本）
├─ marketplace/effects/         商店内置的四个特效示例 DLL（与 examples/effects 源码对应）
├─ examples/MyExpansion.cs      转盘拓展插件示例（资源管理器窗口 → 磁盘列表，不参与构建）
├─ examples/QqMusicExpansion.cs  QQ 音乐窗口 → 播放控制（5 个 SVG 按钮 + 歌词开关）
├─ examples/BrowserExpansionCommon.cs  浏览器插件共用：书签解析、favicon、ExpandItem 子层
├─ examples/ChromeExpansion.cs  Chrome 标签页 + 收藏夹插件（chrome-tabs-bookmarks）
├─ examples/EdgeExpansion.cs    Edge 标签页 + 收藏夹插件（edge-tabs-bookmarks）
├─ examples/ExplorerFoldersExpansion.cs  资源管理器所有文件夹窗口 + 子目录插件（explorer-folders）
└─ tests/                       单元测试、手势测试、功能测试、视觉离屏渲染与夹具
```

## ✅ 测试

测试直接在 `tests\` 下，无需额外测试框架，使用系统 csc 编译：

| 测试 | 断言 | 覆盖内容 |
| --- | --- | --- |
| `tests\WebLinksTests.cs` | 53 | 网址规范化（裸域补 https、路径/查询/锚点保留、默认端口、非法协议与无效地址拒绝）、域名标签、常用项混排与去重/上限/排序、地球图标渲染、指定浏览器可用性校验与参数转义、缺失时回退系统默认、转盘空间构建后的网址分类/标题/图标 |
| `tests\PinCustomizationTests.cs` | 66 | 常用项显示名称/图标 sidecar 的读写、清理与默认回退；SVG 图标库按内容去重、友好名称、大小/非法输入拒绝、渲染与删除；图标仓库聚合仓库与桌面自定义图标并统计使用次数；桌面图标卡片同样可绑定/删除，绑定自动收录原始 SVG 为可复用副本，删除只还原桌面图标并保留库副本与绑定；孤儿桌面图标及残留 `.ico`/`.restore` 清理；绑定/解除绑定并删除使用中的仓库图标（保留显示名称、回退默认图标）；教程入口链接；转盘空间构建优先使用自定义名称/SVG、图标缺失时回退默认；恢复默认与移除常用项后的元数据清理；仓库图标绑定到文件夹、`.lnk`、`.url` 与普通文件（确认后创建桌面快捷方式，成功后原目标不变），以及各目标类型的还原与拒绝路径 |
| `tests\LayoutTests.cs` | 804 | 环数阈值、槽位分配（含 5 项取四个正方向 + 左上槽位）、中心/四角/四边可见容量、不越界、命中测试、标题/提示避让、精灵尺寸 |
| `tests\GestureTests.cs`（`/define:TESTHOOKS`） | 102 | 0.5 秒阈值、中心/角落容量、悬停高亮、鼠标移动/抬起放行与按键状态、拖到图标启动、原地/空白/右键/Esc 取消、滚轮/PgUp/PgDn 翻页、提前移动/释放取消、禁用开关、空文件夹、跨页启动、多层：悬停子文件夹/文件夹快捷方式 0.5 秒在鼠标位置展开、空白 1 秒退回、层内翻页、深层启动、层级栈清理 |
| `tests\FeatureTests.cs` | 31 | SVG 渲染（矩形/圆/透明底/非法 XML/文件）、自定义图标存取与覆盖系统图标、名称去扩展名、.url 图标解析与回退 |
| `tests\EffectTests.cs` | 13 | 8+ 个内置背景特效唯一 id/名称、最少数量的动态特效、默认/未知 id 回退、每个 PaintStatic 全屏不透明、动态帧随时间变化、异常/超大时间安全、损坏插件 DLL 不影响发现 |
| `tests\ExampleEffectTests.cs` | 6 | 编译并验证 `examples/effects/` 的 4 个示例特效：Id/DisplayName 唯一且不与内置冲突、静态帧全屏不透明、动态帧随时间变化且仍铺满、超大时间参数不抛异常 |
| `tests\SpaceTests.cs`（`/define:TESTHOOKS`） | 120 | 常用项存取/去重/上限 6/TryAdd、BuildSpace 两环（6 + 18）新半径与间距/避让/命中/空状态、边缘与角落可见槽位裁剪、第二层分页只切换窗口环而固定环不变、页面构建分类与精灵、空白长按以鼠标位置为圆心进入转盘空间、悬停常用文件夹展开、空白 1 秒退回、拖到窗口切换（测试记录句柄）、20 窗口情形下滚轮/PageUp/PageDown 翻页并在第 2 页切换窗口、拖到常用应用启动、角落第一层只显示部分前序常用项、悬停渐变动画进度与淡出、在展开后的新层级圆心处松开会直接打开该文件夹、离圆心远处松开仍取消、窗口图标左上角 × 命中与关闭、模拟浏览器标签页展开/选中/空白退回（TestWheelExpansion.TabMode，替掉已移除的内置 browser-tabs）、原地取消、空转盘空间、**转盘拓展全流程**（注册表解析/优先级去重、悬停窗口 0.5 秒展开第二层、IconPath 透传、拖到拓展项松开交给拓展 Activate 且不切窗不启动、空拓展退回空间且本手势不重试） |
| `tests\ExpansionTests.cs` | 35 | 转盘拓展注册表：无内置项（初始为空）、按进程名匹配、Find 大小写不敏感、Resolve(null)、插件 DLL 发现（Source/名称/优先级/同 DLL 多类）、损坏 DLL 不影响发现、同 Id 只留第一个、优先级高者胜出、Expand 返回 Title/IconPath/Data、Activate 收到负载、Reload 不重复、Expandable/IconPng/ExpandItem 默认与子层展开 |
| `tests\SvgTests.cs` | 27 | 根元素 fill/style 继承、currentColor 与 `color`、默认浅色填充、紧凑 arc 参数与后续子路径、CSS 优先级/后代/子选择器、带引号的渐变 url、symbol/use viewBox、clip-path、evenodd、嵌套 svg、data URI 图片、渐变缺失回退 |
| `tests\ShortcutTests.cs` | 6 | 文件夹快捷方式解析、文件快捷方式返回 null、失效/链式快捷方式 |
| `tests\DesktopIconTests.cs` | 60 | 多尺寸 ICO 结构、文件夹 desktop.ini 写入/替换/保留其余条目、只读属性、文件夹触碰刷新、原文件备份还原、快捷方式图标位置写入/恢复、重复应用只保留一份 IconResource、非法目标拒绝 |
| `tests\ShortcutArrowTests.cs`（`/define:TESTHOOKS`） | 31 | 透明多尺寸 ICO 结构、隐藏/恢复快捷方式箭头注册表与备份（含缺失值、无关值、重复开启幂等）、失败重启提示，以及转盘在隐藏模式下解析 `.lnk` 并去除箭头叠加层（使用临时测试注册表键，不会改动真实系统设置） |
| `tests\VisualHarness.cs` | 截图 | 离屏反射绘制 2560×1600@150%、1920×1080@100%、角落、贴边、多页、加载/错误/空状态与展开动画帧 |
| `tests\LoadProbe.cs` / `ShortcutProbe.cs` / `TestTool.cs` | — | 加载耗时探针、桌面快捷方式解析、桌面列表视图只读诊断/截图 |

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

# 布局单测
& $csc /nologo /target:exe /optimize+ /out:tests\bin\LayoutTests.exe /reference:System.Drawing.dll src\WheelLayout.cs tests\LayoutTests.cs
.\tests\bin\LayoutTests.exe

# 功能测试（SVG / 自定义图标 / 去后缀 / .url 图标）
& $csc /nologo /target:exe /optimize+ /debug- /out:tests\bin\FeatureTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Xml.dll /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" src\Native.cs src\AppLog.cs src\WheelLayout.cs src\FolderLoader.cs src\BrowserTabs.cs src\WheelSpace.cs src\PinCustomization.cs src\WheelExpansions.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs tests\FeatureTests.cs
.\tests\bin\FeatureTests.exe

# 转盘拓展插件加载测试（会临时用系统 csc 编译几个小插件 DLL 到系统临时目录）
& $csc /nologo /target:exe /optimize+ /debug- /out:tests\bin\ExpansionTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Xml.dll /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" src\Native.cs src\AppLog.cs src\WheelLayout.cs src\FolderLoader.cs src\BrowserTabs.cs src\WheelSpace.cs src\PinCustomization.cs src\WheelExpansions.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs tests\ExpansionTests.cs
.\tests\bin\ExpansionTests.exe

# SVG 渲染器测试
& $csc /nologo /target:exe /optimize+ /out:tests\bin\SvgTests.exe /reference:System.Drawing.dll /reference:System.Xml.dll src\SvgRenderer.cs tests\SvgTests.cs
.\tests\bin\SvgTests.exe

# 灰幕背景特效测试
& $csc /nologo /target:exe /optimize+ /out:tests\bin\EffectTests.exe /reference:System.Drawing.dll src\Native.cs src\AppLog.cs src\BackdropEffects.cs tests\EffectTests.cs
.\tests\bin\EffectTests.exe

# 四个示例特效源码测试（直接编译 examples\effects\*.cs，不写入用户插件目录）
& $csc /nologo /target:exe /optimize+ /debug- /out:tests\bin\ExampleEffectTests.exe /reference:System.dll /reference:System.Drawing.dll /reference:System.Xml.dll src\Native.cs src\AppLog.cs src\BackdropEffects.cs examples\effects\NebulaDriftEffect.cs examples\effects\FirefliesEffect.cs examples\effects\OceanTidesEffect.cs examples\effects\OrreryEffect.cs tests\ExampleEffectTests.cs
.\tests\bin\ExampleEffectTests.exe

# 快捷方式规则测试
& $csc /nologo /target:exe /optimize+ /out:tests\bin\ShortcutTests.exe /reference:System.dll /reference:System.Core.dll src\ShortcutResolver.cs tests\ShortcutTests.cs
.\tests\bin\ShortcutTests.exe

# 桌面图标应用/恢复测试（只在系统临时目录操作，不触碰真实桌面）
& $csc /nologo /target:exe /optimize+ /debug- /out:tests\bin\DesktopIconTests.exe /reference:System.dll /reference:System.Drawing.dll /reference:System.Xml.dll src\Native.cs src\AppLog.cs src\CustomIcons.cs src\SvgRenderer.cs src\ShortcutResolver.cs src\DesktopIconApplier.cs tests\DesktopIconTests.cs
.\tests\bin\DesktopIconTests.exe

# 快捷方式小箭头隐藏/恢复测试（TESTHOOKS；使用隔离的临时注册表键，不会改动真实系统设置）
& $csc /nologo /target:exe /optimize+ /debug- /win32manifest:src\app.manifest /define:TESTHOOKS /out:tests\bin\ShortcutArrowTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Xml.dll src\Native.cs src\AppLog.cs src\WheelLayout.cs src\FolderLoader.cs src\BrowserTabs.cs src\WheelSpace.cs src\PinCustomization.cs src\WheelExpansions.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs src\ShortcutArrowManager.cs tests\ShortcutArrowTests.cs /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll"
.\tests\bin\ShortcutArrowTests.exe

# 手势与多层测试（会短暂在真实屏幕显示灰色覆盖层，但不安装真实钩子；建议空闲时运行）
& $csc /nologo /target:exe /optimize+ /debug- /win32manifest:src\app.manifest /define:TESTHOOKS /out:tests\bin\GestureTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll src\Native.cs src\AppLog.cs src\AppSettings.cs src\DesktopListView.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs src\BackdropEffects.cs src\WheelLayout.cs src\FolderLoader.cs src\BrowserTabs.cs src\WheelSpace.cs src\PinCustomization.cs src\WheelExpansions.cs src\WheelForm.cs src\WheelController.cs /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" tests\GestureTests.cs
.\tests\bin\GestureTests.exe

# 转盘空间测试（TESTHOOKS；同样会短暂显示覆盖层）
& $csc /nologo /target:exe /optimize+ /debug- /win32manifest:src\app.manifest /define:TESTHOOKS /out:tests\bin\SpaceTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll src\Native.cs src\AppLog.cs src\AppSettings.cs src\DesktopListView.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs src\BackdropEffects.cs src\WheelLayout.cs src\FolderLoader.cs src\BrowserTabs.cs src\WheelSpace.cs src\PinCustomization.cs src\WheelExpansions.cs src\WheelForm.cs src\WheelController.cs /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" tests\SpaceTests.cs
.\tests\bin\SpaceTests.exe

# 网址常用项、默认/指定浏览器与图标测试
& $csc /nologo /target:exe /optimize+ /debug- /win32manifest:src\app.manifest /define:TESTHOOKS /out:tests\bin\WebLinksTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" src\Native.cs src\AppLog.cs src\AppSettings.cs src\DesktopListView.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs src\BackdropEffects.cs src\WheelLayout.cs src\FolderLoader.cs src\BrowserTabs.cs src\WheelSpace.cs src\PinCustomization.cs src\WheelExpansions.cs src\WheelForm.cs src\WheelController.cs tests\WebLinksTests.cs
.\tests\bin\WebLinksTests.exe

# 常用项自定义名称/图标、SVG 图标库与图标仓库测试
& $csc /nologo /target:exe /optimize+ /debug- /win32manifest:src\app.manifest /define:TESTHOOKS /out:tests\bin\PinCustomizationTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /reference:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" src\Native.cs src\AppLog.cs src\AppSettings.cs src\DesktopListView.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs src\BackdropEffects.cs src\WheelLayout.cs src\FolderLoader.cs src\BrowserTabs.cs src\WheelSpace.cs src\PinCustomization.cs src\WheelExpansions.cs src\WheelForm.cs src\WheelController.cs src\DesktopIconApplier.cs tests\PinCustomizationTests.cs
.\tests\bin\PinCustomizationTests.exe
```

> `tests\fixtures` 包含 `many`（125 项）、`small9`（9 项）、`empty`（空目录）测试夹具，均为普通测试文件，可删除或重建。多层手势测试会在系统临时目录动态创建嵌套文件夹与 .lnk 并在结束后清理。

## 🔒 隐私

程序默认仅在启动时静默访问 GitHub Releases 检查主程序更新（可在「更新与下载」关闭），并在你打开「更新与下载」页时拉取 GitHub 上的插件目录；只有点击更新、安装所选插件或主动点击外部链接时才会下载对应文件或交给浏览器，不启用 Token、不上传遥测或个人信息，下载的 DLL 会做 SHA-256 校验。四个示例特效本身不联网；除你主动选择上传的 SVG 或图片外不读取文件内容；只枚举项目名称/图标，读取 .url 的 IconFile 指向与文件夹快捷方式目标并按需启动；转盘空间会读取已打开窗口的标题与对应进程路径（仅用于显示图标、切换窗口，以及给转盘拓展提供 `ProcessName/ProcessPath/WindowTitle` 等上下文）；转盘空间的浏览器标签页通过 Windows UI Automation 读取打开的浏览器标签标题并在你选择时选中对应标签；仅在本机注册表保存「是否启用」「开机自启」「灰幕背景特效」「空白处长按转盘空间」「隐藏快捷方式小箭头」「启动时检查更新」「自动更新」等用户设置，小箭头隐藏的原值备份与临时透明图标保存在本地 `%LOCALAPPDATA%\DesktopTurntable\no-shortcut-arrow.ico`，以及当前用户下的「更改图标」和「固定到转盘」右键菜单；常用项路径/网址保存在本地 `%LOCALAPPDATA%\DesktopTurntable\space.txt`，常用项自定义显示名称与图标引用保存在同目录的 `space.txt.meta`；自定义图标保存在本地 `%LOCALAPPDATA%\DesktopTurntable\icons`，其中可复用的 SVG 图标仓库在 `icons\library`（同名索引 `names.tsv`）；特效插件从 `%LOCALAPPDATA%\DesktopTurntable\effects` 的 DLL 加载，转盘拓展插件从 `%LOCALAPPDATA%\DesktopTurntable\expansions` 的 DLL 加载（都仅在你主动放入并重载/下次进入转盘时）；仅在你点击「保存/恢复默认图标」或「自定义图标 → 绑定」时会改动对应文件夹的 `desktop.ini`（及只读属性）、对应 `.lnk` 的图标位置或 `.url` 的 `IconFile` / `IconIndex`；普通文件本身不会被修改，只会在你确认后创建桌面快捷方式；日志只写在 `%LOCALAPPDATA%\DesktopTurntable\log.txt`（设置环境变量 `DESKTOP_TURNTABLE_DEBUG=1` 时才会写入调试日志）。

> 隐私补充：网址常用项只有在你选中网址并松开左键时才交给系统默认浏览器或控制面板中指定的浏览器程序打开；程序本身不访问网络、不读取网页内容。指定的浏览器仅保存为本机注册表 `HKCU\Software\DesktopTurntable\PreferredBrowser`，可随时点「使用系统默认」清除。

## 📄 License

[MIT](LICENSE) © 2026 MoXiaobai1412
