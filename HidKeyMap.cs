using System;

namespace CrossHidKb
{
    /// <summary>
    /// Composite HID report descriptor: boot keyboard + touch digitizer + mouse.
    ///
    /// Report ID 1 = keyboard (8 bytes: modifier, reserved, key1..key6)
    /// Report ID 2 = touch digitizer (5 bytes: tip/in-range, X_lo, X_hi, Y_lo, Y_hi)
    /// Report ID 3 = mouse (5 bytes: buttons, dx, dy, wheel)
    ///
    /// The touch collection uses Stylus + Physical collection + Tip Switch +
    /// In Range, the format validated on Android by BLEFlexHID / SensorTile /
    /// BlueNRG HID touch projects. (Finger + Logical collection tends to be
    /// downgraded to a mouse pointer on Android, which breaks swipe gestures.)
    /// </summary>
    internal static class HidKeyMap
    {
        public const byte REPORT_ID_KEYBOARD = 0x01;
        public const byte REPORT_ID_TOUCH = 0x02;
        public const byte REPORT_ID_MOUSE = 0x03;

        // Swipe gesture tuning (validated by Goodix BLE.HID.Ref.DouYin and
        // ai-passport-tiktok-remote). Absolute coordinates in 0..32767.
        public const int TOUCH_X = 16384;
        public const int TOUCH_CENTER_X = 16384;
        public const int TOUCH_CENTER_Y = 16000;
        public const int TOUCH_Y_BOTTOM = 24000;
        public const int TOUCH_Y_TOP = 8000;
        public const int SWIPE_FRAMES = 12;
        public const int FRAME_DELAY_MS = 15;

        // Mouse control tuning. Slow start for precise aiming, then accelerate
        // while a direction key is held down (no OS key-repeat dependence).
        public const int MOUSE_STEP_MIN = 1;          // first frames: fine control
        public const int MOUSE_STEP_MAX = 35;         // after holding: faster glide
        public const int MOUSE_ACCEL_FRAMES = 10;     // frames to reach full speed
        public const int MOUSE_MOVE_INTERVAL_MS = 45; // throttle between frames
        public const int MOUSE_WHEEL_STEP = 1;
        public const int MOUSE_WHEEL_INTERVAL_MS = 120;

        /// <summary>Speed for the current hold duration (1..ACCEL_FRAMES frames).</summary>
        public static int MouseStep(int holdFrames)
        {
            if (holdFrames <= 1) return MOUSE_STEP_MIN;
            if (holdFrames >= MOUSE_ACCEL_FRAMES) return MOUSE_STEP_MAX;
            return MOUSE_STEP_MIN + (MOUSE_STEP_MAX - MOUSE_STEP_MIN) * holdFrames / MOUSE_ACCEL_FRAMES;
        }

        // Buttons bitmask for mouse reports.
        public const byte MOUSE_BTN_LEFT = 0x01;
        public const byte MOUSE_BTN_RIGHT = 0x02;
        public const byte MOUSE_BTN_MIDDLE = 0x04;

        // Markers stored in _keys[] to debounce swipe arrow key repeats.
        public const byte TAG_SWIPE_UP = 0xD0;
        public const byte TAG_SWIPE_DOWN = 0xD1;

        // HID Information: bcdHID 1.1, country 0, flags 0.
        public static readonly byte[] HidInfo = { 0x11, 0x01, 0x00, 0x00 };

