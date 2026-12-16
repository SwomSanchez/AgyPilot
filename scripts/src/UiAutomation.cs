using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Automation;

public static partial class AgyPilotNative {
    private static bool IsInteractiveControlType(ControlType ct) {
        return ct == ControlType.Button || ct == ControlType.Edit || ct == ControlType.MenuItem ||
               ct == ControlType.TabItem || ct == ControlType.CheckBox || ct == ControlType.ComboBox ||
               ct == ControlType.Slider || ct == ControlType.Hyperlink || ct == ControlType.RadioButton ||
               ct == ControlType.ListItem;
    }

    // Hang-free timeout-safe BFS UI Automation walk (never blocks WinUI3/XAML modal dialogs)
    public static List<string> DumpUiElements(string windowQuery, int maxItems) {
        var result = new List<string>();
        IntPtr hwnd = ResolveActiveWindow(windowQuery);
        if (hwnd == IntPtr.Zero) return result;
        AutomationElement root = null;
        try { root = AutomationElement.FromHandle(hwnd); } catch { return result; }
        if (root == null) return result;

        DumpUiElementsWithWalker(root, TreeWalker.ControlViewWalker, result, maxItems, 1200, 12, 450);
        if (result.Count == 0) {
            DumpUiElementsWithWalker(root, TreeWalker.RawViewWalker, result, maxItems, 600, 10, 300);
        }
        return result;
    }

    private static void DumpUiElementsWithWalker(AutomationElement root, TreeWalker walker, List<string> result, int maxItems, int timeoutMs, int maxDepth, int maxVisited) {
        var sw = Stopwatch.StartNew();
        var queue = new Queue<KeyValuePair<AutomationElement, int>>();
        queue.Enqueue(new KeyValuePair<AutomationElement, int>(root, 0));
        int visited = 0;

        while (queue.Count > 0 && result.Count < maxItems && visited < maxVisited && sw.ElapsedMilliseconds < timeoutMs) {
            var item = queue.Dequeue();
            var el = item.Key;
            int depth = item.Value;
            visited++;

            if (depth > 0) {
                try {
                    if (!el.Current.IsOffscreen) {
                        var ct = el.Current.ControlType;
                        string name = el.Current.Name ?? "";
                        string autoId = el.Current.AutomationId ?? "";
                        if ((IsInteractiveControlType(ct) || !string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(autoId)) &&
                            (!string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(autoId))) {
                            var rect = el.Current.BoundingRectangle;
                            if (!rect.IsEmpty && rect.Width >= 4 && rect.Height >= 4) {
                                int cx = (int)Math.Round(rect.Left + rect.Width / 2.0);
                                int cy = (int)Math.Round(rect.Top + rect.Height / 2.0);
                                string ctName = ct.ProgrammaticName.Replace("ControlType.", "");
                                if (!string.IsNullOrWhiteSpace(autoId)) {
                                    result.Add(string.Format("[{0}] '{1}' id='{2}' center=({3},{4}) size=({5}x{6})", ctName, name, autoId, cx, cy, (int)rect.Width, (int)rect.Height));
                                } else {
                                    result.Add(string.Format("[{0}] '{1}' center=({2},{3}) size=({4}x{5})", ctName, name, cx, cy, (int)rect.Width, (int)rect.Height));
                                }
                            }
                        }
                    }
                } catch {}
            }

            if (depth < maxDepth && sw.ElapsedMilliseconds < timeoutMs) {
                AutomationElement child = null;
                try { child = walker.GetFirstChild(el); } catch { child = null; }
                int sibGuard = 0;
                while (child != null && sibGuard < 150 && sw.ElapsedMilliseconds < timeoutMs) {
                    queue.Enqueue(new KeyValuePair<AutomationElement, int>(child, depth + 1));
                    sibGuard++;
                    try { child = walker.GetNextSibling(child); } catch { child = null; }
                }
            }
        }
    }

    private static AutomationElement FindUiElement(string windowQuery, string elementQuery) {
        if (string.IsNullOrWhiteSpace(elementQuery)) return null;
        IntPtr hwnd = ResolveActiveWindow(windowQuery);
        if (hwnd == IntPtr.Zero) return null;
        AutomationElement root = null;
        try { root = AutomationElement.FromHandle(hwnd); } catch { return null; }
        if (root == null) return null;

        string eq = elementQuery.ToLowerInvariant();
        AutomationElement found = FindUiElementNodeWithWalker(root, TreeWalker.ControlViewWalker, eq, 1200, 12, 450);
        if (found == null) {
            found = FindUiElementNodeWithWalker(root, TreeWalker.RawViewWalker, eq, 600, 10, 300);
        }
        return found;
    }

