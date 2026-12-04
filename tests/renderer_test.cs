using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using ClashTaskbarStatus;

internal static class RendererTests
{
    private static void Check(bool cond, string msg)
    {
        if (!cond) throw new Exception("FAIL: " + msg);
    }

    private static void Main(string[] args)
    {
        ClashDisplayState[] states = {
            ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
                UiRunning = true, CoreRunning = true, ApiReachable = true,
                Mode = "rule", MixedPort = 7897, TunEnabledInCore = true, TunDeviceName = "Meta",
                SystemProxyEnabled = true, SystemProxyHost = "127.0.0.1", SystemProxyPort = 7897,
                LocalProxyPortOpen = true, TunAdapterUp = true, TunAdapterName = "Meta",
                ActiveNode = "US-LA-01",
                ExitCountryCode = "US", ExitCountryName = "United States", ExitCity = "Los Angeles",
                HasTrafficSample = true, DownBytesPerSec = 12 * 1024 * 1024 + 512 * 1024, UpBytesPerSec = 48 * 1024
            }),
            ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
                UiRunning = true, CoreRunning = true, ApiReachable = true,
                Mode = "rule", MixedPort = 7897, TunEnabledInCore = true, TunAdapterUp = true,
                ActiveNode = "JP-Tokyo-01",
                ExitCountryCode = "JP", ExitCountryName = "Japan", ExitCity = "Tokyo",
                HasTrafficSample = true, DownBytesPerSec = 420 * 1024, UpBytesPerSec = 15 * 1024
            }),
            ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
                UiRunning = true, CoreRunning = true, ApiReachable = true,
                Mode = "rule", MixedPort = 7897, TunEnabledInCore = true, TunAdapterUp = true,
                ActiveNode = "HK-01",
                ExitCountryCode = "HK", ExitCountryName = "Hong Kong",
                HasTrafficSample = true, DownBytesPerSec = 1800 * 1024, UpBytesPerSec = 92 * 1024
            }),
            ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
                UiRunning = true, CoreRunning = true, ApiReachable = true,
                Mode = "rule", MixedPort = 7897, TunEnabledInCore = false, SystemProxyEnabled = false,
                ExitCountryCode = "CN", ExitCountryName = "China"
            }),
            ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
                ExitCountryCode = "CN", ExitCountryName = "China"
            }),
            ClashStatusEvaluator.Evaluate(new ClashRawSnapshot {
                SystemProxyEnabled = true, SystemProxyHost = "127.0.0.1", SystemProxyPort = 7897, LocalProxyPortOpen = false
            })
        };

        foreach (ClashDisplayState st in states) {
            int measured = StatusRenderer.MeasureRequiredWidth(st, 96, false);
            Check(measured <= StatusRenderer.PreferredWidthAt96Dpi + 6, "text fits preferred width for " + st.Line1 + "/" + st.Line2 + " (" + measured + ")");

            using (Bitmap bmp = StatusRenderer.Render(st, StatusRenderer.PreferredWidthAt96Dpi, 48, 96, false, false)) {
                Check(bmp.GetPixel(0, 0).A == 0, "top-left corner transparent");
                Check(bmp.GetPixel(bmp.Width - 1, bmp.Height - 1).A == 0, "bottom-right corner transparent");

                int iconPixels = 0;
                for (int x = 6; x < 32; x++) {
                    for (int y = 12; y < 36; y++) {
                        if (bmp.GetPixel(x, y).A > 200) iconPixels++;
                    }
                }
                Check(iconPixels >= 40, "flag or status dot rendered clearly for " + st.Line1);

                int textPixels = 0;
                for (int x = 36; x < bmp.Width - 4; x++) {
                    for (int y = 4; y < bmp.Height - 4; y++) {
                        if (bmp.GetPixel(x, y).A > 80) textPixels++;
                    }
                }
                Check(textPixels >= 70, "two-line text rendered clearly for " + st.Line1);
            }

            using (Bitmap compact = StatusRenderer.Render(st, StatusRenderer.CompactWidthAt96Dpi, 48, 96, true, true)) {
                Check(compact.GetPixel(0, 0).A == 0, "compact mode corner transparent");
            }
        }

        string previewPath = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "preview.png");
        int scale = 2;
        int slotW = StatusRenderer.PreferredWidthAt96Dpi * scale;
        int slotH = 48 * scale;
        int pad = 16;
        int sheetW = slotW * 2 + pad * 3;
        int sheetH = states.Length * (slotH + pad) + pad;

        using (Bitmap sheet = new Bitmap(sheetW, sheetH, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(sheet)) {
            g.Clear(Color.FromArgb(255, 24, 28, 36));
            for (int i = 0; i < states.Length; i++) {
                int y = pad + i * (slotH + pad);
                using (SolidBrush darkBar = new SolidBrush(Color.FromArgb(255, 19, 32, 43)))
                    g.FillRectangle(darkBar, pad, y, slotW, slotH);
                using (Bitmap darkOverlay = StatusRenderer.Render(states[i], slotW, slotH, 192, false, false))
                    g.DrawImage(darkOverlay, pad, y);

                int rightX = pad * 2 + slotW;
                using (SolidBrush lightBar = new SolidBrush(Color.FromArgb(255, 238, 243, 248)))
                    g.FillRectangle(lightBar, rightX, y, slotW, slotH);
                using (Bitmap lightOverlay = StatusRenderer.Render(states[i], slotW, slotH, 192, true, false))
                    g.DrawImage(lightOverlay, rightX, y);
            }
            sheet.Save(previewPath, ImageFormat.Png);
        }

        Console.WriteLine("PASS: renderer_test (preview: " + previewPath + ")");
    }
}
