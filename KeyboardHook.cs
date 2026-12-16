using System;
using System.Runtime.InteropServices;

namespace CrossHidKb
{
    /// <summary>
    /// Global low-level keyboard hook. Reports raw key events to the owner;
    /// the owner decides whether to swallow them while controlling.
    /// </summary>
    internal sealed class KeyboardHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const uint LLKHF_EXTENDED = 0x01;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        public delegate bool KeyEventHandler(uint vk, uint scan, bool extended, bool keyDown);
        public event KeyEventHandler OnKey;

        private LowLevelKeyboardProc _proc;
        private IntPtr _hook = IntPtr.Zero;

        public bool Install()
        {
            _proc = HookCallback;
            IntPtr module = GetModuleHandle(null);
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, module, 0);
            return _hook != IntPtr.Zero;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && OnKey != null)
            {
                var kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                IntPtr wp = wParam;
                bool keyDown = wp == (IntPtr)WM_KEYDOWN || wp == (IntPtr)WM_SYSKEYDOWN;
                bool keyUp = wp == (IntPtr)WM_KEYUP || wp == (IntPtr)WM_SYSKEYUP;
                if (keyDown || keyUp)
                {
                    bool extended = (kb.flags & LLKHF_EXTENDED) != 0;
                    bool swallow = OnKey(kb.vkCode, kb.scanCode, extended, keyDown);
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
