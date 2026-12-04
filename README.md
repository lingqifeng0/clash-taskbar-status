# Clash Verge 任务栏状态指示器 · Clash Taskbar Status

轻量、免注入、零报毒的 Windows 11 任务栏状态小组件：直接显示在任务栏左侧（天气小组件右侧空白区），实时同步 Clash Verge Rev「IP 信息」的**国旗 + 出口国家**与实时上下行网速。

## 实机效果与状态预览

**Windows 11 任务栏实机效果**：

<img src="docs/images/taskbar-live.png" alt="Windows 11 任务栏实机效果" width="360">

**深色 / 浅色任务栏 6 种状态对照**（代理生效 / 切换国家 / 待机未开代理 / 未开启直连 / 死代理异常）：

<img src="docs/images/states-preview.png" alt="深浅色任务栏 6 种状态对照" width="680">

## 特性

- **零注入、不报毒**：不修改也不注入 `explorer.exe`，采用原生 32 位透明分层窗口（`UpdateLayeredWindow`），底下的 Windows 11 任务栏磨砂背景完全透出。
- **鼠标完全穿透**：纯展示不打扰（`WS_EX_TRANSPARENT` + `HTTRANSPARENT`），不会误触、不抢焦点。
- **真实路由同步（国旗 + 出口国家 + 实时网速）**：
  - **矢量高清国旗 + 状态角标**：内置 30+ 常见国家矢量国旗（支持美/中/日/港/台/新/英/德/韩/法/荷/加/澳等及通用代码徽章），右下角附带状态小圆点（🟢 代理已开启 / 🟡 待机或直连 / ⚪ 未开启 / 🔵 启动中 / 🔴 死代理异常）。
  - **严格跟随系统真实路由**：开启系统代理时走系统代理，关闭系统代理时直连系统路由（开 TUN 走 TUN，未开 TUN 自动切回直连归属国如 `🇨🇳 China`）；系统代理、TUN、模式或节点变动时立即刷新，平时每 120 秒自动同步（不主动测延迟）。
  - **第二行实时网速 / 直连提示**：代理开启时通过 `verge-mihomo` 本地 `/traffic` 单长连接按秒推送 `↓ / ↑` 实时速率，零额外外网流量；待机/直连/未开启时清晰显示对应状态。
- **自适应布局与高稳定性**：通过批量 `CacheRequest` UI Automation 自动贴合天气小组件右侧；自带粘性槽位保留与 200ms `HWND_TOPMOST` 层级守护，过滤 Win11 隐身（DWM Cloaked）全屏壳窗口，防止点击任务栏或开关开始菜单后偶发消失；支持高 DPI、深浅色任务栏切换、全屏避让与 `explorer.exe` 重启自动恢复。
- **单文件便携 + 开机自启**：纯 Windows 内置 `.NET Framework 4.x` 构建，单文件约 90 KB，无第三方依赖。

## 下载与使用

1. 前往 [Releases 页面](https://github.com/lingqifeng0/clash-taskbar-status/releases/latest) 下载单文件 `ClashTaskbarStatus.exe`。
2. 直接双击运行 `ClashTaskbarStatus.exe`（无弹窗，自动出现在任务栏天气小组件右侧与右下角托盘区）。
3. 右键右下角状态圆点托盘图标：
   - 查看完整状态（系统代理 / TUN / 模式）、IP 位置、当前节点名与实时速度
   - 切换 **显示出口国家（取消则显示节点名）**
   - 勾选 **登录 Windows 时自动启动**（移动程序路径后重新勾选一次即可更新启动路径）
   - 可选 **在所有显示器任务栏显示**
   - 点击 **立即刷新状态与 IP 位置** 或 **退出**。

## 从源码构建与测试

在 Windows 11 x64 下无需安装额外 SDK（复用系统自带 64 位 `.NET Framework 4.x` 编译器），项目根目录执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -LiveTest
```

生成的独立可执行文件位于 `dist\ClashTaskbarStatus.exe`。
