# Clash Verge 任务栏状态指示器 · Clash Taskbar Status

轻量、免注入、零报毒的 Windows 11 任务栏状态小组件：直接显示在任务栏左侧（天气小组件右侧空白区），实时同步 Clash Verge「IP 信息」卡片的**国旗 + 出口国家**与实时网速。

## 特性

- **零注入、不报毒**：不修改也不注入 `explorer.exe`，采用原生 32 位透明分层窗口（`UpdateLayeredWindow`），底下的 Windows 11 任务栏磨砂背景完全透出。
- **鼠标完全穿透**：纯展示不打扰（`WS_EX_TRANSPARENT` + `HTTRANSPARENT`），不会误触、不抢焦点。
- **真实路由同步（国旗 + 出口国家 + 实时网速）**：
  - **左侧矢量国旗 + 状态角标**：内置 30+ 常见国家高清矢量国旗（支持美/中/日/港/台/新/英/德/韩/法/荷/加/澳等及通用代码徽章），右下角附带状态小圆点（🟢 代理已开启 / 🟡 待机或直连 / ⚪ 未开启 / 🔵 启动中 / 🔴 死代理异常）。
  - **严格跟随系统真实路由**：开启系统代理时走系统代理，关闭系统代理时直连系统路由（若开着 TUN 走 TUN，未开 TUN 走本地直连并自动切回 `🇨🇳 China`）；系统代理、TUN、模式或节点变化时立即刷新，平时每 120 秒同步一次（不主动测延迟）。
  - **第二行实时网速 / 直连提示**：代理开启时通过 `verge-mihomo` 本地 `/traffic` 单长连接按秒推送 `↓ / ↑` 实时速率；待机/直连/未开启时清晰显示对应提示。
- **自适应布局与避让**：通过 UI Automation 自动贴合天气小组件右侧；任务栏图标变多时自动切紧凑显示（国旗 + 国家代码）或隐藏；全屏视频/游戏或开始菜单/小组件面板覆盖时自动避让；深浅色任务栏与高 DPI 自动适配；`explorer.exe` 重启后自动恢复。
- **单文件便携 + 开机自启**：纯 Windows 内置 `.NET Framework 4.x` 构建，无第三方依赖，右键托盘图标即可勾选「登录 Windows 时自动启动」。

## 使用方法

1. 运行 `dist\ClashTaskbarStatus.exe`（无弹窗，直接出现在任务栏天气小组件右侧及右下角托盘区）。
2. 右键右下角状态圆点托盘图标：
   - 查看完整状态（系统代理 / TUN / 模式）、IP 位置、当前节点名与实时速度
   - 切换 **显示出口国家（取消则显示节点名）**
   - 勾选 **登录 Windows 时自动启动**
   - 可选 **在所有显示器任务栏显示**
   - 点击 **立即刷新状态与 IP 位置** 或 **退出**。

## 从源码构建与测试

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -LiveTest
```

生成的可执行文件位于 `dist\ClashTaskbarStatus.exe`。
