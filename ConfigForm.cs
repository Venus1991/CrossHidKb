using System;
using System.Drawing;
using System.Windows.Forms;

namespace CrossHidKb
{
    /// <summary>Simple editor for hotkeys and mouse tuning. Edits a copy; caller applies on OK.</summary>
    internal sealed class ConfigForm : Form
    {
        private readonly AppConfig _cfg;
        private readonly TextBox _cycleMode, _toggle, _exitAlt;
        private readonly TextBox _videoPrev, _videoNext;
        private readonly TextBox _mUp, _mDown, _mLeft, _mRight;
        private readonly TextBox _mBtnL, _mBtnR, _mBtnM, _wheelU, _wheelD;
        private readonly NumericUpDown _stepMin, _stepMax, _accelFrames, _intervalMs, _wheelStep;
        private readonly CheckBox _captureMouse;
        private readonly NumericUpDown _mouseSensitivity;

        private static readonly Color C_Bg = Color.FromArgb(248, 250, 252);
        private static readonly Color C_Primary = Color.FromArgb(37, 99, 235);
        private static readonly Color C_Text = Color.FromArgb(30, 41, 59);
        private static readonly Color C_Muted = Color.FromArgb(100, 116, 139);

        private const int LEFT = 20;
        private const int WIDTH = 680;

        public ConfigForm(AppConfig cfg)
        {
            _cfg = cfg;
            Text = "按键与速度配置";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(WIDTH, 850);
            BackColor = C_Bg;
            Font = new Font("Microsoft YaHei", 9);
            AutoScaleMode = AutoScaleMode.Dpi; // 字体与控件同步缩放

            int y = 16;

            // --- section: global hotkeys ---
            Controls.Add(Section("全局快捷键", LEFT, y)); y += 36;
            _toggle = AddKeyRow("进入/退出控制", "F9 或 Esc 之类的切换键", ref y, cfg.Hotkeys.ToggleCapture);
            _exitAlt = AddKeyRow("退出键（备用）", "第二个退出键", ref y, cfg.Hotkeys.ExitAlt);
            _cycleMode = AddKeyRow("切换模式", "循环 打字/刷视频/鼠标", ref y, cfg.Hotkeys.CycleMode);
            y += 8;

            // --- section: video mode ---
            Controls.Add(Section("刷视频模式", LEFT, y)); y += 36;
            _videoPrev = AddKeyRow("上一个视频", "触摸下滑", ref y, cfg.Hotkeys.VideoPrev);
            _videoNext = AddKeyRow("下一个视频", "触摸上滑", ref y, cfg.Hotkeys.VideoNext);
            y += 8;

            // --- section: mouse mode keys ---
            Controls.Add(Section("鼠标模式按键", LEFT, y)); y += 36;
            _mUp = AddKeyRow("指针上移", "", ref y, cfg.Hotkeys.MouseUp);
            _mDown = AddKeyRow("指针下移", "", ref y, cfg.Hotkeys.MouseDown);
            _mLeft = AddKeyRow("指针左移", "", ref y, cfg.Hotkeys.MouseLeft);
            _mRight = AddKeyRow("指针右移", "", ref y, cfg.Hotkeys.MouseRight);
            _mBtnL = AddKeyRow("鼠标左键", "按住保持", ref y, cfg.Hotkeys.MouseBtnLeft);
            _mBtnR = AddKeyRow("鼠标右键", "按住保持", ref y, cfg.Hotkeys.MouseBtnRight);
            _mBtnM = AddKeyRow("鼠标中键", "按住保持", ref y, cfg.Hotkeys.MouseBtnMiddle);
            _wheelU = AddKeyRow("滚轮上", "", ref y, cfg.Hotkeys.WheelUp);
            _wheelD = AddKeyRow("滚轮下", "", ref y, cfg.Hotkeys.WheelDown);
            y += 8;

            // --- section: mouse speed ---
            Controls.Add(Section("鼠标速度", LEFT, y)); y += 36;
            _stepMin = AddNumRow("起步速度（单位/帧）", 1, 100, cfg.Mouse.StepMin, ref y);
            _stepMax = AddNumRow("最高速度（单位/帧）", 1, 200, cfg.Mouse.StepMax, ref y);
            _accelFrames = AddNumRow("加速帧数", 1, 60, cfg.Mouse.AccelFrames, ref y);
            _intervalMs = AddNumRow("帧间隔（毫秒）", 10, 200, cfg.Mouse.IntervalMs, ref y);
            _wheelStep = AddNumRow("滚轮步长", 1, 10, cfg.Mouse.WheelStep, ref y);
            y += 6;

            // --- section: physical mouse capture ---
            Controls.Add(Section("物理鼠标接管", LEFT, y)); y += 36;
            _captureMouse = new CheckBox
            {
                Text = "进入控制后接管物理鼠标，移动/点击/滚轮直接转发手机（光标锁定屏幕中心）",
                Location = new Point(LEFT, y + 2), Size = new Size(WIDTH - 40, 24),
                Checked = cfg.Mouse.CapturePhysicalMouse, ForeColor = C_Text
            };
            Controls.Add(_captureMouse); y += 30;
            _mouseSensitivity = AddNumRow("鼠标灵敏度（%）", 20, 300, cfg.Mouse.MouseSensitivity, ref y);
            y += 6;

            var hint = new Label
            {
                Location = new Point(LEFT, y + 2), Size = new Size(WIDTH - 40, 40),
                ForeColor = C_Muted,
                Font = new Font("Microsoft YaHei", 8),
                Text = "键名写法：F1–F24、A–Z、0–9、UP/DOWN/LEFT/RIGHT、ESC、PGUP、PGDN、SPACE、ENTER 等。\r\n" +
                       "改错了点“恢复默认”，或删掉 exe 同目录的 crosshid.config.json。"
            };
            Controls.Add(hint);
            y += 48;

            // --- buttons: positioned right after all content ---
            var btnSave = MakeBtn("保存并应用", LEFT, y, 150, C_Primary);
            btnSave.Click += BtnSave_Click;
            Controls.Add(btnSave);
            var btnCancel = MakeBtn("取消", LEFT + 160, y, 90, Color.FromArgb(100, 116, 139));
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);
            var btnReset = MakeBtn("恢复默认", LEFT + 260, y, 110, Color.FromArgb(148, 163, 184));
            btnReset.Click += BtnReset_Click;
            Controls.Add(btnReset);

