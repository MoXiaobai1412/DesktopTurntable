# 桌面转盘 DesktopTurntable

[![Version](https://img.shields.io/badge/version-1.13.1-2563eb)](https://github.com/MoXiaobai1412/DesktopTurntable/releases/latest)
[![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0ea5e9)](#)
[![MIT](https://img.shields.io/badge/license-MIT-22c55e)](LICENSE)

在桌面图标上按住鼠标左键，常用文件就会在指针旁展开成一圈转盘；继续按住并拖到目标上松开，即可打开文件、进入文件夹或切换窗口。转盘空间、多标签、自定义图标、灰幕特效和插件都可以在全新的 Win11 风格控制面板里管理。

![桌面文件转盘：按住桌面文件夹展开三层圆环，拖动并高亮目标](docs/gifs/wheel-hero.gif)

## 主要功能

- **桌面转盘**：长按桌面文件或快捷方式展开，支持多层文件夹、多页图标、应用窗口和浏览器标签切换。
- **转盘空间**：在桌面空白处长按打开，内圈是常用项，外圈可按类别筛选、搜索和分页管理插件、商店与灰幕特效。
- **快捷固定**：在转盘空间内悬停文件或文件夹，按设定的快捷键（默认 `Ctrl+B`）即可固定到外圈；固定项按最近打开时间排列，未打开的会淡化显示。悬停固定项后点击左上角 `×` 可移除固定，原文件不受影响。
- **快捷抓取**：转盘已打开并悬停真实文件时，按住设定的抓取键即可直接拖到资源管理器、聊天窗口或其他程序；默认右键，也可改为中键、侧键或键盘键。还支持拖出剪贴板插件记录的文件，每个文件对应一个独立项目。
- **任意键位录制（v1.13.1）**：在「转盘空间设置」中点击键位框，再按下想要的鼠标键或键盘组合键即可录入，不只是固定预设；`Esc` 取消。点击录制的按键不会触发转盘、固定或抓取，抓取与固定也不能设为同一个按键。
- **自助清理**：内置「自助清理」常驻插件可一键清理全部、未打开项、仅保留锁定项，或旋转外圈微调要清理的最旧项数量；也可维护锁定列表。清理只作用于快捷固定项，不会动普通文件、窗口或插件。
- **自定义图标**：导入 SVG 文件、粘贴 SVG 代码，或直接在软件内搜索 Iconfont 并选用；支持图标库搜索、分页、容量选择及直接给常用项更换图标。
- **Win11 风格控制面板**：浅色圆角卡片、原生/经典/海蓝/暮紫配色，设置页更清爽；图标库、插件与特效列表均支持搜索、筛选、分页和每页数量切换。
- **个性化与扩展**：内置 8 款灰幕特效并支持插件特效，可调图标尺寸与圆环间距、灰幕模糊与淡入淡出，另有插件扩展与在线商店。
- **安全更新**：检查 GitHub 正式发行版并校验 SHA-256；下载、校验、替换自动完成，也可以手动选择安装包。

![新版控制面板：通用设置、外观配色与版本更新](docs/screenshots/control-panel.png)

## 开始使用

1. 在 [Releases](https://github.com/MoXiaobai1412/DesktopTurntable/releases/latest) 下载 `DesktopTurntable.exe`（可选下载 `SHA256SUMS.txt` 校验）。
2. 双击运行，无需安装。首次运行会创建桌面应用快捷方式，并在右下角托盘常驻。
3. 在桌面文件、文件夹或快捷方式上**按住鼠标左键约 0.5 秒**展开转盘，拖到目标上松开执行；在空白处松开取消。
4. 在桌面**空白处**按住左键约 0.9 秒进入转盘空间；托盘右键可打开控制面板或退出。

系统要求：Windows 10 / 11 x64，.NET Framework 4.8（Windows 10 1903 及以上通常已内置）。

## 操作速查

| 场景 | 操作 |
| --- | --- |
| 打开桌面转盘 | 在桌面图标上按住左键，等待圆环展开 |
| 打开文件 / 文件夹 | 拖到目标项上松开；在文件夹项上继续停留可展开下一层 |
| 取消 | 松开前移出圆环到空白处，或按 `Esc` / 单击右键 |
| 翻页 | 鼠标滚轮，或 `PageUp` / `PageDown` |
| 进入转盘空间 | 桌面空白处长按左键约 0.9 秒 |
| 高级模式 | 设置中开启后，在任意页面同时按住左右键达到响应时间；松开右键不退出，松开左键才退出 |
| 快捷固定 | 转盘空间内悬停本地文件或文件夹，按设定的快捷键（默认 `Ctrl+B`）固定 / 取消固定；悬停后点击左上角 `×` 仅移除固定；在「转盘空间设置」点击键位框即可录制任意键盘组合 |
| 快捷抓取 | 默认悬停文件后按住右键拖出；在「转盘空间设置」点击键位框可录制任意键盘组合、鼠标右键 / 中键 / X1 / X2。**仅在转盘已经打开并悬停真实文件时生效** |
| 自助清理 | 在转盘空间外圈找到「自助清理」常驻插件，选择清理范围；「按时间清理」可旋拧调整最旧项个数 |
| 按类别管理 | 插件拓展可按「已开启 / 未开启」「应用拓展 / 常驻插件」筛选；商店、特效同样可搜索、筛选、分页 |

> 快捷抓取不占用左键，也不会与高级模式的左右同时按键混淆：高级模式的左右键只负责激活；进入转盘空间后需松开并重新按一次配置的抓取键，才开始拖拽。在桌面上左右同按进入高级模式后，右键不会弹出或残留在桌面右键菜单。

## 界面预览

| 转盘空间 | 灰幕特效 |
| --- | --- |
| ![转盘空间：内圈常用项、外圈运行中窗口与常驻插件](docs/gifs/wheel-space.gif) | ![星夜灰幕特效上展开的转盘空间](docs/gifs/backdrop-effects.gif) |

![控制面板与新设置页动态演示](docs/gifs/control-panel.gif)

| 图标库 | 视图设置 |
| --- | --- |
| ![图标库：Iconfont 搜索、SVG 导入、搜索与分页](docs/screenshots/icon-repository.png) | ![视图设置：图标形状、标签、大小、间距与灰幕模糊](docs/screenshots/view-settings.png) |

| 插件拓展分类 | 插件商店筛选 |
| --- | --- |
| ![插件拓展：按启用状态与插件类型分类](docs/screenshots/space-plugins.png) | ![插件商店：状态筛选、搜索、分页](docs/screenshots/space-store.png) |

![灰幕特效库：内置与插件特效一起筛选、分页](docs/screenshots/backdrop-effects.png)

## 从源码构建

需要 Windows PowerShell、.NET Framework 4.8 的 `csc.exe`（系统自带）。仓库不依赖 Visual Studio 或 npm。

```powershell
git clone https://github.com/MoXiaobai1412/DesktopTurntable.git
cd DesktopTurntable
powershell -ExecutionPolicy Bypass -File build.ps1
```

生成物位于 `dist\DesktopTurntable.exe`。构建脚本也会编译随附的常驻插件与示例扩展。

## 数据与隐私

- 设置保存在当前用户注册表 `HKCU\Software\DesktopTurntable`；图标库、自定义图标、转盘空间数据保存在 `%LOCALAPPDATA%\DesktopTurntable`。
- 只有主动搜索 Iconfont、检查更新、访问插件/特效商店时才访问网络；不会上传本地文件或桌面内容。
- 程序不安装驱动或系统服务，不修改系统文件；关闭即退出托盘进程。

## 更多资料

- [扩展与插件说明](docs/expansions.md) · [灰幕特效说明](docs/effects-guide.md) · [插件/特效市场](docs/marketplace.md)
- [问题反馈](https://github.com/MoXiaobai1412/DesktopTurntable/issues)

## 许可

MIT License，详见 [LICENSE](LICENSE)。欢迎提交 Issue 或 Pull Request。
