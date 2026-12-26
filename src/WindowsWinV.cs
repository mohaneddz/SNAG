using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Win32;

namespace SmartClipboard
{
    /// <summary>
    /// Turns Explorer's own Win+V off and back on through its DisabledHotkeys value (a string of letters).
    /// Explorer reads the value only when it starts. After that Win+V belongs to nobody, so SNAG can register it as a
    /// normal hotkey, which works even where the keyboard hook is blind (while an administrator window has focus).
    /// </summary>
    internal static class WindowsWinV
    {
        const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string ValueName = "DisabledHotkeys";

        /// <summary>True while SNAG holds Win+V itself, which Windows only allows once Explorer has let go of it.</summary>
        public static bool Owned;

        /// <summary>True when Explorer still has to restart before the last switch fully applies.</summary>
        public static bool RestartPending;

        public static void SetDisabled(bool disabled)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(ExplorerKey))
                {
                    string before = k.GetValue(ValueName) as string ?? "", after = WithV(before, disabled);
                    if (after == before) return;
                    if (after.Length == 0) k.DeleteValue(ValueName, false);
                    else k.SetValue(ValueName, after, RegistryValueKind.String);
                }
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        /// <summary>Adds or removes V and keeps any other letters the user has disabled.</summary>
        internal static string WithV(string letters, bool present)
        {
            string others = letters.Replace("V", "").Replace("v", "");
            if (!present) return others;
            return others.Length == letters.Length ? letters + "V" : letters;
        }

        /// <summary>Restarts the desktop shell. Windows brings it back by itself; it is only started here if that doesn't happen.</summary>
        public static void RestartExplorer()
        {
            uint pid;
            Native.GetWindowThreadProcessId(Native.GetShellWindow(), out pid);
            if (pid == 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    using (Process shell = Process.GetProcessById((int)pid)) { shell.Kill(); shell.WaitForExit(5000); }
                    for (int i = 0; i < 25; i++)
                    {
                        Thread.Sleep(200);
                        if (Native.GetShellWindow() != IntPtr.Zero) return;
                    }
                    Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
                }
                catch (Exception ex) { Program.Log(ex); }
            });
        }
    }
}
