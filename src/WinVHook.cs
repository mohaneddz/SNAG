using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SmartClipboard
{
    /// <summary>
    /// Low-level keyboard hook (WH_KEYBOARD_LL) that intercepts Win+V before explorer.exe so SNAG fully
    /// replaces Windows' built-in Win+V clipboard. Unhooking restores the built-in one instantly.
    ///
    /// Reliability notes: Windows silently removes a low-level hook whose callback is too slow, so the hook
    /// lives on its own thread with a dedicated message pump (a busy UI thread can never stall it), Win key
    /// state is tracked from the hook's own events and checked against the live state, and a watchdog reinstalls
    /// the hook periodically in case Windows dropped it anyway.
    ///
    /// The hook sees nothing while an administrator window has focus; WindowsWinV covers that case.
    /// </summary>
    internal sealed class WinVHook : IDisposable
    {
        const int VK_V = 0x56;
        const int VK_LWIN = 0x5B;
        const int VK_RWIN = 0x5C;
        const int VK_SHIFT = 0x10, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1;
        const int VK_CONTROL = 0x11, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
        const int VK_MENU = 0x12, VK_LMENU = 0xA4, VK_RMENU = 0xA5;
        const byte VK_DUMMY = 0xE8; // unassigned VK used to cancel Start Menu activation on Win release
        const uint LLKHF_INJECTED = 0x10;
        const uint MsgRehook = Native.WM_APP + 1;
        const int WatchdogMs = 3000;

        readonly Native.LowLevelKeyboardProc proc;
        readonly object gate = new object();
        Thread thread;
        uint threadId;
        IntPtr hook = IntPtr.Zero;
        Timer watchdog;
        IntPtr targetHwnd = IntPtr.Zero;
        int triggerMsg;
        bool vSwallowed;
        bool lWin, rWin, ctrl, alt, shift;

        public bool IsActive { get { return thread != null && hook != IntPtr.Zero; } }

        public WinVHook()
        {
            proc = HookCallback;
        }

        public bool Install(IntPtr hwnd, int message)
        {
            lock (gate)
            {
                targetHwnd = hwnd;
                triggerMsg = message;
                if (thread != null) return hook != IntPtr.Zero;

                var ready = new ManualResetEvent(false);
                thread = new Thread(() => Pump(ready)) { IsBackground = true, Name = "SnagWinVHook" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                ready.WaitOne(2000);
                watchdog = new Timer(delegate { Rehook(); }, null, WatchdogMs, WatchdogMs);
                return hook != IntPtr.Zero;
            }
        }

        public void Uninstall()
        {
            Thread t;
            uint id;
            lock (gate)
            {
                if (watchdog != null) { watchdog.Dispose(); watchdog = null; }
                t = thread;
                id = threadId;
                thread = null;
            }
            if (t == null) return;
            Native.PostThreadMessage(id, Native.WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
            t.Join(1000);
        }

        void Rehook()
        {
            uint id;
            lock (gate) { id = threadId; if (thread == null) return; }
            Native.PostThreadMessage(id, MsgRehook, UIntPtr.Zero, IntPtr.Zero);
        }

        void Pump(ManualResetEvent ready)
        {
            threadId = Native.GetCurrentThreadId();
            Hook();
            ready.Set();
            Native.MSG msg;
            while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == MsgRehook) { Unhook(); Hook(); continue; }
                Native.TranslateMessage(ref msg);
                Native.DispatchMessage(ref msg);
            }
            Unhook();
        }

        void Hook()
        {
            if (hook != IntPtr.Zero) return;
            // Read what is held right now: starting from "nothing" would let Win+V through if Win went down before a rehook.
            lWin = IsDown(VK_LWIN);
            rWin = IsDown(VK_RWIN);
            ctrl = IsDown(VK_CONTROL);
            alt = IsDown(VK_MENU);
            shift = IsDown(VK_SHIFT);
            hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, Native.GetModuleHandle(null), 0);
        }

        static bool IsDown(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        void Unhook()
        {
            if (hook == IntPtr.Zero) return;
            Native.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }

        IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                uint vk = (uint)Marshal.ReadInt32(lParam);
                uint flags = (uint)Marshal.ReadInt32(lParam, 8);
                int msg = wParam.ToInt32();
                bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;

                if ((flags & LLKHF_INJECTED) == 0 || vk == VK_V)
                {
                    switch (vk)
                    {
                        case VK_LWIN: lWin = down; break;
                        case VK_RWIN: rWin = down; break;
                        case VK_CONTROL: case VK_LCONTROL: case VK_RCONTROL: ctrl = down; break;
                        case VK_MENU: case VK_LMENU: case VK_RMENU: alt = down; break;
                        case VK_SHIFT: case VK_LSHIFT: case VK_RSHIFT: shift = down; break;
                    }
                }

                if (vk == VK_V && (flags & LLKHF_INJECTED) == 0)
                {
                    if (down)
                    {
                        // Key-ups that happen on the lock screen or a UAC prompt never arrive here, so a modifier only blocks if it is really held.
                        bool winDown = lWin || rWin || IsDown(VK_LWIN) || IsDown(VK_RWIN);
                        bool blocked = (ctrl && IsDown(VK_CONTROL)) || (alt && IsDown(VK_MENU)) || (shift && IsDown(VK_SHIFT));
                        if (winDown && !blocked)
                        {
                            if (!vSwallowed)
                            {
                                vSwallowed = true;
                                // Tell Windows a Win+key combo occurred so releasing Win won't open Start Menu
                                Native.keybd_event(VK_DUMMY, 0, 0, UIntPtr.Zero);
                                Native.keybd_event(VK_DUMMY, 0, 2 /* KEYEVENTF_KEYUP */, UIntPtr.Zero);
                                IntPtr target = targetHwnd;
                                if (target != IntPtr.Zero)
                                    Native.PostMessage(target, triggerMsg, IntPtr.Zero, IntPtr.Zero);
                            }
                            return (IntPtr)1;
                        }
                    }
                    else if (up && vSwallowed)
                    {
                        vSwallowed = false;
                        return (IntPtr)1;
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
