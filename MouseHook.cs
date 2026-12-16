using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CrossHidKb
{
    /// <summary>
    /// 低级鼠标钩子（WH_MOUSE_LL）。在鼠标模式且进入控制时接管物理鼠标：
    /// 相对移动、左右中键、滚轮转成 HID 鼠标报告转发到手机，并吞掉事件让 PC 光标停在屏幕中心。
    /// 未接管时全部放行，不影响正常操作 PC。
    /// </summary>
    internal sealed class MouseHook : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_MBUTTONDOWN = 0x0207;
        private const int WM_MBUTTONUP = 0x0208;
        private const int WM_MOUSEWHEEL = 0x020A;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        // 返回 true = 吞掉事件（已转发手机）；false = 放行给 PC。
        public delegate bool MouseEventHandler(int dx, int dy, int wheel, byte buttonsDown, byte buttonsUp);
        public event MouseEventHandler OnMouse;

        private LowLevelMouseProc _proc;
        private IntPtr _hook = IntPtr.Zero;
        private bool _recentering;
        private readonly int _cx, _cy;

        public MouseHook()
        {
            var vs = SystemInformation.VirtualScreen;
            _cx = vs.Left + vs.Width / 2;
            _cy = vs.Top + vs.Height / 2;
        }

        public bool Install()
        {
            _proc = HookCallback;
            IntPtr module = GetModuleHandle(null);
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, module, 0);
            return _hook != IntPtr.Zero;
        }

        /// <summary>进入接管时把光标锁到中心，作为相对位移基准。</summary>
        public void LockToCenter()
        {
            _recentering = true;
            SetCursorPos(_cx, _cy);
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && OnMouse != null)
            {
                var ms = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                int msg = wParam.ToInt32();

                if (msg == WM_MOUSEMOVE)
                {
                    // 回中操作自己产生的移动事件，跳过
                    if (_recentering) { _recentering = false; return CallNextHookEx(_hook, nCode, wParam, lParam); }
                    int dx = ms.pt.X - _cx;
                    int dy = ms.pt.Y - _cy;
                    bool swallow = OnMouse(dx, dy, 0, 0, 0);
                    if (swallow)
                    {
                        // 吞掉后把光标拉回中心，下一帧才能继续取到相对位移
                        _recentering = true;
                        SetCursorPos(_cx, _cy);
                        return new IntPtr(1);
                    }
                    return CallNextHookEx(_hook, nCode, wParam, lParam);
                }

                byte down = 0, up = 0;
                int wheel = 0;
                switch (msg)
                {
                    case WM_LBUTTONDOWN: down = 0x01; break;
                    case WM_LBUTTONUP:   up   = 0x01; break;
                    case WM_RBUTTONDOWN: down = 0x02; break;
                    case WM_RBUTTONUP:   up   = 0x02; break;
                    case WM_MBUTTONDOWN: down = 0x04; break;
                    case WM_MBUTTONUP:   up   = 0x04; break;
                    case WM_MOUSEWHEEL:
                        int delta = (short)(ms.mouseData >> 16);
                        wheel = delta > 0 ? 1 : (delta < 0 ? -1 : 0);
                        break;
                }
                if (down != 0 || up != 0 || wheel != 0)
                {
                    bool swallow = OnMouse(0, 0, wheel, down, up);
                    if (swallow) return new IntPtr(1);
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (_hook != IntPtr.Zero) { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
        }
    }
}
