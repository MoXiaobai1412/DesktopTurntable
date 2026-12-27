# 灰幕特效插件示例

十四个可直接编译运行的完整示例都在这里（C# 5 / .NET Framework 4.8，不依赖第三方库）：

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
| `GalaxyEffect.cs` | `example-galaxy` | 银河 | 紫蓝旋臂与金白核心缓缓旋转，两千余颗星尘与闪烁星点铺满深空 |
| `BlackHoleEffect.cs` | `example-black-hole` | 黑洞 | 金橙吸积盘旋绕纯黑事件视界，上方弯折成引力透镜光弧，星尘与光丝流动 |
| `MandalaEffect.cs` | `example-mandala` | 万花曼陀罗 | 靛紫夜空下 D8 对称的八重曼陀罗：青紫宝石花瓣、八颗金珠与中心八角金星层层相绕、反向旋转 |
| `LotusEffect.cs` | `example-lotus` | 镜水莲华 | 青黑水面上的 D12 对称三层十二瓣粉莲：金色花蕊、涟漪水环与对称漂移光点 |
| `SnowflakeEffect.cs` | `example-snowflake` | 六出冰华 | 冰蓝夜色中的 D6 对称六出雪花：双层晶体反向旋转、六颗卫星小雪花沿轨道同行、闪烁冰尘 |
| `ButterflyEffect.cs` | `example-butterfly` | 镜影蝶舞 | 紫暮中左右镜像对称的珠光蝴蝶：前后翅珠光斑点闪烁、蝶翼轻颤翻飞、触角与星尘微动 |

> `NebulaDriftEffect.cs`（1.2.0）演示了高性能动画写法：在 `PaintStatic` 把四朵星云烘焙成全尺寸预乘 alpha 位图，`PaintFrame` 只做 1:1 `DrawImage` 平移叠加并复用星点画刷；避免每帧使用 `PathGradientBrush` 或带缩放的透明 `DrawImage`（两者都是 GDI+ 的慢路径）。
>
> v1.7.4 新增的四款（暮色山岚、霜花微光、碧渊水母、樱色晚风）演示**低内存**写法：不分配全屏位图、不加载贴图、不逐像素操作；只在实例里缓存极少量 `Pen/Brush` 与点数组，几何全部实时算出来。四个 DLL 本体分别只有 9–11 KB，1200×760 渲染每帧约 0–1 ms，低配电脑和大屏也放心使用。
>
> v1.9.0 的银河、黑洞演示**局部纹理 + 矢量动态层**：`PaintStatic` 只烘焙一张 896×896 / 1024×1024 的预乘 ARGB 局部纹理（非全屏、不逐帧重算），再用缓存的画刷、钢笔与坐标数组绘制少量轨道星、光丝和柔光。两款 DLL 约 16 KB，1600×900 每帧约 0.5 ms；局部纹理随插件实例常驻，约占用 3.1 MiB / 4 MiB 像素缓冲，禁用或卸载后由宿主释放引用并交给垃圾回收。

> 新增的四款**对称美学**示例（万花曼陀罗、镜水莲华、六出冰华、镜影蝶舞）演示如何用最少的路径与变换画出对称图案：每款只定义一瓣花瓣 / 一条冰晶枝 / 右侧一只翅膀，其余部分通过 `RotateTransform`、`ScaleTransform(-1, 1)`（镜像）与 `Graphics.Save/Restore` 复制出来；全部几何在实例中缓存为 `GraphicsPath`，不创建全屏位图、不逐像素操作、不加载贴图，DLL 约 11–14 KB。
>
一条命令编译安装（先退出桌面转盘）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File examples\effects\build.ps1
```

想从零学习如何制作插件、API 契约、性能优化、调试与上架商店，请阅读完整开发手册：**[`docs/effects-guide.md`](../../docs/effects-guide.md)**。

也可以不编译，直接在控制面板 →「外观与灰幕 → 灰幕背景 → 特效商店」下载这十四个例子的预编译版本；下载后会直接出现在灰幕背景页的「灰幕背景特效」卡片网格中，每张非预装特效卡片右上角带删除按钮（点击并确认后删除所属插件 DLL，不再提供启用/停用开关）。