        public static readonly byte[] ReportMap =
        {
            // ---- Keyboard: Report ID 1 (standard boot keyboard) ----
            0x05, 0x01,                    // Usage Page (Generic Desktop)
            0x09, 0x06,                    // Usage (Keyboard)
            0xA1, 0x01,                    // Collection (Application)
            0x85, 0x01,                    //   Report ID (1)
            0x05, 0x07,                    //   Usage Page (Keyboard/Keypad)
            0x19, 0xE0,                    //   Usage Minimum (Left Control)
            0x29, 0xE7,                    //   Usage Maximum (Right GUI)
            0x15, 0x00,                    //   Logical Minimum (0)
            0x25, 0x01,                    //   Logical Maximum (1)
            0x75, 0x01,                    //   Report Size (1)
            0x95, 0x08,                    //   Report Count (8)
            0x81, 0x02,                    //   Input (Data,Var,Abs)
            0x95, 0x01,                    //   Report Count (1)
            0x75, 0x08,                    //   Report Size (8)
            0x81, 0x03,                    //   Input (Cnst,Var,Abs)
            0x95, 0x06,                    //   Report Count (6)
            0x75, 0x08,                    //   Report Size (8)
            0x15, 0x00,                    //   Logical Minimum (0)
            0x25, 0x65,                    //   Logical Maximum (101)
            0x05, 0x07,                    //   Usage Page (Keyboard)
            0x19, 0x00,                    //   Usage Minimum (Keyboard 0)
            0x29, 0x65,                    //   Usage Maximum (Keyboard 101)
            0x81, 0x00,                    //   Input (Data,Ary,Abs)
            0xC0,                          // End Collection

            // ---- Touch Screen Digitizer: Report ID 2 (Stylus + Physical) ----
            0x05, 0x0D,                    // Usage Page (Digitizer)
            0x09, 0x04,                    // Usage (Touch Screen)
            0xA1, 0x01,                    // Collection (Application)
            0x85, 0x02,                    //   Report ID (2)
            0x09, 0x20,                    //   Usage (Stylus)
            0xA1, 0x00,                    //   Collection (Physical)
            0x09, 0x42,                    //     Usage (Tip Switch)
            0x09, 0x32,                    //     Usage (In Range)
            0x15, 0x00,                    //     Logical Minimum (0)
            0x25, 0x01,                    //     Logical Maximum (1)
            0x75, 0x01,                    //     Report Size (1)
            0x95, 0x02,                    //     Report Count (2)
            0x81, 0x02,                    //     Input (Data,Var,Abs)
            0x75, 0x06,                    //     Report Size (6)
            0x95, 0x01,                    //     Report Count (1)
            0x81, 0x01,                    //     Input (Cnst,Ary,Abs)
            0x05, 0x01,                    //     Usage Page (Generic Desktop)
            0x09, 0x30,                    //     Usage (X)
            0x09, 0x31,                    //     Usage (Y)
            0x15, 0x00,                    //     Logical Minimum (0)
            0x26, 0xFF, 0x7F,              //     Logical Maximum (32767)
            0x75, 0x10,                    //     Report Size (16)
            0x95, 0x02,                    //     Report Count (2)
            0x81, 0x02,                    //     Input (Data,Var,Abs)
            0xC0,                          //   End Collection (Physical)
            0xC0,                          // End Collection (Application)

            // ---- Mouse: Report ID 3 (boot mouse + wheel) ----
            0x05, 0x01,                    // Usage Page (Generic Desktop)
            0x09, 0x02,                    // Usage (Mouse)
            0xA1, 0x01,                    // Collection (Application)
            0x85, 0x03,                    //   Report ID (3)
            0x09, 0x01,                    //   Usage (Pointer)
            0xA1, 0x00,                    //   Collection (Physical)
            0x05, 0x09,                    //     Usage Page (Button)
            0x19, 0x01,                    //     Usage Minimum (Button 1)
            0x29, 0x03,                    //     Usage Maximum (Button 3)
            0x15, 0x00,                    //     Logical Minimum (0)
            0x25, 0x01,                    //     Logical Maximum (1)
            0x95, 0x03,                    //     Report Count (3)
            0x75, 0x01,                    //     Report Size (1)
            0x81, 0x02,                    //     Input (Data,Var,Abs)
            0x95, 0x01,                    //     Report Count (1)
            0x75, 0x05,                    //     Report Size (5)
            0x81, 0x01,                    //     Input (Cnst,Ary,Abs)
            0x05, 0x01,                    //     Usage Page (Generic Desktop)
            0x09, 0x30,                    //     Usage (X)
            0x09, 0x31,                    //     Usage (Y)
            0x09, 0x38,                    //     Usage (Wheel)
            0x15, 0x81,                    //     Logical Minimum (-127)
            0x25, 0x7F,                    //     Logical Maximum (127)
            0x75, 0x08,                    //     Report Size (8)
            0x95, 0x03,                    //     Report Count (3)
            0x81, 0x06,                    //     Input (Data,Var,Rel)
            0xC0,                          //   End Collection (Physical)
            0xC0,                          // End Collection (Application)
        };

