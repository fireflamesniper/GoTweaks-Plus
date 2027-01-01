using System;
using System.Runtime.InteropServices;
using System.Threading;
using NLog;

namespace XboxGamingBarHelper.Labs
{
    /// <summary>
    /// "Shift + Tab" remap action: sends the keyboard Shift+Tab chord that opens the Steam
    /// in-game overlay. Unlike the generic keyboard-shortcut path (which injects all key events
    /// in one burst), this holds each key for a few frames and includes hardware scan codes,
    /// because games reading raw input / polling key state (and the overlay hooked into them)
    /// can miss a zero-duration tap or a VK-only event.
    /// </summary>
    internal static class ShiftTabAction
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static int busy;

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_SCANCODE = 0x0008;
        private const ushort VK_LSHIFT = 0xA0;
        private const ushort VK_TAB = 0x09;
        private const ushort SC_LSHIFT = 0x2A;
        private const ushort SC_TAB = 0x0F;

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        /// <summary>Fire Shift+Tab once on a background thread (the HID read loop must not block).</summary>
        public static void Fire(string source)
        {
            if (Interlocked.Exchange(ref busy, 1) == 1)
            {
                Logger.Debug($"ShiftTabAction: already sending, ignoring ({source})");
                return;
            }

            var t = new Thread(() =>
            {
                try
                {
                    string reason;
                    bool steamFront = SteamForeground.IsSteamOrSteamGameInFront(out reason);
                    Logger.Info($"ShiftTabAction: sending Shift+Tab ({source}); steamFront={steamFront} ({reason})");

                    bool ok = Key(VK_LSHIFT, SC_LSHIFT, false);
                    Thread.Sleep(30);
                    ok &= Key(VK_TAB, SC_TAB, false);
                    Thread.Sleep(60);
                    ok &= Key(VK_TAB, SC_TAB, true);
                    Thread.Sleep(30);
                    ok &= Key(VK_LSHIFT, SC_LSHIFT, true);

                    if (!ok)
                        Logger.Warn("ShiftTabAction: one or more SendInput calls failed (target may be running at a higher integrity level)");
                }
                catch (Exception ex)
                {
                    Logger.Error($"ShiftTabAction: {ex.Message}");
                    // Never leave Shift stuck down.
                    try { Key(VK_LSHIFT, SC_LSHIFT, true); } catch { }
                }
                finally
                {
                    Interlocked.Exchange(ref busy, 0);
                }
            })
            { IsBackground = true, Name = "ShiftTabAction" };
            t.Start();
        }

        private static bool Key(ushort vk, ushort scan, bool up)
        {
            var inputs = new INPUT[1];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].u.ki.wVk = vk;
            inputs[0].u.ki.wScan = scan;
            // Scan-code flag so raw-input readers see a real key; wVk still fills the VK for
            // message-based readers (Windows derives VK from scan when SCANCODE is set).
            inputs[0].u.ki.dwFlags = KEYEVENTF_SCANCODE | (up ? KEYEVENTF_KEYUP : 0);
            uint sent = SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
            if (sent != 1)
                Logger.Warn($"ShiftTabAction: SendInput VK=0x{vk:X2} up={up} failed, err={Marshal.GetLastWin32Error()}");
            return sent == 1;
        }
    }
}
