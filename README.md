# NvReplayGuard

超轻量的 **NVIDIA App 即时重放（Instant Replay）守护工具**，专门解决「每次想按快捷键保存最近 5 分钟精彩回放，才发现即时重放不知什么时候被关掉了（或开机没打开）」的痛点。

A lightweight Windows system-tray watchdog (~20 KB binary, ~3–6 MB RAM, 0% idle CPU) that keeps **NVIDIA App Instant Replay** enabled without DLL hooks, memory access, or touching game processes.

---

## 核心特性 / Features

- **极低资源占用**：单文件原生编译（仅 ~20 KB），常驻内存约 **3~6 MB**，休眠巡检 **0% CPU**，零第三方依赖。
- **零 Hook、零注入、零接触游戏进程**：
  - 不注入 DLL、不挂键盘钩子（无 `SetWindowsHookEx`）、不读写内存、不查游戏进程名。
  - 每 **60 秒** 仅只读检查 `%LOCALAPPDATA%\NVIDIA Corporation\NVIDIA Overlay\ShareSettings.json` 中的 `settings.video.irEnabled`，并自动读取你当前配置的开关热键（`DVRToggle`，默认 `Alt + Shift + F10`）。
- **智能游戏避让 + 无焦点穿透悬浮通知（免疫游戏勿扰模式 & Wallpaper Engine 误报）**：
  - 结合微软官方壳层 API `SHQueryUserNotificationState`（仅拦截 D3D 独占全屏/锁屏/演示模式，避免 Win11/Wallpaper Engine 的 `QUNS_BUSY` 误判）与 NVIDIA Overlay 自身的 `console.log` 显示状态（精准识别全屏与无边框全屏游戏）。
  - **如果在游戏内**：弹出 **1 次**自绘无焦点鼠标穿透悬浮提示条（`WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW`，绕过 Windows 11 游戏勿扰屏蔽，绝不抢焦点/不切屏，4.5 秒后自动淡出），并附带可选轻提示音（独占全屏也能听见）；切回桌面后自动触发热键恢复。
- **冷却防死循环保护**：
  - 触发热键 3 秒后自动复核是否真正恢复；若连续 2 次恢复失败，或恢复后 3 分钟内再次被 DRM/受保护内容关闭，自动进入 **15 分钟冷却期** 并弹窗提示，防止反复死循环。
- **防打断输入保护**：
  - 检测到用户正按住 Shift / Ctrl / Alt / Win / 鼠标左右键时自动延后 10 秒再试。
- **便捷托盘控制**：
  - 绿点 = 即时重放正常开启；橙点 = 已关闭/冷却中/游戏中暂缓；灰点 = 已暂停或 Overlay 未运行。
  - 右键菜单支持：**立即检测并恢复**、**测试悬浮提示条**、**暂停守护**、**游戏中自动避让**、**仅弹窗提醒不自动按键**（纯通知模式）、**提示音提醒**、**开机自动启动**、**打开运行日志**、**退出**。

---

## 下载与使用 / Download & Usage

### 方式一：直接下载（推荐）

前往 [Releases 页面](https://github.com/Tracersboy/NvReplayGuard/releases/latest) 下载由 GitHub Actions 自动编译的 `NvReplayGuard.exe`（或 `NvReplayGuard-win-x64.zip`），双击运行即可。

### 方式二：本地一键编译

无需安装 Visual Studio 或 .NET SDK，直接使用 Windows 自带的 `.NET Framework 4.x` 编译器即可一键编译：

```bat
git clone https://github.com/Tracersboy/NvReplayGuard.git
cd NvReplayGuard
build.bat
```

编译完成后双击生成的 `NvReplayGuard.exe` 运行，任务栏右下角（或折叠托盘 `^` 中）会出现状态圆点图标；右键勾选 **「开机自动启动」** 即可随系统自启。

---

## 搭配建议 / Tips

- 建议同时在 NVIDIA Overlay（`Alt + Z` → 设置 → 视频捕获）中**关闭「桌面捕获（Desktop Capture）」**，可大幅减少浏览网页视频/流媒体 DRM 导致的即时重放被强制关闭。
- 若游玩对模拟按键极度敏感的内核反作弊游戏，可在托盘右键勾选 **「仅弹窗提醒、不自动按键」**，切换为纯通知提醒模式。

---

## 开源协议 / License

[MIT License](LICENSE)
