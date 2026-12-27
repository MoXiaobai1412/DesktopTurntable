# 版本更新与插件商店

桌面转盘 v1.7.4 起（自 v1.7.0 新控制面板延续，v1.7.3 修复转盘重绘，v1.7.4 优化亮度滚轮并新增四款特效），主程序更新与插件商店彻底分开：**主程序更新**内嵌到「通用设置」页的「应用更新」；插件商店拆为两个独立入口——「转盘空间 → 插件拓展 → **插件商店**」只显示转盘拓展，「外观与灰幕 → 灰幕背景 → **特效商店**」只显示灰幕背景特效。旧「更新与下载」「插件管理」「混合插件商店」页面已移除。

## 用户侧

### 检查并安装主程序更新

1. 打开托盘右键菜单 →「打开控制面板…」→「通用设置」→「应用更新」卡片，也可以直接点击左下角版本号胶囊立即检查。
2. 点击「检查更新」比较最新正式版与当前版本。有新版本时点击「立即更新 / 下载并安装」；下载完成后会校验 SHA-256，再由 `apply-update.ps1` 在当前进程退出后替换主程序并重启。任何一步失败都不会删除现有版本，可点「打开 Releases」手动下载。
3. 更新查询优先使用 GitHub Releases API。若接口返回 403（未认证请求限流）或 404（接口不可用 / 尚无 Release），会自动回退到 `github.com/.../releases/latest` 重定向与 `releases.atom` 订阅源，再按标签从 `releases/download/<tag>/` 下载主程序；三者都不可用时才提示网络失败，并给出可读原因。
4. 「启动时检查应用更新」默认开启，启动后在后台静默检查；若发现新版会用托盘气泡提醒。「发现新版本后自动下载并安装」默认关闭，开启后才会在校验通过后自动重启安装。

### 两个独立的插件商店

1. 转盘空间 → 插件拓展 →「**插件商店 →**」进入「插件商店 · 转盘拓展」；外观与灰幕 → 灰幕背景 →「**特效商店 →**」进入「插件商店 · 灰幕特效」。每页只显示对应 kind 的条目并自动拉取仓库 [marketplace/catalog.json](../marketplace/catalog.json)；随时可点「刷新目录」。
2. 目录当前共 20 个条目（6 个转盘拓展 + 14 个灰幕特效），每行显示名称、版本、类型、当前状态、描述与文件大小；已安装的转盘拓展可直接「更新 / 删除 / 启用 / 禁用」，灰幕特效提供「下载 / 更新 / 删除」，不再显示启用/禁用。灰幕背景页的非预装特效卡片右上角、选中圆点左侧带删除按钮，卡片网格和商店都不再展现灰幕特效的启停开关。
3. 点击每项的下载按钮或更新按钮：程序先下载 `.dll` 到临时文件，校验文件大小与 SHA-256，通过后才写入 `%LOCALAPPDATA%\DesktopTurntable\expansions` 或 `effects`，随后自动重新加载并以新版本生效。删除会卸载插件、移除文件或安排下次启动删除；删除后可以再次下载。
4. **重名保护**：显示名称或插件 Id 与已安装的其他插件相同、或商店目录内部重复的条目会被标记为「重名 · 不下载」且禁止下载；同名插件不会被覆盖或并存安装。插件不会自动更新，必须由你在对应商店操作。

更新设置保存在 `HKCU\Software\DesktopTurntable` 的 `CheckUpdatesOnStartup`、`AutoUpdate`（DWORD，1/0）。所有版本查询和商店目录读取都只在后台线程进行，不阻塞转盘手势和面板绘制。

## 维护者：发布主程序

1. 更新 `src/AppUpdate.cs（AppVersion 版本常量）` 中的版本号并重新运行 `build.ps1`。
2. 创建 `vX.Y.Z` 标签并发布 GitHub Release（**必须至少有一个已发布 Release，否则接口会返回 404**）。
3. 上传：
   - `DesktopTurntable.exe` 作为主程序发行资产（也可附带 `DesktopTurntable.exe.sha256` 或 `SHA256SUMS.txt`）；
   - 可选的 `update.json`，字段包括 `version`（例如 `1.6.0`）、`tag`、`title`、`notes`（版本说明）。没有 manifest 时会从 Release 的 `tag_name`、`name`、`body` 读取。
4. 检查顺序：`https://api.github.com/repos/MoXiaobai1412/DesktopTurntable/releases/latest` → `https://github.com/MoXiaobai1412/DesktopTurntable/releases/latest` → `https://github.com/MoXiaobai1412/DesktopTurntable/releases.atom`。未认证 API 每小时只有 60 次配额，所以前两步失败不会中断检查，只会记录调试日志并继续回退。

## 维护者：发布插件到商店

商店目录由仓库根目录的 `marketplace/catalog.json` 提供（raw GitHub），无需服务器：

```json
{
  "schema": 1,
  "items": [
    {
      "id": "example-nebula",
      "kind": "effect",
      "name": "星云幻境",
      "version": "1.1.0",
      "description": "缓缓流动、带颜色的星云与闪烁星点。",
      "file": "NebulaDriftEffect.dll",
      "path": "effects/NebulaDriftEffect.dll",
      "sha256": "小写十六进制 SHA-256",
      "size": 5632
    }
  ]
}
```

- `id` 唯一且不含斜杠；`kind` 只能是 `effect`（灰幕特效）或 `expansion`（转盘空间拓展）；`file` 只能是纯 `.dll` 文件名，不能包含路径分隔符或 `..`。
- `name` 是用户看到的显示名称。**新增条目时不要与已有条目或已安装插件的显示名称、Id 重名**：程序会拒绝下载重名条目，`tools/verify_marketplace.py` 也会在提交前检查。
- 插件 DLL 放在 `marketplace/effects/` 或 `marketplace/expansions/`，`path` 相对 `marketplace/`，不得用 `..`。`sha256` 必填；`size` 可选，存在时必须与实际文件字节数一致。
- 安装后的文件名来自 `file`。应用按 `id` 判断是否已安装、按 SHA-256 判断是否有更新。**更换 DLL 内容时必须同时更新 `sha256`（以及需要时的版本号和 `size`）**。
- 仓库自带十四个特效示例插件（旧四款：仲夏流萤 / 星云幻境 / 深海潮汐 / 太阳系仪；v1.7.4 新增：暮色山岚 / 霜花微光 / 碧渊水母 / 樱色晚风；v1.9.0 新增：银河 / 黑洞；新增四款对称美学：万花曼陀罗 / 镜水莲华 / 六出冰华 / 镜影蝶舞）与六个转盘拓展示例（含设置与截图常驻插件）的构建产物，源码分别在 `examples/effects/` 与 `examples/expansions/`。编译后把 DLL 复制到 `marketplace/effects/` 或 `marketplace/expansions/` 并更新对应哈希。可运行 `python tools/verify_marketplace.py` 验证目录与构建产物一致、哈希与大小正确、没有重名条目；也可用本地静态服务器预览商店：

```powershell
python -m http.server 8765 --bind 127.0.0.1 --directory marketplace
```

不要在这里分发需要管理员安装的驱动或不透明可执行文件。DLL 以当前用户权限在桌面转盘进程内运行，请只收录你信任并审阅过的产物。
