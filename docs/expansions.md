# 🧩 转盘拓展开发文档（Wheel Expansion）

转盘空间的外环原本只能“拖到窗口上松开 → 切换窗口”；浏览器窗口还能停 0.5 秒展开标签页。
**转盘拓展（Wheel Expansion）** 把这套“悬停外环窗口 0.5 秒 → 在该窗口下方展开第二层 → 拖到某一项上松开”的能力做成了通用扩展点：

- 同一个窗口槽位，只要有一个拓展的 `Matches` 返回 `true`，悬停 0.5 秒就会展开由这个拓展提供的第二层；
- “针对不同软件定制不同拓展”通过**每个拓展自己判断窗口属于哪个软件**实现（看进程名、进程路径、窗口标题等）；
- 随程序发布的 Chrome / Edge 标签页与收藏夹插件、资源管理器文件夹窗口插件，以及 QQ 音乐插件，都是用同一套接口写的普通 DLL 插件（见 3.5 节）；程序本身不再内置任何转盘拓展。

> 前提：拓展只作用于**转盘空间的外环窗口槽位**（第二层）；普通文件夹转盘的子文件夹展开、转盘空间内环的常用文件夹展开不受影响。

---

## 1. 用户侧工作流程

1. 在桌面空白处长按 0.5 秒进入**转盘空间**。外环是当前已打开的应用窗口。
2. 把鼠标停在某个窗口槽位上（不用松开左键）**0.5 秒**：
   - 打开转盘空间时程序已经为每个窗口问过所有拓展“你管这个窗口吗”（`Matches`），选出了优先级最高的一个；
   - 命中后，鼠标处（当前圆心）会展开该拓展的**第二层**：标题是窗口标题（为空时用拓展的显示名），项目来自 `Expand` 的返回值。
3. 在这一层里可以继续悬停/翻页/拖拽，操作与普通转盘一致：
   - 拖到某一项上松开左键 → 调用该拓展的 `Activate(context, item)`，`item.Data` 就是展开时放进去的对象；
   - 停在空白处 1 秒 → 退回转盘空间，继续停在空白处可继续退回；Esc / 右键 / 空白处松开 → 退出整个转盘空间；
   - 在第二层的圆心处松开会切到**原来那个窗口**；
   - 项目多于单页容量时可用滚轮 / PageUp / PageDown 翻页。
4. 如果 `Expand` 返回 `null`、空列表，或返回的项过滤后没有可见标题：
   - 不会显示空气泡，而是自动退回转盘空间；
   - 这一轮手势里**不再重复对同一个窗口尝试**这个拓展（避免反复“打开又关闭”）。重新进入转盘空间会重新尝试。
5. 没有匹配的窗口保持原样：悬停 0.5 秒没有任何展开，拖到上面松开就是普通的切换窗口。

---

## 2. 快速上手：最小可运行插件

一个插件就是一个 **.NET Framework 4.x（C# 5 语法）** 类库 DLL，里面有一个**公开、非抽象、带无参构造函数**的类继承 `DesktopTurntable.WheelExpansion`。

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using DesktopTurntable;

public sealed class NotepadExpansion : WheelExpansion
{
    public override string Id { get { return "my-notepad"; } }          // 唯一 id（不区分大小写）
    public override string DisplayName { get { return "记事本 · 快捷操作"; } }

    // 只有记事本窗口才展开
    public override bool Matches(WheelExpansionContext context)
    {
        return context != null &&
               string.Equals(context.ProcessName, "notepad.exe", StringComparison.OrdinalIgnoreCase);
    }

    // 返回第二层要显示的项目（最多 60 项，Title 为空会被跳过）
    public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
    {
        List<WheelExpansionItem> items = new List<WheelExpansionItem>();
        WheelExpansionItem it = new WheelExpansionItem();
        it.Title = "打开记事本所在位置";
        it.IconPath = context.ProcessPath;       // 可选，不填默认用窗口程序图标
        it.Data = "open-folder";                  // 任意对象，Activate 时原样拿回
        items.Add(it);
        return items;
    }

    // 用户松开在某一项上时调用；item.Data 就是上面放的对象
    public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
    {
        if (!object.Equals(item != null ? item.Data : null, "open-folder")) return;
        Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + context.ProcessPath + "\"")
        { UseShellExecute = true });
    }
}
```

完整、可直接使用的示例见 [`examples\MyExpansion.cs`](../examples/MyExpansion.cs)（针对 `explorer.exe` 窗口展开本机磁盘列表，松开在磁盘上即在资源管理器中打开）。

真实软件示例见 [`examples\QqMusicExpansion.cs`](../examples\QqMusicExpansion.cs)：针对 `QQMusic.exe` 窗口展开「QQ 音乐 · 播放控制」第二层，共 5 项（正上「桌面歌词」开关、正右「下一首」、正下「播放／暂停」、正左「上一首」、左上「显示 QQ 音乐」）。5 项在 `WheelLayout` 里落到 8 槽圆环的 0/2/4/6/7 号槽位（四个正方向 + 左上）。所有图标都是插件自带的 SVG（`WheelExpansionItem.IconSvg`），并随播放、歌词状态切换样式：

- 播放/暂停与切歌：通过系统媒体传输控件（SMTC）找到 `SourceAppUserModelId == "QQMusic.exe"` 的会话，调用 `TryTogglePlayPauseAsync` / `TrySkipNextAsync` / `TrySkipPreviousAsync`（用反射把 WinRT 的 `IAsyncOperation<bool>` 转成 `Task` 等待）。同一个按钮在播放时显示暂停图标、暂停时显示播放图标。
- 桌面歌词：一个开关按钮（胶囊轨道 + 滑块）——蓝色滑块靠右表示歌词显示中，灰色滑块靠左表示已隐藏；点击发送 `Ctrl+Alt+W`。歌词状态通过枚举 QQ 音乐进程是否有标题含「桌面歌词」的可见顶层窗口得到。
- 显示主窗口：`IsIconic` 时 `ShowWindow(SW_RESTORE)`，否则 `ShowWindow(SW_SHOW)`，再 `SwitchToThisWindow`。
- 如果用户改过 QQ 音乐的热键，需要相应修改源码里的 `VkKeyW` 及修饰键。切歌与播放/暂停不受影响。

编译（在仓库根目录，除引用宿主 exe 外还需 `System.Runtime.WindowsRuntime.dll` 做 WinRT 反射等待）：

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:library /optimize+ /codepage:65001 /platform:x64 /reference:dist\DesktopTurntable.exe /r:System.Runtime.WindowsRuntime.dll /out:dist\QqMusicExpansion.dll examples\QqMusicExpansion.cs
# 把 dist\QqMusicExpansion.dll 复制到 %LOCALAPPDATA%\DesktopTurntable\expansions
# 重启托盘程序（或在控制面板「转盘空间 → 插件拓展」页点「重新加载」且未占用同名 DLL），再进入转盘空间悬停在 QQ 音乐窗口上 0.5 秒
```

