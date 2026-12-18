<div align="center">

# 🌀 桌面转盘 · DesktopTurntable

**长按桌面文件夹 0.5 秒，把文件夹变成围绕图标展开的环形转盘；悬停子文件夹还能一层层往里展开**

[![Windows 11](https://img.shields.io/badge/Windows-11-0078D4?logo=windows11&logoColor=white)](#)
[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?logo=dotnet&logoColor=white)](#)
[![C# 5.0](https://img.shields.io/badge/C%23-5.0-239120?logo=csharp&logoColor=white)](#)
[![EXE 167 KB](https://img.shields.io/badge/EXE-167%20KB-22c55e)](#)
[![License MIT](https://img.shields.io/badge/License-MIT-yellow)](LICENSE)

![桌面转盘预览](docs/screenshots/preview.png)

</div>

> 一个常驻系统托盘的 Windows 11 桌面小工具。
> 在桌面**文件夹图标**（或指向文件夹的**快捷方式**）上按住鼠标左键 **0.5 秒**，全屏灰幕淡入，文件夹内容围绕该图标向外展开成 1–3 层环形转盘；**按住拖到某个项目上松开**即可启动，在空白处 / 原地松开，或按 Esc / 点右键即退出。
> 转盘展开期间，把鼠标停在任意**子文件夹 / 文件夹快捷方式**上 0.5 秒，就会在鼠标所在位置展开下一层；在空白处停 1 秒则退回上一层，层数不限。

## ✨ 特性

- **长按触发，圆心跟随**：0.5 秒长按判定，转盘圆心就是当前文件夹图标在桌面上的位置，而不是屏幕中心。
- **多层深入（不限层数）**：第 1 层里把鼠标停在子文件夹或指向文件夹的快捷方式上 0.5 秒 → 以当前鼠标位置为圆心展开该文件夹，上一层自动隐入灰幕之下；在空白处停 1 秒退回上一层；每层都能独立翻页。
- **位置自适应**：圆心在屏幕中心时每页最多 **48** 个槽位（8 + 16 + 24）；贴边约剩一半（约 27），角落约剩 1/4（约 16），自动裁掉会出屏或压住标题/提示的槽位。
- **单层最多 3 层环，滚轮翻页**：本页 ≤ 8 项 1 环、≤ 24 项 2 环、超过则 3 环；放不下的项目用**鼠标滚轮 / PageUp / PageDown** 翻页。
- **图标 + 名称**：每个图标下方显示名称（自动去掉 `.lnk`、`.url`、`.docx` 等扩展名，过长自动省略），悬停项高亮并显示完整名称。
- **.url 快捷方式图标**：自动读取 `.url` 里的 `IconFile` / `IconIndex` 并显示对应程序图标，取不到时回退系统图标。
- **自定义文件夹图标（SVG）**：右键桌面文件夹或文件夹快捷方式 →「更改图标」，粘贴一段 SVG 代码或选择 `.svg` 文件；保存后**桌面上的实际图标和转盘里的图标会一起替换**，随时可「恢复默认图标」。窗口会在任务栏显示独立按钮。
- **丝滑简约**：灰幕约 0.15 秒淡入，项目从文件夹图标中心由内环到外环依次扩散到位（约 0.32 秒缓出），随后保持静态简约画面。
- **极轻量**：单文件 exe 约 **167 KB**，只依赖系统自带的 .NET Framework 4.8；空闲常驻内存约 **33 MB**，转盘只在按住期间显示，退出或退回上一层即释放相应图标位图。
- **安全克制**：不安装驱动、不需要管理员权限、不联网、不上传数据；读取或启动失败只写本地日志并气泡提示，不崩溃。

## 📥 下载与运行

1. 下载 [`dist/DesktopTurntable.exe`](dist/DesktopTurntable.exe)（或从 [Releases](../../releases) 下载）。
2. 双击运行，托盘出现转盘图标即已就绪（首次启动会有气泡提示；同时自动注册右键菜单「更改图标」）。
3. 右键托盘图标可勾选 **开机自动启动**。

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
5. **多层展开**：保持按住，把鼠标移到某个子文件夹或指向文件夹的快捷方式图标/名称上停住 **0.5 秒** → 以当前鼠标位置为圆心展开这个子文件夹；重复即可无限深入。把鼠标移到空白处停 **1 秒** → 退回上一层（恢复到离开时的页码），继续在空白处停 1 秒可继续退回；回到第 1 层后不会自动退出，仍需松开左键才会结束手势。
6. 按下 0.5 秒之前移动鼠标（超过约 4 像素）或松开左键不会触发转盘，正常桌面操作不受影响。
7. **更改图标**：右键桌面上的文件夹或文件夹快捷方式 → **更改图标**（Windows 11 默认右键菜单里在「显示更多选项」下）→ 在弹出的窗口里粘贴 SVG 代码或点「选择 SVG 文件…」→「保存」。保存后桌面上显示的图标和转盘里的图标都会换成新图标；窗口会在任务栏显示单独按钮并自动切到前台。文件夹的桌面图标会被资源管理器缓存，保存/恢复后程序会询问是否立即重启资源管理器刷新（会关闭已打开的文件夹窗口）；快捷方式图标会立刻更新。再次打开可修改或「恢复默认图标」（同时还原桌面图标）。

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

## 🖼 自定义图标（SVG）

- 入口：右键桌面文件夹或文件夹快捷方式 →「更改图标」。仅对文件夹或目标为文件夹的快捷方式显示有效结果（其他对象会提示不支持）。编辑窗口固定显示在任务栏（独立按钮）并在打开时自动切到前台。
- 方式一：直接粘贴 SVG 代码（`<svg …>…</svg>`）；方式二：点「选择 SVG 文件…」载入 `.svg` 文件（≤ 800 KB）。窗口内实时预览。
- 保存时会同时做三件事：① 保存 SVG 供转盘渲染；② 生成包含 16 / 20 / 24 / 32 / 40 / 48 / 64 / 128 / 256 px 九种尺寸的 `.ico`；③ 应用到真实桌面图标：
  - **真实文件夹**：在其 `desktop.ini` 的 `[.ShellClassInfo]` 中写入 `IconResource=<图标路径>,0`（保留其余条目），并给文件夹加上「只读」属性——这是资源管理器识别自定义文件夹图标所必需的；`desktop.ini` 按隐藏 + 系统 + 存档属性保存。写入后会轻微触碰该文件夹以让资源管理器重新读取 `desktop.ini`。
  - **文件夹快捷方式 (.lnk)**：改写该 `.lnk` 的图标位置（`IShellLinkW.SetIconLocation` 指向生成的 `.ico`），不会改动目标文件夹本身。
  - 最后通过 `SHChangeNotify` 通知外壳刷新。实测资源管理器**不会**因外部修改 `desktop.ini` 而立即刷新文件夹桌面图标（通知、F5、刷新桌面消息均无效），因此保存/恢复文件夹图标后，窗口会询问是否立即重启 `explorer.exe` 让新图标马上生效；选「否」则会在下次登录/资源管理器重启后生效。快捷方式图标会立即刷新。
- 恢复默认图标：还原应用前的状态——文件夹恢复原来的 `desktop.ini`（若原本没有则删除）与原始文件夹属性；快捷方式恢复原来的图标位置；同时删除生成的 `.ico` 与 SVG。
- 图标独立保存：真实文件夹按文件夹路径保存；通过快捷方式修改时按快捷方式（`.lnk`）路径单独保存，不改动目标文件夹本身。
- 存储位置：`%LOCALAPPDATA%` + `DesktopTurntable\icons\<SHA1(路径)>.svg`、同哈希的 `.ico`，以及保存原图标状态的 `.restore` / `.desktop.ini` 备份文件。直接删除这些文件不会自动还原桌面图标，请使用窗口里的「恢复默认图标」。
- 渲染为内置的轻量 SVG 光栅化器（无第三方库，离线运行）：支持常见形状（path / rect / circle / ellipse / line / polyline / polygon，含紧凑 arc 参数）、`<g>` 分组、`<use>`/`<symbol>`、嵌套 `<svg>` 的 `viewBox`、`transform`、填充/描边/透明度/虚线/`fill-rule=evenodd`、线性/径向渐变（`url(#id)` 与 `url('#id')`）、`style` 属性与 `<style>` CSS（标签/类/ID 复合选择器、后代与 `>` 子选择器，按 specificity 覆盖 presentation 属性）、`clip-path`、`<image>` 的 `data:` 内嵌图片（位图与 SVG）、以及 `currentColor`。为了在深色转盘里可见，**未指定 `fill` 或使用 `currentColor` 的图形会以浅色（默认白色）渲染**，设置 `color` 属性可改变 `currentColor`。**不支持** `<text>` 文字、滤镜、`mask`、`pattern`、动画、外部图片/字体引用；无法识别的填充会回退为当前颜色而不是消失。SVG 在 8–256 px 下按正方形渲染，透明背景。
- 修改或删除 SVG 后无需重启程序：下次展开转盘（或重新加载该页）时重新读取并渲染。

## 🧰 托盘菜单与右键菜单

右键托盘图标：

- **启用长按转盘**：临时开关长按触发（保存在 `HKCU\Software\DesktopTurntable\Enabled`）。
- **开机自动启动**：写入/移除 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 的 `DesktopTurntable` 值。
- **使用说明**：弹出简要操作说明（双击托盘图标同效）。
- **退出**：结束程序并释放鼠标 / 键盘钩子。

右键桌面文件夹 / 文件夹快捷方式：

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
├─ assets/app.ico               应用图标
├─ tools/make-icon.ps1          图标生成脚本
├─ docs/screenshots/            README 截图
├─ src/
│  ├─ Program.cs                入口（含 --change-icon 模式）、单实例互斥、异常兜底、右键菜单注册
│  ├─ TrayContext.cs            托盘图标与菜单、气泡提示、使用说明
│  ├─ WheelController.cs        独立转盘线程：低级钩子、长按判定、多层悬停展开/空白退回、翻页、后台加载、启动
│  ├─ DesktopListView.cs        定位桌面 SysListView32、跨进程读取命中项文本与图标中心、解析桌面文件夹/快捷方式/源路径
│  ├─ ShortcutResolver.cs       解析 .lnk 目标：仅目标本身是文件夹（含链式）时返回该文件夹
│  ├─ WheelLayout.cs            纯几何：圆心、1–3 环、按位置裁剪槽位、分页容量、命中测试
│  ├─ FolderLoader.cs           目录枚举/排序、名称去扩展名、.url 图标解析、自定义图标优先、系统 JUMBO 图标与精灵缓存
│  ├─ WheelForm.cs              GDI+ 渲染：灰幕、引导环、精灵、展开动画、多层切换、悬停高亮、标题/提示胶囊
│  ├─ SvgRenderer.cs            纯 C# 轻量 SVG 光栅化器
│  ├─ CustomIcons.cs            自定义 SVG 图标的存取（%LOCALAPPDATA%\DesktopTurntable\icons）
│  ├─ DesktopIconApplier.cs     生成多尺寸 .ico 并应用到真实桌面图标（desktop.ini / .lnk），支持备份与恢复
│  ├─ IconDialog.cs             「更改图标」窗口：SVG 代码粘贴/文件选择/预览/保存/恢复默认，任务栏可见
│  ├─ ShellIntegration.cs       写入 HKCU 文件夹与 .lnk 的「更改图标」上下文菜单
│  ├─ Native.cs                 Win32 P/Invoke、ExtractIconEx、COM 图像列表接口、结构体
│  ├─ AppLog.cs / AppSettings.cs 日志与注册表设置
│  └─ app.manifest              PerMonitorV2 DPI 感知、Win10/11 兼容标记
└─ tests/                       单元测试、手势测试、功能测试、视觉离屏渲染与夹具
```

## ✅ 测试

测试直接在 `tests\` 下，无需额外测试框架，使用系统 csc 编译：

| 测试 | 断言 | 覆盖内容 |
| --- | --- | --- |
| `tests\LayoutTests.cs` | 798 | 环数阈值、槽位分配、中心/四角/四边可见容量、不越界、命中测试、标题/提示避让、精灵尺寸 |
| `tests\GestureTests.cs`（`/define:TESTHOOKS`） | 102 | 0.5 秒阈值、中心/角落容量、悬停高亮、鼠标移动/抬起放行与按键状态、拖到图标启动、原地/空白/右键/Esc 取消、滚轮/PgUp/PgDn 翻页、提前移动/释放取消、禁用开关、空文件夹、跨页启动、多层：悬停子文件夹/文件夹快捷方式 0.5 秒在鼠标位置展开、空白 1 秒退回、层内翻页、深层启动、层级栈清理 |
| `tests\FeatureTests.cs` | 31 | SVG 渲染（矩形/圆/透明底/非法 XML/文件）、自定义图标存取与覆盖系统图标、名称去扩展名、.url 图标解析与回退 |
| `tests\SvgTests.cs` | 27 | 根元素 fill/style 继承、currentColor 与 `color`、默认浅色填充、紧凑 arc 参数与后续子路径、CSS 优先级/后代/子选择器、带引号的渐变 url、symbol/use viewBox、clip-path、evenodd、嵌套 svg、data URI 图片、渐变缺失回退 |
| `tests\ShortcutTests.cs` | 6 | 文件夹快捷方式解析、文件快捷方式返回 null、失效/链式快捷方式 |
| `tests\DesktopIconTests.cs` | 60 | 多尺寸 ICO 结构、文件夹 desktop.ini 写入/替换/保留其余条目、只读属性、文件夹触碰刷新、原文件备份还原、快捷方式图标位置写入/恢复、重复应用只保留一份 IconResource、非法目标拒绝 |
| `tests\VisualHarness.cs` | 截图 | 离屏反射绘制 2560×1600@150%、1920×1080@100%、角落、贴边、多页、加载/错误/空状态与展开动画帧 |
| `tests\LoadProbe.cs` / `ShortcutProbe.cs` / `TestTool.cs` | — | 加载耗时探针、桌面快捷方式解析、桌面列表视图只读诊断/截图 |

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

# 布局单测
& $csc /nologo /target:exe /optimize+ /out:tests\bin\LayoutTests.exe /reference:System.Drawing.dll src\WheelLayout.cs tests\LayoutTests.cs
.\tests\bin\LayoutTests.exe

# 功能测试（SVG / 自定义图标 / 去后缀 / .url 图标）
& $csc /nologo /target:exe /optimize+ /debug- /out:tests\bin\FeatureTests.exe /reference:System.dll /reference:System.Drawing.dll /reference:System.Xml.dll src\Native.cs src\AppLog.cs src\WheelLayout.cs src\FolderLoader.cs src\CustomIcons.cs src\SvgRenderer.cs tests\FeatureTests.cs
.\tests\bin\FeatureTests.exe

# SVG 渲染器测试
& $csc /nologo /target:exe /optimize+ /out:tests\bin\SvgTests.exe /reference:System.Drawing.dll /reference:System.Xml.dll src\SvgRenderer.cs tests\SvgTests.cs
.\tests\bin\SvgTests.exe

# 快捷方式规则测试
& $csc /nologo /target:exe /optimize+ /out:tests\bin\ShortcutTests.exe /reference:System.dll /reference:System.Core.dll src\ShortcutResolver.cs tests\ShortcutTests.cs
.\tests\bin\ShortcutTests.exe

# 桌面图标应用/恢复测试（只在系统临时目录操作，不触碰真实桌面）
& $csc /nologo /target:exe /optimize+ /debug- /out:tests\bin\DesktopIconTests.exe /reference:System.dll /reference:System.Drawing.dll /reference:System.Xml.dll src\Native.cs src\AppLog.cs src\CustomIcons.cs src\SvgRenderer.cs src\ShortcutResolver.cs src\DesktopIconApplier.cs tests\DesktopIconTests.cs
.\tests\bin\DesktopIconTests.exe

# 手势与多层测试（会短暂在真实屏幕显示灰色覆盖层，但不安装真实钩子；建议空闲时运行）
& $csc /nologo /target:exe /optimize+ /debug- /win32manifest:src\app.manifest /define:TESTHOOKS /out:tests\bin\GestureTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll src\Native.cs src\AppLog.cs src\DesktopListView.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs src\WheelLayout.cs src\FolderLoader.cs src\WheelForm.cs src\WheelController.cs tests\GestureTests.cs
.\tests\bin\GestureTests.exe
```

> `tests\fixtures` 包含 `many`（125 项）、`small9`（9 项）、`empty`（空目录）测试夹具，均为普通测试文件，可删除或重建。多层手势测试会在系统临时目录动态创建嵌套文件夹与 .lnk 并在结束后清理。

## 🔒 隐私

程序不联网、不上传任何数据；不读取文件内容，只枚举项目名称/图标，读取 .url 的 IconFile 指向与文件夹快捷方式目标并按需启动；仅在本机注册表保存「是否启用」「开机自启」两个设置，以及当前用户下的「更改图标」右键菜单；自定义图标保存在本地 `%LOCALAPPDATA%\DesktopTurntable\icons`；仅在你点击「保存/恢复默认图标」时会改动对应文件夹的 `desktop.ini`（及只读属性）或对应 `.lnk` 的图标位置；日志只写在 `%LOCALAPPDATA%\DesktopTurntable\log.txt`（设置环境变量 `DESKTOP_TURNTABLE_DEBUG=1` 时才会写入调试日志）。

## 📄 License

[MIT](LICENSE) © 2026 MoXiaobai1412
