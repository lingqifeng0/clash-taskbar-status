using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Forms;

namespace ClashTaskbarStatus
{
    internal sealed class TaskbarItem
    {
        public string AutomationId = "";
        public string ClassName = "";
        public string Name = "";
        public Rectangle Bounds;
    }

    internal sealed class TaskbarSlot
    {
        public IntPtr TaskbarHwnd;
        public bool IsPrimary;
        public uint Dpi;
        public Rectangle TaskbarBounds;
        public Rectangle SlotBounds;
        public bool Compact;
    }

    internal sealed class TaskbarProbeOutcome
    {
        public readonly List<TaskbarSlot> Slots = new List<TaskbarSlot>();
        public readonly HashSet<IntPtr> InspectedWithValidUia = new HashSet<IntPtr>();
    }

    internal static class TaskbarGapPlanner
    {
        internal static TaskbarSlot ComputeSlot(
            IntPtr taskbarHwnd,
            bool isPrimary,
            Rectangle taskbar,
            Rectangle screen,
            uint dpi,
            IList<TaskbarItem> items,
            int preferredWidth,
            int compactWidth)
        {
            if (!IsTaskbarUsable(taskbar, screen)) return null;
            if (items == null || items.Count == 0) return null;

            double scale = (dpi < 72 || dpi > 480 ? 96u : dpi) / 96.0;
            int pad = Math.Max(6, (int)Math.Round(10.0 * scale));
            int edgeMargin = Math.Max(8, (int)Math.Round(12.0 * scale));

            List<TaskbarItem> valid = new List<TaskbarItem>();
            foreach (TaskbarItem item in items) {
                if (item == null) continue;
                Rectangle b = item.Bounds;
                if (b.Width < 8 || b.Height < Math.Max(14, taskbar.Height / 3)) continue;
                // Ignore giant container wrappers that span a huge portion of the taskbar.
                if (b.Width > taskbar.Width * 0.36 &&
                    item.AutomationId.IndexOf("Search", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (b.Right <= taskbar.Left || b.Left >= taskbar.Right) continue;
                if (b.Bottom <= taskbar.Top || b.Top >= taskbar.Bottom) continue;
                valid.Add(item);
            }
            if (valid.Count == 0) return null;

            TaskbarItem start = FindStartButton(valid);
            TaskbarItem widgets = FindWidgetsButton(valid, taskbar, start, scale);

            bool centeredLayout = start != null
                ? start.Bounds.Left > taskbar.Left + (int)Math.Round(120.0 * scale)
                : HasLeftSideEmptySpace(valid, widgets, taskbar, scale);

            if (centeredLayout) {
                int leftEdge = widgets != null
                    ? widgets.Bounds.Right + pad
                    : taskbar.Left + edgeMargin;

                int rightLimit = (start != null && start.Bounds.Left > leftEdge)
                    ? start.Bounds.Left
                    : (taskbar.Right - edgeMargin);

                // Only shrink rightLimit for distinct controls strictly to the right of the Widgets area;
                // ignore nested/overlapping sub-elements inside the Widgets button itself.
                int minDistinctLeft = widgets != null ? (widgets.Bounds.Right + 2) : (taskbar.Left + edgeMargin);
                foreach (TaskbarItem item in valid) {
                    if (widgets != null && ReferenceEquals(item, widgets)) continue;
                    if (widgets != null && item.Bounds.Left < minDistinctLeft) continue;
                    if (item.Bounds.Left >= leftEdge && item.Bounds.Left < rightLimit)
                        rightLimit = item.Bounds.Left;
                }

                int rightEdge = rightLimit - pad;
                return FitSlotInGap(taskbarHwnd, isPrimary, taskbar, dpi, leftEdge, rightEdge, preferredWidth, compactWidth, true);
            }

            // Left-aligned taskbar fallback: find the widest open gap between app icons and system tray.
            List<Rectangle> intervals = new List<Rectangle>();
            foreach (TaskbarItem item in valid) intervals.Add(item.Bounds);
            intervals.Sort(delegate(Rectangle a, Rectangle b) { return a.Left.CompareTo(b.Left); });

            List<int[]> merged = new List<int[]>();
            foreach (Rectangle r in intervals) {
                if (merged.Count == 0 || r.Left > merged[merged.Count - 1][1] + 4) {
                    merged.Add(new[] { r.Left, r.Right });
                } else if (r.Right > merged[merged.Count - 1][1]) {
                    merged[merged.Count - 1][1] = r.Right;
                }
            }

            int bestGapLeft = 0, bestGapRight = 0, bestWidth = 0;
            for (int i = 0; i + 1 < merged.Count; i++) {
                int gl = merged[i][1] + pad;
                int gr = merged[i + 1][0] - pad;
                int w = gr - gl;
                if (w > bestWidth) {
                    bestWidth = w;
                    bestGapLeft = gl;
                    bestGapRight = gr;
                }
            }

            if (merged.Count > 0) {
                int tailLeft = merged[merged.Count - 1][1] + pad;
                int tailRight = taskbar.Right - edgeMargin;
                if (tailRight - tailLeft > bestWidth) {
                    bestWidth = tailRight - tailLeft;
                    bestGapLeft = tailLeft;
                    bestGapRight = tailRight;
                }
            }

            if (bestWidth <= 0) return null;
            return FitSlotInGap(taskbarHwnd, isPrimary, taskbar, dpi, bestGapLeft, bestGapRight, preferredWidth, compactWidth, true);
        }

        internal static bool IsTaskbarUsable(Rectangle taskbar, Rectangle screen)
        {
            if (taskbar.Width < 200 || taskbar.Height < 24 || taskbar.Height > 180) return false;
            Rectangle visible = Rectangle.Intersect(taskbar, screen);
            return visible.Width >= taskbar.Width - 8 && visible.Height >= taskbar.Height - 4;
        }

        private static TaskbarSlot FitSlotInGap(
            IntPtr taskbarHwnd,
            bool isPrimary,
            Rectangle taskbar,
            uint dpi,
            int gapLeft,
            int gapRight,
            int preferredWidth,
            int compactWidth,
            bool alignLeft)
        {
            int available = gapRight - gapLeft;
            if (available < compactWidth) return null;

            bool compact = available < preferredWidth;
            int width = compact ? Math.Min(compactWidth, available) : Math.Min(preferredWidth, available);
            int x = alignLeft ? gapLeft : (gapRight - width);

            return new TaskbarSlot {
                TaskbarHwnd = taskbarHwnd,
                IsPrimary = isPrimary,
                Dpi = dpi,
                TaskbarBounds = taskbar,
                SlotBounds = new Rectangle(x, taskbar.Top, width, taskbar.Height),
                Compact = compact
            };
        }

        private static TaskbarItem FindStartButton(List<TaskbarItem> items)
        {
            foreach (TaskbarItem item in items) {
                if (string.Equals(item.AutomationId, "StartButton", StringComparison.OrdinalIgnoreCase))
                    return item;
            }
            foreach (TaskbarItem item in items) {
                if (item.ClassName.IndexOf("StartButton", StringComparison.OrdinalIgnoreCase) >= 0)
                    return item;
            }
            return null;
        }

        private static TaskbarItem FindWidgetsButton(List<TaskbarItem> items, Rectangle taskbar, TaskbarItem start, double scale)
        {
            foreach (TaskbarItem item in items) {
                if (string.Equals(item.AutomationId, "WidgetsButton", StringComparison.OrdinalIgnoreCase))
                    return item;
            }

            int leftThreshold = taskbar.Left + (int)Math.Round(36.0 * scale);
            int maxWidgetsRight = taskbar.Left + (int)Math.Round(taskbar.Width * 0.28);
            TaskbarItem candidate = null;
            foreach (TaskbarItem item in items) {
                if (start != null && ReferenceEquals(item, start)) continue;
                if (item.Bounds.Left <= leftThreshold && item.Bounds.Right <= maxWidgetsRight) {
                    if (start != null && item.Bounds.Right >= start.Bounds.Left - 4) continue;
                    if (candidate == null || item.Bounds.Right > candidate.Bounds.Right)
                        candidate = item;
                }
            }
            return candidate;
        }

        private static bool HasLeftSideEmptySpace(List<TaskbarItem> items, TaskbarItem widgets, Rectangle taskbar, double scale)
        {
            int leftBoundary = widgets != null ? widgets.Bounds.Right : taskbar.Left;
            int minNext = taskbar.Right;
            foreach (TaskbarItem item in items) {
                if (widgets != null && ReferenceEquals(item, widgets)) continue;
                if (item.Bounds.Left > leftBoundary + 4 && item.Bounds.Left < minNext)
                    minNext = item.Bounds.Left;
            }
            return (minNext - leftBoundary) >= (int)Math.Round(100.0 * scale);
        }
    }

    internal static class TaskbarLocator
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;

        private delegate bool EnumWindowCallback(IntPtr hwnd, IntPtr parameter);

        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeRect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out NativeRect pvAttribute, int cbAttribute);