设置环境变量 `DESKTOP_TURNTABLE_DEBUG=1` 时，插件会在 `%LOCALAPPDATA%\DesktopTurntable\qqmusic-expansion.log` 记录每次激活的动作（如 `activate lyric`、`activate next`），便于排查按键无响应的问题。

浏览器 / 收藏夹 / 资源管理器插件（三层展开的真实示例）：

- [`examples\BrowserExpansionCommon.cs`](../examples/BrowserExpansionCommon.cs)：浏览器插件共用部分——`BrowserExpansionBase`、书签解析（`BookmarkNode` / `BrowserBookmarks`）、历史标题与 favicon 读取（`BrowserFaviconCache` + 只读 `SqliteDb`，`winsqlite3.dll`）、递归子层 `ExpandItem`。
- [`examples\ChromeExpansion.cs`](../examples/ChromeExpansion.cs)（Id `chrome-tabs-bookmarks`）与 [`examples\EdgeExpansion.cs`](../examples/EdgeExpansion.cs)（Id `edge-tabs-bookmarks`）：进程名分别是 `chrome.exe` / `msedge.exe`。第二层 = 该浏览器的所有标签页（标题来自 UI Automation，数据 `BrowserTabCommand{Index}`，图标用 favicon 或回退到浏览器 exe）+ 一个可以继续展开的「收藏夹」。收藏夹根下是 `bookmark_bar` / `other` / `synced` 等文件夹（有多个 profile 时标题带「· 默认 / · 个人」等目录名），之后每一层都是真实的书签树：文件夹继续可展开（`Expandable=true`），URL 项显示网页 favicon（没有就用浏览器默认图标）、松开即 `Process.Start(url)`。
- [`examples\ExplorerFoldersExpansion.cs`](../examples/ExplorerFoldersExpansion.cs)（Id `explorer-folders`，`Priority=10`）：对 `explorer.exe` 的 `CabinetWClass` 窗口，第二层列出**本机所有已打开的文件资源管理器窗口**（`Shell.Application` 的 `Windows` 集合取窗口句柄+路径，标题取窗口标题或文件夹名），每项 `Expandable=true`；再往里每层是该文件夹的直接子目录（`Directory.GetDirectories`），可无限多层展开，每层超过 60 项由宿主自动分页。松开一个文件夹项会切回对应的已开窗口，否则在资源管理器里打开该路径。
- 三个插件的编译产物在 `dist\ChromeExpansion.dll`、`dist\EdgeExpansion.dll`、`dist\ExplorerFoldersExpansion.dll`，并已复制到拓展目录。浏览器插件编译需要额外引用 `System.Web.Extensions.dll`（书签 JSON 解析用 `JavaScriptSerializer`）：

  ```powershell
  $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
  & $csc /nologo /target:library /codepage:65001 /out:dist\EdgeExpansion.dll /reference:System.dll /reference:System.Core.dll /reference:System.Web.Extensions.dll /reference:dist\DesktopTurntable.exe examples\EdgeExpansion.cs examples\BrowserExpansionCommon.cs
  & $csc /nologo /target:library /codepage:65001 /out:dist\ChromeExpansion.dll /reference:System.dll /reference:System.Core.dll /reference:System.Web.Extensions.dll /reference:dist\DesktopTurntable.exe examples\ChromeExpansion.cs examples\BrowserExpansionCommon.cs
  & $csc /nologo /target:library /codepage:65001 /out:dist\ExplorerFoldersExpansion.dll /reference:System.dll /reference:System.Core.dll /reference:dist\DesktopTurntable.exe examples\ExplorerFoldersExpansion.cs
  ```

  浏览器插件的两个开关：书签「收藏夹」根项默认开启，如果只想要标签页，可创建空文件 `%LOCALAPPDATA%\DesktopTurntable\browser-bookmarks.off`（删除即恢复）；favicon 读取的是各 profile 的 `Favicons` + `History` 数据库的临时副本（`%TEMP%\dt_browser_*.db`，用完即删，不会锁住浏览器文件），90 秒内结果会缓存；`History` 里找不到标题对应 favicon 时回退到浏览器 exe 的默认图标。Chrome/Edge 都按 `%LOCALAPPDATA%\...\User Data\<profile>` 自动发现，多个 profile 的书签会合并展示。

### 2.1 编译（在仓库根目录）

使用 Windows 自带的 C# 5 编译器，引用随程序发布的 `dist\DesktopTurntable.exe`：

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:library /optimize+ /reference:dist\DesktopTurntable.exe /out:MyExpansion.dll examples\MyExpansion.cs
```

- 目标框架只能是 **.NET Framework 4.x**（不要用 .NET Core / .NET 5+ 的 `dotnet build` 产物，那是另一个运行时，加载器找不到）；
- 编译语法上限是 **C# 5**（这个 csc 不支持字符串内插 `$"..."`、`nameof`、表达式体成员、`?.` 等）；需要新语法可以自己用新版 Roslyn 编译，但输出必须是能引用老框架 exe 的 .NET Framework 程序集；
- 可以引用 `System.dll` / `System.Core.dll` / `System.Drawing.dll` / `System.Windows.Forms.dll` 等框架程序集，以及 `dist\DesktopTurntable.exe` 里的 `DesktopTurntable.*` 公共类型。**不要**引用其它第三方 DLL，除非你确定运行时能解析到它（插件目录不会被当作依赖探测路径，稳妥起见把逻辑写在一个 DLL 里）。

截图与录制插件由多个源文件组成，需要一起编译：

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:library /platform:anycpu /optimize+ /debug- /codepage:65001 /out:dist\ScreenCaptureResidentPlugin.dll /reference:dist\DesktopTurntable.exe /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll examples\expansions\ScreenCapture*.cs
```

