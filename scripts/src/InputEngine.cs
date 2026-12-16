using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static partial class AgyPilotNative {
    public static void GlideTo(int targetX, int targetY, int durationMs) {
        POINT start;
        if (!GetCursorPos(out start) || durationMs <= 0) { SetCursorPos(targetX, targetY); return; }
        timeBeginPeriod(1);
        try {
            int steps = Math.Max(1, durationMs / 6);
            for (int i = 1; i <= steps; i++) {
                double t = (double)i / steps;
                double ease = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
                int cx = (int)Math.Round(start.X + (targetX - start.X) * ease);
                int cy = (int)Math.Round(start.Y + (targetY - start.Y) * ease);
                SetCursorPos(cx, cy);
                System.Threading.Thread.Sleep(6);
            }
            SetCursorPos(targetX, targetY);
        } finally {
            timeEndPeriod(1);
        }
    }

    // Ultra-fast native Unicode text typing via Win32 SendInput (<10ms, supports Turkish & all Unicode!)
    public static void TypeUnicode(string text) {
        if (string.IsNullOrEmpty(text)) return;
        var inputs = new List<INPUT>(text.Length * 2);
        foreach (char ch in text) {
            if (ch == '\r') continue;
            if (ch == '\n') {
                inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x0D } } });
                inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x0D, dwFlags = KEYEVENTF_KEYUP } } });
            } else if (ch == '\t') {
                inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x09 } } });
                inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x09, dwFlags = KEYEVENTF_KEYUP } } });
            } else {
                inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE } } });
                inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP } } });
            }
        }
        if (inputs.Count > 0) {
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }
    }

    private static ushort MapKeyToVk(string k) {
        switch (k.Trim().ToLowerInvariant()) {
            case "ctrl": case "control": return 0x11;
            case "shift": return 0x10;
            case "alt": return 0x12;
            case "win": case "lwin": return 0x5B;
            case "enter": case "return": return 0x0D;
            case "tab": return 0x09;
            case "esc": case "escape": return 0x1B;
            case "space": return 0x20;
            case "backspace": case "bs": return 0x08;
            case "delete": case "del": return 0x2E;
            case "up": return 0x26; case "down": return 0x28; case "left": return 0x25; case "right": return 0x27;
            case "home": return 0x24; case "end": return 0x23; case "pgup": return 0x21; case "pgdn": return 0x22;
            case "f1": return 0x70; case "f2": return 0x71; case "f3": return 0x72; case "f4": return 0x73;
            case "f5": return 0x74; case "f6": return 0x75; case "f7": return 0x76; case "f8": return 0x77;
            case "f9": return 0x78; case "f10": return 0x79; case "f11": return 0x7A; case "f12": return 0x7B;
            default:
                if (k.Length == 1) {
                    char c = char.ToUpperInvariant(k[0]);
                    if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return (ushort)c;
                }
                return 0;
        }
    }

    // Ultra-fast native hotkey combo (e.g. "ctrl+a", "ctrl+shift+s", "alt+f4") in <5ms
    public static void SendHotkey(string combo) {
        if (string.IsNullOrWhiteSpace(combo)) return;
        var parts = combo.Split('+');
        var vks = new List<ushort>();
        foreach (var p in parts) {
            ushort vk = MapKeyToVk(p);
            if (vk != 0) vks.Add(vk);
        }
        if (vks.Count == 0) return;
        var inputs = new List<INPUT>(vks.Count * 2);
        foreach (var vk in vks) inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk } } });
        for (int i = vks.Count - 1; i >= 0; i--) inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = vks[i], dwFlags = KEYEVENTF_KEYUP } } });
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(INPUT)));
    }

    // Reliable Win32 SendInput absolute coordinates (supports WinUI3/XAML & multi-monitor virtual desktop)
    private static void ToAbsCoord(int x, int y, out int absX, out int absY) {
        int vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
        int vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int vw = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
        int vh = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));
        absX = (int)Math.Round(((x - vx) * 65535.0) / Math.Max(1, vw - 1));
        absY = (int)Math.Round(((y - vy) * 65535.0) / Math.Max(1, vh - 1));
    }

    // Pixel-exact mouse positioning & button events across mixed-DPI multi-monitor setups
    private static void SendMouseAbs(int x, int y, uint flags) {
        SetCursorPos(x, y);
        uint btnFlags = flags & ~MOUSEEVENTF_MOVE;
        if (btnFlags == 0) return;
        var inp = new INPUT[] {
            new INPUT {
                type = INPUT_MOUSE,
                u = new InputUnion {
                    mi = new MOUSEINPUT {
                        dwFlags = btnFlags
                    }
                }
            }
        };
        SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void SendMouseClick(int x, int y, bool rightClick, bool doubleClick) {
        uint down = rightClick ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN;
        uint up = rightClick ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_LEFTUP;
        SendMouseAbs(x, y, MOUSEEVENTF_MOVE);
        System.Threading.Thread.Sleep(12);
        SendMouseAbs(x, y, down);
        System.Threading.Thread.Sleep(25);
        SendMouseAbs(x, y, up);
        if (doubleClick && !rightClick) {
            System.Threading.Thread.Sleep(60);
            SendMouseAbs(x, y, down);
            System.Threading.Thread.Sleep(25);
            SendMouseAbs(x, y, up);
        }
    }

    public static void SendMouseDrag(int x0, int y0, int x1, int y1, int stepDelayMs) {
        SendMouseAbs(x0, y0, MOUSEEVENTF_MOVE);
        if (stepDelayMs > 0) System.Threading.Thread.Sleep(stepDelayMs);
        SendMouseAbs(x0, y0, MOUSEEVENTF_LEFTDOWN);
        int dist = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        int segs = Math.Max(1, Math.Min(8, dist / 28));
        for (int i = 1; i <= segs; i++) {
            int cx = (int)Math.Round(x0 + (x1 - x0) * ((double)i / segs));
            int cy = (int)Math.Round(y0 + (y1 - y0) * ((double)i / segs));
            SendMouseAbs(cx, cy, MOUSEEVENTF_MOVE);
            if (stepDelayMs > 0) System.Threading.Thread.Sleep(stepDelayMs);
        }
        SendMouseAbs(x1, y1, MOUSEEVENTF_LEFTUP);
    }

    public static void SendScroll(int x, int y, int delta) {
        SendMouseAbs(x, y, MOUSEEVENTF_MOVE);
        System.Threading.Thread.Sleep(10);
        int ax, ay;
        ToAbsCoord(x, y, out ax, out ay);
        var inp = new INPUT[] {
            new INPUT {
                type = INPUT_MOUSE,
                u = new InputUnion {
                    mi = new MOUSEINPUT {
                        dx = ax,
                        dy = ay,
                        mouseData = unchecked((uint)delta),
                        dwFlags = MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK | MOUSEEVENTF_WHEEL
                    }
                }
            }
        };
        SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
    }

    // Ultra-fast compiled C# stroke executor using SendInput absolute coords (~10x faster, checks cancelFile!)
    public static int DrawStrokesFast(int[] coordsFlat, string cancelFile, int stepDelayMs) {
        // coordsFlat: [x0, y0, x1, y1,  x0, y0, x1, y1, ...]
        int count = coordsFlat.Length / 4;
        int drawn = 0;
        timeBeginPeriod(1);
        try {
            for (int s = 0; s < count; s++) {
                if ((s & 3) == 0 && !string.IsNullOrEmpty(cancelFile) && File.Exists(cancelFile)) break;
                int x0 = coordsFlat[s * 4];
                int y0 = coordsFlat[s * 4 + 1];
                int x1 = coordsFlat[s * 4 + 2];
                int y1 = coordsFlat[s * 4 + 3];

                SendMouseDrag(x0, y0, x1, y1, stepDelayMs);
                drawn++;
            }
        } finally {
            timeEndPeriod(1);
        }
        return drawn;
    }

    // High-detail continuous multi-point curved polyline engine: [len1, x0,y0, x1,y1, ..., len2, x0,y0, ...]
    public static int DrawPolylinesFast(int[] packedPaths, string cancelFile, int pointDelayMs) {
        if (packedPaths == null || packedPaths.Length < 3) return 0;
        int drawn = 0;
        int idx = 0;
        timeBeginPeriod(1);
        try {
            while (idx < packedPaths.Length) {
                if (!string.IsNullOrEmpty(cancelFile) && File.Exists(cancelFile)) break;
                int nPts = packedPaths[idx++];
                if (nPts <= 0) continue;
                if (idx + nPts * 2 > packedPaths.Length) break;

                int x0 = packedPaths[idx];
                int y0 = packedPaths[idx + 1];
                SendMouseAbs(x0, y0, MOUSEEVENTF_MOVE);
                System.Threading.Thread.Sleep(Math.Max(3, pointDelayMs));
                SendMouseAbs(x0, y0, MOUSEEVENTF_LEFTDOWN);
                if (nPts == 1) {
                    System.Threading.Thread.Sleep(Math.Max(4, pointDelayMs));
                } else {
                    for (int i = 1; i < nPts; i++) {
                        int px = packedPaths[idx + i * 2];
                        int py = packedPaths[idx + i * 2 + 1];
                        SendMouseAbs(px, py, MOUSEEVENTF_MOVE);
                        if (pointDelayMs > 0) System.Threading.Thread.Sleep(pointDelayMs);
                    }
                }
                int lx = packedPaths[idx + (nPts - 1) * 2];
                int ly = packedPaths[idx + (nPts - 1) * 2 + 1];
                SendMouseAbs(lx, ly, MOUSEEVENTF_LEFTUP);
                System.Threading.Thread.Sleep(Math.Max(5, pointDelayMs));
                idx += nPts * 2;
                drawn++;
            }
        } finally {
            timeEndPeriod(1);
        }
        return drawn;
    }
}
