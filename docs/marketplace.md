# 版本更新与插件商店

桌面转盘 v1.5.0 起内置「更新与下载」页，把**主程序更新**与**插件更新**分开管理。

## 用户侧

1. 打开托盘右键菜单 →「打开控制面板…」→「更新与下载」。
2. 点击「检查更新」访问 GitHub Releases，比较最新正式版版本号。有新版本时点击「下载并安装」；下载完成后会校验 SHA-256，再由 `apply-update.ps1` 在当前进程退出后替换主程序并重启。任何一步失败都不会删除现有版本，可点「打开 Releases」手动下载。
3. 「启动时检查应用更新」默认开启，启动后在后台静默检查；若发现新版会用托盘气泡提醒。「发现新版本后自动下载并安装」默认关闭，开启后才会在校验通过后自动重启安装。插件永远不会自动更新，必须在本页确认勾选后点击「安装所选」。
4. 下方商店显示目录中的转盘拓展与灰幕特效。安装时会下载 `.dll` 到临时文件，校验大小与 SHA-256 后才移动到 `%LOCALAPPDATA%\DesktopTurntable\expansions` 或 `effects`，然后自动重新加载插件列表。它只下载 DLL 到插件目录，不会自动运行你未确认的文件；失效或来源不可信的安装包会被拒绝。

更新设置保存在 `HKCU\Software\DesktopTurntable` 的 `CheckUpdatesOnStartup`、`AutoUpdate`（DWORD，1/0）。所有版本查询和商店目录读取都只在后台线程进行，不阻塞转盘手势和面板绘制。

## 维护者：发布主程序

1. 更新 `src/AppVersion.cs` 中的版本号并重新运行 `build.ps1`。
2. 创建 `vX.Y.Z` 标签并发布 GitHub Release。
3. 上传：
   - `DesktopTurntable.exe` 作为主程序发行资产；
   - 同名 `.sha256` 校验文件（内容为十六进制 SHA-256，可带文件名，也可只写哈希）；
   - 可选的 `update.json`，字段包括 `version`（例如 `1.6.0`）、`tag`、`title`、`notes`（版本说明）。没有 manifest 时会从 Release 的 `tag_name`、`name`、`body` 读取。
4. 应用使用 GitHub API `https://api.github.com/repos/MoXiaobai1412/DesktopTurntable/releases/latest` 检查正式版本；未认证请求有频率限制，所以代码在失败时只提示或静默跳过，不影响主功能。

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
- 插件 DLL 放在 `marketplace/effects/` 或 `marketplace/expansions/`，`path` 相对 `marketplace/`，不得用 `..`。`sha256` 必填；`size` 可选，存在时必须与实际文件字节数一致。
- 安装后的文件名来自 `file`。应用按 `id` 判断是否已安装、按 SHA-256 判断是否有更新。**更换 DLL 内容时必须同时更新 `sha256`（以及需要时的版本号和 `size`）**。
- 仓库自带四个特效示例插件构建产物，`examples/effects/build.ps1` 编译后再把 DLL 复制到 `marketplace/effects/`，并更新对应哈希。可运行 `python tools/verify_marketplace.py` 验证目录与构建产物一致、哈希与大小正确；也可用本地静态服务器预览商店：

```powershell
python -m http.server 8765 --bind 127.0.0.1 --directory marketplace
```

不要在这里分发需要管理员安装的驱动或不透明可执行文件。DLL 以当前用户权限在桌面转盘进程内运行，请只收录你信任并审阅过的产物。
