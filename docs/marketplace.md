# 版本更新与插件商店

桌面转盘 v1.5.0 起内置「更新与下载」页与独立的「插件商店」页：**主程序更新**与**插件商店**彻底分开——更新页只负责主程序，插件与灰幕特效的下载、更新统一放在左侧导航的「插件商店」页，并按「灰幕特效插件」「转盘拓展插件」两组分开展示。

## 用户侧

### 检查并安装主程序更新

1. 打开托盘右键菜单 →「打开控制面板…」→「更新与下载」。
2. 点击「检查更新」比较最新正式版与当前版本（卡片上显示 `v1.5.1` 等版本号）。有新版本时点击「下载并安装」；下载完成后会校验 SHA-256，再由 `apply-update.ps1` 在当前进程退出后替换主程序并重启。任何一步失败都不会删除现有版本，可点「打开 Releases」手动下载。
3. 更新查询优先使用 GitHub Releases API。若接口返回 403（未认证请求限流）或 404（接口不可用 / 尚无 Release），会自动回退到 `github.com/.../releases/latest` 重定向与 `releases.atom` 订阅源，再按标签从 `releases/download/<tag>/` 下载主程序；三者都不可用时才提示网络失败，并给出可读原因。
4. 「启动时检查应用更新」默认开启，启动后在后台静默检查；若发现新版会用托盘气泡提醒。「发现新版本后自动下载并安装」默认关闭，开启后才会在校验通过后自动重启安装。

### 插件商店（独立页面）

1. 打开控制面板 →「插件商店」。页面自动拉取仓库 [marketplace/catalog.json](../marketplace/catalog.json)；可随时点「重新拉取」刷新列表。
2. 商店列出转盘拓展与灰幕特效（内置 8 个条目：4 个特效 + 4 个拓展示例）。每个条目显示类型、名称与版本、说明、来源 Id，以及「未安装 / 已安装 / 可更新 / 重名 · 不下载」状态。
3. 勾选未安装的条目后点「安装所选」：程序先下载 `.dll` 到临时文件，校验文件大小与 SHA-256，通过后才移动到 `%LOCALAPPDATA%\DesktopTurntable\expansions` 或 `effects`，随后自动重新加载插件列表。已安装且哈希一致的条目不会重复下载；哈希不同的条目显示「可更新」，可勾选更新。
4. **重名保护**：显示名称或插件 Id 与已安装的其他插件相同、或商店目录内部重复的条目会被标记为「重名 · 不下载」，复选框置灰不可勾选；即使通过其他途径进入安装流程，`Install` 也会在下载前再次拦截。同名插件不会被覆盖或并存安装。插件永远不会自动更新，必须在本页确认勾选后点击「安装所选」；安装器不会自动运行你未确认的文件，失效或来源不可信的安装包会被拒绝。

更新设置保存在 `HKCU\Software\DesktopTurntable` 的 `CheckUpdatesOnStartup`、`AutoUpdate`（DWORD，1/0）。所有版本查询和商店目录读取都只在后台线程进行，不阻塞转盘手势和面板绘制。

## 维护者：发布主程序

1. 更新 `src/AppVersion.cs` 中的版本号并重新运行 `build.ps1`。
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
- 仓库自带四个特效示例插件与四个转盘拓展示例的构建产物，源码分别在 `examples/effects/` 与 `examples/expansions/`。编译后把 DLL 复制到 `marketplace/effects/` 或 `marketplace/expansions/` 并更新对应哈希。可运行 `python tools/verify_marketplace.py` 验证目录与构建产物一致、哈希与大小正确、没有重名条目；也可用本地静态服务器预览商店：

```powershell
python -m http.server 8765 --bind 127.0.0.1 --directory marketplace
```

不要在这里分发需要管理员安装的驱动或不透明可执行文件。DLL 以当前用户权限在桌面转盘进程内运行，请只收录你信任并审阅过的产物。