它不依赖系统截图工具：抓屏与窗口捕获使用 GDI / PrintWindow，选区、窗口悬停高亮与标注编辑器均由插件自绘；录制由后台线程按 10 帧/秒抓屏并编码为纯托管的 MJPEG AVI。截图编辑器支持画笔、荧光笔、矩形、箭头、文字、撤销、清空、复制和 PNG 另存为；录制控制条可停止保存或取消，视频保存在 `视频\桌面转盘录制\录制_*.avi`，录制为无声视频。

### 2.2 安装与生效

1. 把编译好的 `.dll` 放进拓展目录（托盘右键 → **打开控制面板…** → **转盘空间 → 插件拓展** → **打开拓展文件夹** 会自动创建并打开它）：

   ```
   %LOCALAPPDATA%\DesktopTurntable\expansions\
   ```

2. 在控制面板的 **转盘空间 → 插件拓展** 页点 **重新加载**。气泡会显示“已重新加载转盘拓展：共 N 个（其中插件 M 个）”；同一个页面按插件文件（DLL）分组列出当前已识别的转盘拓展，并标出「已启用 / 已停用」。灰幕特效则在「外观与灰幕 → 灰幕背景」页的「灰幕背景特效」卡片网格中显示，下载/自制的非预装特效卡片右上角、选中圆点左侧带删除按钮，不再有启用/停用开关。
3. 新加入的 DLL 会在**下一次进入转盘空间**时生效（窗口的拓展匹配在进入转盘空间时计算）。
4. **随时启用 / 停用（转盘拓展）**：每张转盘拓展卡片右侧有开关。一个 DLL 里包含多个拓展时，开关会一起启用/停用该 DLL 的全部条目；停用结果写在插件目录的 `.disabled` 文件里，重启后仍保留。停用不会卸载已经载入内存的程序集，但相关条目会立即从匹配中排除；再次打开开关即可恢复，无需重启程序。灰幕特效不再提供启用/停用开关：所有已安装的灰幕特效都会在灰幕背景页显示并可用，旧 `.disabled` 中的停用状态不再生效。
5. **删除插件文件**：点卡片上的「删除」并确认。插件条目会立刻从当前会话移除；如果 DLL 文件被其他程序占用，暂时无法删除，程序会把文件名记入插件目录的 `.uninstall` 文件，并在**下次启动桌面转盘时自动删除**该 DLL（之后不再加载）。面板会提示是已立即删除还是已安排下次启动删除。
6. 反例排查：控制面板的插件列表里没有出现你的拓展 → 看日志（见第 7 节）；被同名 Id 顶掉、缺无参构造函数、类不是 `public`、不是 `WheelExpansion` 子类、DLL 是 x86/AnyCPU 不兼容等等都会在日志里留下原因或被静默跳过。

> 更新同名插件代码前请先退出托盘程序，再替换 DLL；也可以在「转盘空间 → 插件拓展」页删除旧插件后重启，让延后删除生效后再放入新版。

---

## 3. API 参考

命名空间均为 `DesktopTurntable`，源码见 `src\WheelExpansions.cs`。

### 3.1 `WheelExpansion`（抽象基类，插件要继承它）

| 成员 | 签名 | 说明 |
| --- | --- | --- |
| `Id` | `public abstract string Id { get; }` | 唯一标识，不区分大小写。为空/纯空白的拓展会被跳过。与已有 Id 冲突时保留先注册的那个（插件按 DLL 文件名排序先加载先得）。 |
| `DisplayName` | `public abstract string DisplayName { get; }` | 人类可读名称：出现在控制面板的插件列表、日志、窗口标题为空时的层标题。为空时回退成 `Id`。 |
| `Priority` | `public virtual int Priority { get; }` | 默认 `0`。同一个窗口有多个拓展匹配时取 `Priority` 最大者；相等时取先注册者（文件名排序靠前的优先）。 |
| `Matches` | `public abstract bool Matches(WheelExpansionContext context)` | 判断这个拓展是否负责该窗口。**必须快**（见第 5 节）；抛异常等于不匹配，并写日志。 |
| `Expand` | `public abstract IList<WheelExpansionItem> Expand(WheelExpansionContext context)` | 在**后台线程**生成第二层的项目列表。返回 `null` / 空 / 全部标题为空 → 取消展开退回空间。抛异常 → 记日志并退出该层。最多取前 `WheelExpansionRegistry.MaxExpansionItems`（60）项。 |
| `ExpandItem` | `public virtual IList<WheelExpansionItem> ExpandItem(WheelExpansionContext context, WheelExpansionItem item)` | 可选。第二层里某个 `Expandable=true` 的项目被悬停 0.5 秒时调用：`item` 是上一层的那个 `WheelExpansionItem`（其 `Data` 原样可取），返回第三层的项目列表。默认返回 `null`（不支持继续展开）。可多级递归；同样最多 60 项 / 层、自动分页。 |
| `Activate` | `public virtual void Activate(WheelExpansionContext context, WheelExpansionItem item)` | 用户松开在某一项上时调用。默认空实现。**后台线程**（测试模式同步）。`item` 就是 `Expand` 返回列表里的那个对象，`item.Data` 原样返回。 |

> 一个 DLL 里可以有多个拓展类，会全部注册（各自独立 Id / 优先级）。静态状态在进程内共享——同一 DLL 的拓展只实例化一次。

### 3.2 `WheelExpansionContext`（只读的窗口信息）

由程序填写，属性都是 `get; internal set;`，插件只能读：

| 属性 | 类型 | 含义 |
| --- | --- | --- |
| `WindowHandle` | `IntPtr` | 该外环槽位对应的顶层窗口句柄。 |
| `ProcessId` | `int` | 拥有该窗口的进程 id（测试/未知时可能为 0）。 |
| `ProcessPath` | `string` | 可执行文件完整路径，如 `C:\...\chrome.exe`（可能为空）。 |
| `ProcessName` | `string` | 仅文件名，如 `chrome.exe`（可能为空）。做软件匹配时最常用。 |
| `WindowTitle` | `string` | 转盘上显示的窗口标题（单行）。可用于细分“同软件不同窗口”（例如标题含某个关键词时给不同项目）。 |
| `DpiScale` | `float` | 当前显示器缩放，1.0 = 96 dpi。 |
| `IconPx` | `int` | 该显示器上转盘图标边长（像素）。需要自己画图标/选尺寸时可参考。 |

