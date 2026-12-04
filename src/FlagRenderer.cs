using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ClashTaskbarStatus
{
    internal static class FlagRenderer
    {
        internal static void DrawFlag(Graphics g, string countryCode, RectangleF rect, bool lightTaskbar)
        {
            string cc = (countryCode ?? "").Trim().ToUpperInvariant();
            if (rect.Width < 4f || rect.Height < 4f) return;

            float radius = Math.Max(1.8f, rect.Height * 0.16f);
            GraphicsState saved = g.Save();
            try {
                using (GraphicsPath clip = CreateRoundedRect(rect, radius)) {
                    g.SetClip(clip, CombineMode.Intersect);
                    DrawFlagContent(g, cc, rect);
                }

                // Subtle hairline border so white flags (JP, KR, FI) stay crisp on light taskbar
                // and dark flags (US, GB, AU) stay defined on dark taskbar.
                Color borderColor = lightTaskbar
                    ? Color.FromArgb(60, 15, 23, 42)
                    : Color.FromArgb(65, 255, 255, 255);
                using (GraphicsPath borderPath = CreateRoundedRect(
                    new RectangleF(rect.X + 0.5f, rect.Y + 0.5f, rect.Width - 1f, rect.Height - 1f),
                    Math.Max(1f, radius - 0.4f)))
                using (Pen borderPen = new Pen(borderColor, 1f)) {
                    g.DrawPath(borderPen, borderPath);
                }
            } finally {
                g.Restore(saved);
            }
        }

        private static void DrawFlagContent(Graphics g, string cc, RectangleF r)
        {
            switch (cc) {
                case "US": DrawUS(g, r); return;
                case "CN": DrawCN(g, r); return;
                case "JP": DrawJP(g, r); return;
                case "HK": DrawHK(g, r); return;
                case "TW": DrawTW(g, r); return;
                case "SG": DrawSG(g, r); return;
                case "GB":
                case "UK": DrawGB(g, r); return;
                case "DE": DrawHorizontalStripes(g, r, Color.FromArgb(20, 20, 20), Color.FromArgb(221, 0, 0), Color.FromArgb(255, 206, 0)); return;
                case "FR": DrawVerticalStripes(g, r, Color.FromArgb(0, 85, 164), Color.White, Color.FromArgb(239, 65, 53)); return;
                case "NL": DrawHorizontalStripes(g, r, Color.FromArgb(174, 28, 40), Color.White, Color.FromArgb(33, 70, 139)); return;
                case "RU": DrawHorizontalStripes(g, r, Color.White, Color.FromArgb(0, 57, 166), Color.FromArgb(213, 43, 30)); return;
                case "IT": DrawVerticalStripes(g, r, Color.FromArgb(0, 146, 70), Color.White, Color.FromArgb(206, 43, 55)); return;
                case "IE": DrawVerticalStripes(g, r, Color.FromArgb(22, 155, 98), Color.White, Color.FromArgb(255, 136, 62)); return;
                case "BE": DrawVerticalStripes(g, r, Color.FromArgb(20, 20, 20), Color.FromArgb(253, 218, 36), Color.FromArgb(239, 51, 64)); return;
                case "AT": DrawHorizontalStripes(g, r, Color.FromArgb(237, 41, 57), Color.White, Color.FromArgb(237, 41, 57)); return;
                case "PL": DrawTwoHorizontal(g, r, Color.White, Color.FromArgb(220, 20, 60)); return;
                case "ID": DrawTwoHorizontal(g, r, Color.FromArgb(206, 17, 38), Color.White); return;
                case "UA": DrawTwoHorizontal(g, r, Color.FromArgb(0, 91, 187), Color.FromArgb(255, 213, 0)); return;
                case "ES": DrawES(g, r); return;
                case "KR": DrawKR(g, r); return;
                case "CA": DrawCA(g, r); return;
                case "AU": DrawAU(g, r); return;
                case "CH": DrawCH(g, r); return;
                case "SE": DrawNordicCross(g, r, Color.FromArgb(0, 106, 167), Color.FromArgb(254, 204, 2), Color.Empty); return;
                case "FI": DrawNordicCross(g, r, Color.White, Color.FromArgb(0, 53, 128), Color.Empty); return;
                case "NO": DrawNordicCross(g, r, Color.FromArgb(186, 12, 47), Color.FromArgb(0, 32, 91), Color.White); return;
                case "IN": DrawIN(g, r); return;
                case "BR": DrawBR(g, r); return;
                case "VN": DrawVN(g, r); return;
                case "TR": DrawTR(g, r); return;
                case "TH": DrawTH(g, r); return;
                case "MY": DrawMY(g, r); return;
                case "MO": DrawMO(g, r); return;
                case "AE": DrawAE(g, r); return;
                default: DrawFallbackBadge(g, cc, r); return;
            }
        }

        private static void DrawUS(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.White);
            float stripeH = r.Height / 13f;
            using (SolidBrush red = new SolidBrush(Color.FromArgb(178, 34, 52))) {
                for (int i = 0; i < 13; i += 2)
                    g.FillRectangle(red, r.X, r.Y + i * stripeH, r.Width, stripeH + 0.3f);
            }
            RectangleF canton = new RectangleF(r.X, r.Y, r.Width * 0.44f, stripeH * 7f);
            Fill(g, canton, Color.FromArgb(60, 59, 110));

            using (SolidBrush star = new SolidBrush(Color.FromArgb(245, 255, 255, 255))) {
                float dot = Math.Max(1.0f, r.Height * 0.068f);
                for (int row = 0; row < 4; row++) {
                    int cols = (row % 2 == 0) ? 4 : 3;
                    float y = canton.Y + canton.Height * (row + 0.85f) / 4.7f;
                    for (int col = 0; col < cols; col++) {
                        float xFrac = (row % 2 == 0) ? (col + 0.7f) / 4.4f : (col + 1.2f) / 4.4f;
                        float x = canton.X + canton.Width * xFrac;
                        g.FillEllipse(star, x - dot / 2f, y - dot / 2f, dot, dot);
                    }
                }
            }
        }

        private static void DrawCN(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(222, 41, 16));
            Color gold = Color.FromArgb(255, 222, 0);
            DrawStar(g, gold, r.X + r.Width * 0.19f, r.Y + r.Height * 0.28f, r.Height * 0.16f);
            float sm = r.Height * 0.065f;
            DrawStar(g, gold, r.X + r.Width * 0.34f, r.Y + r.Height * 0.14f, sm);
            DrawStar(g, gold, r.X + r.Width * 0.40f, r.Y + r.Height * 0.25f, sm);
            DrawStar(g, gold, r.X + r.Width * 0.40f, r.Y + r.Height * 0.38f, sm);
            DrawStar(g, gold, r.X + r.Width * 0.34f, r.Y + r.Height * 0.49f, sm);
        }

        private static void DrawJP(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.White);
            float d = r.Height * 0.58f;
            using (SolidBrush red = new SolidBrush(Color.FromArgb(188, 0, 45)))
                g.FillEllipse(red, r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
        }

        private static void DrawHK(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(222, 41, 16));
            float cx = r.X + r.Width * 0.5f;
            float cy = r.Y + r.Height * 0.5f;
            float pr = r.Height * 0.17f;
            float dist = r.Height * 0.16f;
            using (SolidBrush white = new SolidBrush(Color.White)) {
                for (int i = 0; i < 5; i++) {
                    double angle = -Math.PI / 2.0 + i * 2.0 * Math.PI / 5.0;
                    float px = cx + (float)(Math.Cos(angle) * dist);
                    float py = cy + (float)(Math.Sin(angle) * dist);
                    g.FillEllipse(white, px - pr * 0.72f, py - pr * 0.72f, pr * 1.44f, pr * 1.44f);
                }
            }
            using (SolidBrush center = new SolidBrush(Color.FromArgb(222, 41, 16)))
                g.FillEllipse(center, cx - pr * 0.36f, cy - pr * 0.36f, pr * 0.72f, pr * 0.72f);
        }

        private static void DrawTW(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(254, 0, 0));
            RectangleF canton = new RectangleF(r.X, r.Y, r.Width * 0.5f, r.Height * 0.52f);
            Fill(g, canton, Color.FromArgb(0, 0, 149));
            float cx = canton.X + canton.Width * 0.5f;
            float cy = canton.Y + canton.Height * 0.5f;
            float outer = canton.Height * 0.34f;
            DrawStar(g, Color.White, cx, cy, outer, 8);
            using (SolidBrush sun = new SolidBrush(Color.White))
                g.FillEllipse(sun, cx - outer * 0.52f, cy - outer * 0.52f, outer * 1.04f, outer * 1.04f);
        }

        private static void DrawSG(Graphics g, RectangleF r)
        {
            DrawTwoHorizontal(g, r, Color.FromArgb(239, 51, 64), Color.White);
            float cx = r.X + r.Width * 0.22f;
            float cy = r.Y + r.Height * 0.26f;
            float cr = r.Height * 0.18f;
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush red = new SolidBrush(Color.FromArgb(239, 51, 64))) {
                g.FillEllipse(white, cx - cr, cy - cr, cr * 2f, cr * 2f);
                g.FillEllipse(red, cx - cr * 0.52f, cy - cr * 0.85f, cr * 1.7f, cr * 1.7f);
                float dot = Math.Max(1.2f, r.Height * 0.08f);
                float scx = r.X + r.Width * 0.35f;
                for (int i = 0; i < 5; i++) {
                    double a = -Math.PI / 2.0 + i * 2.0 * Math.PI / 5.0;
                    float sx = scx + (float)(Math.Cos(a) * cr * 0.55f);
                    float sy = cy + (float)(Math.Sin(a) * cr * 0.55f);
                    g.FillEllipse(white, sx - dot / 2f, sy - dot / 2f, dot, dot);
                }
            }
        }

        private static void DrawGB(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(1, 33, 105));
            using (Pen whiteDiag = new Pen(Color.White, r.Height * 0.18f))
            using (Pen redDiag = new Pen(Color.FromArgb(200, 16, 46), r.Height * 0.08f)) {
                g.DrawLine(whiteDiag, r.Left, r.Top, r.Right, r.Bottom);
                g.DrawLine(whiteDiag, r.Right, r.Top, r.Left, r.Bottom);
                g.DrawLine(redDiag, r.Left, r.Top, r.Right, r.Bottom);
                g.DrawLine(redDiag, r.Right, r.Top, r.Left, r.Bottom);
            }
            float cw = r.Height * 0.30f;
            float rw = r.Height * 0.18f;
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush red = new SolidBrush(Color.FromArgb(200, 16, 46))) {
                g.FillRectangle(white, r.X + (r.Width - cw) / 2f, r.Y, cw, r.Height);
                g.FillRectangle(white, r.X, r.Y + (r.Height - cw) / 2f, r.Width, cw);
                g.FillRectangle(red, r.X + (r.Width - rw) / 2f, r.Y, rw, r.Height);
                g.FillRectangle(red, r.X, r.Y + (r.Height - rw) / 2f, r.Width, rw);
            }
        }

        private static void DrawKR(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.White);
            float d = r.Height * 0.48f;
            RectangleF circle = new RectangleF(r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
            using (SolidBrush red = new SolidBrush(Color.FromArgb(205, 46, 58)))
            using (SolidBrush blue = new SolidBrush(Color.FromArgb(0, 71, 160))) {
                g.FillPie(red, circle.X, circle.Y, circle.Width, circle.Height, 180f, 180f);
                g.FillPie(blue, circle.X, circle.Y, circle.Width, circle.Height, 0f, 180f);
                float sub = d * 0.5f;
                g.FillEllipse(red, circle.X, circle.Y + sub * 0.5f, sub, sub);
                g.FillEllipse(blue, circle.X + sub, circle.Y + sub * 0.5f, sub, sub);
            }
            using (Pen bar = new Pen(Color.FromArgb(30, 30, 30), Math.Max(1.0f, r.Height * 0.065f))) {
                float ox = r.Width * 0.16f, oy = r.Height * 0.20f, len = r.Height * 0.16f;
                g.DrawLine(bar, r.Left + ox, r.Top + oy + len * 0.5f, r.Left + ox + len, r.Top + oy);
                g.DrawLine(bar, r.Right - ox - len, r.Top + oy, r.Right - ox, r.Top + oy + len * 0.5f);
                g.DrawLine(bar, r.Left + ox, r.Bottom - oy - len * 0.5f, r.Left + ox + len, r.Bottom - oy);
                g.DrawLine(bar, r.Right - ox - len, r.Bottom - oy, r.Right - ox, r.Bottom - oy - len * 0.5f);
            }
        }

        private static void DrawCA(Graphics g, RectangleF r)
        {
            Color red = Color.FromArgb(216, 6, 33);
            Fill(g, r, Color.White);
            using (SolidBrush b = new SolidBrush(red)) {
                g.FillRectangle(b, r.X, r.Y, r.Width * 0.25f, r.Height);
                g.FillRectangle(b, r.Right - r.Width * 0.25f, r.Y, r.Width * 0.25f, r.Height);
            }
            DrawStar(g, red, r.X + r.Width * 0.5f, r.Y + r.Height * 0.48f, r.Height * 0.26f, 7);
        }

        private static void DrawAU(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(1, 33, 105));
            DrawGB(g, new RectangleF(r.X, r.Y, r.Width * 0.5f, r.Height * 0.52f));
            DrawStar(g, Color.White, r.X + r.Width * 0.25f, r.Y + r.Height * 0.74f, r.Height * 0.12f, 6);
            DrawStar(g, Color.White, r.X + r.Width * 0.74f, r.Y + r.Height * 0.28f, r.Height * 0.08f, 5);
            DrawStar(g, Color.White, r.X + r.Width * 0.84f, r.Y + r.Height * 0.48f, r.Height * 0.08f, 5);
            DrawStar(g, Color.White, r.X + r.Width * 0.66f, r.Y + r.Height * 0.52f, r.Height * 0.08f, 5);
            DrawStar(g, Color.White, r.X + r.Width * 0.75f, r.Y + r.Height * 0.74f, r.Height * 0.09f, 5);
        }

        private static void DrawCH(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(213, 43, 30));
            float arm = r.Height * 0.20f;
            float len = r.Height * 0.60f;
            using (SolidBrush white = new SolidBrush(Color.White)) {
                g.FillRectangle(white, r.X + (r.Width - arm) / 2f, r.Y + (r.Height - len) / 2f, arm, len);
                g.FillRectangle(white, r.X + (r.Width - len) / 2f, r.Y + (r.Height - arm) / 2f, len, arm);
            }
        }

        private static void DrawES(Graphics g, RectangleF r)
        {
            Color red = Color.FromArgb(170, 21, 27);
            Color yellow = Color.FromArgb(241, 191, 0);
            Fill(g, r, yellow);
            using (SolidBrush b = new SolidBrush(red)) {
                g.FillRectangle(b, r.X, r.Y, r.Width, r.Height * 0.25f);
                g.FillRectangle(b, r.X, r.Y + r.Height * 0.75f, r.Width, r.Height * 0.25f);
            }
        }

        private static void DrawIN(Graphics g, RectangleF r)
        {
            DrawHorizontalStripes(g, r, Color.FromArgb(255, 153, 51), Color.White, Color.FromArgb(19, 136, 8));
            float d = r.Height * 0.24f;
            using (Pen wheel = new Pen(Color.FromArgb(0, 0, 128), Math.Max(1f, r.Height * 0.06f)))
                g.DrawEllipse(wheel, r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
        }

        private static void DrawBR(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(0, 156, 59));
            PointF[] diamond = {
                new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * 0.14f),
                new PointF(r.X + r.Width * 0.88f, r.Y + r.Height * 0.5f),
                new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * 0.86f),
                new PointF(r.X + r.Width * 0.12f, r.Y + r.Height * 0.5f)
            };
            using (SolidBrush yellow = new SolidBrush(Color.FromArgb(255, 223, 0)))
                g.FillPolygon(yellow, diamond);
            float d = r.Height * 0.42f;
            using (SolidBrush blue = new SolidBrush(Color.FromArgb(0, 39, 118)))
                g.FillEllipse(blue, r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
        }

        private static void DrawVN(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(218, 37, 29));
            DrawStar(g, Color.FromArgb(255, 255, 0), r.X + r.Width * 0.5f, r.Y + r.Height * 0.52f, r.Height * 0.28f);
        }

        private static void DrawTR(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(227, 10, 23));
            float cx = r.X + r.Width * 0.40f;
            float cy = r.Y + r.Height * 0.50f;
            float cr = r.Height * 0.24f;
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush red = new SolidBrush(Color.FromArgb(227, 10, 23))) {
                g.FillEllipse(white, cx - cr, cy - cr, cr * 2f, cr * 2f);
                g.FillEllipse(red, cx - cr * 0.48f, cy - cr * 0.80f, cr * 1.6f, cr * 1.6f);
            }
            DrawStar(g, Color.White, r.X + r.Width * 0.62f, cy, r.Height * 0.12f);
        }

        private static void DrawTH(Graphics g, RectangleF r)
        {
            float unit = r.Height / 6f;
            Fill(g, new RectangleF(r.X, r.Y, r.Width, unit + 0.5f), Color.FromArgb(165, 25, 49));
            Fill(g, new RectangleF(r.X, r.Y + unit, r.Width, unit + 0.5f), Color.White);
            Fill(g, new RectangleF(r.X, r.Y + unit * 2f, r.Width, unit * 2f + 0.5f), Color.FromArgb(45, 42, 74));
            Fill(g, new RectangleF(r.X, r.Y + unit * 4f, r.Width, unit + 0.5f), Color.White);
            Fill(g, new RectangleF(r.X, r.Y + unit * 5f, r.Width, unit + 0.5f), Color.FromArgb(165, 25, 49));
        }

        private static void DrawMY(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.White);
            float sh = r.Height / 10f;
            using (SolidBrush red = new SolidBrush(Color.FromArgb(204, 0, 1))) {
                for (int i = 0; i < 10; i += 2)
                    g.FillRectangle(red, r.X, r.Y + i * sh, r.Width, sh + 0.3f);
            }
            RectangleF canton = new RectangleF(r.X, r.Y, r.Width * 0.48f, r.Height * 0.55f);
            Fill(g, canton, Color.FromArgb(1, 0, 102));
            Color gold = Color.FromArgb(255, 204, 0);
            float cx = canton.X + canton.Width * 0.42f;
            float cy = canton.Y + canton.Height * 0.50f;
            float cr = canton.Height * 0.32f;
            using (SolidBrush yb = new SolidBrush(gold))
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(1, 0, 102))) {
                g.FillEllipse(yb, cx - cr, cy - cr, cr * 2f, cr * 2f);
                g.FillEllipse(bb, cx - cr * 0.45f, cy - cr * 0.80f, cr * 1.6f, cr * 1.6f);
            }
            DrawStar(g, gold, canton.X + canton.Width * 0.68f, cy, canton.Height * 0.22f, 6);
        }

        private static void DrawMO(Graphics g, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(0, 120, 94));
            using (SolidBrush white = new SolidBrush(Color.White))
                g.FillEllipse(white, r.X + r.Width * 0.34f, r.Y + r.Height * 0.42f, r.Width * 0.32f, r.Height * 0.30f);
            DrawStar(g, Color.FromArgb(255, 222, 0), r.X + r.Width * 0.5f, r.Y + r.Height * 0.24f, r.Height * 0.11f);
        }

        private static void DrawAE(Graphics g, RectangleF r)
        {
            float hoist = r.Width * 0.26f;
            RectangleF right = new RectangleF(r.X + hoist, r.Y, r.Width - hoist, r.Height);
            DrawHorizontalStripes(g, right, Color.FromArgb(0, 115, 47), Color.White, Color.FromArgb(20, 20, 20));
            Fill(g, new RectangleF(r.X, r.Y, hoist, r.Height), Color.FromArgb(255, 0, 0));
        }

        private static void DrawNordicCross(Graphics g, RectangleF r, Color bg, Color cross, Color border)
        {
            Fill(g, r, bg);
            float cx = r.X + r.Width * 0.34f;
            float cy = r.Y + r.Height * 0.5f;
            if (!border.IsEmpty) {
                float bw = r.Height * 0.26f;
                using (SolidBrush b = new SolidBrush(border)) {
                    g.FillRectangle(b, cx - bw / 2f, r.Y, bw, r.Height);
                    g.FillRectangle(b, r.X, cy - bw / 2f, r.Width, bw);
                }
            }
            float cw = border.IsEmpty ? r.Height * 0.20f : r.Height * 0.14f;
            using (SolidBrush c = new SolidBrush(cross)) {
                g.FillRectangle(c, cx - cw / 2f, r.Y, cw, r.Height);
                g.FillRectangle(c, r.X, cy - cw / 2f, r.Width, cw);
            }
        }

        private static void DrawHorizontalStripes(Graphics g, RectangleF r, Color c1, Color c2, Color c3)
        {
            float h = r.Height / 3f;
            Fill(g, new RectangleF(r.X, r.Y, r.Width, h + 0.5f), c1);
            Fill(g, new RectangleF(r.X, r.Y + h, r.Width, h + 0.5f), c2);
            Fill(g, new RectangleF(r.X, r.Y + h * 2f, r.Width, h + 0.5f), c3);
        }

        private static void DrawVerticalStripes(Graphics g, RectangleF r, Color c1, Color c2, Color c3)
        {
            float w = r.Width / 3f;
            Fill(g, new RectangleF(r.X, r.Y, w + 0.5f, r.Height), c1);
            Fill(g, new RectangleF(r.X + w, r.Y, w + 0.5f, r.Height), c2);
            Fill(g, new RectangleF(r.X + w * 2f, r.Y, w + 0.5f, r.Height), c3);
        }

        private static void DrawTwoHorizontal(Graphics g, RectangleF r, Color top, Color bottom)
        {
            float h = r.Height / 2f;
            Fill(g, new RectangleF(r.X, r.Y, r.Width, h + 0.5f), top);
            Fill(g, new RectangleF(r.X, r.Y + h, r.Width, h + 0.5f), bottom);
        }

        private static void DrawFallbackBadge(Graphics g, string cc, RectangleF r)
        {
            Fill(g, r, Color.FromArgb(51, 65, 85));
            string label = string.IsNullOrEmpty(cc) ? "IP" : (cc.Length > 2 ? cc.Substring(0, 2) : cc);
            using (Font f = new Font("Segoe UI", Math.Max(7f, r.Height * 0.56f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush b = new SolidBrush(Color.White))
            using (StringFormat fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) {
                g.DrawString(label, f, b, r, fmt);
            }
        }

        private static void DrawStar(Graphics g, Color color, float cx, float cy, float outerRadius, int points = 5)
        {
            float innerRadius = outerRadius * 0.42f;
            PointF[] pts = new PointF[points * 2];
            for (int i = 0; i < pts.Length; i++) {
                double angle = -Math.PI / 2.0 + i * Math.PI / points;
                float rad = (i % 2 == 0) ? outerRadius : innerRadius;
                pts[i] = new PointF(cx + (float)(Math.Cos(angle) * rad), cy + (float)(Math.Sin(angle) * rad));
            }
            using (SolidBrush brush = new SolidBrush(color))
                g.FillPolygon(brush, pts);
        }

        private static void Fill(Graphics g, RectangleF r, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
                g.FillRectangle(b, r);
        }

        private static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
