using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class GenerateIcon
{
    private static int Main(string[] args)
    {
        if (args.Length != 1) {
            Console.Error.WriteLine("Usage: generate_icon.exe <output.ico>");
            return 1;
        }

        int[] sizes = { 16, 24, 32, 48, 64, 128 };
        List<byte[]> pngs = new List<byte[]>();

        foreach (int size in sizes) {
            using (Bitmap bmp = RenderIconBitmap(size))
            using (MemoryStream ms = new MemoryStream()) {
                bmp.Save(ms, ImageFormat.Png);
                pngs.Add(ms.ToArray());
            }
        }

        using (FileStream fs = File.Create(args[0]))
        using (BinaryWriter bw = new BinaryWriter(fs)) {
            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)sizes.Length);

            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) {
                int s = sizes[i];
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)pngs[i].Length);
                bw.Write((uint)offset);
                offset += pngs[i].Length;
            }
            for (int i = 0; i < pngs.Count; i++) bw.Write(pngs[i]);
        }
        return 0;
    }

    private static Bitmap RenderIconBitmap(int size)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp)) {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float pad = size * 0.08f;
            float d = size - pad * 2f;
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new RectangleF(pad, pad, d, d),
                Color.FromArgb(255, 31, 41, 55),
                Color.FromArgb(255, 17, 24, 39),
                45f)) {
                g.FillEllipse(bg, pad, pad, d, d);
            }

            float ringW = Math.Max(1.2f, size * 0.065f);
            using (Pen ring = new Pen(Color.FromArgb(170, 34, 197, 94), ringW))
                g.DrawEllipse(ring, pad + ringW / 2f, pad + ringW / 2f, d - ringW, d - ringW);

            float haloD = size * 0.56f;
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(65, 34, 197, 94)))
                g.FillEllipse(halo, (size - haloD) / 2f, (size - haloD) / 2f, haloD, haloD);

            float dotD = size * 0.34f;
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(255, 34, 197, 94)))
                g.FillEllipse(dot, (size - dotD) / 2f, (size - dotD) / 2f, dotD, dotD);
        }
        return bmp;
    }
}
