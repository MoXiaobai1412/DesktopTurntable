<div align="center">

# 🌀 桌面转盘 · DesktopTurntable

**长按桌面文件夹 0.5 秒，把文件夹变成围绕图标展开的环形转盘**

[![Windows 11](https://img.shields.io/badge/Windows-11-0078D4?logo=windows11&logoColor=white)](#)
[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?logo=dotnet&logoColor=white)](#)
[![C# 5.0](https://img.shields.io/badge/C%23-5.0-239120?logo=csharp&logoColor=white)](#)
[![EXE 108.5 KB](https://img.shields.io/badge/EXE-108.5%20KB-22c55e)](#)
[![License MIT](https://img.shields.io/badge/License-MIT-yellow)](LICENSE)

![桌面转盘预览](docs/screenshots/preview.png)

</div>

> 一个常驻系统托盘的 Windows 11 桌面小工具。
> 在桌面**文件夹图标**（或指向文件夹的**快捷方式**）上按住鼠标左键 **0.5 秒**，全屏灰幕淡入，文件夹内容围绕该图标向外展开成 1–3 层环形转盘；**按住拖到某个项目上松开**即可启动，在空白处 / 原地松开，或按 Esc / 点右键即退出。

## ✨ 特性

- **长按触发，圆心跟随**：0.5 秒长按判定，转盘圆心就是当前文件夹图标在桌面上的位置，而不是屏幕中心。
- **位置自适应**：圆心在屏幕中心时每页最多 **48** 个槽位（8 + 16 + 24）；贴边约剩一半（约 27），角落约剩 1/4（约 16），自动裁掉会出屏或压住标题/提示的槽位。
- **最多 3 层，滚轮翻页**：本页 ≤ 8 项 1 层、≤ 24 项 2 层、超过则 3 层；放不下的项目用**鼠标滚轮 / PageUp / PageDown** 翻页。
- **图标 + 名称**：每个图标下方显示文件名（过长自动省略），悬停项高亮并显示完整名称。
- **丝滑展开**：灰幕约 0.15 秒淡入，项目从文件夹图标中心由内环到外环依次扩散到位（约 0.32 秒缓出），随后保持静态简约画面。
- **极轻量**：单文件 exe 约 **108.5 KB**，只依赖系统自带的 .NET Framework 4.8；空闲常驻内存约 **33 MB**，转盘只在按住期间显示，退出即释放图标位图。
- **安全克制**：不安装驱动、不需要管理员权限、不联网、不上传数据；读取或启动失败只写本地日志并气泡提示，不崩溃。

## 📥 下载与运行

1. 下载 [`dist/DesktopTurntable.exe`](dist/DesktopTurntable.exe)（或从 [Releases](../../releases) 下载）。
2. 双击运行，托盘出现转盘图标即已就绪（首次启动会有气泡提示）。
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
4. 转盘打开后可用 **鼠标滚轮 / PageUp / PageDown** 翻页。
5. 按下 0.5 秒之前移动鼠标（超过约 4 像素）或松开左键不会触发转盘，正常桌面操作不受影响。

| 操作 | 效果 |
| --- | --- |
| 长按桌面文件夹 / 文件夹快捷方式 0.5 秒 | 进入转盘模式 |
| 按住拖到图标或名称上松开 | 启动高亮项目 |
| 在空白处或原地松开 | 退出，不启动 |
| Esc / 右键 | 退出，不启动 |
| 滚轮 / PageUp / PageDown | 上一页 / 下一页 |
| 转盘打开前移动或松开 | 取消触发，按普通桌面操作处理 |

### 展开动效

| 单环 + 悬停高亮 | 从图标中心扩散（中间帧） | 多环多页（125 项） | 圆心在角落（约 1/4 区域） |
| :-: | :-: | :-: | :-: |
| ![单环悬停](docs/screenshots/hover.png) | ![展开中间帧](docs/screenshots/reveal.png) | ![多环多页](docs/screenshots/preview.png) | ![角落布局](docs/screenshots/corner.png) |

> 以上截图由离屏渲染生成（2560×1600 @150%）。

## 🌀 圆心、层数与分页

- 转盘**最多 3 层**，环容量分别为 **8 / 16 / 24** 个槽位：
  - 本页项目 ≤ 8 → 1 层；≤ 24 → 2 层；> 24 → 3 层。
- **圆心 = 文件夹图标中心**，直接复用在桌面上的位置；转盘半径固定，屏幕边缘只保留能完整放下「图标 + 名称」的槽位。
- 容量随位置变化（以 2560×1600 @150% 为例，其他分辨率按比例自适应）：

| 圆心位置 | 每页槽位 | 125 项时页数 |
| --- | --- | --- |
| 屏幕中心 / 桌面中部（如小说、需求文档） | 48（8 + 16 + 24） | 3 页 |
| 靠近屏幕左右/上下边缘 | 约 27 | 5 页 |
| 屏幕角落 | 约 16 | 8 页 |

- 一页放不下的项目通过**滚轮 / PageUp / PageDown** 分页浏览，标题显示「第 p / P 页」，末页为剩余项目。
- 为避免遮挡，可见槽位会避开顶部标题胶囊和底部提示胶囊区域；边角处中央圆盘也会自动收小，保证完整显示在屏内。

## 🧰 托盘菜单

右键托盘图标：

- **启用长按转盘**：临时开关长按触发（保存在 `HKCU\Software\DesktopTurntable\Enabled`）。
- **开机自动启动**：写入/移除 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 的 `DesktopTurntable` 值。
- **使用说明**：弹出简要操作说明（双击托盘图标同效）。
- **退出**：结束程序并释放鼠标 / 键盘钩子。

## 📌 范围与限制

- 仅对桌面（当前用户桌面与公共桌面）上**直接放置的真实文件夹**与**指向文件夹的快捷方式（.lnk）**生效；普通文件、回收站 / 此电脑等虚拟图标、以及指向文件/程序/网址的快捷方式不触发。
- 只展示文件夹的**顶层项目**，不递归子文件夹；隐藏 / 系统项目（如 `desktop.ini`）会被跳过。
- 空文件夹也会进入灰幕，提示「空文件夹，松开退出」，松开即退出。
- 仅支持 Windows 11（依赖 .NET Framework 4.8、资源管理器桌面列表视图和系统图像列表接口）。
- 多显示器时，灰幕与转盘显示在文件夹图标所在的那块显示器上。
- 鼠标 / 键盘监听使用低级钩子，仅用于判定长按与转盘手势；转盘处于展开状态时不会阻止鼠标移动。

## 🔨 从源码构建

要求：Windows 11 自带的 .NET Framework 4.x（使用系统自带的 C# 5 编译器 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，**无需安装 .NET SDK**）。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

输出 `dist\DesktopTurntable.exe`（`/target:winexe /platform:anycpu /optimize+ /debug-`，PerMonitorV2 DPI 感知，嵌入图标与清单）。

- 修改图标：运行 `powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1` 重新生成 `assets\app.ico`。
- 构建前请先退出正在运行的旧版程序，否则 csc 会因 exe 被占用而失败（CS0016）。

## 📁 项目结构

```
DesktopTurntable/
├─ dist/DesktopTurntable.exe    可直接运行的成品
├─ build.ps1                    一键构建脚本
├─ assets/app.ico               应用图标
├─ tools/make-icon.ps1          图标生成脚本
├─ docs/screenshots/            README 截图
├─ src/
│  ├─ Program.cs                入口、单实例互斥、异常兜底
│  ├─ TrayContext.cs            托盘图标与菜单、气泡提示、使用说明
│  ├─ WheelController.cs        独立转盘线程：低级鼠标/键盘钩子、长按判定、拖拽/悬停/释放手势、后台加载与翻页、启动
│  ├─ DesktopListView.cs        定位桌面 SysListView32、跨进程读取命中项文本与图标中心、解析真实桌面文件夹与快捷方式
│  ├─ ShortcutResolver.cs       解析 .lnk 目标：仅目标本身是文件夹（含链式）时返回该文件夹
│  ├─ WheelLayout.cs            纯几何：圆心、1–3 层环、按位置裁剪槽位、分页容量、命中测试
│  ├─ FolderLoader.cs           目录枚举/排序、系统 JUMBO 图标提取、圆角底座+名称精灵缓存
│  ├─ WheelForm.cs              GDI+ 渲染：灰幕、引导环、精灵、展开动画、悬停高亮、标题/提示胶囊
│  ├─ Native.cs                 Win32 P/Invoke、COM 图像列表接口、结构体
│  ├─ AppLog.cs / AppSettings.cs 日志与注册表设置
│  └─ app.manifest              PerMonitorV2 DPI 感知、Win10/11 兼容标记
└─ tests/                       单元测试、手势测试、视觉离屏渲染与夹具
```

## ✅ 测试

测试直接在 `tests\` 下，无需额外测试框架，使用系统 csc 编译：

| 测试 | 断言 | 覆盖内容 |
| --- | --- | --- |
| `tests\LayoutTests.cs` | 798 | 环数阈值、槽位分配、中心/四角/四边可见容量、不越界、命中测试、标题/提示避让、精灵尺寸 |
| `tests\GestureTests.cs`（`/define:TESTHOOKS`） | 79 | 0.5 秒阈值、中心/角落容量、悬停高亮、鼠标移动/抬起放行与按键状态、拖到图标启动、原地/空白/右键/Esc 取消、滚轮/PgUp/PgDn 翻页、提前移动/释放取消、禁用开关、空文件夹、跨页启动 |
| `tests\ShortcutTests.cs` | 6 | 文件夹快捷方式解析、文件快捷方式返回 null、失效/链式快捷方式 |
| `tests\VisualHarness.cs` | 截图 | 离屏反射绘制 2560×1600@150%、1920×1080@100%、角落、贴边、多页、加载/错误/空状态与展开动画帧 |
| `tests\LoadProbe.cs` / `ShortcutProbe.cs` / `TestTool.cs` | — | 加载耗时探针、桌面快捷方式解析、桌面列表视图只读诊断/截图 |

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

# 布局单测
& $csc /nologo /target:exe /optimize+ /out:tests\bin\LayoutTests.exe /reference:System.Drawing.dll src\WheelLayout.cs tests\LayoutTests.cs
.\tests\bin\LayoutTests.exe

# 快捷方式规则测试
& $csc /nologo /target:exe /optimize+ /out:tests\bin\ShortcutTests.exe /reference:System.dll /reference:System.Core.dll src\ShortcutResolver.cs tests\ShortcutTests.cs
.\tests\bin\ShortcutTests.exe

# 手势测试（会短暂在真实屏幕显示灰色覆盖层，但不安装真实钩子；建议空闲时运行）
& $csc /nologo /target:exe /optimize+ /debug- /win32manifest:src\app.manifest /define:TESTHOOKS /out:tests\bin\GestureTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll src\Native.cs src\AppLog.cs src\DesktopListView.cs src\ShortcutResolver.cs src\WheelLayout.cs src\FolderLoader.cs src\WheelForm.cs src\WheelController.cs tests\GestureTests.cs
.\tests\bin\GestureTests.exe
```

> `tests\fixtures\` 包含 `many`（125 项）、`small9`（9 项）、`empty`（空目录）测试夹具，均为普通测试文件，可删除或重建。

## 🔒 隐私

程序不联网、不上传任何数据；不读取文件内容，只枚举项目名称/图标并按需启动；仅在本机注册表保存「是否启用」和「开机自启」两个设置；日志只写在 `%LOCALAPPDATA%\DesktopTurntable\log.txt`（设置环境变量 `DESKTOP_TURNTABLE_DEBUG=1` 时才会写入调试日志）。

## 📄 License

[MIT](LICENSE) © 2026 MoXiaobai1412
