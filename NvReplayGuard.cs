using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NvReplayGuard
{
    static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        static void Main(string[] args)
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Local\\NvReplayGuard_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new GuardContext());

            GC.KeepAlive(_singleInstanceMutex);
        }
    }

    /// <summary>
    /// 纯标准 Win32 无焦点鼠标穿透悬浮提示条：
    /// - 穿透 Windows 11 游戏勿扰模式，可在无边框全屏游戏右上角直接可见；
    /// - WS_EX_NOACTIVATE + WS_EX_TRANSPARENT + WS_EX_TOOLWINDOW：绝不抢焦点、不切屏、鼠标点击直接穿透；
    /// - 零 Hook、零注入、零接触游戏进程。
    /// </summary>
    sealed class OverlayToastForm : Form
    {
        private const int DisplayDurationMs = 4500;
        private const int FadeIntervalMs = 30;
        private const double MaxOpacity = 0.94;

        private readonly string _title;
        private readonly string _message;
        private readonly Color _accentColor;
        private readonly System.Windows.Forms.Timer _holdTimer;
        private readonly System.Windows.Forms.Timer _fadeTimer;

        public OverlayToastForm(string title, string message, Color accentColor)
        {
            _title = title ?? "";
            _message = message ?? "";
            _accentColor = accentColor;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Width = 376;
            Height = 82;
            BackColor = Color.FromArgb(26, 30, 36);
            Opacity = MaxOpacity;

            Rectangle screen = Screen.PrimaryScreen.Bounds;
            Location = new Point(screen.Right - Width - 24, screen.Top + 58);

            _holdTimer = new System.Windows.Forms.Timer { Interval = DisplayDurationMs };
            _holdTimer.Tick += (s, e) =>
            {
                _holdTimer.Stop();
                _fadeTimer.Start();
            };

            _fadeTimer = new System.Windows.Forms.Timer { Interval = FadeIntervalMs };
            _fadeTimer.Tick += (s, e) =>
            {
                if (Opacity > 0.08)
                {
                    Opacity -= 0.08;
                }
                else
                {
                    _fadeTimer.Stop();
                    Close();
                }
            };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                m.Result = (IntPtr)HTTRANSPARENT;
                return;
            }
            base.WndProc(ref m);
        }

        public void ShowPassive()
        {
            ShowWindow(Handle, SW_SHOWNOACTIVATE);
            SetWindowPos(Handle, HWND_TOPMOST, Left, Top, Width, Height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
            _holdTimer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // 外边框
            using (var borderPen = new Pen(Color.FromArgb(62, 70, 84), 1f))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }

            // 左侧状态彩条
            using (var accentBrush = new SolidBrush(_accentColor))
            {
                g.FillRectangle(accentBrush, 0, 0, 5, Height);
            }

            // 标题
            using (var titleFont = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Color.FromArgb(245, 248, 252)))
            {
                g.DrawString(_title, titleFont, titleBrush, new RectangleF(16, 11, Width - 26, 22));
            }

            // 正文
            using (var bodyFont = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular))
            using (var bodyBrush = new SolidBrush(Color.FromArgb(196, 205, 218)))
            {
                g.DrawString(_message, bodyFont, bodyBrush, new RectangleF(16, 35, Width - 26, 40));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _holdTimer.Stop();
                _holdTimer.Dispose();
                _fadeTimer.Stop();
                _fadeTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const int WM_NCHITTEST = 0x0084;
        private const int HTTRANSPARENT = -1;
        private const int SW_SHOWNOACTIVATE = 4;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_NOOWNERZORDER = 0x0200;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    }

    sealed class GuardContext : ApplicationContext
    {
        private const int CheckIntervalMs = 60 * 1000;      // 每 1 分钟巡检一次
        private const int BootDelayMs = 15 * 1000;          // 启动后延迟 15 秒首次巡检
        private const int VerifyDelayMs = 3000;             // 发送热键后 3 秒复核状态
        private const int BusyWaitIntervalMs = 10 * 1000;   // 游戏中暂缓时每 10 秒静默检查是否切回桌面
        private const int MaxConsecutiveFailures = 2;       // 连续失败 2 次进入冷却
        private const int CooldownMinutes = 15;             // 冷却时间 15 分钟
        private const int RapidDropWindowSeconds = 180;     // 恢复后 3 分钟内再次掉线计入失败
        private const int ConsoleLogTailBytes = 131072;     // 仅读取 NVIDIA console.log 末尾 128 KB
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string PrefRegPath = @"Software\NvReplayGuard";
        private const string AppName = "NvReplayGuard";

        private readonly string _shareSettingsPath;
        private readonly string _nvConsoleLogPath;
        private readonly string _logPath;
        private readonly NotifyIcon _trayIcon;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly ToolStripMenuItem _avoidFullscreenItem;
        private readonly ToolStripMenuItem _notifyOnlyItem;
        private readonly ToolStripMenuItem _soundItem;
        private readonly ToolStripMenuItem _autoStartItem;
        private readonly System.Windows.Forms.Timer _checkTimer;
        private readonly System.Windows.Forms.Timer _verifyTimer;
        private readonly Icon _iconGreen;
        private readonly Icon _iconAmber;
        private readonly Icon _iconGray;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        private OverlayToastForm _activeToast = null;
        private bool _paused = false;
        private bool _avoidFullscreen = true;
        private bool _notifyOnly = false;
        private bool _soundEnabled = true;
        private bool _isVerifying = false;
        private bool _notifiedDefer = false;
        private int _consecutiveFailures = 0;
        private DateTime _cooldownUntil = DateTime.MinValue;
        private DateTime _lastRecoverUtc = DateTime.MinValue;
        private DateTime _lastCheckLocal = DateTime.MinValue;

        public GuardContext()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string nvOverlayDir = Path.Combine(localAppData, @"NVIDIA Corporation\NVIDIA Overlay");
            _shareSettingsPath = Path.Combine(nvOverlayDir, "ShareSettings.json");
            _nvConsoleLogPath = Path.Combine(nvOverlayDir, "console.log");
            _logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NvReplayGuard.log");

            LoadPreferences();

            _iconGreen = CreateDotIcon(Color.FromArgb(46, 204, 113));
            _iconAmber = CreateDotIcon(Color.FromArgb(243, 156, 18));
            _iconGray = CreateDotIcon(Color.FromArgb(149, 165, 166));

            var menu = new ContextMenuStrip();
            _statusItem = new ToolStripMenuItem("状态：初始化中...") { Enabled = false };
            var checkNowItem = new ToolStripMenuItem("立即检测并恢复", null, (s, e) => OnManualCheck());
            var testToastItem = new ToolStripMenuItem("测试悬浮提示条", null, (s, e) =>
                ShowNotice("NVIDIA 即时重放守护", "悬浮提示条正常（不抢焦点、鼠标穿透，支持游戏勿扰模式）。", ToolTipIcon.Info));
            _pauseItem = new ToolStripMenuItem("暂停守护（手动关闭重放时用）", null, (s, e) => TogglePause());
            _avoidFullscreenItem = new ToolStripMenuItem("游戏中自动避让（仅弹一次通知）", null, (s, e) => ToggleAvoidFullscreen()) { Checked = _avoidFullscreen };
            _notifyOnlyItem = new ToolStripMenuItem("仅弹窗提醒、不自动按键", null, (s, e) => ToggleNotifyOnly()) { Checked = _notifyOnly };
            _soundItem = new ToolStripMenuItem("提示音提醒（独占全屏也可感知）", null, (s, e) => ToggleSound()) { Checked = _soundEnabled };
            _autoStartItem = new ToolStripMenuItem("开机自动启动", null, (s, e) => ToggleAutoStart()) { Checked = IsAutoStartEnabled() };
            var openLogItem = new ToolStripMenuItem("打开运行日志", null, (s, e) => OpenLog());
            var exitItem = new ToolStripMenuItem("退出", null, (s, e) => ExitGuard());

            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(checkNowItem);
            menu.Items.Add(testToastItem);
            menu.Items.Add(_pauseItem);
            menu.Items.Add(_avoidFullscreenItem);
            menu.Items.Add(_notifyOnlyItem);
            menu.Items.Add(_soundItem);
            menu.Items.Add(_autoStartItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(openLogItem);
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = _iconGreen,
                Text = "NVIDIA 即时重放守护 v2.2：启动中...",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => OnManualCheck();

            _checkTimer = new System.Windows.Forms.Timer { Interval = BootDelayMs };
            _checkTimer.Tick += OnCheckTimerTick;
            _checkTimer.Start();

            _verifyTimer = new System.Windows.Forms.Timer { Interval = VerifyDelayMs };
            _verifyTimer.Tick += OnVerifyTimerTick;

            string blockReason;
            bool inGame = IsInGameOrLocked(out blockReason);
            Log("NvReplayGuard v2.2 启动。监控文件: " + _shareSettingsPath +
                ", SendInput 大小=" + Marshal.SizeOf(typeof(INPUT)) +
                ", 初始状态=" + (inGame ? blockReason : "桌面可恢复") +
                ", 游戏避让=" + _avoidFullscreen +
                ", 仅提醒=" + _notifyOnly +
                ", 提示音=" + _soundEnabled);
            UpdateUiState(_iconGreen, "等待首次巡检（15秒后）");
            TrimMemory();
        }

        private void OnCheckTimerTick(object sender, EventArgs e)
        {
            if (_checkTimer.Interval != CheckIntervalMs)
            {
                _checkTimer.Interval = CheckIntervalMs;
            }
            RunCheck(false);
        }

        private void OnManualCheck()
        {
            _cooldownUntil = DateTime.MinValue;
            _consecutiveFailures = 0;
            _notifiedDefer = false;
            Log("用户手动触发立即检测。");
            RunCheck(true);
        }

        private void RunCheck(bool manual)
        {
            if (_isVerifying)
            {
                return;
            }

            _lastCheckLocal = DateTime.Now;

            if (_paused && !manual)
            {
                UpdateUiState(_iconGray, "已暂停守护");
                return;
            }

            if (!manual && DateTime.Now < _cooldownUntil)
            {
                int minsLeft = Math.Max(1, (int)Math.Ceiling((_cooldownUntil - DateTime.Now).TotalMinutes));
                UpdateUiState(_iconAmber, "冷却中（剩余约 " + minsLeft + " 分钟）");
                return;
            }

            if (_cooldownUntil != DateTime.MinValue && DateTime.Now >= _cooldownUntil)
            {
                Log("冷却期结束，重置失败计数并恢复正常巡检。");
                _cooldownUntil = DateTime.MinValue;
                _consecutiveFailures = 0;
            }

            if (!IsNvidiaOverlayRunning())
            {
                UpdateUiState(_iconGray, "未检测到 NVIDIA Overlay 进程");
                if (manual)
                {
                    ShowNotice("NVIDIA Overlay 未运行", "未检测到 NVIDIA Overlay 进程，请先确认 NVIDIA App 覆盖层已开启。", ToolTipIcon.Warning);
                }
                TrimMemory();
                return;
            }

            bool irEnabled;
            int[] hotkeyVks;
            string readErr;
            if (!TryReadShareSettings(out irEnabled, out hotkeyVks, out readErr))
            {
                Log("读取 ShareSettings.json 失败: " + readErr);
                UpdateUiState(_iconAmber, "读取配置失败");
                TrimMemory();
                return;
            }

            if (irEnabled)
            {
                _notifiedDefer = false;
                if (_consecutiveFailures > 0 && (DateTime.UtcNow - _lastRecoverUtc).TotalSeconds > RapidDropWindowSeconds)
                {
                    _consecutiveFailures = 0;
                }
                UpdateUiState(_iconGreen, "即时重放：已开启");
                if (manual)
                {
                    ShowNotice("即时重放状态正常", "当前 NVIDIA 即时重放已经处于开启状态。", ToolTipIcon.Info);
                }
                TrimMemory();
                return;
            }

            // 仅弹窗提醒模式（完全不发模拟按键，每次掉线仅弹一次）
            if (_notifyOnly && !manual)
            {
                UpdateUiState(_iconAmber, "即时重放已关闭（仅提醒模式）");
                if (!_notifiedDefer)
                {
                    _notifiedDefer = true;
                    Log("检测到即时重放已关闭（当前为仅提醒模式，已弹一次悬浮通知）。");
                    ShowNotice("NVIDIA 即时重放已关闭", "当前处于「仅提醒模式」，请手动按 Alt+Shift+F10 重新开启。", ToolTipIcon.Warning);
                }
                TrimMemory();
                return;
            }

            // 游戏内避让：结合 SHQueryUserNotificationState (仅 D3D 全屏/锁屏) + NVIDIA console.log (全屏/无边框游戏)
            // 不受 Wallpaper Engine / Windows 11 桌面 BUSY 误报影响，且零接触任何游戏进程
            string blockReason;
            if (!manual && _avoidFullscreen && IsInGameOrLocked(out blockReason))
            {
                UpdateUiState(_iconAmber, "已关闭（游戏中暂缓，切出自动恢复）");
                _checkTimer.Interval = BusyWaitIntervalMs;
                if (!_notifiedDefer)
                {
                    _notifiedDefer = true;
                    Log("检测到即时重放已关闭，但当前处于游戏/锁屏状态 (" + blockReason + ")，已弹出无焦点悬浮提示并待切回桌面后自动恢复。");
                    ShowNotice("NVIDIA 即时重放已关闭", "游戏中已避让不发按键；可手动按 Alt+Shift+F10，或切回桌面自动恢复。", ToolTipIcon.Warning);
                }
                TrimMemory();
                return;
            }

            // 若之前在游戏里暂缓过，现在回到桌面则立即恢复
            if (_notifiedDefer)
            {
                Log("已离开游戏回到桌面，准备自动恢复即时重放。");
                _notifiedDefer = false;
            }
            else
            {
                Log("检测到即时重放为关闭状态 (irEnabled=false)。");
            }

            // 若刚恢复不久又立刻被关（如 DRM 阻止），计入失败
            if (!manual && _lastRecoverUtc != DateTime.MinValue &&
                (DateTime.UtcNow - _lastRecoverUtc).TotalSeconds <= RapidDropWindowSeconds)
            {
                _consecutiveFailures++;
                Log("恢复后短时间内再次被关闭，当前连续失败计数=" + _consecutiveFailures);
                if (_consecutiveFailures >= MaxConsecutiveFailures)
                {
                    EnterCooldown("恢复后很快再次被关闭（可能被受保护视频/DRM 阻止）");
                    TrimMemory();
                    return;
                }
            }

            // 避免用户正在按住修饰键或鼠标键时发送组合键
            if (!manual && AreUserInputKeysPressed())
            {
                Log("检测到用户正按住修饰键/鼠标按键，10 秒后重试恢复。");
                _checkTimer.Interval = BusyWaitIntervalMs;
                UpdateUiState(_iconAmber, "已关闭（等待按键空闲后恢复）");
                return;
            }

            // 发送官方热键恢复
            int[] vksToSend = (hotkeyVks != null && hotkeyVks.Length > 0) ? hotkeyVks : new[] { 18, 16, 121 };
            Log("在桌面状态下发送热键恢复即时重放: [" + string.Join(",", vksToSend) + "]");

            bool sentOk = SendHotkeyCombo(vksToSend);
            if (!sentOk)
            {
                Log("SendInput 发送失败，Win32Error=" + Marshal.GetLastWin32Error());
            }

            _isVerifying = true;
            _lastRecoverUtc = DateTime.UtcNow;
            UpdateUiState(_iconAmber, "已发送恢复热键，复核中...");
            _verifyTimer.Start();
        }

        private void OnVerifyTimerTick(object sender, EventArgs e)
        {
            _verifyTimer.Stop();
            _isVerifying = false;

            bool irEnabled;
            int[] dummy;
            string err;
            if (TryReadShareSettings(out irEnabled, out dummy, out err) && irEnabled)
            {
                Log("复核成功：即时重放已重新开启 (irEnabled=true)。");
                _notifiedDefer = false;
                UpdateUiState(_iconGreen, "即时重放：已自动恢复开启");
                ShowNotice("已自动恢复 NVIDIA 即时重放", "检测到即时重放被关闭，已通过热键自动重新开启。", ToolTipIcon.Info);
            }
            else
            {
                _consecutiveFailures++;
                Log("复核未生效（irEnabled 仍为 false，err=" + (err ?? "none") + "），连续失败次数=" + _consecutiveFailures);
                if (_consecutiveFailures >= MaxConsecutiveFailures)
                {
                    EnterCooldown("连续 " + _consecutiveFailures + " 次自动恢复未生效（可能受 DRM 保护或热键被拦截）");
                }
                else
                {
                    UpdateUiState(_iconAmber, "恢复未生效，1 分钟后重试 (" + _consecutiveFailures + "/" + MaxConsecutiveFailures + ")");
                }
            }

            TrimMemory();
        }

        private void EnterCooldown(string reason)
        {
            _cooldownUntil = DateTime.Now.AddMinutes(CooldownMinutes);
            Log("进入 " + CooldownMinutes + " 分钟冷却期（至 " + _cooldownUntil.ToString("HH:mm:ss") + "），原因: " + reason);
            UpdateUiState(_iconAmber, "冷却中（至 " + _cooldownUntil.ToString("HH:mm") + "）");
            ShowNotice(
                "即时重放守护已进入冷却",
                reason + "。已暂停自动重试 " + CooldownMinutes + " 分钟，可右键托盘手动重试。",
                ToolTipIcon.Warning);
        }

        private bool IsInGameOrLocked(out string reason)
        {
            reason = null;

            int quns;
            int hr = SHQueryUserNotificationState(out quns);
            if (hr == 0)
            {
                if (quns == QUNS_RUNNING_D3D_FULL_SCREEN)
                {
                    reason = "D3D全屏游戏(QUNS=3)";
                    return true;
                }
                if (quns == QUNS_NOT_PRESENT)
                {
                    reason = "锁屏/屏保(QUNS=1)";
                    return true;
                }
                if (quns == QUNS_PRESENTATION_MODE)
                {
                    reason = "演示模式(QUNS=4)";
                    return true;
                }
            }

            bool nvFullscreen;
            bool nvBorderless;
            if (TryReadNvidiaDisplayState(out nvFullscreen, out nvBorderless) && (nvFullscreen || nvBorderless))
            {
                reason = nvBorderless ? "NVIDIA识别无边框全屏游戏" : "NVIDIA识别全屏游戏";
                return true;
            }

            return false;
        }

        private bool TryReadNvidiaDisplayState(out bool fullscreen, out bool borderlessMode)
        {
            fullscreen = false;
            borderlessMode = false;

            try
            {
                if (!File.Exists(_nvConsoleLogPath))
                {
                    return false;
                }

                string tail;
                using (var fs = new FileStream(_nvConsoleLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = fs.Length;
                    long start = Math.Max(0, len - ConsoleLogTailBytes);
                    fs.Seek(start, SeekOrigin.Begin);
                    byte[] buf = new byte[len - start];
                    int read = fs.Read(buf, 0, buf.Length);
                    tail = Encoding.UTF8.GetString(buf, 0, read);
                }

                const string marker = "new display state:";
                int idx = tail.LastIndexOf(marker, StringComparison.Ordinal);
                if (idx < 0)
                {
                    return false;
                }

                int openBrace = tail.IndexOf('{', idx + marker.Length);
                if (openBrace < 0) return false;
                int closeBrace = tail.IndexOf('}', openBrace + 1);
                if (closeBrace < 0) return false;

                string jsonBlock = tail.Substring(openBrace, closeBrace - openBrace + 1);
                var obj = _json.Deserialize<Dictionary<string, object>>(jsonBlock);
                if (obj == null) return false;

                if (obj.ContainsKey("fullscreen"))
                {
                    fullscreen = ToBoolFlag(obj["fullscreen"]);
                }
                if (obj.ContainsKey("borderlessMode"))
                {
                    borderlessMode = ToBoolFlag(obj["borderlessMode"]);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool ToBoolFlag(object val)
        {
            if (val == null) return false;
            if (val is bool) return (bool)val;
            try
            {
                return Convert.ToInt32(val) != 0;
            }
            catch
            {
                return false;
            }
        }

        private bool TryReadShareSettings(out bool irEnabled, out int[] dvrToggle, out string error)
        {
            irEnabled = false;
            dvrToggle = null;
            error = null;

            try
            {
                if (!File.Exists(_shareSettingsPath))
                {
                    error = "文件不存在";
                    return false;
                }

                string content;
                using (var fs = new FileStream(_shareSettingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    content = sr.ReadToEnd();
                }

                var root = _json.Deserialize<Dictionary<string, object>>(content);
                if (root == null || !root.ContainsKey("settings"))
                {
                    error = "缺少 settings 字段";
                    return false;
                }

                var settings = root["settings"] as Dictionary<string, object>;
                if (settings == null || !settings.ContainsKey("video"))
                {
                    error = "缺少 video 字段";
                    return false;
                }

                var video = settings["video"] as Dictionary<string, object>;
                if (video != null && video.ContainsKey("irEnabled") && video["irEnabled"] is bool)
                {
                    irEnabled = (bool)video["irEnabled"];
                }
                else
                {
                    error = "缺少 irEnabled 字段";
                    return false;
                }

                if (settings.ContainsKey("shortcuts"))
                {
                    var shortcuts = settings["shortcuts"] as Dictionary<string, object>;
                    if (shortcuts != null && shortcuts.ContainsKey("DVRToggle"))
                    {
                        var arr = shortcuts["DVRToggle"] as object[];
                        if (arr != null && arr.Length > 0)
                        {
                            dvrToggle = new int[arr.Length];
                            for (int i = 0; i < arr.Length; i++)
                            {
                                dvrToggle[i] = Convert.ToInt32(arr[i]);
                            }
                        }
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool IsNvidiaOverlayRunning()
        {
            var procs = Process.GetProcessesByName("NVIDIA Overlay");
            try
            {
                return procs.Length > 0;
            }
            finally
            {
                foreach (var p in procs)
                {
                    p.Dispose();
                }
            }
        }

        private static bool AreUserInputKeysPressed()
        {
            int[] checkKeys = { 0x10, 0x11, 0x12, 0x5B, 0x5C, 0x01, 0x02 };
            foreach (int vk in checkKeys)
            {
                if ((GetAsyncKeyState(vk) & 0x8000) != 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static ushort NormalizeVk(int vk)
        {
            if (vk == 18) return 0xA4; // VK_MENU -> VK_LMENU
            if (vk == 16) return 0xA0; // VK_SHIFT -> VK_LSHIFT
            if (vk == 17) return 0xA2; // VK_CONTROL -> VK_LCONTROL
            return (ushort)vk;
        }

        private static bool SendSingleKey(ushort vk, bool keyUp)
        {
            ushort scan = (ushort)MapVirtualKey(vk, 0);
            uint flags = keyUp ? KEYEVENTF_KEYUP : 0u;

            var input = new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = scan,
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            uint res = SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
            return res == 1;
        }

        private static bool SendHotkeyCombo(int[] rawVks)
        {
            ushort[] vks = new ushort[rawVks.Length];
            for (int i = 0; i < rawVks.Length; i++)
            {
                vks[i] = NormalizeVk(rawVks[i]);
            }

            bool allOk = true;
            for (int i = 0; i < vks.Length; i++)
            {
                allOk &= SendSingleKey(vks[i], false);
                Thread.Sleep(35);
            }
            Thread.Sleep(45);
            for (int i = vks.Length - 1; i >= 0; i--)
            {
                allOk &= SendSingleKey(vks[i], true);
                Thread.Sleep(30);
            }
            return allOk;
        }

        private void LoadPreferences()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(PrefRegPath, false))
                {
                    if (key != null)
                    {
                        object af = key.GetValue("AvoidFullscreen");
                        if (af != null) _avoidFullscreen = Convert.ToInt32(af) != 0;
                        object no = key.GetValue("NotifyOnly");
                        if (no != null) _notifyOnly = Convert.ToInt32(no) != 0;
                        object se = key.GetValue("SoundEnabled");
                        if (se != null) _soundEnabled = Convert.ToInt32(se) != 0;
                    }
                }
            }
            catch { }
        }

        private void SavePreferences()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(PrefRegPath))
                {
                    if (key != null)
                    {
                        key.SetValue("AvoidFullscreen", _avoidFullscreen ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("NotifyOnly", _notifyOnly ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("SoundEnabled", _soundEnabled ? 1 : 0, RegistryValueKind.DWord);
                    }
                }
            }
            catch { }
        }

        private void TogglePause()
        {
            _paused = !_paused;
            _pauseItem.Checked = _paused;
            if (_paused)
            {
                _cooldownUntil = DateTime.MinValue;
                _consecutiveFailures = 0;
                Log("用户暂停了守护。");
                UpdateUiState(_iconGray, "已暂停守护");
            }
            else
            {
                Log("用户恢复了守护。");
                RunCheck(false);
            }
        }

        private void ToggleAvoidFullscreen()
        {
            _avoidFullscreen = !_avoidFullscreen;
            _avoidFullscreenItem.Checked = _avoidFullscreen;
            _notifiedDefer = false;
            SavePreferences();
            Log("游戏中自动避让设置为: " + _avoidFullscreen);
        }

        private void ToggleNotifyOnly()
        {
            _notifyOnly = !_notifyOnly;
            _notifyOnlyItem.Checked = _notifyOnly;
            _notifiedDefer = false;
            SavePreferences();
            Log("仅弹窗提醒模式设置为: " + _notifyOnly);
        }

        private void ToggleSound()
        {
            _soundEnabled = !_soundEnabled;
            _soundItem.Checked = _soundEnabled;
            SavePreferences();
            Log("提示音提醒设置为: " + _soundEnabled);
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        private void ToggleAutoStart()
        {
            bool enable = !IsAutoStartEnabled();
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                {
                    if (key != null)
                    {
                        if (enable)
                        {
                            key.SetValue(AppName, "\"" + Application.ExecutablePath + "\"");
                            Log("已开启开机自启。");
                        }
                        else
                        {
                            key.DeleteValue(AppName, false);
                            Log("已关闭开机自启。");
                        }
                    }
                }
                _autoStartItem.Checked = IsAutoStartEnabled();
            }
            catch (Exception ex)
            {
                Log("修改开机自启失败: " + ex.Message);
            }
        }

        private void OpenLog()
        {
            try
            {
                if (!File.Exists(_logPath))
                {
                    File.WriteAllText(_logPath, "", Encoding.UTF8);
                }
                Process.Start("notepad.exe", "\"" + _logPath + "\"");
            }
            catch { }
        }

        private void ExitGuard()
        {
            Log("用户退出 NvReplayGuard。");
            _checkTimer.Stop();
            _verifyTimer.Stop();
            CloseActiveToast();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _iconGreen.Dispose();
            _iconAmber.Dispose();
            _iconGray.Dispose();
            Application.Exit();
        }

        private void UpdateUiState(Icon icon, string summary)
        {
            _trayIcon.Icon = icon;
            string timeText = _lastCheckLocal == DateTime.MinValue ? "" : (" (" + _lastCheckLocal.ToString("HH:mm") + ")");
            _statusItem.Text = "状态：" + summary + timeText;
            string tooltip = "NVIDIA 即时重放守护 - " + summary;
            if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 63);
            _trayIcon.Text = tooltip;
        }

        private void CloseActiveToast()
        {
            if (_activeToast != null && !_activeToast.IsDisposed)
            {
                try
                {
                    _activeToast.Close();
                    _activeToast.Dispose();
                }
                catch { }
            }
            _activeToast = null;
        }

        private void ShowNotice(string title, string text, ToolTipIcon icon)
        {
            // 1. 自绘无焦点鼠标穿透悬浮条（穿透 Windows 11 游戏勿扰模式）
            try
            {
                CloseActiveToast();
                Color accent = (icon == ToolTipIcon.Warning || icon == ToolTipIcon.Error)
                    ? Color.FromArgb(243, 156, 18)
                    : Color.FromArgb(46, 204, 113);
                _activeToast = new OverlayToastForm(title, text, accent);
                _activeToast.ShowPassive();
            }
            catch { }

            // 2. 可选系统轻提示音（独占全屏也能听到）
            if (_soundEnabled)
            {
                try
                {
                    if (icon == ToolTipIcon.Warning || icon == ToolTipIcon.Error)
                    {
                        SystemSounds.Exclamation.Play();
                    }
                    else
                    {
                        SystemSounds.Asterisk.Play();
                    }
                }
                catch { }
            }

            // 3. 同步写入 Windows 通知中心留档
            try
            {
                _trayIcon.ShowBalloonTip(4000, title, text, icon);
            }
            catch { }
        }

        private void Log(string msg)
        {
            try
            {
                if (File.Exists(_logPath) && new FileInfo(_logPath).Length > 200 * 1024)
                {
                    string[] lines = File.ReadAllLines(_logPath, Encoding.UTF8);
                    int skip = Math.Max(0, lines.Length - 200);
                    var sb = new StringBuilder();
                    for (int i = skip; i < lines.Length; i++) sb.AppendLine(lines[i]);
                    File.WriteAllText(_logPath, sb.ToString(), Encoding.UTF8);
                }
                File.AppendAllText(_logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        private static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        private static Icon CreateDotIcon(Color color)
        {
            using (var bmp = new Bitmap(16, 16))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var bg = new SolidBrush(Color.FromArgb(30, 34, 40)))
                {
                    g.FillEllipse(bg, 1, 1, 14, 14);
                }
                using (var dot = new SolidBrush(color))
                {
                    g.FillEllipse(dot, 3, 3, 10, 10);
                }
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private const int QUNS_NOT_PRESENT = 1;
        private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
        private const int QUNS_PRESENTATION_MODE = 4;
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);
    }
}