同一个窗口的 `WheelExpansionContext` 会在 `Matches`、`Expand`、`Activate` 之间原样传递（就是同一个对象）。

### 3.3 `WheelExpansionItem`（第二层的一个项目）

| 属性 | 类型 | 说明 |
| --- | --- | --- |
| `Title` | `string`（get/set） | 图标下方的文字。**为空/纯 null 的项目会被跳过**；过长会按转盘标签规则省略。 |
| `IconPath` | `string`（get/set） | 可选。用来提取图标的路径（`.exe` / `.dll` / `.ico` / `.lnk` / 文件夹 / 磁盘根目录…，走系统 shell 图标）。`null`/空 → 用该窗口程序（`ProcessPath`）的图标；指定路径取不到图标时自动回退到程序图标。 |
| `IconSvg` | `string`（get/set） | 可选。直接给一段 SVG（`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">…</svg>`，支持 `path`/`rect`（含 `rx`/`ry`）/`circle`/`ellipse`/`line`/`polygon`/`polyline`/`g`，不支持文字），宿主用 `SvgRenderer` 按图标尺寸渲染成位图；**优先于 `IconPath`**，渲染失败才回退到 `IconPath`/程序图标。适合按状态切换的自绘图标（如空心/实心心形、开关）。 |
| `IconPng` | `byte[]`（get/set） | 可选。PNG 文件的原始字节（如网页 favicon）。宿主优先用 `IconPng` 解码成图标（**优先于 `IconSvg`、`IconPath`**；解码失败会自动回退到下一级）。适合从缓存文件/数据库取到的位图图标。 |
| `Data` | `object`（get/set） | 插件自定义负载，`Activate` 时原样拿回。可以是任意对象（如 `BrowserTabInfo`、字符串、坐标…）。 |
| `HoverActivate` | `bool`（get/set） | 默认 `false`。设为 `true` 时，鼠标**悬停**在该项上满 0.5 秒（`SubFolderDwellMs`）即视为「松开激活」：宿主关闭转盘并为这一项调用 `Activate`（`Activate` 收到的就是该 `WheelExpansionItem`）。适合「悬停某项即打开/执行」的交互；不支持悬停激活时保持默认即可，仍需拖到项上或松开触发。 |
| `Expandable` | `bool`（get/set） | 默认 `false`。设为 `true` 时，鼠标停在**拓展层里的这一项**上满 0.5 秒会调用 `ExpandItem(context, item)` 展开下一层（类似文件夹）；返回空则回到上一层。正常拖到它上面松开仍然调用 `Activate(context, item)`。 |

### 3.4 其它公共类型

```csharp
public sealed class WheelExpansionTarget      // 某个窗口最终解析出的拓展
{
    public WheelExpansion Expansion { get; internal set; }
    public WheelExpansionContext Context { get; internal set; }
}

public sealed class WheelExpansionEntry       // 注册表里的一项（控制面板/诊断用）
{
    public string Id; public string DisplayName; public int Priority;
    public bool BuiltIn;        // 宿主内置拓展标记；当前版本没有内置拓展，始终为 false
    public string Source;       // 来源 DLL 的完整路径
    public WheelExpansion Expansion;
}

public static class WheelExpansionRegistry   // 发现、解析；一般插件不需要自己调用
{
    public const int MaxExpansionItems = 60;
    public static string ExpansionsDirectory { get; }   // %LOCALAPPDATA%\DesktopTurntable\expansions
    public static string DirectoryOverride;             // 仅测试/嵌入用，正式使用请勿设置
    public static List<WheelExpansionEntry> All();       // 当前注册表（现在全部来自插件 DLL）
    public static WheelExpansionEntry Find(string id);  // 大小写不敏感；找不到返回 null
    public static int PluginCount { get; }               // 已注册的插件拓展数
    public static void Reload();                         // 清空列表；下次使用时重扫目录（已加载的 DLL 不重复载入）
    public static WheelExpansionTarget Resolve(WheelExpansionContext context); // 选出优先级最高的匹配；无则 null
}
```

`WheelExpansionRegistry.Resolve` 的细节：遍历所有条目逐个调用 `Matches`（异常的当不匹配），用严格大于（`>`）比较优先级，所以同优先级保留先出现的。

### 3.5 随程序发布的插件（全部为 DLL 插件，无内置项）

| Id | 源码 / 类 | DisplayName | 何时匹配 | 层内容 |
| --- | --- | --- | --- | --- |
| `qqmusic-control` | `examples\QqMusicExpansion.cs` / `QqMusicExpansion` | QQ 音乐 · 播放控制 | `QQMusic.exe` | 5 个 SVG 按钮：歌词开关 / 下一首 / 播放暂停 / 上一首 / 显示 QQ 音乐 |
| `chrome-tabs-bookmarks` | `examples\ChromeExpansion.cs` + `BrowserExpansionCommon.cs` | Chrome · 标签页与收藏夹 | `chrome.exe` | 该浏览器的标签页（同 exe 汇总，UIA 读取）+「收藏夹」（可多层展开的书签树）；标签页图标优先网页 favicon，没有则 Chrome 默认图标 |
| `edge-tabs-bookmarks` | `examples\EdgeExpansion.cs` + `BrowserExpansionCommon.cs` | Edge · 标签页与收藏夹 | `msedge.exe` | 同上（Edge 的 profile 与 favicon） |
| `explorer-folders` | `examples\ExplorerFoldersExpansion.cs` | 资源管理器 · 所有文件夹窗口 | `explorer.exe` 的 `CabinetWClass` | 所有已打开的文件资源管理器窗口 → 任意多层子文件夹；松开文件夹项切到对应窗口/新开该路径 |
| `example-settings` | `examples\expansions\SettingsResidentPlugin.cs` / `SettingsResidentPlugin` | 设置 | 常驻，不匹配窗口（继承 `WheelResidentPlugin`） | 转盘空间外环的「设置」入口；由商店的常驻插件安装，点击可展开系统快捷设置 |
| `screen-capture` | `examples\expansions\ScreenCaptureResidentPlugin.cs` 及同目录 `ScreenCapture*.cs` / `ScreenCaptureResidentPlugin` | 截图与录制 | 常驻，不匹配窗口（继承 `WheelResidentPlugin`） | 转盘空间外环的「截图与录制」入口，**完全自研、不调用系统截图工具**：全屏截图、窗口截图、矩形截图、窗口录制、矩形录制。截图使用 GDI / PrintWindow，选区与窗口悬停高亮为自绘冻结快照，完成后进入自带标注编辑器（画笔、荧光笔、矩形、箭头、文字、撤销、清空、复制、PNG 另存为）；录制为 10 帧/秒的无声 MJPEG AVI，置顶控制条可停止保存或取消，完成后可打开文件或另存为 |

