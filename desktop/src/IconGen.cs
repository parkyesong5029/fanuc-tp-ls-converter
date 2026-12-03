using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

static class IconGen
{
    static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        GraphicsPath path = new GraphicsPath();
        int d = Math.Max(2, radius * 2);
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static byte[] RenderPng(int size)
    {
        using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            int pad = Math.Max(1, (int)(size * 0.05));
            int w = size - 2 * pad;
            Rectangle rect = new Rectangle(pad, pad, w, w);
            int rad = Math.Max(2, (int)(size * 0.20));

            using (GraphicsPath cardPath = RoundedRect(rect, rad))
            using (LinearGradientBrush bg = new LinearGradientBrush(
                rect,
                Color.FromArgb(15, 23, 42),
                Color.FromArgb(30, 41, 59),
                LinearGradientMode.ForwardDiagonal))
            using (SolidBrush accent = new SolidBrush(Color.FromArgb(245, 158, 11)))
            using (SolidBrush emerald = new SolidBrush(Color.FromArgb(34, 197, 94)))
            using (SolidBrush white = new SolidBrush(Color.FromArgb(248, 250, 252)))
            using (Pen border = new Pen(Color.FromArgb(245, 158, 11), Math.Max(1.2f, size * 0.045f)))
            using (Font f1 = new Font("Segoe UI", size * 0.30f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font f2 = new Font("Segoe UI", size * 0.24f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillPath(bg, cardPath);

                // Clipped top amber industrial bar
                g.SetClip(cardPath);
                int barH = Math.Max(2, (int)(size * 0.14));
                g.FillRectangle(accent, pad, pad, w, barH);
                // Subtle bottom emerald micro-accent
                int botH = Math.Max(1, (int)(size * 0.06));
                g.FillRectangle(emerald, pad, pad + w - botH, w, botH);
                g.ResetClip();

                g.DrawPath(border, cardPath);

                RectangleF rTop = new RectangleF(pad, pad + barH, w, (w - barH - botH) * 0.54f);
                RectangleF rBot = new RectangleF(pad, pad + barH + (w - barH - botH) * 0.44f, w, (w - barH - botH) * 0.54f);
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
