using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CrossHidKb
{
    public partial class MainForm : Form
    {
        private enum WorkMode { Typing, Video, Mouse }
        private WorkMode _mode = WorkMode.Typing;

        private readonly BleHidServer _server = new BleHidServer();
        private KeyboardHook _hook;
        private MouseHook _mouseHook;
        private readonly object _keyLock = new object();

        private byte _modifiers;
        private readonly byte[] _keys = new byte[6];
        private bool _capturing;
        private bool _started;
        private ulong _sentCount;

        // Video mode: Up/Down arrows -> touch swipe gestures.
        private readonly object _swipeLock = new object();
        private bool _swipeBusy;
        private ulong _swipeCount;

        // Mouse mode state: direction driven by a dedicated timer for smooth movement.
        private int _mouseDx, _mouseDy;
        private int _mouseHoldFrames;
        private int _mouseLastDx, _mouseLastDy;
        private byte _mouseButtons;
        private ulong _mouseCount;

        // Hotkeys resolved from config (refreshed on load / after editing).
        private AppConfig _cfg;
        private uint _vkToggle, _vkExitAlt, _vkCycleMode;
        private uint _vkVideoPrev, _vkVideoNext;
        private uint _vkUp, _vkDown, _vkLeft, _vkRight;
        private uint _vkBtnL, _vkBtnR, _vkBtnM, _vkWheelU, _vkWheelD;

        // Mouse mode key tags for debounce (outside valid HID usage range).
        private const byte TAG_WHEEL_UP = 0xD2;
        private const byte TAG_WHEEL_DOWN = 0xD3;

        // UI controls.
        private Panel pnlHeader, pnlStatus, pnlActions, pnlHint, pnlLog;
        private Label lblTitle, lblSub, lblStatus, lblMode, lblCount, lblLogTitle;
        private Label[] _hintLines;
        private Button btnStart, btnCapture, btnMode, btnConfig, btnAbout;
        private TextBox txtLog;
        private Timer _uiTimer, _mouseTimer;

        // 托盘图标与右键菜单
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _miToggleService;

        // Palette.
        private static readonly Color C_Bg = Color.FromArgb(248, 250, 252);
        private static readonly Color C_Card = Color.White;
        private static readonly Color C_Primary = Color.FromArgb(37, 99, 235);
        private static readonly Color C_PrimaryDark = Color.FromArgb(29, 78, 216);
        private static readonly Color C_Green = Color.FromArgb(22, 163, 74);
        private static readonly Color C_Text = Color.FromArgb(30, 41, 59);
        private static readonly Color C_Muted = Color.FromArgb(100, 116, 139);
        private static readonly Color C_Line = Color.FromArgb(226, 232, 240);

        public MainForm()
        {
            _cfg = AppConfig.Load();
            ApplyConfig();
            BuildUi();
            LoadIconFromResource();
            BuildTray();
            _server.Log = AppendLog;
            AppendLog("CrossHID 已就绪：键盘 + 刷视频 + 鼠标");
            AppendLog("配对一次即可长期使用；停止服务会保留配对，下次启动手机可自动重连。");
            AppendLog("使用：1> 启动服务  2>手机配对本电脑  3>连上后进入控制");
            AppendLog($"按键配置：{AppConfig.ConfigPath}（点“按键配置”可改，即时生效）");
            Load += MainForm_Load;
            Resize += MainForm_Resize;
            FormClosing += MainForm_FormClosing;
        }

        /// <summary>创建右下角托盘图标：双击显示窗口，右键停止服务 / 退出。</summary>
        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Items.Add("显示窗口", null, (s, e) => RestoreFromTray());
            _trayMenu.Items.Add(new ToolStripSeparator());
            _miToggleService = new ToolStripMenuItem(_started ? "停止服务" : "启动服务");
            _miToggleService.Click += (s, e) => ToggleServiceFromTray();
            _trayMenu.Items.Add(_miToggleService);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add("退出应用", null, (s, e) => ExitFromTray());

            _trayIcon = new NotifyIcon
            {
                Icon = Icon ?? SystemIcons.Application,
                Text = "CrossHID · 蓝牙键鼠助手",
                ContextMenuStrip = _trayMenu,
                Visible = false
            };
            _trayIcon.DoubleClick += (s, e) => RestoreFromTray();
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void MainForm_Resize(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized)
            {
                Hide();
                _trayIcon.Visible = true;
                if (_started) AppendLog("已最小化到托盘，服务继续运行。");
            }
        }

        private async void ToggleServiceFromTray()
        {
            if (_started)
            {
                await StopServiceAsync();
            }
            else
            {
                await StartServiceAsync();
            }
            UpdateTrayMenu();
        }

        private void ExitFromTray()
        {
            Close(); // 走 FormClosing，统一做停止服务 + 断开 + 释放托盘
        }

        private void UpdateTrayMenu()
        {
            if (_miToggleService != null)
                _miToggleService.Text = _started ? "停止服务" : "启动服务";
        }

        /// <summary>Re-resolve all cached VK codes and interval from current config.</summary>
        private void ApplyConfig()
        {
            var h = _cfg.Hotkeys;
            _vkToggle = AppConfig.ParseVk(h.ToggleCapture);
            _vkExitAlt = AppConfig.ParseVk(h.ExitAlt);
            _vkCycleMode = AppConfig.ParseVk(h.CycleMode);
            _vkVideoPrev = AppConfig.ParseVk(h.VideoPrev);
            _vkVideoNext = AppConfig.ParseVk(h.VideoNext);
            _vkUp = AppConfig.ParseVk(h.MouseUp);
            _vkDown = AppConfig.ParseVk(h.MouseDown);
            _vkLeft = AppConfig.ParseVk(h.MouseLeft);
            _vkRight = AppConfig.ParseVk(h.MouseRight);
            _vkBtnL = AppConfig.ParseVk(h.MouseBtnLeft);
            _vkBtnR = AppConfig.ParseVk(h.MouseBtnRight);
            _vkBtnM = AppConfig.ParseVk(h.MouseBtnMiddle);
            _vkWheelU = AppConfig.ParseVk(h.WheelUp);
            _vkWheelD = AppConfig.ParseVk(h.WheelDown);
            if (_mouseTimer != null)
            {
                _mouseTimer.Interval = Math.Max(10, _cfg.Mouse.IntervalMs);
            }
            if (_hintLines != null) SetHintLines();
        }

        /// <summary>把配置提示按行填入独立的 Label。</summary>
        private void SetHintLines()
        {
            string[] lines = _cfg.BuildHint().Split(new[] { "\r\n" }, StringSplitOptions.None);
            for (int i = 0; i < _hintLines.Length; i++)
                _hintLines[i].Text = i < lines.Length ? lines[i] : string.Empty;
        }

        private void BtnAbout_Click(object sender, EventArgs e)
        {
            MessageBox.Show(
                "CrossHID · 蓝牙键鼠助手\n\n作者：venus\n邮箱：617808324@qq.com\nversion：0.1.0",
                "关于",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void LoadIconFromResource()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("CrossHidKb.app.ico"))
                {
                    if (stream != null) Icon = new Icon(stream);
                }
            }
            catch { }
        }

        private static Panel Card(int x, int y, int w, int h)
        {
            return new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = C_Card
            };
        }

        private static Button MakeButton(string text, int x, int y, int w, int h, Color back, bool primary = false, int fontSize = 11)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei", fontSize, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseDownBackColor = primary ? C_PrimaryDark : Color.FromArgb(30, 41, 59);
            b.FlatAppearance.MouseOverBackColor = primary ? C_PrimaryDark : Color.FromArgb(55, 65, 81);
            return b;
        }

        private void BuildUi()
        {
            Text = "CrossHID · 蓝牙键鼠助手";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(1920, 1080); // 用户指定尺寸
            BackColor = C_Bg;
            Font = new Font("Microsoft YaHei", 9);
            AutoScaleMode = AutoScaleMode.Dpi; // 字体与控件盒子同步缩放，避免高 DPI 下文字溢出重叠

            // 统一间距：外边距 / 卡片间距 / 卡片内边距
            const int M = 12, GAP = 12, P = 24;
            int W = ClientSize.Width - M * 2;   // 卡片可用宽度

            // ---- Header ----
            int headerH = 110;
            pnlHeader = Card(M, M, W, headerH);
            pnlHeader.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 6, BackColor = C_Primary });
            lblTitle = new Label
            {
                Location = new Point(P, 12), Size = new Size(W - P * 2 - 120, 60),
                Font = new Font("Microsoft YaHei", 20, FontStyle.Bold),
                ForeColor = C_Text, Text = "CrossHID",
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft
            };
            lblSub = new Label
            {
                Location = new Point(P, 52), Size = new Size(W - P * 2 - 120, 60),
                Font = new Font("Microsoft YaHei", 11),
                ForeColor = C_Muted, Text = "用电脑键盘控制手机 · 蓝牙直连 · 手机零安装",
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft
            };
            btnAbout = MakeButton("关于", W - P - 96, (headerH - 38) / 2, 96, 38, Color.FromArgb(148, 163, 184), false, 9);
            btnAbout.Click += BtnAbout_Click;
            pnlHeader.Controls.Add(lblTitle);
            pnlHeader.Controls.Add(lblSub);
            pnlHeader.Controls.Add(btnAbout);
            Controls.Add(pnlHeader);

            int y = M + headerH + GAP;

            // ---- Status ----
            int statusH = 96;
            pnlStatus = Card(M, y, W, statusH);
            lblStatus = new Label
            {
                Location = new Point(P, 10), Size = new Size(W - P * 2, 50),
                Font = new Font("Microsoft YaHei", 13, FontStyle.Bold),
                ForeColor = C_Text, Text = "状态：未启动",
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft
            };
            int half = (W - P * 2) / 2;
            lblMode = new Label
            {
                Location = new Point(P, 52), Size = new Size(half, 50),
                Font = new Font("Microsoft YaHei", 11), ForeColor = C_Muted, Text = "模式：打字",
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft
            };
            lblCount = new Label
            {
                Location = new Point(P + half, 52), Size = new Size(half, 50),
                Font = new Font("Consolas", 11), ForeColor = C_Muted, Text = "键 0   滑 0   鼠 0",
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft
            };
            pnlStatus.Controls.Add(lblStatus);
            pnlStatus.Controls.Add(lblMode);
            pnlStatus.Controls.Add(lblCount);
            Controls.Add(pnlStatus);

            y += statusH + GAP;

            // ---- Actions ----
            int actionsH = 76;
            pnlActions = Card(M, y, W, actionsH);
            const int btnH = 46, gap = 16;
            int btnW = (W - P * 2 - gap * 3) / 4;
            int btnY = (actionsH - btnH) / 2;
            btnStart = MakeButton("启动服务", P, btnY, btnW, btnH, C_Primary, true);
            btnStart.Click += BtnStart_Click;
            btnCapture = MakeButton("进入控制", P + (btnW + gap), btnY, btnW, btnH, Color.FromArgb(71, 85, 105));
            btnCapture.Click += BtnCapture_Click;
            btnMode = MakeButton("模式：打字 (F10)", P + (btnW + gap) * 2, btnY, btnW, btnH, C_Green);
            btnMode.Click += BtnMode_Click;
            btnConfig = MakeButton("按键配置", P + (btnW + gap) * 3, btnY, btnW, btnH, Color.FromArgb(139, 92, 246));
            btnConfig.Click += BtnConfig_Click;
            pnlActions.Controls.Add(btnStart);
            pnlActions.Controls.Add(btnCapture);
            pnlActions.Controls.Add(btnMode);
            pnlActions.Controls.Add(btnConfig);
            Controls.Add(pnlActions);

            y += actionsH + GAP;

            // ---- Hint：每行一个 Label，行距紧凑统一 ----
            string[] hintLines = _cfg.BuildHint().Split(new[] { "\r\n" }, StringSplitOptions.None);
            const int hintLineH = 32;
            int hintH = 16 + hintLines.Length * hintLineH + 12;
            pnlHint = Card(M, y, W, hintH);
            pnlHint.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 5, BackColor = C_Green });
            _hintLines = new Label[hintLines.Length];
            for (int i = 0; i < hintLines.Length; i++)
            {
                _hintLines[i] = new Label
                {
                    Location = new Point(P, 16 + i * hintLineH),
                    Size = new Size(W - P * 2, hintLineH),
                    Font = new Font("Microsoft YaHei", 12),
                    ForeColor = Color.FromArgb(51, 65, 85),
                    Text = hintLines[i],
                    AutoSize = false, TextAlign = ContentAlignment.MiddleLeft
                };
                pnlHint.Controls.Add(_hintLines[i]);
            }
            Controls.Add(pnlHint);

            y += hintH + GAP;

            // ---- Log：吃掉所有剩余高度 ----
            int logH = ClientSize.Height - y - M;
            if (logH < 120) logH = 120;
            pnlLog = Card(M, y, W, logH);
            lblLogTitle = new Label
            {
                Location = new Point(P, 10), Size = new Size(200, 28),
                Font = new Font("Microsoft YaHei", 10, FontStyle.Bold),
                ForeColor = C_Muted, Text = "日志",
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft
            };
            txtLog = new TextBox
            {
                Location = new Point(P, 44),
                Size = new Size(W - P * 2, logH - 56),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 12),
                BackColor = Color.FromArgb(248, 250, 252),
                BorderStyle = BorderStyle.None
            };
            pnlLog.Controls.Add(lblLogTitle);
            pnlLog.Controls.Add(txtLog);
            Controls.Add(pnlLog);

            Padding = new Padding(0);

            _uiTimer = new Timer { Interval = 400 };
            _uiTimer.Tick += TimerTick;
            _uiTimer.Start();

            _mouseTimer = new Timer { Interval = Math.Max(10, _cfg.Mouse.IntervalMs) };
            _mouseTimer.Tick += MouseTimer_Tick;
            _mouseTimer.Start();
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            _hook = new KeyboardHook();
            if (!_hook.Install())
                AppendLog("警告：全局键盘钩子安装失败");
            else
                _hook.OnKey += HandleKey;

            _mouseHook = new MouseHook();
            if (!_mouseHook.Install())
                AppendLog("警告：全局鼠标钩子安装失败，物理鼠标转发不可用");
            else
                _mouseHook.OnMouse += HandlePhysicalMouse;
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            // 关闭窗口 = 停止服务并断开连接
            SetCapturing(false);
            _hook?.Dispose();
            _mouseHook?.Dispose();
            _uiTimer?.Stop();
            _mouseTimer?.Stop();
            _server.StopAdvertising();
            _ = Task.Run(async () => await _server.ShutdownAsync());
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            _trayMenu?.Dispose();
        }

        private async void BtnStart_Click(object sender, EventArgs e)
        {
            if (!_started) await StartServiceAsync();
            else await StopServiceAsync();
            ActiveControl = null;
        }

        /// <summary>启动服务（按钮与托盘共用）。</summary>
        private async Task StartServiceAsync()
        {
            btnStart.Enabled = false;
            AppendLog("正在初始化 BLE HID 服务…");
            bool ok = await _server.BuildAsync();
            if (ok) ok = _server.StartAdvertising();
            if (ok)
            {
                _started = true;
                AppendLog("BLE: 服务已启动，手机可搜索配对。");
            }
            RefreshStartButton();
            btnStart.Enabled = true;
        }

        /// <summary>停止服务（按钮与托盘共用）：停广播、断连接、保留配对与服务实例。</summary>
        private async Task StopServiceAsync()
        {
            SetCapturing(false);
            btnStart.Enabled = false;
            await _server.ShutdownAsync();
            _started = false;
            AppendLog("BLE: 服务已停止（配对已保留，下次启动可直接重连）。");
            RefreshStartButton();
            btnStart.Enabled = true;
        }

        private void RefreshStartButton()
        {
            btnStart.Text = _started ? "停止服务" : "启动服务";
            if (_started)
            {
                btnStart.BackColor = Color.FromArgb(220, 38, 38);
                btnStart.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
                btnStart.FlatAppearance.MouseDownBackColor = Color.FromArgb(153, 27, 27);
            }
            else
            {
                btnStart.BackColor = C_Primary;
                btnStart.FlatAppearance.MouseOverBackColor = C_PrimaryDark;
                btnStart.FlatAppearance.MouseDownBackColor = C_PrimaryDark;
            }
            UpdateTrayMenu();
        }

        private void BtnCapture_Click(object sender, EventArgs e)
        {
            SetCapturing(!_capturing);
            ActiveControl = null;
        }

        private void BtnMode_Click(object sender, EventArgs e)
        {
            CycleMode();
            ActiveControl = null;
        }

        private void BtnConfig_Click(object sender, EventArgs e)
        {
            // 编辑前先退出控制，避免配置窗口里打字被转发到手机
            if (_capturing) SetCapturing(false);
            using (var form = new ConfigForm(_cfg))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    if (_cfg.Save())
                    {
                        ApplyConfig();
                        AppendLog("配置已保存并即时生效。");
                        AppendLog(_cfg.BuildHint().Replace("\r\n", " | "));
                    }
                    else
                    {
                        AppendLog("配置保存失败：无法写入 " + AppConfig.ConfigPath);
                    }
                }
            }
            ActiveControl = null;
        }

        private void CycleMode()
        {
            _mode = (WorkMode)(((int)_mode + 1) % 3);
            ResetInputState();
            string name = ModeName(_mode);
            AppendLog($"模式：{name}");
            if (_mode == WorkMode.Video)
                AppendLog($"  刷视频：{_cfg.Hotkeys.VideoPrev} 上一个 / {_cfg.Hotkeys.VideoNext} 下一个（触摸滑动）");
            else if (_mode == WorkMode.Mouse)
            {
                AppendLog($"  鼠标：{_cfg.Hotkeys.MouseUp}/{_cfg.Hotkeys.MouseDown}/{_cfg.Hotkeys.MouseLeft}/{_cfg.Hotkeys.MouseRight} 移动（按住加速），" +
                          $"{_cfg.Hotkeys.MouseBtnLeft}/{_cfg.Hotkeys.MouseBtnRight}/{_cfg.Hotkeys.MouseBtnMiddle} 左右中键，{_cfg.Hotkeys.WheelUp}/{_cfg.Hotkeys.WheelDown} 滚轮");
                if (_capturing && _cfg.Mouse.CapturePhysicalMouse)
                    _mouseHook?.LockToCenter(); // 切到鼠标模式且控制中：锁光标接管
            }
            UpdateUi();
        }

        private static string ModeName(WorkMode m)
        {
            switch (m)
            {
                case WorkMode.Video: return "刷视频";
                case WorkMode.Mouse: return "鼠标";
                default: return "打字";
            }
        }

        /// <summary>Clear all held-key / direction / button state (no BLE sends).</summary>
        private void ResetInputState()
        {
            lock (_keyLock)
            {
                _modifiers = 0;
                Array.Clear(_keys, 0, _keys.Length);
                _mouseDx = 0;
                _mouseDy = 0;
                _mouseLastDx = 0;
                _mouseLastDy = 0;
                _mouseHoldFrames = 0;
                _mouseButtons = 0;
            }
        }

        /// <summary>Release everything on the phone so nothing gets stuck.</summary>
        private void ReleaseAllOnPhone()
        {
            _ = SendEmptyKeyboardAsync();
            _ = _server.SendReportAsync(
                HidKeyMap.TouchReport(false, HidKeyMap.TOUCH_CENTER_X, HidKeyMap.TOUCH_CENTER_Y));
            _ = _server.SendReportAsync(HidKeyMap.MouseReport(0, 0, 0, 0));
        }

        private void SetCapturing(bool on)
        {
            if (_capturing == on) return;
            _capturing = on;
            if (on)
            {
                ResetInputState();
                // 鼠标模式接管物理鼠标：光标锁到屏幕中心作为相对位移基准
                if (_mode == WorkMode.Mouse && _cfg.Mouse.CapturePhysicalMouse)
                {
                    _mouseHook?.LockToCenter();
                    AppendLog("物理鼠标已接管：移动/点击/滚轮直接转发到手机，光标锁定在屏幕中心。");
                }
                AppendLog($"已进入控制（{ModeName(_mode)}）：{_cfg.Hotkeys.ToggleCapture}/{_cfg.Hotkeys.ExitAlt} 退出，{_cfg.Hotkeys.CycleMode} 切模式");
            }
            else
            {
                ResetInputState();
                ReleaseAllOnPhone();
                AppendLog("已退出控制：PC 键盘恢复");
            }
            UpdateUi();
        }

        private bool HandleKey(uint vk, uint scan, bool extended, bool keyDown)
        {
            // 全局快捷键：进入/退出/切模式，不受 capture 状态影响
            if (keyDown && ((_vkToggle != 0 && vk == _vkToggle) || (_vkExitAlt != 0 && vk == _vkExitAlt)))
            {
                BeginInvoke(new Action(() => SetCapturing(!_capturing)));
                return true;
            }
            if (keyDown && _vkCycleMode != 0 && vk == _vkCycleMode)
            {
                BeginInvoke(new Action(CycleMode));
                return true;
            }

            if (!_capturing) return false;
            if (!_server.Connected) return true; // 控制中但未连接：吞掉，避免误操作 PC

            switch (_mode)
            {
                case WorkMode.Video:
                    return HandleVideoKey(vk, keyDown);
                case WorkMode.Mouse:
                    return HandleMouseKey(vk, keyDown);
                default:
                    return HandleTypingKey(vk, scan, extended, keyDown);
            }
        }

        // ---------------- 打字模式 ----------------
        private bool HandleTypingKey(uint vk, uint scan, bool extended, bool keyDown)
        {
            lock (_keyLock)
            {
                byte mod = HidKeyMap.ToModifier(vk, scan, extended);
                if (mod != 0)
                {
                    if (keyDown) _modifiers |= mod;
                    else _modifiers &= (byte)~mod;
                    return SendKeyboardReport();
                }

                byte usage = HidKeyMap.ToUsage(vk);
                if (usage != 0)
                {
                    if (keyDown)
                    {
                        foreach (byte k in _keys) if (k == usage) return true;
                        for (int i = 0; i < _keys.Length; i++)
                            if (_keys[i] == 0) { _keys[i] = usage; break; }
                    }
                    else
                    {
                        for (int i = 0; i < _keys.Length; i++) if (_keys[i] == usage) _keys[i] = 0;
                    }
                    return SendKeyboardReport();
                }
            }
            return true;
        }

        // ---------------- 刷视频模式 ----------------
        private bool HandleVideoKey(uint vk, bool keyDown)
        {
            if (vk != _vkVideoPrev && vk != _vkVideoNext) return true; // 吞掉其它键，避免误操作 PC
            byte tag = vk == _vkVideoPrev ? HidKeyMap.TAG_SWIPE_UP : HidKeyMap.TAG_SWIPE_DOWN;
            if (keyDown)
            {
                lock (_keyLock)
                {
                    if (Array.IndexOf(_keys, tag) >= 0) return true; // 忽略系统重复
                    for (int i = 0; i < _keys.Length; i++) if (_keys[i] == 0) { _keys[i] = tag; break; }
                }
                _ = SwipeAsync(vk == _vkVideoNext); // Next = 上滑 = 下一个
            }
            else
            {
                lock (_keyLock)
                    for (int i = 0; i < _keys.Length; i++) if (_keys[i] == tag) _keys[i] = 0;
            }
            return true;
        }

        /// <summary>Finger down, 12 interpolated move frames, finger up.</summary>
        private async Task SwipeAsync(bool next)
        {
            lock (_swipeLock)
            {
                if (_swipeBusy) return;
                _swipeBusy = true;
            }
            try
            {
                int yStart = next ? HidKeyMap.TOUCH_Y_BOTTOM : HidKeyMap.TOUCH_Y_TOP;
                int yEnd = next ? HidKeyMap.TOUCH_Y_TOP : HidKeyMap.TOUCH_Y_BOTTOM;

                await _server.SendReportAsync(
                    HidKeyMap.TouchReport(false, HidKeyMap.TOUCH_X, yStart));
                await Task.Delay(HidKeyMap.FRAME_DELAY_MS);

                await _server.SendReportAsync(HidKeyMap.TouchReport(true, HidKeyMap.TOUCH_X, yStart));
                _swipeCount++;

                for (int i = 1; i <= HidKeyMap.SWIPE_FRAMES; i++)
                {
                    await Task.Delay(HidKeyMap.FRAME_DELAY_MS);
                    int y = yStart + (yEnd - yStart) * i / HidKeyMap.SWIPE_FRAMES;
                    await _server.SendReportAsync(HidKeyMap.TouchReport(true, HidKeyMap.TOUCH_X, y));
                }

                await Task.Delay(HidKeyMap.FRAME_DELAY_MS);
                await _server.SendReportAsync(HidKeyMap.TouchReport(false, HidKeyMap.TOUCH_X, yEnd));
            }
            finally
            {
                lock (_swipeLock) { _swipeBusy = false; }
            }
        }

        // ---------------- 鼠标模式 ----------------
        private bool HandleMouseKey(uint vk, bool keyDown)
        {
            // 方向键：只维护方向状态，真正发送交给 _mouseTimer
            if (vk == _vkUp || vk == _vkDown || vk == _vkLeft || vk == _vkRight)
            {
                lock (_keyLock)
                {
                    if (vk == _vkUp) _mouseDy = keyDown ? -1 : 0;
                    else if (vk == _vkDown) _mouseDy = keyDown ? 1 : 0;
                    else if (vk == _vkLeft) _mouseDx = keyDown ? -1 : 0;
                    else if (vk == _vkRight) _mouseDx = keyDown ? 1 : 0;
                }
                return true;
            }

            // 鼠标按键：可配置，按住保持
            if (vk == _vkBtnL || vk == _vkBtnR || vk == _vkBtnM)
            {
                byte btn = vk == _vkBtnL ? HidKeyMap.MOUSE_BTN_LEFT
                         : vk == _vkBtnR ? HidKeyMap.MOUSE_BTN_RIGHT
                                         : HidKeyMap.MOUSE_BTN_MIDDLE;
                lock (_keyLock)
                {
                    if (keyDown) _mouseButtons |= btn;
                    else _mouseButtons &= (byte)~btn;
                }
                _ = _server.SendReportAsync(HidKeyMap.MouseReport(_mouseButtons, 0, 0, 0));
                _mouseCount++;
                return true;
            }

            // 滚轮：可配置（默认 PgUp/PgDn），防系统重复
            if (vk == _vkWheelU || vk == _vkWheelD)
            {
                byte tag = vk == _vkWheelU ? TAG_WHEEL_UP : TAG_WHEEL_DOWN;
                if (keyDown)
                {
                    lock (_keyLock)
                    {
                        if (Array.IndexOf(_keys, tag) >= 0) return true;
                        for (int i = 0; i < _keys.Length; i++) if (_keys[i] == 0) { _keys[i] = tag; break; }
                    }
                    int wheel = vk == _vkWheelU ? _cfg.Mouse.WheelStep : -_cfg.Mouse.WheelStep;
                    _ = _server.SendReportAsync(HidKeyMap.MouseReport(_mouseButtons, 0, 0, wheel));
                    _mouseCount++;
                }
                else
                {
                    lock (_keyLock)
                        for (int i = 0; i < _keys.Length; i++) if (_keys[i] == tag) _keys[i] = 0;
                }
                return true;
            }

            return true; // 其它键吞掉
        }

        // ---------------- 物理鼠标捕获 ----------------
        /// <summary>
        /// 低级鼠标钩子回调：仅在「进入控制 + 鼠标模式 + 已连接 + 配置开启」时吞掉事件并转发手机。
        /// 返回 true 表示吞掉（禁止操作 PC）。
        /// </summary>
        private bool HandlePhysicalMouse(int dx, int dy, int wheel, byte buttonsDown, byte buttonsUp)
        {
            if (!_capturing || _mode != WorkMode.Mouse || !_server.Connected) return false;
            if (!_cfg.Mouse.CapturePhysicalMouse) return false;

            // 灵敏度：按百分比缩放位移，再限制到 int8 范围
            int pct = Math.Max(10, _cfg.Mouse.MouseSensitivity);
            int sdx = dx * pct / 100;
            int sdy = dy * pct / 100;
            if (sdx > 127) sdx = 127; if (sdx < -127) sdx = -127;
            if (sdy > 127) sdy = 127; if (sdy < -127) sdy = -127;

            byte buttons;
            lock (_keyLock)
            {
                _mouseButtons |= buttonsDown;
                _mouseButtons &= (byte)~buttonsUp;
                buttons = _mouseButtons;
            }

            _ = _server.SendReportAsync(HidKeyMap.MouseReport(buttons, sdx, sdy, wheel * _cfg.Mouse.WheelStep));
            _mouseCount++;
            return true;
        }

        private void MouseTimer_Tick(object sender, EventArgs e)
        {
            if (!_capturing || _mode != WorkMode.Mouse || !_server.Connected) return;
            int dx, dy;
            byte buttons;
            lock (_keyLock)
            {
                dx = _mouseDx;
                dy = _mouseDy;
                buttons = _mouseButtons;
            }
            if (dx == 0 && dy == 0)
            {
                // 方向松开：重置加速，下次按下重新从慢速起步
                _mouseHoldFrames = 0;
                _mouseLastDx = 0;
                _mouseLastDy = 0;
                return;
            }
            // 方向改变也重新计时，避免斜向切换时突然加速
            if (dx != _mouseLastDx || dy != _mouseLastDy)
            {
                _mouseHoldFrames = 0;
                _mouseLastDx = dx;
                _mouseLastDy = dy;
            }
            _mouseHoldFrames++;
            int step = ConfiguredMouseStep(_mouseHoldFrames);
            _ = _server.SendReportAsync(HidKeyMap.MouseReport(buttons, dx * step, dy * step, 0));
            _mouseCount++;
        }

        /// <summary>Velocity curve driven by current config (StepMin -> StepMax over AccelFrames).</summary>
        private int ConfiguredMouseStep(int holdFrames)
        {
            var m = _cfg.Mouse;
            int min = Math.Max(1, m.StepMin);
            int max = Math.Max(min, m.StepMax);
            int frames = Math.Max(1, m.AccelFrames);
            if (holdFrames <= 1) return min;
            if (holdFrames >= frames) return max;
            return min + (max - min) * holdFrames / frames;
        }

        // ---------------- 报告发送 ----------------
        private bool SendKeyboardReport()
        {
            byte[] report = new byte[9];
            report[0] = HidKeyMap.REPORT_ID_KEYBOARD;
            report[1] = _modifiers;
            report[2] = 0;
            Array.Copy(_keys, 0, report, 3, 6);
            _sentCount++;
            _ = _server.SendReportAsync(report);
            return true;
        }

        private async Task SendEmptyKeyboardAsync()
        {
            byte[] report = new byte[9];
            report[0] = HidKeyMap.REPORT_ID_KEYBOARD; // 其余全 0 = 全部松开
            await _server.SendReportAsync(report);
        }

        private void AppendLog(string msg)
        {
            if (txtLog.IsDisposed) return;
            try
            {
                if (txtLog.InvokeRequired)
                    txtLog.BeginInvoke(new Action(() => txtLog.AppendText(msg + Environment.NewLine)));
                else
                    txtLog.AppendText(msg + Environment.NewLine);
            }
            catch { }
        }

        private void UpdateUi()
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) { BeginInvoke(new Action(UpdateUi)); return; }
                string conn = _server.Connected ? "已连接" : (_started ? "等待连接" : "未启动");
                lblStatus.Text = $"状态：{conn}    控制：{(_capturing ? "进入中" : "未进入")}";
                lblStatus.ForeColor = _server.Connected ? C_Green : C_Text;
                lblMode.Text = $"模式：{ModeName(_mode)}  ·  F10 切换";
                lblCount.Text = $"键 {_sentCount}   滑 {_swipeCount}   鼠 {_mouseCount}";
                btnCapture.Text = _capturing ? "退出控制" : "进入控制";
                btnMode.Text = $"模式：{ModeName(_mode)} (F10)";
            }
            catch { }
        }

        private void TimerTick(object sender, EventArgs e) => UpdateUi();
    }
}