以前内置过的 `browser-tabs`（`BrowserTabsExpansion`）已移除；浏览器能力改由上面的 Chrome / Edge 两个独立插件提供，并通过 `WheelExpansionItem.Expandable` + `WheelExpansion.ExpandItem` + `WheelExpansionItem.IconPng` 支持可多层展开的收藏夹和网页 favicon。

### 3.6 插件参数（v1.8.0）

插件可以实现 `WheelExpansion.GetParameters()`，由控制面板自动生成参数表单。没有参数的旧插件不需要改动，默认声明为空。

| 成员 | 类型 / 默认值 | 说明 |
| --- | --- | --- |
| `Key` | `string` | 参数键，读写值时使用；忽略首尾空白，比较不区分大小写 |
| `Label` | `string` | 表单上的标题；为空时使用 `Key` |
| `Description` | `string` | 可选说明，显示在标题下方并自动换行 |
| `Placeholder` | `string` | 可选占位提示，输入为空时显示，不参与保存 |
| `DefaultValue` | `string` | 尚未保存时的回退值，默认空字符串；用户显式保存的空字符串不会被默认值覆盖 |
| `IsSecret` | `bool`，默认 `false` | `true` 时使用密码框以圆点遮蔽输入；它**不加密磁盘上的值** |
| `Required` | `bool`，默认 `false` | `true` 时空白值不能保存 |
| `MaxLength` | `int`，默认 `0` | 单值最大字符数限制；`0` 使用编辑器默认上限，持久层统一限制为最多 8192 字符 |

在插件里读取参数最简便的方式是 `GetParameterValue(string key)`：它会按 `Id` 查询持久化值，未保存时回退到对应 `WheelPluginParameter.DefaultValue`。值立即生效，不需要重启主程序；宿主读取参数时也不会把密码字段写入日志。

```csharp
public sealed class TranslationExample : WheelExpansion
{
    public override string Id { get { return "example-translate"; } }
    public override string DisplayName { get { return "示例翻译"; } }
    public override bool Matches(WheelExpansionContext context) { return false; }

    public override IList<WheelPluginParameter> GetParameters()
    {
        return new List<WheelPluginParameter>
        {
            new WheelPluginParameter
            {
                Key = "BaseURL", Label = "服务地址",
                Description = "翻译接口的根地址，无需末尾斜杠",
                Placeholder = "https://api.example.com/v1",
                DefaultValue = "https://api.example.com/v1",
                Required = true, MaxLength = 512
            },
            new WheelPluginParameter
            {
                Key = "APIKey", Label = "API Key",
                Description = "服务商控制台签发的密钥，仅本机保存",
                IsSecret = true, Required = true, MaxLength = 256
            }
        };
    }

    public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
    {
        string baseUrl = GetParameterValue("BaseURL");
        string apiKey = GetParameterValue("APIKey");
        // 在请求中使用 baseUrl / apiKey；不要将密钥写入异常消息或日志。
        // 返回 WheelExpansionItem 列表；配置缺失时可返回空列表。
        return new List<WheelExpansionItem>();
    }
}
```

已安装的拓展卡片若声明了至少一个有效参数，会显示「参数设置」。弹窗按 `DisplayName` / `Id` 分组，展示该插件的所有参数；保存时先校验必填与长度，再原子写入并刷新插件卡片。`GetParameterValue` 每次都读取最新保存值，所以下一次展开即可使用新配置。无声明参数的插件不显示按钮。旧数据或已被移除参数的历史值仍保留在文件里，重新声明同一个键即可再次读取。

持久化位置是 `%LOCALAPPDATA%\DesktopTurntable\plugin-parameters.xml`，由公共静态类 `WheelPluginSettings` 管理，按键名（`Key`）与实际 `Id` 存储：

```csharp
public static string StoragePath { get; }                         // 当前参数的 XML 路径
public static string StoragePathOverride;                        // 仅测试隔离用
public static string GetValue(string pluginId, string key, string defaultValue);
public static bool TryGetValue(string pluginId, string key, out string value);
public static bool SetValue(string pluginId, string key, string value); // 写入成功返回 true
```

> **隐私提醒：** 参数文件是当前用户目录中的**明文 XML**，不是 Windows 凭据保险库。`APIKey` 等敏感值在界面里只做了视觉遮蔽，能读取该用户文件的人仍然能看到明文。请不要在共享或不受信任的电脑上保存高权限密钥；插件也应自行避免记录或外传这些值。

---

## 4. 发现与加载规则

程序首次需要拓展列表时（打开控制面板的插件列表、或进入转盘空间解析窗口）会扫描 `WheelExpansionRegistry.ExpansionsDirectory`：

1. 目录不存在 → 没有任何拓展（不报错）；
2. 按文件修改时间从新到旧扫描 DLL。同一进程内，内容相同的 DLL 复用已加载的程序集，文件读取后立即关闭。
3. 对每个程序集取 `GetTypes()`（`ReflectionTypeLoadException` 时用其已加载的部分类型），挑出：
   - 非抽象、非接口、非泛型定义，且 `typeof(WheelExpansion).IsAssignableFrom(type)`；
   - 有公开无参构造函数（`GetConstructor(Type.EmptyTypes) != null`）；
   - `Activator.CreateInstance` 实例化成功后加入插件列表（异常写日志并跳过该类）。
4. 重新加载会再次扫描文件并创建新的插件实例。内容变化的 DLL 会加载新版本，内容未变化的 DLL 会保留静态状态。
5. 同一个 Id（不区分大小写）只保留先出现的那一个：同一文件里先声明的类优先；文件名排前的 DLL 优先。
6. 任何一步失败（坏 DLL、无清单、缺依赖、构造抛异常…）都只写日志并继续处理剩下的文件和类型——一个坏插件不会影响其它插件或宿主功能。

