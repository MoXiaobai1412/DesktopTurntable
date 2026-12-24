# 灰幕特效插件示例

把「外观与灰幕」页的背景特效做成一个普通 .NET Framework 4.8 类库 DLL 即可。本目录提供 4 个可直接安装的动态特效和一个一键构建脚本。

| 源码 | Id | 名称 | 画面 |
| --- | --- | --- | --- |
| `NebulaDriftEffect.cs` | `example-nebula` | 星云幻境 | 深紫夜色中缓慢漂移的紫/玫红/蓝/暖色星云，细碎星尘呼吸闪烁 |
| `FirefliesEffect.cs` | `example-fireflies` | 仲夏流萤 | 深绿夏夜，34 只暖绿与青金色流萤起伏飘动，远处芦苇剪影与花粉微光 |
| `OceanTidesEffect.cs` | `example-tides` | 深海潮汐 | 月下海面，四层前后起伏的蓝紫潮浪、碎月光、波峰亮线与上升气泡 |
| `OrreryEffect.cs` | `example-orrery` | 星轨仪 | 精细刻度星盘缓慢旋转，三层扫掠校准弧与五颗带发光尾迹的渐变行星 |

![四种示例特效的静态合并预览](../../docs/screenshots/example-effects.png)

> 上图来自真实 `PaintStatic` + `PaintFrame` 输出；实际特效是持续运动的背景。

## 1. 文件与加载规则

- 特效就是一个 **.NET Framework 4.8 类库 DLL**（不是图片、JSON 或配置文件）。一个 DLL 里可以有多个特效类，也可以一个 DLL 只放一种（本目录脚本按源码文件分别输出 DLL）。
- 载入时程序扫描 `%LOCALAPPDATA%\DesktopTurntable\effects\*.dll`，用反射寻找其中 **public、非抽象、带无参构造函数的 `DesktopTurntable.BackdropEffect` 子类**。
- 每个子类必须提供唯一的 `Id`（不区分大小写，不能与内置 8 种或其它插件冲突）和非空的 `DisplayName`；否则该特效不会出现在外观页，失败原因写入同目录上级的 `log.txt`。
- DLL 引用的 DesktopTurntable 版本要匹配当前 `dist\DesktopTurntable.exe`。源码编译时只需要 `DesktopTurntable.exe` 与系统自带的 `System.Drawing.dll`，无需安装 SDK。
- 放进 DLL 后，打开 **控制面板 → 外观与灰幕 → 重新加载特效**，新特效即出现并可在卡片中点选；也可以在「插件管理」页启用/停用/删除整个特效 DLL。若同名 DLL 已被当前进程加载，重新编译前请先退出桌面转盘再运行脚本。

## 2. 最快的开始方式

在仓库根目录打开 PowerShell（Windows 10/11 自带 .NET Framework 4.8）：

```powershell
# 退出正在运行的桌面转盘（若它已经加载过旧版示例 DLL），然后：
powershell -NoProfile -ExecutionPolicy Bypass -File examples\effects\build.ps1

# 指定其它输出文件夹也可以：
powershell -NoProfile -ExecutionPolicy Bypass -File examples\effects\build.ps1 -OutputDir C:\Temp\my-effects

# 然后在 控制面板 → 外观与灰幕 → 重新加载特效
# 或在 控制面板 → 插件管理 → 重新加载特效 / 重新打开程序
```

脚本做的事情等价于对每个 `.cs` 执行：

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" `
    /nologo /target:library /optimize+ /codepage:65001 `
    /reference:dist\DesktopTurntable.exe /reference:System.Drawing.dll `
    /out:NebulaDriftEffect.dll examples\effects\NebulaDriftEffect.cs
# 默认直接输出 / 覆盖到 %LOCALAPPDATA%\DesktopTurntable\effects
```

## 3. 一个特效最小长什么样

`BackdropEffect` 的契约（`src\BackdropEffects.cs`）：

```csharp
namespace DesktopTurntable
{
    public abstract class BackdropEffect
    {
        public abstract string Id { get; }
        public abstract string DisplayName { get; }
        public virtual bool Animated { get { return false; } }

        // 必须完全不透明地覆盖 bounds。窗口尺寸 / DPI / 切换特效时只调用一次，结果会缓存。
        public abstract void PaintStatic(Graphics g, Rectangle bounds, float dpiScale);

