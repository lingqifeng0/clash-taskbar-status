using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClashTaskbarStatus
{
    internal sealed class StatusOverlayWindow : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private const int GWL_EXSTYLE = -20;
        private const uint GW_HWNDPREV = 3;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int Width, Height; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, uint dwFlags);

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        private Rectangle currentBounds;
        private ClashDisplayState lastState;
        private bool lastLightTheme;
        private bool lastCompact;
        private uint lastDpi;
        private bool hasPainted;

        internal StatusOverlayWindow()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(1, 1);
            Location = new Point(-32000, -32000);
            TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            const int WM_MOUSEACTIVATE = 0x0021;
            const int HTTRANSPARENT = -1;
            const int MA_NOACTIVATE = 3;

            if (m.Msg == WM_NCHITTEST) {
                m.Result = new IntPtr(HTTRANSPARENT);
                return;
            }
            if (m.Msg == WM_MOUSEACTIVATE) {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        internal void Apply(TaskbarSlot slot, ClashDisplayState state, bool lightTaskbar, HashSet<IntPtr> ownHandles)
        {
            if (slot == null || state == null ||
                !TaskbarLocator.IsTaskbarStillUsable(slot.TaskbarHwnd) ||
                TaskbarLocator.IsOccludedByFullscreenOrPopup(slot.SlotBounds)) {
                if (Visible) Hide();
                return;
            }

            Rectangle bounds = slot.SlotBounds;
            bool needRepaint = !hasPainted ||
                !Visible ||
                bounds != currentBounds ||
                lastLightTheme != lightTaskbar ||
                lastCompact != slot.Compact ||
                lastDpi != slot.Dpi ||
                !state.SameVisualAs(lastState);

            if (!Visible) Show();

            if (needRepaint) {
                using (Bitmap bmp = StatusRenderer.Render(state, bounds.Width, bounds.Height, slot.Dpi, lightTaskbar, slot.Compact)) {
                    ApplyBitmap(bmp, bounds.Location);
                }
                currentBounds = bounds;
                lastState = state;
                lastLightTheme = lightTaskbar;
                lastCompact = slot.Compact;
                lastDpi = slot.Dpi;
                hasPainted = true;
            }

            MaintainZOrder(slot.TaskbarHwnd, ownHandles);
        }

        internal void MaintainZOrder(IntPtr taskbarHwnd, HashSet<IntPtr> ownHandles)
        {
            if (!Visible || IsDisposed || taskbarHwnd == IntPtr.Zero) return;

            IntPtr aboveTaskbar = GetWindow(taskbarHwnd, GW_HWNDPREV);
            int guard = 0;
            while (aboveTaskbar != IntPtr.Zero && ownHandles != null && ownHandles.Contains(aboveTaskbar) && guard++ < 16) {
                if (aboveTaskbar == Handle) return; // Already sitting cleanly above the taskbar.
                aboveTaskbar = GetWindow(aboveTaskbar, GW_HWNDPREV);
            }

            if (aboveTaskbar == Handle) return;

            IntPtr insertAfter = HWND_TOPMOST;
            if (aboveTaskbar != IntPtr.Zero) {
                int exStyle = GetWindowLong(aboveTaskbar, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOPMOST) != 0)
                    insertAfter = aboveTaskbar;
            }

            SetWindowPos(Handle, insertAfter, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        private void ApplyBitmap(Bitmap bitmap, Point location)
        {
            IntPtr screenDc = IntPtr.Zero;
            IntPtr memDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;

            try {
                screenDc = GetDC(IntPtr.Zero);
                memDc = CreateCompatibleDC(screenDc);
                hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                POINT topPos = new POINT { X = location.X, Y = location.Y };
                SIZE size = new SIZE { Width = bitmap.Width, Height = bitmap.Height };
                POINT srcPos = new POINT { X = 0, Y = 0 };
                BLENDFUNCTION blend = new BLENDFUNCTION {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };

                UpdateLayeredWindow(Handle, screenDc, ref topPos, ref size, memDc, ref srcPos, 0, ref blend, ULW_ALPHA);
            } finally {
                if (oldBitmap != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }
}