> 测试钩子：定义 `TESTHOOKS` 编译时，`WheelExpansionRegistry.TestExpansions` 可以在加载插件 DLL 之前注入内存里的测试拓展（`SpaceTests` 用它覆盖完整手势流程）。正式构建（`/define:TESTHOOKS` 未定义）没有这个列表。

---

## 5. 线程模型与性能约束

| 环节 | 运行在哪个线程 | 说明 |
| --- | --- | --- |
| `Matches(context)` | 后台线程（线程池），进入转盘空间时对每个窗口调用一遍 | `BeginLoadSpace` → `WheelSpaceBuilder.Build` → 对每个枚举到的窗口调用 `WheelExpansionRegistry.Resolve`。窗口最多 48 个（按应用去重后），所以不要在这里做重 I/O、网络或长时间计算；也不要修改 UI。 |
| `Expand(context)` | 后台线程（线程池） | 鼠标悬停满 0.5 秒后才被调用；返回前转盘会显示中心“加载中”。做耗时操作（查文件、问 COM、UIA 等）是可以的，但用户一直按住鼠标，太慢体验差（浏览器标签页查询就是在这个线程做的）。**绝不能**直接操作 WinForms 控件。 |
| `ExpandItem(context, item)` | 后台线程（线程池） | 鼠标在拓展层里某个 `Expandable=true` 的项目上悬停满 0.5 秒后调用；用于书签文件夹、资源管理器子目录等继续下钻。规则与 `Expand` 相同（最多 60 项 / 层、可翻页、空结果回到上一层）。 |
| `Activate(context, item)` | 后台线程（线程池） | 松开鼠标后，在关闭灰幕和清理层级之后调用；可以放心做 `Process.Start`、切窗口、COM 调用等。自动化的异常会被写日志（`Wheel expansion activate failed: <id>`）而不会崩程序。 |
| 测试模式（`TESTHOOKS` 且 `_testMode`） | 转盘线程同步 | 方便单元测试断言；插件不需要关心。 |

补充：

- 插件对象可能被多个线程调用（`Resolve` 的 `Matches` 与 `Expand`/`Activate`）；请做好同步，避免共享可变状态。
- 展开中的 `Expand` 结果带“请求版本号”：用户已经退出、换了层或翻页时，迟到的结果会被丢弃并释放位图——插件不需要处理取消，但应在 `Expand` 里少做无用的重活。
- 单次 `Expand` 返回的列表**最多显示 60 项**（`MaxExpansionItems`），多余的忽略；`Title` 为空/纯 null 的项被跳过（预算按原始列表前 60 项计）。
- 图标提取：`null` 的 `IconPath` 用 `context.ProcessPath`，否则用 `IconPath`；该路径提取不到时回退到 `context.ProcessPath`。所有项目用同一份代码加载（IMAGELIST 精灵缓存），无需插件自己画图。
- 项目多于单页容量自动分页；翻页是 `PageUp/PageDown/滚轮`，与普通转盘一致。
- 空的展开结果会被记为“该窗口此手势内无拓展可展开”，不会每秒重试；退出转盘空间再进入即可重试（比如你刚打开了浏览器标签但浏览器窗口列表没变）。

---

## 6. 与手势/层级的交互细节（实现视角）

`src\WheelController.cs` 中的关键路径：

- 进入转盘空间：`BeginLoadSpace` → `WheelSpaceBuilder.Build`。窗口条目的 `FolderEntry.Expansion = WheelExpansionRegistry.Resolve(ctx)`（`WheelSpace.cs`）；`WheelItem.Expansion` 指向它。
- 悬停外环窗口 `UpdateDwell`：`hoveredItem.Expansion != null && hoveredItem.WindowHandle != _noExpansionHwnd` → 停留 `SubFolderDwellMs = 500` 毫秒后调用 `ExpandWindowExpansion(hoveredItem.Expansion)`：
  - `_expansionMode = true; _expansionTarget = target;`、层标题 = `WindowTitle` 或 `DisplayName`；
  - `BeginLoadExpansion` 在后台调用 `target.Expansion.Expand(target.Context)`，把结果转成 `FolderCatalog/FolderEntry`（`Entry.ExpansionItem = item; Entry.IconPath = item.IconPath;`、`FullPath = exePath`），再 `IconExtractor.LoadPage(cat, 0, geometry, true, exePath)` 取图标；`LoadPage` 里若 `item.IconSvg` 非空先用 `SvgRenderer.Render` 渲染，失败才回退 shell 图标；
  - 成功 → 压入层级栈 `_levels.Push(...)`，转盘显示第二层（`_expansionMode=true`, `_expansionTarget=target`）；
  - 失败/空 → `_noExpansionHwnd = context.WindowHandle; PopLevel(); ResetDwell();` 回到空间。
- 这一层里的 `PopLevel`（空白停 1 秒）→ 退回转盘空间并清除 `_expansionMode/_expansionTarget`；`_noExpansionHwnd` 直到手势结束才清空。
- 松开：`FinishGestureAt` 在 `_expansionMode` 且悬停项有 `Entry.ExpansionItem` 时记录 `_pendingExpansionTarget/_pendingExpansionItem`；`EndWheel` 清理（关灰幕、释放页面）之后调用 `ActivateExpansionItem` → `ThreadPool.QueueUserWorkItem` 中 `target.Expansion.Activate(target.Context, item)`。
- 在第二层的圆心处松开：切到 `target.Context.WindowHandle` 对应的原窗口。
- 多级展开（书签文件夹、资源管理器子目录）：`UpdateDwell` 在 `_expansionMode` 内检测 `hoveredItem.Entry.ExpansionItem.Expandable`，停满 0.5 秒调用 `ExpandIntoHoveredExpansionItem()` → 复用 `ShowChildLevel` / `BeginLoadExpansionItems(target, parentItem, …)`，把 `LevelState.ExpansionMode/ExpansionTarget` 记进层级栈（`PopLevel` 会恢复），`ExpandItem` 返回的项目再经 `IconExtractor.LoadPage` 加载（`IconPng` → `IconSvg` → `IconPath` → 程序图标）；日志为 `Expand item: <id> (<标题>)` / `Expansion item loaded: <id>, <n> item(s)`。
- 兼容旧逻辑：改动前浏览器标签页用 `FolderEntry.ExpandsTabs` 布尔值 + `_tabsMode/_tabsHwnd`；现在统一为 `WheelItem.Expansion/WheelExpansionTarget/_expansionMode/_expansionTarget`。原先的内置 `BrowserTabsExpansion` 已删除，标签页/收藏夹现在是 `examples` 里的独立插件。