        // PnP ID: vendor source 0x0002 (USB-IF), vendor 0x1D6B, product 0x0003.
        public static readonly byte[] PnpId = { 0x02, 0x6B, 0x1D, 0x03, 0x00, 0x00, 0x01 };

        /// <summary>
        /// 6-byte touch report: [0x02, tip|inrange, X_lo, X_hi, Y_lo, Y_hi].
        /// bit0 = Tip Switch (finger down), bit1 = In Range (always 1 while contacting).
        /// Down => 0x03, Up => 0x02.
        /// </summary>
        public static byte[] TouchReport(bool tip, int x, int y)
        {
            if (x < 0) x = 0; if (x > 32767) x = 32767;
            if (y < 0) y = 0; if (y > 32767) y = 32767;
            byte state = tip ? (byte)0x03 : (byte)0x02; // in-range bit set both cases
            return new byte[]
            {
                REPORT_ID_TOUCH,
                state,
                (byte)(x & 0xFF),
                (byte)((x >> 8) & 0xFF),
                (byte)(y & 0xFF),
                (byte)((y >> 8) & 0xFF)
            };
        }

        /// <summary>
        /// 5-byte mouse report: [0x03, buttons, dx, dy, wheel].
        /// dx/dy/wheel are signed int8; pass any int and it is truncated.
        /// </summary>
        public static byte[] MouseReport(byte buttons, int dx, int dy, int wheel)
        {
            return new byte[]
            {
                REPORT_ID_MOUSE,
                buttons,
                (byte)(dx & 0xFF),
                (byte)(dy & 0xFF),
                (byte)(wheel & 0xFF)
            };
        }

        public static byte ToUsage(uint vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return (byte)(vk - 0x41 + 0x04);
            if (vk >= 0x30 && vk <= 0x39) return vk == 0x30 ? (byte)0x27 : (byte)(vk - 0x31 + 0x1E);

            switch (vk)
            {
                case 0x0D: return 0x28; // Enter
                case 0x1B: return 0x29; // Esc
                case 0x08: return 0x2A; // Backspace
                case 0x09: return 0x2B; // Tab
                case 0x20: return 0x2C; // Space
                case 0xBD: return 0x2D; // -
                case 0xBB: return 0x2E; // =
                case 0xDB: return 0x2F; // [
                case 0xDD: return 0x30; // ]
                case 0xDC: return 0x31; // backslash
                case 0xBA: return 0x33; // ;
                case 0xDE: return 0x34; // '
                case 0xC0: return 0x35; // `
                case 0xBC: return 0x36; // ,
                case 0xBE: return 0x37; // .
                case 0xBF: return 0x38; // /
                case 0x14: return 0x39; // Caps Lock
                case 0x91: return 0x47; // Scroll Lock
                case 0x13: return 0x48; // Pause
                case 0x2D: return 0x49; // Insert
                case 0x24: return 0x4A; // Home
                case 0x21: return 0x4B; // Page Up
                case 0x2E: return 0x4C; // Delete
                case 0x23: return 0x4D; // End
                case 0x22: return 0x4E; // Page Down
                case 0x27: return 0x4F; // Right
                case 0x25: return 0x50; // Left
                case 0x28: return 0x51; // Down
                case 0x26: return 0x52; // Up
                case 0x90: return 0x53; // Num Lock
                case 0x6F: return 0x54; // Num /
                case 0x6A: return 0x55; // Num *
                case 0x6D: return 0x56; // Num -
                case 0x6B: return 0x57; // Num +
                case 0x6E: return 0x58; // Num .
                default:
                    if (vk >= 0x70 && vk <= 0x7B) return (byte)(vk - 0x70 + 0x3A); // F1-F12
                    if (vk >= 0x60 && vk <= 0x69) return (byte)(vk - 0x60 + 0x62); // Num 0-9
                    return 0;
            }
        }

        public static byte ToModifier(uint vk, uint scanCode, bool extended)
        {
            switch (vk)
            {
                case 0x10: return scanCode == 0x36 ? (byte)0x20 : (byte)0x02; // Shift
                case 0x11: return extended ? (byte)0x10 : (byte)0x01;         // Ctrl
                case 0x12: return extended ? (byte)0x40 : (byte)0x04;         // Alt
                case 0x5B: return 0x08; // LWin
                case 0x5C: return 0x80; // RWin
                default: return 0;
            }
        }
    }
}
