# 灰幕特效插件制作指南

这份文档是 **灰幕特效（Backdrop Effect）插件** 的完整开发手册。它回答三件事：特效插件到底是什么、宿主程序如何调用它、怎样从零写出并调试一个能在转盘里运行的特效。目前仓库自带 14 个可直接运行的开源码例，读完本文再去改它们会很容易。

> 适用版本：桌面转盘 **1.5 及以上**，.NET Framework 4.8（Windows 10/11 自带，不需要安装 .NET SDK 或 Visual Studio）。
>
> 📚 这是特效插件的完整制作指南。只想安装现成特效：打开控制面板 →「外观与灰幕 → 灰幕背景 → 特效商店」，在「插件商店 · 灰幕特效」中下载、更新或删除即可；仓库随附 14 个示例（仲夏流萤、星云幻境、深海潮汐、太阳系仪、暮色山岚、霜花微光、碧渊水母、樱色晚风、银河、黑洞、万花曼陀罗、镜水莲华、六出冰华、镜影蝶舞）。前 8 款自 v1.7.4 起可在商店直接下载，银河与黑洞自 v1.9.0 起上架，新增的四款对称美学特效也已在商店目录上架。想自己写：从[第 1 节](#1-原理特效插件是什么)读起，复制[最小模板](#41-最小可运行模板)就能编译出第一个 DLL。

## 0. 先看效果和源码

| 源码 | Id | 名称 | 画面 |
| --- | --- | --- | --- |
| `NebulaDriftEffect.cs` | `example-nebula` | 星云幻境 | 深紫夜色中缓慢漂移的紫 / 玫红 / 蓝 / 暖色星云，细碎星尘呼吸闪烁 |
| `FirefliesEffect.cs` | `example-fireflies` | 仲夏流萤 | 深绿夏夜，34 只暖绿与青金色流萤起伏飘动，远处芦苇剪影与花粉微光 |
| `OceanTidesEffect.cs` | `example-tides` | 深海潮汐 | 月下海面，四层前后起伏的蓝紫潮浪、碎月光、波峰亮线与上升气泡 |
| `OrreryEffect.cs` | `example-orrery` | 太阳系仪 | 脉动日冕的太阳、八大行星沿倾斜轨道公转、土星环、小行星带、地球的月亮与闪烁星空，带发光尾迹与渐隐轨道 |
| `DuskRidgeEffect.cs` | `example-dusk-ridge` | 暮色山岚 | 暮紫到橙金的落日、三层山脊与湖面倒影，飞鸟、薄雾和波光微动（纯矢量渐变，无位图） |
| `FrostBloomEffect.cs` | `example-frost-bloom` | 霜花微光 | 极光、雪山雪原与旋转的六角冰晶，霜羽、雪尘和星点闪烁（纯矢量，无位图） |
| `JellyfishDriftEffect.cs` | `example-jellyfish-drift` | 碧渊水母 | 深蓝碧海的光柱里五只水母分层上浮，触须轻摆、伞盖呼吸发光、海草摇曳（纯矢量） |
| `SakuraBreezeEffect.cs` | `example-sakura-breeze` | 樱色晚风 | 粉紫暮色、暖色太阳光斑与花枝，三十片花瓣和前景虚化光斑随风旋转飘散（纯矢量） |
| `GalaxyEffect.cs` | `example-galaxy` | 银河 | 紫蓝旋臂与金白核心缓缓旋转，蓝紫恒星云、暖色尘埃与闪烁星点构成深空旋涡（局部预计算纹理 + 矢量星尘） |
| `BlackHoleEffect.cs` | `example-black-hole` | 黑洞 | 金橙吸积盘旋绕纯黑事件视界，后方盘面弯折成引力透镜光弧，星尘与光丝沿轨道流动（局部预计算纹理 + 矢量光丝） |
| `MandalaEffect.cs` | `example-mandala` | 万花曼陀罗 | 靛紫夜空下 D8 对称的八重曼陀罗：青紫宝石花瓣、八颗金珠与中心八角金星层层相绕、反向旋转（纯矢量） |
| `LotusEffect.cs` | `example-lotus` | 镜水莲华 | 青黑水面上的 D12 对称三层十二瓣粉莲：金色花蕊、涟漪水环与对称漂移光点（纯矢量） |
| `SnowflakeEffect.cs` | `example-snowflake` | 六出冰华 | 冰蓝夜色中的 D6 对称六出雪花：双层晶体反向旋转、六颗卫星小雪花沿轨道同行、闪烁冰尘（纯矢量） |
| `ButterflyEffect.cs` | `example-butterfly` | 镜影蝶舞 | 紫暮中左右镜像对称的珠光蝴蝶：前后翅珠光斑点闪烁、蝶翼轻颤翻飞、触角与星尘微动（纯矢量） |

![四种示例特效的静态合并预览](screenshots/example-effects.png)

![v1.7.4 新增四款低内存动态特效：暮色山岚、霜花微光、碧渊水母、樱色晚风](screenshots/new-effects-v174.png)

![v1.9.0 银河：紫蓝旋臂与金白核心](screenshots/effect-galaxy-v190.png)

![v1.9.0 黑洞：金橙吸积盘、引力透镜光弧与纯黑事件视界](screenshots/effect-black-hole-v190.png)

![四款对称美学示例特效：左上万花曼陀罗、右上镜水莲华、左下六出冰华、右下镜影蝶舞](screenshots/effect-symmetry.png)

> 上图为真实 `PaintStatic` + `PaintFrame` 输出；实际特效是持续运动的灰幕背景。

| 文件 | 作用 |
| --- | --- |
| `NebulaDriftEffect.cs` | 四朵多色星云漂移与呼吸（每朵在 `PaintStatic` 预烘焙成径向渐变位图，帧内 1:1 `DrawImage` 直绘），96 颗细星闪烁 |
| `FirefliesEffect.cs` | 确定性分布的 34 只带多层暖光晕的流萤，静态层含芦苇剪影 |
| `OceanTidesEffect.cs` | 四层 `GraphicsPath` 渐变海浪、月光碎线与气泡 |
| `OrreryEffect.cs` | 太阳与八大行星、倾斜轨道、土星环、小行星带、月亮与闪烁星空 |
| `DuskRidgeEffect.cs` | 多段渐变色天空、程序化曲线山脊、湖面反光与飞鸟；只在静态层创建渐变对象 |
| `FrostBloomEffect.cs` | 极光曲线、山与雪原、旋转六角冰晶；每帧用同一支 `Pen` 绘制节点和分形，无大位图 |
| `JellyfishDriftEffect.cs` | 光柱、海草、五只水母（光晕、触须、伞盖）全部由 GDI+ 图元与缓存 `Brush/Pen` 绘制 |
| `SakuraBreezeEffect.cs` | 渐变黄昏、程序化花枝与三十个花瓣多边形；复用同一 `SolidBrush` 和 8 点数组 |
| `GalaxyEffect.cs` | `PaintStatic` 只生成一张 896×896 的星云旋臂核心；2300 颗星尘静态分布，动态层用缓存的画刷/钢笔叠加 172 颗轨道星、58 颗闪烁星与几团柔光，全部坐标相对局部半径 |
| `BlackHoleEffect.cs` | `PaintStatic` 逐像素烘焙一张 1024×1024 的吸积盘/透镜光弧/黑洞核心；动态层仅叠加 132 颗星、34 条光丝笔与 76 个火花光点 |
| `MandalaEffect.cs` | D8 对称：只定义一片 `_petal` 花瓣与一颗八角 `_star`，靠 `RotateTransform` 复现 8 瓣；分离花萼 / 主瓣 / 金珠 / 中瓣 / 内瓣 / 星心六层，青紫与金色在反向旋转中呼吸开合 |
| `LotusEffect.cs` | D12 对称：一片宽花瓣 `_petal` + 中脉 `_sheen` 由 `DrawPetalRing` 旋转 12 次成环，三层环正反转动、开合各不相同；涟漪、花蕊、雄蕊与漂移光点全部按 12 或 6 的倍数对称布置 |
| `SnowflakeEffect.cs` | D6 对称：一条冰晶主枝 `_arm`（中央柄 + 菱形尖 + 四对 ±60° 侧枝）旋转 6 次成晶体，内层 30° 错位反向旋转；六个卫星小雪花沿 1.15R 轨道绕行、自转，冰尘按 6 重对称闪烁 |
| `ButterflyEffect.cs` | 左右镜像对称：只绘制右半的前后翅、内层翅与翅脉，`ScaleTransform(-1, 1)` 画出左半；`flap = 0.58 + 0.42·(0.5 + 0.5·cos(1.45t))` 驱动双翅同步开合，躯干、触角、斑点与背景星尘均沿中轴对称 |
| `build.ps1` | 一条命令编译全部示例并安装到当前用户的特效目录 |

> **内存友好做法（v1.7.4 四款新示例）**：不创建全屏 `Bitmap`、不加载贴图、不逐像素 `SetPixel`，也不在动画帧里反复 `new Pen/Brush/GraphicsPath`；几何点在栈上的短数组中复用，只有极少量 GDI 对象常驻。DLL 本体约 9–11 KB，1200×760 的单帧绘制约 0–1 ms，可作为低配机器 / 4K 屏写特效的模板。
>
> **局部纹理 + 矢量动态层（v1.9.0 银河 / 黑洞）**：`PaintStatic` 仅预计算一张 896×896（银河）或 1024×1024（黑洞）的预乘 ARGB 星云/吸积盘纹理，不创建全屏位图；每帧只在缓存的位图上叠加少量矢量星点、光丝与柔光。开发机 1600×900 实测每帧约 0.5 ms、DLL 约 16 KB。两张纹理的像素缓冲约为 3.1 MiB / 4 MiB，随插件实例常驻；禁用或卸载后宿主释放实例引用，由垃圾回收释放纹理。内存特别紧张时仍应优先选择上面的纯矢量做法。

---

## 1. 原理：特效插件是什么

1. **文件形态**：一个普通 **.NET Framework 4.8 类库 DLL**（`.dll`），不是图片、JSON 或配置文件。
2. **编译引用**：DLL 引用 `DesktopTurntable.exe`，继承其中的 `DesktopTurntable.BackdropEffect`。编译只需要 `DesktopTurntable.exe` 和系统自带的 `System.Drawing.dll`。
3. **安装位置**：当前用户目录 `%LOCALAPPDATA%\DesktopTurntable\effects\`（即 `C:\Users\<你>\AppData\Local\DesktopTurntable\effects`）。
4. **发现方式**：宿主扫描该目录的 `*.dll`（按文件名排序），用反射查找 **public、非抽象、实现了 `BackdropEffect`、且有无参构造函数** 的类。每个类实例就是一个可选项；**一个 DLL 可以包含多个特效类**，也可以一组一个。
5. **显示位置**：
   - 控制面板 → **外观与灰幕 → 灰幕背景**：出现在「灰幕背景特效」卡片网格中、内置 8 种特效卡片之后；每张已下载特效卡片右上角、选中圆点左侧带 **删除** 按钮，点击并确认后会删除该特效所属的整个插件 DLL（DLL 正被占用时在下次启动时自动删除）。
   - 特效的启用/停用开关与独立的「已下载的灰幕特效插件」分区已移除；旧版本写入的 `.disabled` 停用状态不再生效，所有已安装特效都会直接显示并可用。
   - 旧版托盘菜单「灰幕背景特效」也可选择或重新加载。
6. **选中后的执行流程**：

```text
打开转盘
  → 第一次需要绘制背景
      → 新建/复用该特效实例
      → 调用一次 PaintStatic(g, bounds, dpiScale)      // 生成整张不透明底图并缓存
  → 动画计时器约每 33 ms 跳一次（≈30 fps，转盘可见且 Animated=true 时）
      → 调用 PaintFrame(g, bounds, dpiScale, seconds)   // 在缓存的底图上叠加这一帧的透明动态元素
  → 转盘收起后动画停止，底图缓存继续保留
  → 切换特效 / 窗口尺寸改变 / DPI 改变时重新调用 PaintStatic
```

> 关键区别：**静态背景只画一次并缓存；动态元素每帧只重画自己。** 把星空、山、海、光晕底图全部放在 `PaintStatic`，把飞动、闪烁、波浪相位放在 `PaintFrame`，是写高性能特效最重要的习惯。

---

## 2. 最快的上手方式

在仓库根目录打开 PowerShell；先退出正在运行的桌面转盘（否则旧 DLL 被当前进程加载，Windows 无法覆盖它）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File examples\effects\build.ps1

# 也可以输出到别处，再手动复制到 effects 目录：
powershell -NoProfile -ExecutionPolicy Bypass -File examples\effects\build.ps1 -OutputDir C:\Temp\my-effects
```

然后在 **控制面板 → 外观与灰幕 → 灰幕背景 → 重新加载** 即可看到新卡片；点击卡片立即切换。

脚本对每个 `.cs` 做的等价命令：

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" `
    /nologo /target:library /optimize+ /codepage:65001 `
    /reference:dist\DesktopTurntable.exe /reference:System.Drawing.dll `
    /out:NebulaDriftEffect.dll examples\effects\NebulaDriftEffect.cs
# 默认输出到 %LOCALAPPDATA%\DesktopTurntable\effects
```

> 说明：`csc.exe` 是 .NET Framework 自带的 **C# 5** 编译器，不要使用 C# 6+ 语法（例如 `nameof`、`?.`、字符串内插 `$""`、表达式体成员）。可用语言特性以 C# 5 为上限。

---

## 3. API 契约（必须准确实现）

完整定义见 `src\BackdropEffects.cs` 顶部，去掉注释后只有下面这些：

```csharp
namespace DesktopTurntable
{
    public abstract class BackdropEffect
    {
        public abstract string Id { get; }
        public abstract string DisplayName { get; }
        public virtual bool Animated { get { return false; } }
        public float OriginX { get; private set; }
        public float OriginY { get; private set; }
        public bool HasOrigin { get; private set; }
        public void SetOrigin(float x, float y);

        public abstract void PaintStatic(Graphics g, Rectangle bounds, float dpiScale);
        public virtual void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds) { }
    }
}
```

| 成员 | 什么时候调用 | 你必须做什么 |
| --- | --- | --- |
| `Id` | 加载时读一次 | 稳定、唯一、建议全小写带作者前缀，如 `example-nebula`。不区分大小写，与内置或其他插件重复时后来的会被忽略；发布后不要改。 |
| `DisplayName` | 加载时读一次 | 卡片上的名字，可随意改；留空会退回显示 `Id`。 |
| `Animated` | 加载时读一次 | `false`（默认）表示静态特效，只显示 `PaintStatic` 结果；`true` 才需要实现并播放 `PaintFrame`。 |
| `HasOrigin` / `OriginX` / `OriginY` | 每次打开转盘前由宿主调用 `SetOrigin` 更新 | 只读坐标，单位是灰幕窗口的本地像素（左上角为原点）。`HasOrigin == false` 表示尚未记录起点，应回退到 `bounds` 中心。位置感知特效（例如太阳系仪、水波涟漪）应在 `PaintStatic` / `PaintFrame` 中优先使用这组坐标，而不是写死中心。起点是按下鼠标时的位置，在本轮手势中不会跟随鼠标移动；父类已提供 `SetOrigin`，插件无需也不应自己改写。 |
| `PaintStatic(g, bounds, dpiScale)` | 首次显示、切换特效、窗口尺寸或 DPI 改变时 | **必须用不透明内容完整覆盖 `bounds`**（含四角）。结果被缓存；不要在这里画会动的粒子。 |
| `PaintFrame(g, bounds, dpiScale, seconds)` | 仅 `Animated == true` 时，转盘展开期间约 30 fps | 在缓存底图上叠加这一帧的动态内容。**不要清空背景、不要重涂整块不透明底色。** 可以什么都不做。 |

### 3.1 宿主提供的 `Graphics` 状态与保证

- `g` 由宿主创建并管理，可直接用 `SolidBrush` / `Pen` / `LinearGradientBrush` / `PathGradientBrush` / `GraphicsPath`。
- `bounds` 是整块灰幕的本地矩形（在当前实现中就是 `(0, 0, 窗口宽, 窗口高)`）；窗口通常是全屏尺寸，会随分辨率、缩放和多显示器变化。
- `dpiScale` 是当前窗口 DPI 缩放倍数（100% 为 `1.0`，150% 为 `1.5`）。线宽、半径、字体等“物理尺寸”建议乘以它；百分比坐标直接用宽高算即可。
- `seconds` 是单调增长的动画秒数（`double`），从本次动画开始计时，可能很大，不要转成 `int` 毫秒或假设从零开始。
- 动画由 UI 线程计时器驱动（约 30fps），`PaintStatic` / `PaintFrame` 都在绘制路径中执行；**不要阻塞、弹窗、`Application.DoEvents()`、`Thread.Sleep`**，也不要在绘制中做网络或磁盘 I/O。
- 异常保护：宿主会捕获 `PaintStatic` / `PaintFrame` 的异常并写入上层 `log.txt`，特效报错不会让主程序崩溃，但那一帧会缺失或退回底色。频繁抛异常既看不到效果也会拖慢界面。

> 安全提示：特效 DLL 是运行在桌面转盘进程内的普通 .NET 代码（完全信任权限），不是沙箱。请只安装你信任来源的 DLL。仓库示例和官方商店条目均附源码可审计。

---

## 4. 从零写一个特效

### 4.1 最小可运行模板

新建 `MyBackdropEffect.cs`，保存为 UTF-8：

```csharp
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    public sealed class MyBackdropEffect : BackdropEffect
    {
        public override string Id { get { return "my-backdrop"; } }
        public override string DisplayName { get { return "我的背景"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            // 不透明的底：渐变矩形的 Height 用 +1，避免 GDI+ 底边漏一个像素。
            using (LinearGradientBrush b = new LinearGradientBrush(
                new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height + 1),
                Color.FromArgb(255, 16, 23, 42), Color.FromArgb(255, 3, 7, 18), 90f))
            {
                g.FillRectangle(b, bounds);
            }
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float x = bounds.X + w * (0.5f + 0.25f * (float)Math.Cos(seconds * 0.6));
            float y = bounds.Y + h * (0.5f + 0.20f * (float)Math.Sin(seconds * 0.6));
            float r = 30f * (dpiScale <= 0f ? 1f : dpiScale);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(40, 125, 211, 252)))
            {
                g.FillEllipse(b, x - r, y - r, r * 2f, r * 2f);
            }
        }
    }
}
```

编译并安装：

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" `
  /nologo /target:library /optimize+ /codepage:65001 `
  /reference:dist\DesktopTurntable.exe /reference:System.Drawing.dll `
  /out:MyBackdropEffect.dll MyBackdropEffect.cs
