using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AdeptiScanner_GI
{
    class GameVisibilityHandler
    {
        static IntPtr game = IntPtr.Zero;
        public static bool enabled = true;
        public static bool captureGameProcess()
        {
            game = IntPtr.Zero;
            if (!enabled)
            {
                return false;
            }
            if (!ScannerForm.IsAdministrator())
                return false;
            Process[] ans = Process.GetProcessesByName("GenshinImpact");
            foreach(Process proc in ans)
            {
                // The window caption follows the game's display language.
                // The executable identity and a real top-level window suffice.
                if (proc.MainWindowHandle != IntPtr.Zero)
                {
                    game = proc.MainWindowHandle;
                    break;
                }
            }
            return game != IntPtr.Zero;
        }

        public static void bringGameToFront()
        {
            if (game == IntPtr.Zero || !enabled)
            {
                return;
            }
            ShowWindow(game, 9); //9 = SW_RESTORE
            SetForegroundWindow(game);
            System.Threading.Thread.Sleep(100);
        }

        public static bool getGameLocation(out System.Drawing.Rectangle gameLocation)
        {
            gameLocation = System.Drawing.Rectangle.Empty;
            if (game == IntPtr.Zero || !enabled)
            {
                return false;
            }

            RECT rct;

            bool ans = GetWindowRect(game, out rct);
            if (ans)
            {
                gameLocation = new System.Drawing.Rectangle(rct.Left, rct.Top, rct.Right - rct.Left, rct.Bottom - rct.Top);
            }
            return ans;
        }

        public static bool? IsGameFocused()
        {
            if (game == IntPtr.Zero ||!enabled)
            {
                return null;
            }

            IntPtr foreground = GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground == game)
            {
                return true;
            }
            return false;
        }

        public static void bringScannerToFront()
        {
            if (ScannerForm.INSTANCE.InvokeRequired)
            {
                ScannerForm.INSTANCE.Invoke(new Action(bringScannerToFront));
                return;
            }
            SetForegroundWindow(ScannerForm.INSTANCE.Handle);
        }

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;        // x position of upper-left corner
            public int Top;         // y position of upper-left corner
            public int Right;       // x position of lower-right corner
            public int Bottom;      // y position of lower-right corner
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    }
}
