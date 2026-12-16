using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace ChatStickies
{
    public static class Win32Helper
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const uint GA_ROOT = 2;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        private const int LOGPIXELSX = 88;
        private const int LOGPIXELSY = 90;

        public static void GetSystemDpiScale(out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            try
            {
                IntPtr hdc = GetDC(IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    int dpiX = GetDeviceCaps(hdc, LOGPIXELSX);
                    int dpiY = GetDeviceCaps(hdc, LOGPIXELSY);
                    ReleaseDC(IntPtr.Zero, hdc);
                    if (dpiX > 0) scaleX = dpiX / 96.0;
                    if (dpiY > 0) scaleY = dpiY / 96.0;
                }
            }
            catch
            {
                scaleX = 1.0;
                scaleY = 1.0;
            }
        }

        public static void MakeWindowClickThrough(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;
            int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
            SetWindowLong(hWnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }

        public static void MakeToolWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;
            int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
            SetWindowLong(hWnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
        }

        public static bool IsValidWindow(IntPtr hWnd)
        {
            return hWnd != IntPtr.Zero && IsWindow(hWnd);
        }

        public static bool IsMinimized(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            return IsIconic(hWnd);
        }

        public static bool IsVisible(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            return IsWindowVisible(hWnd);
        }

        public static uint GetProcessId(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return 0;
            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            return pid;
        }

        public static string GetTitle(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return "";
            int len = GetWindowTextLength(hWnd);
            if (len <= 0) return "";
            StringBuilder sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static string GetProcessName(IntPtr hWnd)
        {
            try
            {
                uint pid = GetProcessId(hWnd);
                if (pid == 0) return "";
                Process proc = Process.GetProcessById((int)pid);
                return proc.ProcessName;
            }
            catch
            {
                return "";
            }
        }

        public static bool TryGetWindowBoundsDip(IntPtr hWnd, double scaleX, double scaleY, out Rect bounds)
        {
            bounds = Rect.Empty;
            if (!IsValidWindow(hWnd)) return false;

            RECT rect;
            int hr = DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf(typeof(RECT)));
            if (hr != 0)
            {
                if (!GetWindowRect(hWnd, out rect))
                {
                    return false;
                }
            }

            if (scaleX <= 0) scaleX = 1.0;
            if (scaleY <= 0) scaleY = 1.0;

            double left = rect.Left / scaleX;
            double top = rect.Top / scaleY;
            double width = (rect.Right - rect.Left) / scaleX;
            double height = (rect.Bottom - rect.Top) / scaleY;
            if (width <= 0 || height <= 0) return false;

            bounds = new Rect(left, top, width, height);
            return true;
        }

        public static List<WindowTargetInfo> GetVisibleWindows()
        {
            List<WindowTargetInfo> results = new List<WindowTargetInfo>();
            uint selfPid = (uint)Process.GetCurrentProcess().Id;

            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hWnd)) return true;

                uint pid = GetProcessId(hWnd);
                if (pid == selfPid || pid == 0) return true;

                string title = GetTitle(hWnd);
                if (string.IsNullOrWhiteSpace(title)) return true;

                StringBuilder cls = new StringBuilder(128);
                GetClassName(hWnd, cls, cls.Capacity);
                string className = cls.ToString();
                if (className == "Progman" || className == "WorkerW" || className == "Shell_TrayWnd"
                    || className == "Windows.UI.Core.CoreWindow")
                {
                    return true;
                }

                string procName = GetProcessName(hWnd);
                if (string.IsNullOrEmpty(procName)) return true;
                if (string.Equals(procName, "TextInputHost", StringComparison.OrdinalIgnoreCase)) return true;

                WindowTargetInfo info = new WindowTargetInfo();
                info.Handle = hWnd;
                info.ProcessName = procName;
                info.Title = title;
                results.Add(info);
                return true;
            }, IntPtr.Zero);

            // Put Antigravity and common chat browsers near the top
            results.Sort(delegate(WindowTargetInfo a, WindowTargetInfo b)
            {
                int pa = GetPriority(a.ProcessName);
                int pb = GetPriority(b.ProcessName);
                if (pa != pb) return pa.CompareTo(pb);
                return string.Compare(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase);
            });

            return results;
        }

        private static int GetPriority(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return 99;
            string p = procName.ToLowerInvariant();
            if (p.Contains("antigravity")) return 0;
            if (p.Contains("cursor") || p.Contains("code") || p.Contains("windsurf")) return 1;
            if (p.Contains("chrome") || p.Contains("msedge") || p.Contains("firefox") || p.Contains("arc")) return 2;
            return 10;
        }

        public static WindowTargetInfo FindBestWindow(string processName, string titleHint)
        {
            List<WindowTargetInfo> list = GetVisibleWindows();
            if (!string.IsNullOrEmpty(processName))
            {
                // Exact process + title match
                if (!string.IsNullOrEmpty(titleHint))
                {
                    foreach (WindowTargetInfo w in list)
                    {
                        if (string.Equals(w.ProcessName, processName, StringComparison.OrdinalIgnoreCase)
                            && w.Title != null && w.Title.IndexOf(titleHint, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return w;
                        }
                    }
                }
                // Process match
                foreach (WindowTargetInfo w in list)
                {
                    if (string.Equals(w.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
                    {
                        return w;
                    }
                }
            }

            // Fallback: look for Antigravity automatically
            foreach (WindowTargetInfo w in list)
            {
                if (w.ProcessName.IndexOf("Antigravity", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return w;
                }
            }

            return list.Count > 0 ? list[0] : null;
        }

        public static WindowTargetInfo GetWindowUnderCursor()
        {
            POINT pt;
            if (!GetCursorPos(out pt)) return null;
            IntPtr hWnd = WindowFromPoint(pt);
            if (hWnd == IntPtr.Zero) return null;
            IntPtr root = GetAncestor(hWnd, GA_ROOT);
            if (root != IntPtr.Zero) hWnd = root;

            uint selfPid = (uint)Process.GetCurrentProcess().Id;
            if (GetProcessId(hWnd) == selfPid) return null;

            string title = GetTitle(hWnd);
            string proc = GetProcessName(hWnd);
            if (string.IsNullOrEmpty(proc)) return null;

            WindowTargetInfo info = new WindowTargetInfo();
            info.Handle = hWnd;
            info.ProcessName = proc;
            info.Title = string.IsNullOrEmpty(title) ? proc : title;
            return info;
        }
    }
}
