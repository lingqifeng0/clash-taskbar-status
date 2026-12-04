using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Microsoft.Win32;

namespace ClashTaskbarStatus
{
    internal static class TaskbarTheme
    {
        private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        internal static bool IsLightTaskbar()
        {
            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, false)) {
                    if (key == null) return false;
                    object val = key.GetValue("SystemUsesLightTheme");
                    if (val == null) return false;
                    return Convert.ToInt32(val) != 0;
                }
            } catch (Exception) {
                return false;
            }
        }
    }

    internal static class StatusRenderer
    {
        internal const int PreferredWidthAt96Dpi = 186;
        internal const int CompactWidthAt96Dpi = 74;

        internal static int MeasureRequiredWidth(ClashDisplayState state, uint dpi, bool compact)
        {
            if (state == null) return (int)Math.Ceiling((compact ? CompactWidthAt96Dpi : PreferredWidthAt96Dpi) * (dpi / 96.0));
            float scale = (dpi < 72 || dpi > 480 ? 96u : dpi) / 96.0f;

            using (Bitmap probe = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(probe))
            using (StringFormat fmt = CreateStringFormat()) {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                float leftPad = 6f * scale;
                float iconW = 24f * scale;
                float iconTextGap = 8f * scale;
                float rightPad = 8f * scale;

                if (compact) {
                    using (Font f = CreateFont(11.8f * scale, FontStyle.Regular)) {
                        float w = g.MeasureString(state.CompactText ?? "", f, 1000, fmt).Width;
                        int total = (int)Math.Ceiling(leftPad + iconW + iconTextGap + w + rightPad);
                        return Math.Max((int)Math.Ceiling(64f * scale), total);
                    }
                }

                using (Font f1 = CreateFont(12.2f * scale, FontStyle.Regular))
                using (Font f2 = CreateFont(10.8f * scale, FontStyle.Regular)) {
                    float w1 = g.MeasureString(state.Line1 ?? "", f1, 1000, fmt).Width;
                    float w2 = g.MeasureString(state.Line2 ?? "", f2, 1000, fmt).Width;
                    int total = (int)Math.Ceiling(leftPad + iconW + iconTextGap + Math.Max(w1, w2) + rightPad);
                    return Math.Max((int)Math.Ceiling(142f * scale), total);
                }
            }
        }

        internal static Bitmap Render(ClashDisplayState state, int width, int height, uint dpi, bool lightTaskbar, bool compact)
        {
            if (width <= 0) width = 1;
            if (height <= 0) height = 1;
            if (state == null) state = ClashStatusEvaluator.Evaluate(null);

            float scale = (dpi < 72 || dpi > 480 ? 96u : dpi) / 96.0f;
            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);

            using (Graphics g = Graphics.FromImage(bmp))
            using (StringFormat fmt = CreateStringFormat()) {
                g.Clear(Color.FromArgb(0, 0, 0, 0));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float leftPad = 6f * scale;
                float iconW = 24f * scale;
                float iconCenterX = leftPad + iconW / 2f;
                float iconCenterY = height / 2f;

                if (!string.IsNullOrWhiteSpace(state.FlagCountryCode)) {
                    float flagW = 23f * scale;
                    float flagH = 16f * scale;
                    RectangleF flagRect = new RectangleF(
                        leftPad,
                        iconCenterY - flagH / 2f,
                        flagW,
                        flagH);
                    FlagRenderer.DrawFlag(g, state.FlagCountryCode, flagRect, lightTaskbar);

                    // Crisp status dot badge at the bottom-right corner of the flag.
                    float badgeCore = 6.6f * scale;
                    float badgeRing = badgeCore + 2.6f * scale;
                    float bx = flagRect.Right - 1.2f * scale;
                    float by = flagRect.Bottom - 0.8f * scale;
                    Color ringBg = lightTaskbar
                        ? Color.FromArgb(240, 238, 243, 248)
                        : Color.FromArgb(240, 19, 30, 40);
                    using (SolidBrush ringBrush = new SolidBrush(ringBg))
                        g.FillEllipse(ringBrush, bx - badgeRing / 2f, by - badgeRing / 2f, badgeRing, badgeRing);
                    using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(255, state.DotColor.R, state.DotColor.G, state.DotColor.B)))
                        g.FillEllipse(dotBrush, bx - badgeCore / 2f, by - badgeCore / 2f, badgeCore, badgeCore);
                } else {
                    float outerDiameter = 15f * scale;
                    float innerDiameter = 9.0f * scale;
                    Color dot = state.DotColor;
                    int haloAlpha = lightTaskbar ? 46 : 58;
                    using (SolidBrush halo = new SolidBrush(Color.FromArgb(haloAlpha, dot.R, dot.G, dot.B))) {
                        g.FillEllipse(halo,
                            iconCenterX - outerDiameter / 2f,
                            iconCenterY - outerDiameter / 2f,
                            outerDiameter,
                            outerDiameter);
                    }
                    using (SolidBrush core = new SolidBrush(Color.FromArgb(255, dot.R, dot.G, dot.B))) {
                        g.FillEllipse(core,
                            iconCenterX - innerDiameter / 2f,
                            iconCenterY - innerDiameter / 2f,
                            innerDiameter,
                            innerDiameter);
                    }
                }

                Color primaryText = lightTaskbar
                    ? Color.FromArgb(245, 20, 24, 31)
                    : Color.FromArgb(250, 248, 250, 252);
                Color secondaryText = lightTaskbar
                    ? Color.FromArgb(215, 62, 70, 84)
                    : Color.FromArgb(204, 198, 208, 222);

                float textX = leftPad + iconW + 8f * scale;
                float textWidth = Math.Max(1f, width - textX - 4f * scale);

                if (compact) {
                    using (Font f = CreateFont(11.8f * scale, FontStyle.Regular))
                    using (SolidBrush b = new SolidBrush(primaryText)) {
                        float lineH = f.GetHeight(g);
                        float y = (height - lineH) / 2f;
                        g.DrawString(state.CompactText ?? "", f, b, new RectangleF(textX, y, textWidth, lineH + 2f), fmt);
                    }
                    return bmp;
                }

                using (Font f1 = CreateFont(12.2f * scale, FontStyle.Regular))
                using (Font f2 = CreateFont(10.8f * scale, FontStyle.Regular))
                using (SolidBrush b1 = new SolidBrush(primaryText))
                using (SolidBrush b2 = new SolidBrush(secondaryText)) {
                    float h1 = f1.GetHeight(g);
                    float h2 = f2.GetHeight(g);
                    float lineGap = 1.2f * scale;
                    float totalH = h1 + lineGap + h2;
                    float startY = Math.Max(1f, (height - totalH) / 2f);

                    g.DrawString(state.Line1 ?? "", f1, b1, new RectangleF(textX, startY, textWidth, h1 + 2f), fmt);
                    g.DrawString(state.Line2 ?? "", f2, b2, new RectangleF(textX, startY + h1 + lineGap, textWidth, h2 + 2f), fmt);
                }
            }

            return bmp;
        }

        private static Font CreateFont(float pixelSize, FontStyle style)
        {
            if (pixelSize < 8f) pixelSize = 8f;
            try {
                return new Font("Microsoft YaHei UI", pixelSize, style, GraphicsUnit.Pixel);
            } catch (Exception) {
                return new Font("Segoe UI", pixelSize, style, GraphicsUnit.Pixel);
            }
        }

        private static StringFormat CreateStringFormat()
        {
            StringFormat fmt = new StringFormat(StringFormat.GenericTypographic);
            fmt.FormatFlags |= StringFormatFlags.NoWrap;
            fmt.Trimming = StringTrimming.EllipsisCharacter;
            return fmt;
        }
    }
}