        internal static TaskbarProbeOutcome FindSlots(bool includeSecondary, int preferredWidthAt96Dpi, int compactWidthAt96Dpi)
        {
            TaskbarProbeOutcome outcome = new TaskbarProbeOutcome();
            List<KeyValuePair<IntPtr, bool>> bars = new List<KeyValuePair<IntPtr, bool>>();
            EnumWindows(delegate(IntPtr hwnd, IntPtr ignored) {
                if (!IsWindowVisible(hwnd)) return true;
                StringBuilder cls = new StringBuilder(64);
                GetClassName(hwnd, cls, cls.Capacity);
                string className = cls.ToString();
                if (className == "Shell_TrayWnd")
                    bars.Add(new KeyValuePair<IntPtr, bool>(hwnd, true));
                else if (includeSecondary && className == "Shell_SecondaryTrayWnd")
                    bars.Add(new KeyValuePair<IntPtr, bool>(hwnd, false));
                return true;
            }, IntPtr.Zero);

            foreach (KeyValuePair<IntPtr, bool> barEntry in bars) {
                IntPtr hwnd = barEntry.Key;
                bool isPrimary = barEntry.Value;
                try {
                    NativeRect rawBar;
                    if (!GetWindowRect(hwnd, out rawBar)) continue;
                    Rectangle barRect = Rectangle.FromLTRB(rawBar.Left, rawBar.Top, rawBar.Right, rawBar.Bottom);
                    Rectangle screenRect = Screen.FromRectangle(barRect).Bounds;
                    if (!TaskbarGapPlanner.IsTaskbarUsable(barRect, screenRect)) continue;

                    uint dpi = ReadDpi(hwnd);
                    double scale = dpi / 96.0;
                    int prefW = (int)Math.Ceiling(preferredWidthAt96Dpi * scale);
                    int compW = (int)Math.Ceiling(compactWidthAt96Dpi * scale);

                    List<TaskbarItem> items = InspectTaskbarItems(hwnd);
                    if (items.Count > 0) {
                        outcome.InspectedWithValidUia.Add(hwnd);
                        TaskbarSlot slot = TaskbarGapPlanner.ComputeSlot(hwnd, isPrimary, barRect, screenRect, dpi, items, prefW, compW);
                        if (slot != null) outcome.Slots.Add(slot);
                    }
                } catch (ElementNotAvailableException) {
                } catch (InvalidOperationException) {
                } catch (COMException) { }
            }
            return outcome;
        }