            // Grow the dialog if content exceeded the initial height.
            int needed = y + 32 + 16;
            if (needed > ClientSize.Height) ClientSize = new Size(ClientSize.Width, needed);
        }

        private static Button MakeBtn(string text, int x, int y, int w, Color back)
        {
            var b = new Button
            {
                Text = text, Location = new Point(x, y), Size = new Size(w, 32),
                FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = Color.White,
                Font = new Font("Microsoft YaHei", 9, FontStyle.Bold), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private static Label Section(string text, int x, int y)
        {
            return new Label
            {
                Text = text, Location = new Point(x, y), Size = new Size(WIDTH - 40, 26),
                Font = new Font("Microsoft YaHei", 10, FontStyle.Bold), ForeColor = C_Primary
            };
        }

        private TextBox AddKeyRow(string label, string hint, ref int y, string value)
        {
            var lb = new Label
            {
                Text = label, Location = new Point(LEFT, y + 4), Size = new Size(150, 24), ForeColor = C_Text
            };
            var tb = new TextBox
            {
                Text = value, Location = new Point(LEFT + 156, y), Size = new Size(120, 28),
                Font = new Font("Consolas", 9)
            };
            var hb = new Label
            {
                Text = hint, Location = new Point(LEFT + 286, y + 4), Size = new Size(320, 24),
                ForeColor = C_Muted, Font = new Font("Microsoft YaHei", 8)
            };
            Controls.Add(lb); Controls.Add(tb); Controls.Add(hb);
            y += 30;
            return tb;
        }

        private NumericUpDown AddNumRow(string label, int min, int max, int value, ref int y)
        {
            var lb = new Label
            {
                Text = label, Location = new Point(LEFT, y + 4), Size = new Size(200, 24), ForeColor = C_Text
            };
            var num = new NumericUpDown
            {
                Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)),
                Location = new Point(LEFT + 210, y), Size = new Size(100, 28),
                Font = new Font("Consolas", 9)
            };
            Controls.Add(lb); Controls.Add(num);
            y += 30;
            return num;
        }