新增/修改的文件（方便定位源码）：

| 文件 | 作用 |
| --- | --- |
| `src\WheelExpansions.cs` | 上下文、项目、基类（含 `ExpandItem`）、注册表、插件加载（不再含任何内置拓展） |
| `src\WheelController.cs` | 展开第二层的通用流程（`ExpandWindowExpansion` / `BeginLoadExpansion` / `ActivateExpansionItem`） |
| `src\WheelSpace.cs` | `Build` 中为窗口调用 `WheelExpansionRegistry.Resolve` 并存进 `FolderEntry.Expansion/WheelItem.Expansion` |
| `src\FolderLoader.cs` | `FolderEntry.ExpansionItem`、`FolderEntry.IconPath`（图标覆盖+回退）、`FolderEntry.ExpansionItem.IconSvg`（SVG 渲染，失败再回退） |
| `src\TrayContext.cs` | 精简的托盘菜单（仅「打开控制面板…」「退出」两项）与气泡提示 |
| `src/PanelRedesign.cs`、`src/PanelPluginPages.cs`、`src/PanelSpacePages.cs`、`src/MarketStorePage.cs` | v1.7.2 新版控制面板：分组导航的全部子项直接展开不折叠（通用设置 / 转盘空间三子页 / 外观与灰幕两子页 / 自定义图标 / 使用说明），悬停高光动效与页面淡入淡出；「转盘空间 → 插件拓展」按 DLL 分组管理转盘拓展，提供启用/停用、删除、重新加载、打开目录；独立转盘插件商店。v1.7.3 修复分层转盘窗口只在加载状态重绘、不显示转盘内容的问题 |
| `src\PanelUi.cs` | 控制面板自绘控件；`PluginCard` 负责单个插件卡片的图标、状态标签、启用开关与删除按钮 |
| `src\HelpPage.cs` | 控制面板「使用说明」页的自绘内容：三步上手、核心玩法、快速设置直达卡片与细节提示 |
| `examples\MyExpansion.cs` | 示例插件（资源管理器 → 磁盘列表） |
| `examples\QqMusicExpansion.cs` | 真实插件示例（QQ 音乐窗口 → 播放控制第二层：5 个自绘 SVG 图标按钮，含歌词开关，无音量项） |
| `tests\ExpansionTests.cs` | 插件发现/优先级/坏 DLL 测试 + `Expandable`/`IconPng`/`ExpandItem` 契约（35 条断言） |
| `tests\SpaceTests.cs` | `Scenario_WindowExpansion`：注册表→窗口槽→展开层→激活 的全流程（15 条断言） |

---

## 7. 日志与诊断

日志文件：`%LOCALAPPDATA%\DesktopTurntable\log.txt`（只在环境变量 `DESKTOP_TURNTABLE_DEBUG=1` 时写调试行，错误始终记录）。与拓展相关的日志行：

| 日志 | 含义 |
| --- | --- |
| `[ERROR] Load wheel expansion plugin failed: <dll>` | DLL 加载/取类型失败（异常栈在后面）。 |
| `[ERROR] Create wheel expansion plugin failed: <type> (<dll>)` | 找到了类型但实例化失败（构造函数抛异常等）。 |
| `[ERROR] Wheel expansion failed to describe itself` | 读 `Id`/`DisplayName`/`Priority` 抛异常，该拓展被跳过。 |
| `[ERROR] Wheel expansion match failed: <id>` | `Matches` 抛异常（视为不匹配）。 |
| `[DEBUG] Expand window: <id> (<窗口标题>)` | 开始展开某个拓展的第二层。 |
| `[DEBUG] Expansion loaded: <id>, <n> item(s)` | 第二层生成成功。 |
| `[ERROR] Expand window failed: <id>` | `Expand` 抛异常（会自动退回空间）。 |
| `[DEBUG] No expansion items: empty` / 错误消息 | 展开结果为空。 |
| `[DEBUG] Wheel expansion activate: <id>` | 正在执行 `Activate`。 |
| `[ERROR] Wheel expansion activate failed: <id>` | `Activate` 抛异常（已捕获，不影响程序）。 |

控制面板「转盘空间 → 插件拓展」页按插件文件分组展示已识别的 `WheelExpansionRegistry.All()`；灰幕特效在「外观与灰幕 → 灰幕背景」的卡片网格中展示：若你的插件没有出现在列表里，说明它没有被成功注册（或 DLL 已在 `.uninstall` / `.pending-delete` 中等待下次启动删除）。转盘拓展卡片上的开关对应 `WheelExpansionRegistry.SetEnabled(id, enabled)`，会一次性启停同一 DLL 的全部转盘拓展条目；删除按钮对应 `Uninstall(id, out deferred)`，被占用的 DLL 会延后到下次启动删除。灰幕特效卡片不再有启用/停用开关，每个非预装特效卡片上的删除按钮调用 `BackdropEffectRegistry.Uninstall(id, out deferred)`，删除该特效所属的整个插件 DLL；内置特效不显示删除按钮。

---

## 8. 限制与注意