        internal static bool IsTaskbarStillUsable(IntPtr taskbarHwnd)
        {
            NativeRect raw;
            if (taskbarHwnd == IntPtr.Zero || !IsWindowVisible(taskbarHwnd) || !GetWindowRect(taskbarHwnd, out raw))
                return false;
            Rectangle bar = Rectangle.FromLTRB(raw.Left, raw.Top, raw.Right, raw.Bottom);
            return TaskbarGapPlanner.IsTaskbarUsable(bar, Screen.FromRectangle(bar).Bounds);
        }

        internal static bool IsWindowCloaked(IntPtr hwnd)
        {
            try {
                int cloaked;
                if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0)
                    return cloaked != 0;
            } catch (Exception) { }
            return false;
        }

        internal static bool TryGetVisibleWindowRect(IntPtr hwnd, out Rectangle rect)
        {
            NativeRect raw;
            try {
                if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out raw, Marshal.SizeOf(typeof(NativeRect))) == 0) {
                    rect = Rectangle.FromLTRB(raw.Left, raw.Top, raw.Right, raw.Bottom);
                    if (rect.Width > 0 && rect.Height > 0) return true;
                }
            } catch (Exception) { }

            if (GetWindowRect(hwnd, out raw)) {
                rect = Rectangle.FromLTRB(raw.Left, raw.Top, raw.Right, raw.Bottom);
                return rect.Width > 0 && rect.Height > 0;
            }
            rect = Rectangle.Empty;
            return false;
        }

        internal static bool IsOccludedByFullscreenOrPopup(Rectangle slotBounds)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || IsIconic(fg) || !IsWindowVisible(fg) || IsWindowCloaked(fg))
                return false;

            int exStyle = GetWindowLong(fg, GWL_EXSTYLE);
            if ((exStyle & WS_EX_TRANSPARENT) != 0)
                return false;

            StringBuilder sb = new StringBuilder(128);
            GetClassName(fg, sb, sb.Capacity);
            string cls = sb.ToString();
            if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "Progman" || cls == "WorkerW")
                return false;

            Rectangle fgRect;
            if (!TryGetVisibleWindowRect(fg, out fgRect)) return false;
            Rectangle screen = Screen.FromRectangle(slotBounds).Bounds;

            return IsForegroundOccluding(cls, fgRect, screen, slotBounds);
        }

        internal static bool IsForegroundOccluding(string cls, Rectangle fgRect, Rectangle screen, Rectangle slotBounds)
        {
            // Hide when a real fullscreen game or video covers the entire monitor.
            if (fgRect.Left <= screen.Left + 2 && fgRect.Top <= screen.Top + 2 &&
                fgRect.Right >= screen.Right - 2 && fgRect.Bottom >= screen.Bottom - 2)
                return true;

            // Hide when a visible (non-cloaked) Shell flyout (Widgets board, Start menu, Search, context menu) overlaps our widget.
            if (IsShellPopupClass(cls) && fgRect.IntersectsWith(slotBounds))
                return true;

            return false;
        }

        internal static bool IsShellPopupClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            return cls == "Windows.UI.Core.CoreWindow" ||
                cls == "XamlExplorerHostIslandWindow" ||
                cls == "TopLevelWindowForOverflowXamlIsland" ||
                cls == "TaskListThumbnailWnd" ||
                cls == "Xaml_WindowedPopupClass" ||
                cls == "#32768";
        }

        internal static uint ReadDpi(IntPtr hwnd)
        {
            uint dpi = 96;
            try { dpi = GetDpiForWindow(hwnd); }
            catch (EntryPointNotFoundException) { }
            if (dpi < 72 || dpi > 480) dpi = 96;
            return dpi;
        }

        private static List<TaskbarItem> InspectTaskbarItems(IntPtr taskbarHwnd)
        {
            List<TaskbarItem> items = new List<TaskbarItem>();
            AutomationElement root = AutomationElement.FromHandle(taskbarHwnd);
            if (root == null) return items;

            // Use CacheRequest so all properties are fetched in a single atomic cross-process IPC call
            // instead of hundreds of per-property roundtrips into explorer.exe.
            CacheRequest cache = new CacheRequest();
            cache.TreeScope = TreeScope.Element;
            cache.Add(AutomationElement.AutomationIdProperty);
            cache.Add(AutomationElement.ClassNameProperty);
            cache.Add(AutomationElement.NameProperty);
            cache.Add(AutomationElement.IsOffscreenProperty);
            cache.Add(AutomationElement.BoundingRectangleProperty);

            Condition cond = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));

            using (cache.Activate()) {
                AutomationElementCollection elements = root.FindAll(TreeScope.Descendants, cond);
                foreach (AutomationElement el in elements) {
                    try {
                        AutomationElement.AutomationElementInformation p = el.Cached;
                        if (p.IsOffscreen) continue;
                        System.Windows.Rect r = p.BoundingRectangle;
                        if (r.IsEmpty || double.IsNaN(r.X) || double.IsNaN(r.Y) || double.IsNaN(r.Width) || double.IsNaN(r.Height))
                            continue;
                        Rectangle rect = Rectangle.FromLTRB(
                            (int)Math.Round(r.Left),
                            (int)Math.Round(r.Top),
                            (int)Math.Round(r.Right),
                            (int)Math.Round(r.Bottom));
                        items.Add(new TaskbarItem {
                            AutomationId = p.AutomationId ?? "",
                            ClassName = p.ClassName ?? "",
                            Name = p.Name ?? "",
                            Bounds = rect
                        });
                    } catch (ElementNotAvailableException) {
                    } catch (InvalidOperationException) {
                    } catch (COMException) { }
                }
            }
            return items;
        }
    }
}