Copy-Item .\MyBackdropEffect.dll "$env:LOCALAPPDATA\DesktopTurntable\effects\MyBackdropEffect.dll" -Force
```

然后打开/重新加载控制面板的「外观与灰幕」选中「我的背景」。

### 4.2 只想要静态背景？

`Animated` 保持默认 `false`，只实现 `PaintStatic` 即可，`PaintFrame` 不会调用。例如静态渐变 + 几何图案：

```csharp
public sealed class MyStaticEffect : BackdropEffect
{
    public override string Id { get { return "my-static"; } }
    public override string DisplayName { get { return "静态夜色"; } }

    public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
    {
        using (LinearGradientBrush b = new LinearGradientBrush(
            new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height + 1),
            Color.FromArgb(255, 10, 22, 40), Color.FromArgb(255, 3, 8, 18), 90f))
            g.FillRectangle(b, bounds);
        // 用 SolidBrush(Color.FromArgb(alpha, r, g, b)) 半透明叠加在已不透明的底色上。
        using (SolidBrush glow = new SolidBrush(Color.FromArgb(22, 56, 189, 248)))
            g.FillEllipse(glow, bounds.Width * 0.15f, bounds.Height * 0.10f,
                bounds.Width * 0.55f, bounds.Height * 0.55f);
    }
}
```

### 4.3 多个特效放在同一个 DLL

只要在同一个程序集里写多个 **public、非抽象、有无参构造** 的 `BackdropEffect` 子类即可；每个类的 `Id` 必须不同。在「外观与灰幕 → 灰幕背景」里每个类各自显示为一张卡片，卡片右上角、选中圆点左侧的删除按钮删除的是它们所属的整个插件 DLL（该 DLL 里的全部特效会一起移除）。若想让每个特效单独删除/卸载，请分别编成不同 DLL。

---

## 5. 写出好看的特效：实战要点

### 5.1 静态层 / 动态层正确分工

- `PaintStatic` 适合：底色渐变、星云大光斑、地平线、山/海浪静态轮廓、远景剪影、固定网格。
- `PaintFrame` 适合：粒子位置变化、呼吸闪烁透明度、行波相位移动、旋转刻度、尾迹、上升气泡。
- `PaintFrame` 只能用**半透明叠加**（`Color.FromArgb(alpha, ...)`）。不要 `g.Clear(...)`，那会擦掉缓存的背景；也不要 `g.FillRectangle(不透明背景)` 每帧重铺。
- 如果某个动态元素是常驻静态结构（例如星盘刻度），在 `PaintStatic` 画一次，只在 `PaintFrame` 旋转/高亮。

### 5.2 用确定性时间函数，不要每帧重建随机粒子

- 正确：用 `seconds` 做 `Math.Sin/Cos`、取模偏移；粒子初始位置用 `i` 的整数 hash 或固定数组，初始化后保存在实例字段中。
- 不建议：`PaintFrame` 里每次 `new Random()`，会让粒子闪烁跳变。
- `seconds` 可能持续很久：用 `% 1`、`Math.Sin` 等周期性函数；避免对 `seconds` 直接做无界累加、超大数组或逐渐增长的历史列表。
- 动画是从选中/打开转盘时开始计时的，不要假设上一帧一定在 33ms 前；若需要帧间平滑，用 `seconds` 的绝对函数而非固定增量。

### 5.3 响应任意尺寸、高 DPI 和负坐标

- 所有布局用 `bounds.Width` / `bounds.Height` 的百分比或相对位置，不要写死 1920×1080；也不要假设 `bounds.X/Y` 永远是 0（虽然当前宿主传 (0,0,w,h)）。
- 细线/描边/高光半径可用 `float s = dpiScale <= 0f ? 1f : dpiScale;` 后相乘；`bounds` 已是物理像素尺寸，百分比无需再乘 DPI。
- `Pen` 宽度、光晕半径都尽量与 `Math.Min(w,h)` 成比例，避免在 4K 屏上只剩几个像素。
- `PaintStatic` 必须覆盖整个 `bounds`：`LinearGradientBrush` 矩形宽度或高度为 0 时会抛异常；高度建议 `+1`。角落也要被底层不透明填满。

### 5.4 GDI+ 的对象生命周期

- 每个 `Brush` / `Pen` / `GraphicsPath` / `Font` / `Bitmap` 用 `using` 包裹，GDI 句柄泄漏会让长期运行的动画越来越卡甚至崩。
- 渐变画刷每帧复用字段或创建小对象都可以，但注意静态字段不是必需的；一个实例会缓存整个会话。从 1.5 起，内置示例和示例插件演示了**复用画刷、缓存渐变/路径并避免帧间分配**的写法：动态帧只更新自己的相位和透明度，不重建大对象；长期播放或低配设备建议照这个方式写。
- `GraphicsPath` 的 `AddLine/AddBezier/AddCurve` 等 API 在 System.Drawing 中可用，无需 System.Windows.Forms。
- 抗锯齿由宿主 `OnPaint` 设置；不要自己改宿主的 CompositingMode 后不恢复。若临时修改 `g` 的状态，用 `GraphicsState s = g.Save(); try { ... } finally { g.Restore(s); }`。

### 5.5 性能基准

- 动态层约 30fps，绘制预算通常 **几毫秒/帧**。先做静态层，再让每帧只画十几到几十个动态对象。
- 避免每帧：创建超大位图、调用 `Image.FromFile`、读取磁盘/网络/注册表、反射、LINQ 大列表、`Application.DoEvents`。
- 粒子上限建议几十个；背景纹理用 `LinearGradientBrush`/`PathGradientBrush`，不要用逐像素 `SetPixel`（非常慢）。
- 若静态层包含极大路径，只在 `PaintStatic` 画一次，不要在 `PaintFrame` 重复构建。
- 可以在 `PaintStatic` 创建并缓存 `Bitmap` 纹理，但必须正确释放；更简单是直接由 `PaintStatic` 画矢量图形。`PaintStatic` 在尺寸 / DPI / 切换特效时只会重画一次。
- GDI+ 的 `PathGradientBrush.FillPath` 是逐像素软件填充，**带缩放**的透明 `DrawImage` 也很慢：大面积每帧使用会掉到个位数帧率（例如星云幻境 1.1.0 在 2560×1600 下约 149 ms/帧）。做法是像星云幻境 1.2.0 那样：在 `PaintStatic`（或首次使用时）把柔和的径向渐变**烘焙成整尺寸的 32bppPArgb 位图**（`LockBits` 直接写像素，注意预乘 alpha），帧内只做**不缩放**的 1:1 `DrawImage` 平移叠加，约 12 ms/帧；若每帧变化的是亮度/颜色，就缓存多张或配合少量矢量绘制。
- 连续动画的热路径（`PaintFrame`）尽量零分配：把 `SolidBrush`、`Pen`、`LinearGradientBrush`、`GraphicsPath` 放进实例字段并在尺寸变化时重建，帧中只改 `Color`/透明度/位置，或用完后在 `Dispose` 释放。不要每帧 `new Bitmap` 或反复 `string.Format`。
- 宿主侧的开销也计入每帧预算：v1.8.1 起灰幕背景和模糊直接在分层 DIB 上按行合成，不再保留整屏托管副本；隐藏后释放图层与行缓冲。因此 `PaintStatic`/`PaintFrame` 仍应避免自己再创建整屏临时位图或逐像素 `SetPixel`，把全屏级的缓存限制在真正需要的静态层。

### 5.6 主题与可发现性

- 取色给出清晰主色和低饱和暗底，保证上面的转盘文字和图标仍可读；避免整屏纯白或高对比噪点。
- `DisplayName` 用 2~8 个中文字符较短；`Id` 用英文小写连字符，发布后稳定不变，避免抢占别人的名字。
- 示例源码约 2.7 万字符，可以直接复制 `NebulaDriftEffect.cs` 改 `Id`、`DisplayName` 和色彩做自己的第一版。

---

## 6. 本地调试与验证

### 6.1 不改宿主直接出图

可以写一个临时测试程序引用 `dist\DesktopTurntable.exe`，调用你的特效输出 PNG，这样每次改图不用重新打开转盘：

```csharp
using System;
using System.Drawing;
using System.Drawing.Imaging;
using DesktopTurntable;

