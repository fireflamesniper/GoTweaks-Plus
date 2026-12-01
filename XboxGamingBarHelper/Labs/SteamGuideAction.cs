using NLog;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace XboxGamingBarHelper.Labs
{
    /// <summary>
    /// "Steam Guide" Legion button action: opens Steam's own overlay — what the Steam button
    /// does in a Steam game (Big Picture's overlay when the game was started from Big Picture)
    /// — without Xbox Game Bar or any other overlay reacting, unlike the Xbox "Guide" action.
    ///
    /// Steam exposes no external command for its Steam-button menu (there is no steam:// URL
    /// for it), so this sends Steam's in-game overlay shortcut (Shift+Tab, Steam's default),
    /// which only Steam's overlay hook answers. Guards, so it never does anything elsewhere:
    ///   - Steam is not running            -> nothing.
    ///   - the foreground app does not have Steam's overlay loaded (GameOverlayRenderer)
    ///                                     -> nothing (would otherwise type Shift+Tab into it).
    /// If the foreground process' module list can't be read (anti-cheat-protected games),
    /// the shortcut is sent anyway, since those are typically Steam games with the overlay.
    /// </summary>
    internal static class SteamGuideAction
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        // Steam's default "Shortcut key(s)" under Settings > In Game.
        private const string SteamOverlayShortcut = "Shift+Tab";

        public static void Trigger()
        {
            try
            {
                if (!IsSteamRunning())
                {
                    Logger.Info("Steam Guide: Steam is not running — ignoring");
                    return;
                }

                string reason;
                if (!ForegroundHasSteamOverlay(out reason))
                {
                    Logger.Info($"Steam Guide: foreground app has no Steam overlay ({reason}) — ignoring");
                    return;
                }

                Logger.Info($"Steam Guide: sending Steam overlay shortcut {SteamOverlayShortcut} ({reason})");
                Windows.User32.SendKeyboardShortcut(SteamOverlayShortcut);
            }
            catch (Exception ex)
            {
                Logger.Warn($"Steam Guide failed: {ex.Message}");
            }
        }

        private static bool IsSteamRunning()
        {
            var processes = Process.GetProcessesByName("steam");
            bool running = processes.Length > 0;
            foreach (var p in processes) p.Dispose();
            return running;
        }

        private static bool ForegroundHasSteamOverlay(out string reason)
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
            {
                reason = "no foreground window";
                return false;
            }
            GetWindowThreadProcessId(hwnd, out uint pid);

            using (var process = Process.GetProcessById((int)pid))
            {
                string name = process.ProcessName;
                try
                {
                    foreach (ProcessModule module in process.Modules)
                    {
                        string file = module.ModuleName;
                        if (string.Equals(file, "GameOverlayRenderer64.dll", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(file, "GameOverlayRenderer.dll", StringComparison.OrdinalIgnoreCase))
                        {
                            reason = $"{name} has the Steam overlay";
                            return true;
                        }
                    }
                    reason = name;
                    return false;
                }
                catch (Exception ex)
                {
                    // Access denied / protected process (anti-cheat): assume a Steam game.
                    reason = $"{name}, modules unreadable ({ex.GetType().Name}) — assuming Steam game";
                    return true;
                }
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    }
}