- **只支持转盘空间外环窗口**：普通文件夹转盘的子文件夹（悬停 0.5 秒展开）是另一套机制（`TryResolveChildFolder/ExpandIntoHoveredFolder`），不会被拓展插件接管；转盘空间第一层（内环常用项）只支持文件夹/应用本身，也不走拓展。
- **每个窗口只出一个拓展**：多个匹配时只有一个（优先级最高）会展开；不会把多个拓展的项目合并。
- **进入转盘空间时窗口列表是快照**：手势期间新开/关闭窗口不会实时出现；`Expand` 里可以读到最新数据（比如浏览器新开的标签）。
- **停用/删除不等于卸载程序集、也不支持热替换**：.NET Framework 的默认加载上下文不支持卸载程序集；`Reload()` 只发现新 DLL，不重读已加载的 DLL。停用只排除条目，删除会立即移除插件条目，但被占用的 DLL 文件要到下次启动才会真正删除；更新插件请先停用/删除旧文件并重启，再替换或放入新 DLL。
- **无沙箱**：插件与程序同进程、以当前用户完全权限运行。只安装可信的 DLL。
- **代理/网络**：`Expand`/`Activate` 在后台线程，你可以在自己的插件里用网络/COM，但程序的承诺仍是“不联网、不上传数据”——是否联网由你的插件代码决定；不要把用户数据发给别人。
- **图标**：默认是 32px 左右的 shell 图标；`IconPath` 给的路径若是 shell 不认识的格式，会回退为程序图标。想用自己画的矢量图标（例如随状态切换颜色/形状），设置 `IconSvg`（见 3.3）；位图图标仍可写成一个 `.ico`/可执行资源并用 `IconPath` 指向它。
- `WheelExpansionRegistry.DirectoryOverride` 只用于测试或嵌入式调用（改目录）；正式使用通过控制面板的「重新加载拓展」即可，不要在你的插件代码里改它。

---

## 9. 测试与验证

仓库自带两层测试：

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = @(
  "/reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll",
  "/reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll",
  "/reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll"
)

# 注册表 / 插件 DLL 加载测试（35 条断言：无内置项、坏 DLL、优先级、重名 Id、Expand/Activate、Expandable/IconPng/ExpandItem…）
& $csc /nologo /target:exe /optimize+ /debug- /out:tests\bin\ExpansionTests.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Xml.dll @wpf src\Native.cs src\AppLog.cs src\PluginAssemblyCache.cs src\WheelLayout.cs src\FolderLoader.cs src\BrowserTabs.cs src\WheelSpace.cs src\WheelExpansions.cs src\ShortcutResolver.cs src\CustomIcons.cs src\SvgRenderer.cs tests\ExpansionTests.cs
.\tests\bin\ExpansionTests.exe

# SpaceTests（TESTHOOKS）里的 Scenario_WindowExpansion：注册 TestWheelExpansion → 打开空间 → 悬停窗口 0.5s → 第二层 → 悬停/松开 → Activate 收到 Data；关闭按钮/标签页场景用 TestWheelExpansion.TabMode（Expand 调 BrowserTabs.GetTabs、Activate 调 BrowserTabs.SelectTab）；完整编译命令见 README「测试」一节。
.\tests\bin\SpaceTests.exe
```

`tests\ExpansionTests.cs` 会在系统临时目录里用系统 `csc` 现场编译几个小程序集（正常插件、优先级/重名插件、损坏 DLL），把 `WheelExpansionRegistry.DirectoryOverride` 指向临时目录后验证：
`All/Find/PluginCount`、坏 DLL 不影响发现、优先级高者胜出、同 Id 只留第一个、`Expand` 返回项目/负载、`Activate` 拿回 `item.Data`、`Reload()` 不重复、`Expandable`、`IconPng`、`ExpandItem` 默认返回 null 与子层展开。注册表初始为空（不再有内置项），测试注册 3 个插件；`SpaceTests` 的浏览器标签场景由 `TestWheelExpansion.TabMode` 提供，不再依赖内置的 `browser-tabs`。

运行这些测试会在真实日志文件里留下几行测试用的 `[ERROR] Load wheel expansion plugin failed: ...\Temp\...\Broken.dll`——那是「坏 DLL 被正确忽略」的预期日志，不是故障。测试会临时写入并修改注册表的 `WheelExpansionRegistry.DirectoryOverride`（仅进程内静态字段，不改注册表/文件）。

---

## 10. 版本备注

- 引入版本：在「转盘空间第二层固定为浏览器标签页」之后，将其泛化为 `WheelExpansion` 体系，新增 `src\WheelExpansions.cs`、`examples\MyExpansion.cs`、`tests\ExpansionTests.cs` 与本文件。
- 同版本其它改动：灰幕淡入淡出（进入 0.26 秒逐渐变暗 / 退出 0.26 秒逐渐变亮）、转盘空间半径改为按槽位弦长计算（外环 18 槽位）等，细节见 `README.md` 的更新记录与「特性」一节。
- 公开类型是 `WheelExpansion` 系列；`WheelExpansionRegistry` 是 static 类，插件**不需要**也不应该自行加载其它插件 DLL（交给宿主做）。
- 本次改动：移除内置 `BrowserTabsExpansion`；新增 `WheelExpansionItem.IconPng` / `Expandable`、`WheelExpansion.ExpandItem`；新增 Chrome / Edge（标签页+收藏夹）与资源管理器（所有文件夹窗口）插件。
- **v1.8.0**：新增 `WheelPluginParameter`、`WheelPluginSettings` 及 `WheelExpansion.GetParameters()` / `GetParameterValue(string key)`；控制面板为已安装插件自动生成参数表单，提供显隐遮蔽、必填与长度校验、默认值和恢复已保存值；参数保存到 `%LOCALAPPDATA%\DesktopTurntable\plugin-parameters.xml`（明文 XML，详见 3.6）。同时加入 `WheelResidentPlugin` 常驻插件基类和独立发布的「设置」常驻插件。

## 剪贴板常驻插件

在「转盘空间 → 插件拓展」里启用或停用「剪贴板」。点击「记录上限」，可以把记录上限设为 6～48，默认 48。缩小上限会立即移除最旧的记录。

长按桌面空白处，悬停在剪贴板图标上，拖到记录后松开即可重新复制。时间使用本地 24 小时制，跨日不附日期。最近记录靠内，满页时三圈分别为 8、16、24 个位置。红色垃圾桶固定占首位，放不下的记录可用滚轮翻页。

拖到红色垃圾桶松开即可清空插件历史和 Windows 当前剪贴板，无需确认。不会删除原文件，也不会清除 Win+V 的系统历史。

- 文字保留纯文本，标为 T。图片以 PNG 保存在内存。复制 Office 文档、PDF、视频等文件时保留路径，多项选择算一条，显示首个文件的图标。
- 原文件移动或删除后不能通过旧路径恢复。选回剪切记录时按复制处理，不会再次移动文件。
- 记录可能含敏感信息。插件跳过标记为禁止保存的内容，其他应用不一定会提供该标记。历史不写入文件，停用、退出、重启或关机即清空。系统剪贴板及 Windows 自带的历史由系统管理。