class EffectPreview
{
    static void Main(string[] args)
    {
        BackdropEffect fx = new MyBackdropEffect(); // 你的类，或通过反射加载 DLL
        int w = 1280, h = 720;
        using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            fx.PaintStatic(g, new Rectangle(0, 0, w, h), 1.5f);
            if (fx.Animated) fx.PaintFrame(g, new Rectangle(0, 0, w, h), 1.5f, 2.4);
            bmp.Save("preview.png", ImageFormat.Png);
        }
    }
}
```

编译：`csc /target:exe /reference:dist\DesktopTurntable.exe /reference:System.Drawing.dll ...`，运行时把 `DesktopTurntable.exe` 和你的特效 DLL 放在同一目录或已加入探测路径。最好分别看 `PaintStatic` 单独结果、以及多个 `seconds` 值（例如 0、1.5、30、3600）确保动画平滑且大时间不异常。

### 6.2 在真实程序中调试

1. 退出桌面转盘 → 重新编译覆盖 DLL → 启动。
2. 控制面板 → 「外观与灰幕」→ **重新加载特效**；看是否出现卡片。
3. 点卡片切换；若未出现，看 `%LOCALAPPDATA%\DesktopTurntable\log.txt` 里的加载错误（常见：类非 public、抽象、不是 `BackdropEffect` 子类、缺无参构造、类型/程序集引用不匹配、编译语法错误、DLL 被占用没复制成功）。
4. 在「外观与灰幕 → 灰幕背景」中确认该特效卡片是否出现（所有已安装 DLL 都会加载，旧版 `.disabled` 停用状态已不再生效）；若没有出现，点「重新加载」并查看 `log.txt` 的加载错误。
5. 重新编译同名 DLL 前要先退出桌面转盘；若 DLL 已被进程加载，文件被锁不能覆盖，会报编译/写入失败。也可以直接改文件名输出新 DLL 做 A/B 测试。

### 6.3 常见问题排查表

| 现象 | 可能原因与处理 |
| --- | --- |
| 外观页没有新卡片 | 没放到 `%LOCALAPPDATA%\DesktopTurntable\effects`；或者没点「重新加载特效」；类不是 public 或少了无参构造；`Id` 与内置 8 种/别的插件重复。查看 `log.txt`。 |
| 卡片出现但画面黑屏/底色 | `PaintStatic` 没有铺满 `bounds` 或抛异常。先断开 `PaintFrame` 只测静态层。 |
| 动画只有拖影/背景被擦掉 | `PaintFrame` 里调了 `g.Clear` 或铺了不透明背景；只画透明叠加层。 |
| 动画卡顿 | 每帧创建大位图/大量 GDI 对象/像素级绘制/复杂 LINQ；减少动态对象，把重内容移到 `PaintStatic`。 |
| 换分辨率或 150% 缩放后变形/线条过细 | 使用 `bounds.Width/Height` 比例坐标，线宽/半径乘 `dpiScale`，不要写死像素。 |
| 加载报 `Unable to load DLL`/类型转换失败 | 编译引用的是旧版/不同路径的 exe，或者用了别的框架目标；用仓库 `dist\DesktopTurntable.exe` 和系统 csc 重新编译。确保是 `/target:library`。 |
| 改了 DLL 没变化 | 同名 DLL 已经被当前进程加载，覆盖未生效；退出程序再编译/复制，或换个 DLL 文件名。 |
| 动画在转盘打开时不动 | 检查 `Animated` 是否返回 `true`；静态特效默认只画 `PaintStatic`。转盘收起后本来就会停止绘制。 |
| 想要特效出现在外观与灰幕 | 存在同名导出即可：灰幕背景页的卡片网格会自动列出，已下载特效卡片右上角、选中圆点左侧带删除按钮。 |

### 6.4 日志和版本兼容

- 应用日志：`%LOCALAPPDATA%\DesktopTurntable\log.txt`。加载失败记录为 `Load effect plugin failed`、`Create effect plugin failed`，绘制异常为 `Paint backdrop failed` / `Paint backdrop frame failed`。
- 当前插件 API 是源码 ABI：`BackdropEffect` 的成员是虚方法。发布后候选移除/改签名会导致旧 DLL 加载时报 `TypeLoadException`/`MissingMethodException`，因此 API 尽量保持二进制兼容。
- DLL 应在目标机器的 .NET Framework 4.8 下运行；不要使用 .NET Core/.NET 6+ 类型（如 `Span<T>`、`System.Text.Json`）。

---

## 7. 发布你的特效插件

一个可分发特效最少包含：`<唯一名称>.dll`（或若干 `.cs` 源码 + 构建命令），建议同时附 `README.md` 说明 Id、DisplayName、是否 Animated、截图、系统要求、开源许可证。

发布前检查表：

- [ ] 源码中 `Id` 全局唯一、发布后不改；`DisplayName` 简短清楚；`Animated` 正确。
- [ ] `PaintStatic` 覆盖整个画面且不透明；`PaintFrame` 只叠加透明层；不调用 `Application.DoEvents/Thread.Sleep`。
- [ ] 在 1280×720、1920×1080、2560×1440 与 150% DPI 下分别看过静态帧；测试 `seconds` 很大时无异常。
- [ ] 关闭再打开转盘、点其他特效再切回，动画能重新运行且无 GDI 句柄持续增长。
- [ ] 仅引用 `DesktopTurntable.exe` 与 .NET Framework 自带程序集，目标为 .NET Framework 4.8、C# 5 可编译。
- [ ] 如果上架本仓库的 GitHub 特效目录：把 DLL 放进 `marketplace/effects/`（可附说明/截图），在 `marketplace/catalog.json` 里登记 `kind: "effect"`、Id、名称、版本、下载文件名、SHA-256 与大小；在控制面板「外观与灰幕 → 灰幕背景 → 特效商店」（「插件商店 · 灰幕特效」）中会自动拉取并显示；名称或 Id 不得与已有插件重名。
- [ ] 运行仓库根目录的 `python tools/verify_marketplace.py`，确认登记的 DLL 存在、大小和 SHA-256 一致；再提交 PR，等待合并后所有用户就能在「外观与灰幕 → 灰幕背景 → 特效商店」看到并下载你的特效。

安装给普通用户时，把 DLL 放进 `%LOCALAPPDATA%\DesktopTurntable\effects` 后点「重新加载」。卸载时在「外观与灰幕 → 灰幕背景」点击对应特效卡片右上角、选中圆点左侧的删除按钮并确认，整个插件 DLL 会被删除（被占用时会在下次启动删除），或退出程序后手动删文件。灰幕特效不再提供启用/停用开关。

---

## 8. 相关文件索引

| 路径 | 说明 |
| --- | --- |
| `src\BackdropEffects.cs` | `BackdropEffect` 抽象契约、8 个内置特效、加载器 `BackdropEffectRegistry`。 |
| `src\WheelForm.cs` | 静态底图缓存、约 30fps 动画计时、`PaintStatic/PaintFrame` 调用点。 |
| `src/PanelBackdropPage.cs`、`src/PanelPluginPages.cs`、`src/MarketStorePage.cs` | 灰幕背景页特效网格与非预装特效卡片删除 UI，以及特效商店（下载/更新/删除）；`PanelPluginPages.cs` 仅管理转盘拓展。 |
| `examples\effects\*.cs` | 十四个完整可运行示例（旧四款 + v1.7.4 新增暮色山岚 / 霜花微光 / 碧渊水母 / 樱色晚风 + v1.9.0 新增银河 / 黑洞 + 新增四款对称美学特效：万花曼陀罗 / 镜水莲华 / 六出冰华 / 镜影蝶舞）。 |
| `examples\effects\build.ps1` | 批量编译并安装示例到当前用户目录。 |
| `docs\screenshots\example-effects.png`、`docs\screenshots\new-effects-v174.png`、`docs\screenshots\effect-galaxy-v190.png`、`docs\screenshots\effect-black-hole-v190.png`、`docs\screenshots\effect-symmetry.png` | 十四款示例真实渲染预览。 |
| `docs\marketplace.md` | 上架到 GitHub 插件与特效商店时的目录格式、DLL 与 SHA-256 校验规则。 |
| `examples\MyBackdropEffect.cs` | 旧版最小示例（建议以 `examples\effects\` 十四个示例为准）。 |

如果只是想快速修改：复制 `NebulaDriftEffect.cs` 为新文件名 → 改 `Id` 和 `DisplayName` → 运行 `examples\effects\build.ps1` → 在控制面板重新加载。祝做出漂亮的灰幕特效！

---

## 9. 常见问题（FAQ）

**Q：必须先学 C# 或安装 Visual Studio 吗？**
不用。记事本写一个 `.cs` 文件即可，系统自带的 `csc.exe` 会编译。示例工程 14 个文件全部不依赖 NuGet/第三方库。

**Q：一个 DLL 只能有一个特效吗？**
不是。一个 DLL 可以有多个 `public` 的 `BackdropEffect` 子类，各自实现不同 `Id`；在「外观与灰幕 → 灰幕背景」里每个类各显示为一张卡片，卡片上的删除按钮会删除整个插件 DLL（其中的全部特效一起移除）。

**Q：为什么我画的东西没有动？**
确认 `Animated` 返回 `true`，并把移动/闪烁的元素放到 `PaintFrame`；`PaintStatic` 只会被调用一次并缓存。还要确认 `PaintStatic` 没把整个画面用不透明色盖住动态层——`PaintFrame` 中只画半透明小元素。

**Q：转盘打开时卡顿或 GDI 句柄持续增长怎么办？**
把 `new Pen/Brush/GraphicsPath` 移出每帧循环，尺寸变化才重建；不要每帧从文件加载位图，不要对全屏逐像素 `SetPixel`。在任务管理器里观察 GDI 对象数，切换特效/关闭重开后应保持稳定。

**Q：为什么我的 DLL 加载失败？**
依次确认：目标框架 `.NET Framework 4.8`、编译参数 `/target:library`、引用的是仓库的 `dist\DesktopTurntable.exe` 和 `System.Drawing.dll`、类为 `public` 且有无参构造、`Id` 未被占用、DLL 所在目录确实是 `%LOCALAPPDATA%\DesktopTurntable\effects`。然后看 `log.txt` 的 `Load effect plugin failed` 记录。

**Q：怎么进 GitHub 商店？**
参照 `docs\marketplace.md` 准备 `marketplace/effects/<Name>.dll` 并在 `marketplace/catalog.json` 增加条目，运行 `python tools/verify_marketplace.py`，提交 PR。合并后用户下次打开「插件商店」→「灰幕特效插件」即可看到；每个 DLL 的 SHA-256 和文件大小都会校验。
