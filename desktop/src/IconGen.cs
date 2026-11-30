using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

static class IconGen
{
    static byte[] RenderPng(int size)
    {
        using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            int pad = Math.Max(1, (int)(size * 0.06));
            int w = size - 2 * pad;
            Rectangle rect = new Rectangle(pad, pad, w, w);

            using (SolidBrush bg = new SolidBrush(Color.FromArgb(26, 32, 44)))
            using (SolidBrush accent = new SolidBrush(Color.FromArgb(245, 166, 35)))
            using (SolidBrush white = new SolidBrush(Color.White))
            using (Pen border = new Pen(Color.FromArgb(245, 166, 35), Math.Max(1f, size * 0.06f)))
            using (Font f1 = new Font("Segoe UI", size * 0.28f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font f2 = new Font("Segoe UI", size * 0.25f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillRectangle(bg, rect);
                int barH = Math.Max(2, (int)(size * 0.14));
                g.FillRectangle(accent, pad, pad, w, barH);
                g.DrawRectangle(border, rect);

                RectangleF rTop = new RectangleF(pad, pad + barH, w, (w - barH) * 0.50f);
                RectangleF rBot = new RectangleF(pad, pad + barH + (w - barH) * 0.44f, w, (w - barH) * 0.52f);
                g.DrawString("TP", f1, accent, rTop, sf);
                g.DrawString("LS", f2, white, rBot, sf);
            }

            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }
    }

    static void Main(string[] args)
    {
        string outPath = args[0];
        int[] sizes = { 16, 32, 48, 64, 128, 256 };
        List<byte[]> pngs = new List<byte[]>();
        foreach (int sz in sizes) pngs.Add(RenderPng(sz));

        using (FileStream fs = File.Create(outPath))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int sz = sizes[i];
                byte[] data = pngs[i];
                bw.Write((byte)(sz == 256 ? 0 : sz));
                bw.Write((byte)(sz == 256 ? 0 : sz));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)data.Length);
                bw.Write((uint)offset);
                offset += data.Length;
            }
            foreach (byte[] data in pngs) bw.Write(data);
        }
    }
}
