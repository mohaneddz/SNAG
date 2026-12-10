using System;
using System.Runtime.InteropServices;

namespace SmartClipboard
{
    /// <summary>
    /// Low-level keyboard hook (WH_KEYBOARD_LL) that cleanly intercepts Win+V before explorer.exe
    /// so Smart Clipboard can replace Windows' built-in Win+V clipboard without admin rights or restarting Explorer.
    /// Unhooking restores Windows' built-in Win+V instantaneously.
    /// </summary>
    internal sealed class WinVHook : IDisposable
    {
        const int VK_V = 0x56;
        const int VK_LWIN = 0x5B;
        const int VK_RWIN = 0x5C;
        const int VK_SHIFT = 0x10;
        const int VK_CONTROL = 0x11;
        const int VK_MENU = 0x12; // Alt
        const byte VK_DUMMY = 0xE8; // unassigned VK used to cancel Start Menu activation on Win release

        readonly Native.LowLevelKeyboardProc proc;
        IntPtr hook = IntPtr.Zero;
        IntPtr targetHwnd = IntPtr.Zero;
        int triggerMsg;
        bool vSwallowed;

        public bool IsActive { get { return hook != IntPtr.Zero; } }

        public WinVHook()
        {
            proc = HookCallback;
        }

        public bool Install(IntPtr hwnd, int message)
        {
            targetHwnd = hwnd;
            triggerMsg = message;
            if (hook != IntPtr.Zero) return true;
            IntPtr hMod = Native.GetModuleHandle(null);
            hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, hMod, 0);
            vSwallowed = false;
            return hook != IntPtr.Zero;
        }

        public void Uninstall()
        {
            if (hook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }
            vSwallowed = false;
        }

        IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int vk = Marshal.ReadInt32(lParam);
                if (vk == VK_V)
                {
                    int msg = wParam.ToInt32();
                    if (msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN)
                    {
                        bool winDown = ((Native.GetAsyncKeyState(VK_LWIN) & 0x8000) != 0) ||
                                       ((Native.GetAsyncKeyState(VK_RWIN) & 0x8000) != 0);
                        bool otherMods = ((Native.GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0) ||
                                         ((Native.GetAsyncKeyState(VK_MENU) & 0x8000) != 0) ||
                                         ((Native.GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0);
                        if (winDown && !otherMods)
                        {
                            if (!vSwallowed)
                            {
                                vSwallowed = true;
                                // Tell Windows a Win+key combo occurred so releasing Win won't open Start Menu
                                Native.keybd_event(VK_DUMMY, 0, 0, UIntPtr.Zero);
                                Native.keybd_event(VK_DUMMY, 0, 2 /* KEYEVENTF_KEYUP */, UIntPtr.Zero);
                                if (targetHwnd != IntPtr.Zero)
                                    Native.PostMessage(targetHwnd, triggerMsg, IntPtr.Zero, IntPtr.Zero);
                            }
                            return (IntPtr)1;
                        }
                    }
                    else if (msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP)
                    {
                        if (vSwallowed)
                        {
                            vSwallowed = false;
                            return (IntPtr)1;
                        }
                    }
                }
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            Uninstall();
        }
    }
}