        private void BtnReset_Click(object sender, EventArgs e)
        {
            var d = new AppConfig();
            _toggle.Text = d.Hotkeys.ToggleCapture;
            _exitAlt.Text = d.Hotkeys.ExitAlt;
            _cycleMode.Text = d.Hotkeys.CycleMode;
            _videoPrev.Text = d.Hotkeys.VideoPrev;
            _videoNext.Text = d.Hotkeys.VideoNext;
            _mUp.Text = d.Hotkeys.MouseUp;
            _mDown.Text = d.Hotkeys.MouseDown;
            _mLeft.Text = d.Hotkeys.MouseLeft;
            _mRight.Text = d.Hotkeys.MouseRight;
            _mBtnL.Text = d.Hotkeys.MouseBtnLeft;
            _mBtnR.Text = d.Hotkeys.MouseBtnRight;
            _mBtnM.Text = d.Hotkeys.MouseBtnMiddle;
            _wheelU.Text = d.Hotkeys.WheelUp;
            _wheelD.Text = d.Hotkeys.WheelDown;
            _stepMin.Value = d.Mouse.StepMin;
            _stepMax.Value = d.Mouse.StepMax;
            _accelFrames.Value = d.Mouse.AccelFrames;
            _intervalMs.Value = d.Mouse.IntervalMs;
            _wheelStep.Value = d.Mouse.WheelStep;
            _captureMouse.Checked = d.Mouse.CapturePhysicalMouse;
            _mouseSensitivity.Value = d.Mouse.MouseSensitivity;
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {
            // Write into a copy so Cancel semantics stay clean.
            var h = _cfg.Hotkeys;
            h.ToggleCapture = _toggle.Text.Trim();
            h.ExitAlt = _exitAlt.Text.Trim();
            h.CycleMode = _cycleMode.Text.Trim();
            h.VideoPrev = _videoPrev.Text.Trim();
            h.VideoNext = _videoNext.Text.Trim();
            h.MouseUp = _mUp.Text.Trim();
            h.MouseDown = _mDown.Text.Trim();
            h.MouseLeft = _mLeft.Text.Trim();
            h.MouseRight = _mRight.Text.Trim();
            h.MouseBtnLeft = _mBtnL.Text.Trim();
            h.MouseBtnRight = _mBtnR.Text.Trim();
            h.MouseBtnMiddle = _mBtnM.Text.Trim();
            h.WheelUp = _wheelU.Text.Trim();
            h.WheelDown = _wheelD.Text.Trim();

            var m = _cfg.Mouse;
            m.StepMin = (int)_stepMin.Value;
            m.StepMax = (int)_stepMax.Value;
            m.AccelFrames = (int)_accelFrames.Value;
            m.IntervalMs = (int)_intervalMs.Value;
            m.WheelStep = (int)_wheelStep.Value;
            m.CapturePhysicalMouse = _captureMouse.Checked;
            m.MouseSensitivity = (int)_mouseSensitivity.Value;

            string err = _cfg.ValidateKeys();
            if (err != null)
            {
                MessageBox.Show(this, "配置有误：\n" + err + "\n\n请用有效键名，如 F10、Z、UP、PGUP。", "键名无效",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