        // 仅当 Animated == true 时，展开转盘期间约 30 fps 在已缓存的静态层上调用；
        // 只画这一帧的透明运动元素，不要重新铺不透明背景。
        public virtual void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds) { }
    }
}
```

最小模板（其余完整写法直接看本目录四个 `.cs`）：

```csharp
using System;
using System.Drawing;

namespace DesktopTurntable
{
    public sealed class MyBackdropEffect : BackdropEffect
    {
        public override string Id { get { return "my-backdrop"; } }
        public override string DisplayName { get { return "我的背景"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            // 必须铺满边界，连四角都不透明。
            using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height + 1),
                Color.FromArgb(255, 16, 23, 42), Color.FromArgb(255, 3, 7, 18), 90f))
                g.FillRectangle(brush, bounds);
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            float w = bounds.Width, h = bounds.Height;
            float x = w * (0.5f + 0.25f * (float)Math.Cos(seconds * 0.6));
            float y = h * (0.5f + 0.20f * (float)Math.Sin(seconds * 0.6));
            float r = 30f * (dpiScale <= 0f ? 1f : dpiScale);
            using (var b = new SolidBrush(Color.FromArgb(40, 125, 211, 252)))
                g.FillEllipse(b, x - r, y - r, r * 2f, r * 2f);
        }
    }
}
```

## 4. 写好一个特效的要点

1. **静态层与动态层分开**：重渐变、光晕、星野、剪影都画在 `PaintStatic`；`PaintFrame` 只画会动的粒子、波浪、弧光。静态层缓存后每帧只贴图，动态层约 30 fps 限时合成。
2. **首帧就完整**：`PaintStatic` 必须自行填充 `bounds` 为不透明。`PaintFrame` 开始时保留缓存的不透明背景；不要用 `g.Clear(Color.Transparent)` 或把整块涂成半透明，也不要调用 `Application.DoEvents`、阻塞 `Thread.Sleep` 或弹窗。
3. **跟随尺寸与 DPI**：所有坐标都从 `bounds.Width/Height` 推出来，需要清晰描边的笔宽/半径乘上 `dpiScale`（本例用 1.5f 测试）；不要写死 1920×1080 或 2560×1600。不要给 `bounds` 加固定坐标，转盘可能覆盖有限区域，但统一按局部 `bounds` 绘制即可。
4. **只依赖时间和确定性种子**：`PaintFrame` 的 `seconds` 从零持续增长，用 `Math.Sin/Cos` 与整数 hash 生成平滑且可重复的粒子，别用 `Random` 每帧重建或读写磁盘/网络。超大 `seconds` 不应抛异常。
5. **GDI+ / System.Drawing**：用 `SolidBrush`、`Pen`、`LinearGradientBrush`、`PathGradientBrush`、`GraphicsPath.DrawArc/FillEllipse` 等即可；注意 `using` 释放 GDI 句柄。`Graphics` 已由宿主提供，不要自行创建窗口或控件。
6. **性能**：动态层约 30 fps，建议绘制对象控制在几十个以内；本目录每个示例每帧只创建小型画刷/画笔，预览在正常桌面分辨率下足够轻量。可在预览时观察控制面板提示/日志确认。
7. **唯一标识**：`Id` 用稳定、全小写带前缀的字符串（如 `example-orrery`），发布后不要改；`DisplayName` 可自由改。`Animated=false` 时只显示 `PaintStatic`，不播放 `PaintFrame`。

## 5. 四个示例各自展示了什么

- `NebulaDriftEffect.cs`：多色 `PathGradientBrush` 星云随时间漂移、大小与亮度呼吸，点缀 170 颗细星。
- `FirefliesEffect.cs`：按整数 hash 分布 34 只带多层暖光晕的流萤，各自轨道漂移与呼吸；静态层有远景芦苇剪影和深绿大气光。
- `OceanTidesEffect.cs`：静态月亮/光晕，`PaintFrame` 中四层由远到近的 `GraphicsPath` + 线性渐变海浪（相位/速度/振幅不同），叠加月光碎线、波峰高光与上升气泡。
- `OrreryEffect.cs`：旋转的 60 刻度外盘、三条不同速度的彗尾校准弧、五颗按各自半径/相位/方向运行的渐变行星与尾迹。

全部源码约 2.7 万字符，直接改 `Id`/`DisplayName`/颜色或复制其中一个作为你自己的特效起点即可。
