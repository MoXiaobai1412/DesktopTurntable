# 灰幕特效插件示例

四个可直接编译运行的完整示例都在这里（C# 5 / .NET Framework 4.8，不依赖第三方库）：

| 源码 | Id | 名称 | 画面 |
| --- | --- | --- | --- |
| `NebulaDriftEffect.cs` | `example-nebula` | 星云幻境 | 深紫夜色中的多色星云与呼吸星尘 |
| `FirefliesEffect.cs` | `example-fireflies` | 仲夏流萤 | 夏夜里的暖绿/青金流萤与芦苇剪影 |
| `OceanTidesEffect.cs` | `example-tides` | 深海潮汐 | 月下四层蓝紫潮浪、碎月光与气泡 |
| `OrreryEffect.cs` | `example-orrery` | 太阳系仪 | 太阳与八大行星、倾斜轨道、土星环、小行星带、月亮与闪烁星空 |

> `NebulaDriftEffect.cs`（1.2.0）演示了高性能动画写法：在 `PaintStatic` 把四朵星云烘焙成全尺寸预乘 alpha 位图，`PaintFrame` 只做 1:1 `DrawImage` 平移叠加并复用星点画刷；避免每帧使用 `PathGradientBrush` 或带缩放的透明 `DrawImage`（两者都是 GDI+ 的慢路径）。

一条命令编译安装（先退出桌面转盘）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File examples\effects\build.ps1
```

想从零学习如何制作插件、API 契约、性能优化、调试与上架商店，请阅读完整开发手册：**[`docs/effects-guide.md`](../../docs/effects-guide.md)**。

也可以不编译，直接在控制面板 →「插件商店」→「灰幕特效插件」勾选安装这四个例子的预编译版本。
