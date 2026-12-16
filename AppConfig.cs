using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace CrossHidKb
{
    /// <summary>
    /// User-editable configuration (hotkeys + mouse tuning), stored as JSON next
    /// to the exe. Uses System.Text.Json which ships with .NET (not third-party).
    /// Missing/invalid files fall back to built-in defaults.
    /// </summary>
    internal sealed class AppConfig
    {
        public HotkeysConfig Hotkeys { get; set; } = new HotkeysConfig();
        public MouseConfig Mouse { get; set; } = new MouseConfig();

        public static string ConfigPath =>
            Path.Combine(AppContext.BaseDirectory, "crosshid.config.json");

        public sealed class HotkeysConfig
        {
            public string ToggleCapture { get; set; } = "F9";      // 进入/退出控制
            public string ExitAlt { get; set; } = "ESC";           // 备用退出键
            public string CycleMode { get; set; } = "F10";         // 切换模式
            public string VideoPrev { get; set; } = "UP";          // 刷视频上一个
            public string VideoNext { get; set; } = "DOWN";        // 刷视频下一个
            public string MouseUp { get; set; } = "UP";            // 鼠标上移
            public string MouseDown { get; set; } = "DOWN";        // 鼠标下移
            public string MouseLeft { get; set; } = "LEFT";        // 鼠标左移
            public string MouseRight { get; set; } = "RIGHT";      // 鼠标右移
            public string MouseBtnLeft { get; set; } = "Z";        // 左键
            public string MouseBtnRight { get; set; } = "X";       // 右键
            public string MouseBtnMiddle { get; set; } = "C";      // 中键
            public string WheelUp { get; set; } = "PGUP";          // 滚轮上
            public string WheelDown { get; set; } = "PGDN";        // 滚轮下
        }

        public sealed class MouseConfig
        {
            public int StepMin { get; set; } = 1;         // 起步速度（单位/帧）
            public int StepMax { get; set; } = 50;        // 按住加速到（单位/帧）
            public int AccelFrames { get; set; } = 10;    // 多少帧达到最高速
            public int IntervalMs { get; set; } = 45;     // 帧间隔
            public int WheelStep { get; set; } = 1;       // 滚轮步长
            public bool CapturePhysicalMouse { get; set; } = true; // 鼠标模式下接管物理鼠标转发到手机
            public int MouseSensitivity { get; set; } = 100;       // 物理鼠标位移百分比（100=原始）
        }

        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                    var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOpts);
                    if (cfg?.Hotkeys != null && cfg.Mouse != null) return cfg;
                }
            }
            catch { }
            return new AppConfig();
        }

        public bool Save()
        {
            try
            {
                var json = JsonSerializer.Serialize(this, JsonOpts);
                File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
                return true;
            }
            catch { return false; }
        }

        /// <summary>Parse a key name into a Win32 virtual-key code. Returns 0 if invalid.</summary>
        public static uint ParseVk(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return 0;
            var s = name.Trim().ToUpperInvariant();
            switch (s)
            {
                case "ESC": case "ESCAPE": return (uint)Keys.Escape;
                case "PGUP": case "PAGEUP": case "PRIOR": return (uint)Keys.PageUp;
                case "PGDN": case "PAGEDOWN": case "NEXT": return (uint)Keys.PageDown;
                case "SPACE": case "SPACEBAR": return (uint)Keys.Space;
                case "ENTER": case "RETURN": return (uint)Keys.Return;
                case "TAB": return (uint)Keys.Tab;
                case "BKSP": case "BACKSPACE": return (uint)Keys.Back;
                case "DEL": case "DELETE": return (uint)Keys.Delete;
                case "INS": case "INSERT": return (uint)Keys.Insert;
                case "HOME": return (uint)Keys.Home;
                case "END": return (uint)Keys.End;
                case "LSHIFT": case "SHIFT": case "RSHIFT": return 0x10; // VK_SHIFT
                case "LCTRL": case "CTRL": case "CONTROL": case "RCTRL": return 0x11; // VK_CONTROL
                case "LALT": case "ALT": case "RALT": return 0x12; // VK_MENU
            }
            // F1..F24
            if (s.Length >= 2 && s[0] == 'F' && int.TryParse(s.Substring(1), out int fn) && fn >= 1 && fn <= 24)
                return (uint)Keys.F1 + (uint)(fn - 1);
            // Single letter A..Z
            if (s.Length == 1 && s[0] >= 'A' && s[0] <= 'Z')
                return (uint)s[0];
            // Digit 0..9
            if (s.Length == 1 && s[0] >= '0' && s[0] <= '9')
                return (uint)Keys.D0 + (uint)(s[0] - '0');
            // Arrows (Keys.Up etc. use the same VK values)
            if (s == "UP") return (uint)Keys.Up;
            if (s == "DOWN") return (uint)Keys.Down;
            if (s == "LEFT") return (uint)Keys.Left;
            if (s == "RIGHT") return (uint)Keys.Right;
            return 0;
        }

        /// <summary>Human-readable hint for the UI, reflecting current config.</summary>
        public string BuildHint()
        {
            var h = Hotkeys;
            return
                $"{h.CycleMode} 切模式 · {h.ToggleCapture}/{h.ExitAlt} 退出控制（进入后按钮点不到，只用快捷键）\r\n" +
                $"【打字】键盘正常输入，中英文由手机输入法处理。\r\n" +
                $"【刷视频】{h.VideoPrev}=上一个视频，{h.VideoNext}=下一个视频（触摸滑动）。\r\n" +
                $"【鼠标】{h.MouseUp}/{h.MouseDown}/{h.MouseLeft}/{h.MouseRight}=移动指针（轻点慢、按住加速）；" +
                $"{h.MouseBtnLeft}/{h.MouseBtnRight}/{h.MouseBtnMiddle}=左/右/中键；" +
                $"{h.WheelUp}/{h.WheelDown}=滚轮。\r\n" +
                $"【物理鼠标】进入控制后在鼠标模式下，直接移动/点击物理鼠标即可转发（光标锁在屏幕中心，ESC/F9 退出后恢复）。";
        }

        /// <summary>Validate all configured key names; return the first bad field or null.</summary>
        public string ValidateKeys()
        {
            var map = new Dictionary<string, string>
            {
                ["进入/退出控制"] = Hotkeys.ToggleCapture,
                ["退出键"] = Hotkeys.ExitAlt,
                ["切换模式"] = Hotkeys.CycleMode,
                ["刷视频上一个"] = Hotkeys.VideoPrev,
                ["刷视频下一个"] = Hotkeys.VideoNext,
                ["鼠标上"] = Hotkeys.MouseUp,
                ["鼠标下"] = Hotkeys.MouseDown,
                ["鼠标左"] = Hotkeys.MouseLeft,
                ["鼠标右"] = Hotkeys.MouseRight,
                ["鼠标左键"] = Hotkeys.MouseBtnLeft,
                ["鼠标右键"] = Hotkeys.MouseBtnRight,
                ["鼠标中键"] = Hotkeys.MouseBtnMiddle,
                ["滚轮上"] = Hotkeys.WheelUp,
                ["滚轮下"] = Hotkeys.WheelDown,
            };
            foreach (var kv in map)
                if (ParseVk(kv.Value) == 0)
                    return $"{kv.Value} —— {kv.Key} 的键名无效";
            return null;
        }
    }
}
