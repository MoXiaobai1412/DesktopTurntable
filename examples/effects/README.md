# 灰幕特效插件示例

八个可直接编译运行的完整示例都在这里（C# 5 / .NET Framework 4.8，不依赖第三方库）：

| 源码 | Id | 名称 | 画面 |
| --- | --- | --- | --- |
| `NebulaDriftEffect.cs` | `example-nebula` | 星云幻境 | 深紫夜色中的多色星云与呼吸星尘 |
| `FirefliesEffect.cs` | `example-fireflies` | 仲夏流萤 | 夏夜里的暖绿/青金流萤与芦苇剪影 |
| `OceanTidesEffect.cs` | `example-tides` | 深海潮汐 | 月下四层蓝紫潮浪、碎月光与气泡 |
| `OrreryEffect.cs` | `example-orrery` | 太阳系仪 | 太阳与八大行星、倾斜轨道、土星环、小行星带、月亮与闪烁星空 |
| `DuskRidgeEffect.cs` | `example-dusk-ridge` | 暮色山岚 | 暮紫橙金落日、层叠山脊、湖面倒影、飞鸟与波光 |
| `FrostBloomEffect.cs` | `example-frost-bloom` | 霜花微光 | 极光雪山、旋转六角冰晶、霜羽、雪尘与星点 |
| `JellyfishDriftEffect.cs` | `example-jellyfish-drift` | 碧渊水母 | 深蓝碧海光柱、五只呼吸发光的水母与摇曳海草 |
| `SakuraBreezeEffect.cs` | `example-sakura-breeze` | 樱色晚风 | 粉紫暮色、樱色光斑与花枝、三十片旋转飘落的花瓣 |

> `NebulaDriftEffect.cs`（1.2.0）演示了高性能动画写法：在 `PaintStatic` 把四朵星云烘焙成全尺寸预乘 alpha 位图，`PaintFrame` 只做 1:1 `DrawImage` 平移叠加并复用星点画刷；避免每帧使用 `PathGradientBrush` 或带缩放的透明 `DrawImage`（两者都是 GDI+ 的慢路径）。
>
> v1.7.4 新增的四款（暮色山岚、霜花微光、碧渊水母、樱色晚风）演示**低内存**写法：不分配全屏位图、不加载贴图、不逐像素操作；只在实例里缓存极少量 `Pen/Brush` 与点数组，几何全部实时算出来。四个 DLL 本体分别只有 9–11 KB，1200×760 渲染每帧约 0–1 ms，低配电脑和大屏也放心使用。

一条命令编译安装（先退出桌面转盘）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File examples\effects\build.ps1
```

想从零学习如何制作插件、API 契约、性能优化、调试与上架商店，请阅读完整开发手册：**[`docs/effects-guide.md`](../../docs/effects-guide.md)**。

也可以不编译，直接在控制面板 →「外观与灰幕 → 灰幕背景 → 特效商店」下载这八个例子的预编译版本；下载后可在灰幕背景页启用、禁用或删除。