    private static AutomationElement FindUiElementNodeWithWalker(AutomationElement root, TreeWalker walker, string eq, int timeoutMs, int maxDepth, int maxVisited) {
        var sw = Stopwatch.StartNew();
        var queue = new Queue<KeyValuePair<AutomationElement, int>>();
        queue.Enqueue(new KeyValuePair<AutomationElement, int>(root, 0));
        int visited = 0;
        AutomationElement firstPartial = null;

        while (queue.Count > 0 && visited < maxVisited && sw.ElapsedMilliseconds < timeoutMs) {
            var item = queue.Dequeue();
            var el = item.Key;
            int depth = item.Value;
            visited++;

            if (depth > 0) {
                try {
                    if (!el.Current.IsOffscreen) {
                        string name = el.Current.Name ?? "";
                        string autoId = el.Current.AutomationId ?? "";
                        string nl = name.ToLowerInvariant();
                        string al = autoId.ToLowerInvariant();
                        bool exact = nl == eq || al == eq;
                        bool partial = (!string.IsNullOrWhiteSpace(name) && nl.Contains(eq)) ||
                                       (!string.IsNullOrWhiteSpace(autoId) && al.Contains(eq));
                        if (exact || (partial && firstPartial == null)) {
                            var rect = el.Current.BoundingRectangle;
                            if (!rect.IsEmpty && rect.Width >= 2 && rect.Height >= 2) {
                                if (exact) return el;
                                firstPartial = el;
                            }
                        }
                    }
                } catch {}
            }

            if (depth < maxDepth && sw.ElapsedMilliseconds < timeoutMs) {
                AutomationElement child = null;
                try { child = walker.GetFirstChild(el); } catch { child = null; }
                int sibGuard = 0;
                while (child != null && sibGuard < 150 && sw.ElapsedMilliseconds < timeoutMs) {
                    queue.Enqueue(new KeyValuePair<AutomationElement, int>(child, depth + 1));
                    sibGuard++;
                    try { child = walker.GetNextSibling(child); } catch { child = null; }
                }
            }
        }
        return firstPartial;
    }

    public static int[] FindUiElementCenter(string windowQuery, string elementQuery) {
        var el = FindUiElement(windowQuery, elementQuery);
        if (el == null) return null;
        try {
            var rect = el.Current.BoundingRectangle;
            if (!rect.IsEmpty && rect.Width >= 2 && rect.Height >= 2) {
                return new int[] { (int)Math.Round(rect.Left + rect.Width / 2.0), (int)Math.Round(rect.Top + rect.Height / 2.0) };
            }
        } catch {}
        return null;
    }

    public static string UiInvoke(string windowQuery, string elementQuery) {
        var el = FindUiElement(windowQuery, elementQuery);
        if (el == null) return "NOT_FOUND";
        string label = "";
        try {
            string name = el.Current.Name ?? "";
            string autoId = el.Current.AutomationId ?? "";
            label = !string.IsNullOrWhiteSpace(name) ? name : autoId;
        } catch {}

        try {
            object pat;
            if (el.TryGetCurrentPattern(InvokePattern.Pattern, out pat)) {
                ((InvokePattern)pat).Invoke();
                return "INVOKED:" + label;
            }
            if (el.TryGetCurrentPattern(TogglePattern.Pattern, out pat)) {
                ((TogglePattern)pat).Toggle();
                return "INVOKED:" + label;
            }
            if (el.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pat)) {
                ((SelectionItemPattern)pat).Select();
                return "INVOKED:" + label;
            }
        } catch {}

        try {
            var rect = el.Current.BoundingRectangle;
            if (!rect.IsEmpty && rect.Width >= 2 && rect.Height >= 2) {
                int cx = (int)Math.Round(rect.Left + rect.Width / 2.0);
                int cy = (int)Math.Round(rect.Top + rect.Height / 2.0);
                SendMouseClick(cx, cy, false, false);
                return "INVOKED:" + label;
            }
        } catch {}
        return "NOT_FOUND";
    }

    public static string UiSetValue(string windowQuery, string elementQuery, string value) {
        var el = FindUiElement(windowQuery, elementQuery);
        if (el == null) return "NOT_FOUND";
        string label = "";
        try {
            string name = el.Current.Name ?? "";
            string autoId = el.Current.AutomationId ?? "";
            label = !string.IsNullOrWhiteSpace(name) ? name : autoId;
        } catch {}

        string text = value ?? "";
        try {
            object pat;
            if (el.TryGetCurrentPattern(ValuePattern.Pattern, out pat)) {
                ((ValuePattern)pat).SetValue(text);
                return "SET:" + label;
            }
            double num;
            if (el.TryGetCurrentPattern(RangeValuePattern.Pattern, out pat) &&
                double.TryParse(text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out num)) {
                var rvp = (RangeValuePattern)pat;
                if (num < rvp.Current.Minimum) num = rvp.Current.Minimum;
                if (num > rvp.Current.Maximum) num = rvp.Current.Maximum;
                rvp.SetValue(num);
                return "SET:" + label;
            }
        } catch {}

        try {
            var rect = el.Current.BoundingRectangle;
            if (!rect.IsEmpty && rect.Width >= 2 && rect.Height >= 2) {
                int cx = (int)Math.Round(rect.Left + rect.Width / 2.0);
                int cy = (int)Math.Round(rect.Top + rect.Height / 2.0);
                SendMouseClick(cx, cy, false, false);
                System.Threading.Thread.Sleep(40);
                SendHotkey("ctrl+a");
                System.Threading.Thread.Sleep(25);
                if (text.Length > 0) TypeUnicode(text);
                else SendHotkey("backspace");
                return "SET:" + label;
            }
        } catch {}
        return "NOT_FOUND";
    }
}
