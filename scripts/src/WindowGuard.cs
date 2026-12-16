using System;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;

public static partial class AgyPilotNative {
    public static bool MaximizeWindow(string windowQuery) {
        IntPtr hwnd = FindVisibleWindowByTitle(windowQuery);
        if (hwnd == IntPtr.Zero) return false;
        ShowWindow(hwnd, 3);
        SetForegroundWindow(hwnd);
        return true;
    }

    public static bool WaitWindow(string windowQuery, bool waitGone, int timeoutMs) {
        if (timeoutMs < 0) timeoutMs = 5000;
        var sw = Stopwatch.StartNew();
        while (true) {
            bool exists = FindVisibleWindowByTitle(windowQuery) != IntPtr.Zero;
            if (waitGone ? !exists : exists) return true;
            if (sw.ElapsedMilliseconds >= timeoutMs) return false;
            System.Threading.Thread.Sleep(60);
        }
    }

    private static string GetWindowTitleText(IntPtr hWnd) {
        if (hWnd == IntPtr.Zero) return "";
        var sb = new StringBuilder(256);
        GetWindowText(hWnd, sb, 256);
        return sb.ToString();
    }

    private static IntPtr FindVisibleWindowByTitle(string query) {
        if (string.IsNullOrWhiteSpace(query)) return IntPtr.Zero;
        IntPtr found = IntPtr.Zero;
        string q = query.ToLowerInvariant();
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h)) return true;
            string title = GetWindowTitleText(h);
            if (!string.IsNullOrWhiteSpace(title) && title.ToLowerInvariant().Contains(q)) {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static IntPtr ResolveActiveWindow(string windowQuery) {
        IntPtr hwnd = FindVisibleWindowByTitle(windowQuery);
        if (hwnd == IntPtr.Zero) return IntPtr.Zero;
        IntPtr popup = GetLastActivePopup(hwnd);
        if (popup != IntPtr.Zero && popup != hwnd && IsWindowVisible(popup)) {
            SetForegroundWindow(popup);
            return popup;
        }
        IntPtr fg = GetForegroundWindow();
        if (fg != IntPtr.Zero && fg != hwnd && IsWindowVisible(fg)) {
            uint pidTarget, pidFg;
            GetWindowThreadProcessId(hwnd, out pidTarget);
            GetWindowThreadProcessId(fg, out pidFg);
            if (pidTarget != 0 && pidTarget == pidFg) {
                return fg;
            }
        }
        ShowWindow(hwnd, 9);
        SetForegroundWindow(hwnd);
        return hwnd;
    }

    public static string VerifyTargetContext(string expectedTitle, bool allowModal) {
        IntPtr hwnd = FindVisibleWindowByTitle(expectedTitle);
        if (hwnd == IntPtr.Zero) return "WINDOW_NOT_FOUND";

        IntPtr fg = GetForegroundWindow();
        string fgTitle = GetWindowTitleText(fg);
        uint pidTarget = 0, pidFg = 0;
        GetWindowThreadProcessId(hwnd, out pidTarget);
        if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out pidFg);

        IntPtr popup = GetLastActivePopup(hwnd);
        bool hasPopup = (popup != IntPtr.Zero && popup != hwnd && IsWindowVisible(popup));
        bool samePidOtherFg = (fg != IntPtr.Zero && fg != hwnd && pidTarget != 0 && pidFg == pidTarget && IsWindowVisible(fg));
        bool disabled = !IsWindowEnabled(hwnd);

        if (disabled || hasPopup || samePidOtherFg) {
            if (!allowModal) {
                string modalTitle = samePidOtherFg ? fgTitle : (hasPopup ? GetWindowTitleText(popup) : GetWindowTitleText(hwnd));
                return "MODAL_OPEN:" + modalTitle;
            }
            return "OK";
        }

        if (fg != hwnd) {
            return "FOREGROUND_MISMATCH:" + fgTitle;
        }
        return "OK";
    }

    public static string GetModalState(string windowQuery) {
        return VerifyTargetContext(windowQuery, false);
    }

    public static IntPtr FocusByTitle(string query) {
        IntPtr found = IntPtr.Zero;
        string q = query.ToLowerInvariant();
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h)) return true;
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, 256);
            string title = sb.ToString();
            if (!string.IsNullOrWhiteSpace(title) && title.ToLowerInvariant().Contains(q)) {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        if (found != IntPtr.Zero) {
            ShowWindow(found, 9);
            SetForegroundWindow(found);
        }
        return found;
    }

    public static int[] GetWindowCenter(string query) {
        int[] res = null;
        string q = query.ToLowerInvariant();
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h)) return true;
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, 256);
            string title = sb.ToString();
            if (!string.IsNullOrWhiteSpace(title) && title.ToLowerInvariant().Contains(q)) {
                RECT r;
                if (GetWindowRect(h, out r) && (r.Right - r.Left) > 50 && (r.Bottom - r.Top) > 50) {
                    res = new int[] { (r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2, r.Left, r.Top, r.Right, r.Bottom };
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return res;
    }

    public static List<string> ListVisibleWindows() {
        var list = new List<string>();
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h)) return true;
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, 256);
            string title = sb.ToString();
            if (string.IsNullOrWhiteSpace(title)) return true;
            RECT r;
            if (GetWindowRect(h, out r) && (r.Right - r.Left) > 60 && (r.Bottom - r.Top) > 40) {
                int cx = (r.Left + r.Right) / 2;
                int cy = (r.Top + r.Bottom) / 2;
                list.Add(string.Format("hwnd={0} center=({1},{2}) rect=({3},{4},{5},{6}) title='{7}'", h, cx, cy, r.Left, r.Top, r.Right, r.Bottom, title));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
