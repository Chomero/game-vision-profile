// Draws the app icon and writes it as a multi-size .ico (DIB frames + 256px PNG frame).
// Usage: MakeIcon.exe <out.ico> [preview.png] [source image]
// With a source image (png/gif/jpg) the icon is that picture in a rounded tile;
// without one, the built-in monitor glyph is drawn.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

static class MakeIcon
{
    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Draw(Graphics g, int size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
        g.ScaleTransform(size / 256f, size / 256f);

        // Small sizes get thicker strokes so the glyph stays readable.
        float k = size <= 24 ? 1.45f : (size <= 48 ? 1.2f : 1f);

        using (var bg = Round(new RectangleF(6, 6, 244, 244), 54))
        using (var br = new LinearGradientBrush(new PointF(0, 0), new PointF(256, 256),
                   Color.FromArgb(255, 70, 85), Color.FromArgb(242, 169, 0)))
            g.FillPath(br, bg);

        using (var pen = new Pen(Color.White, 17 * k))
        using (var screen = Round(new RectangleF(42, 52, 172, 120), 16))
        {
            pen.LineJoin = LineJoin.Round;
            g.DrawPath(pen, screen);
        }
        using (var white = new SolidBrush(Color.White))
        {
            g.FillRectangle(white, 114, 172, 28, 24);
            using (var foot = Round(new RectangleF(78, 192, 100, 20), 10))
                g.FillPath(white, foot);
        }

        // Double arrow: "switch size".
        using (var pen = new Pen(Color.White, 14 * k))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawLine(pen, 84, 112, 172, 112);
            g.DrawLines(pen, new[] { new PointF(104, 92), new PointF(84, 112), new PointF(104, 132) });
            g.DrawLines(pen, new[] { new PointF(152, 92), new PointF(172, 112), new PointF(152, 132) });
        }
    }

    /// <summary>The source picture, cropped to a centred square, in a rounded tile.</summary>
    static void DrawImage(Graphics g, int size, Image src)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        int side = Math.Min(src.Width, src.Height);
        var crop = new Rectangle((src.Width - side) / 2, (src.Height - side) / 2, side, side);
        using (var scaled = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        {
            using (var sg = Graphics.FromImage(scaled))
            {
                sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                sg.CompositingQuality = CompositingQuality.HighQuality;
                sg.Clear(Color.White);   // transparent pictures sit on white
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);   // no grey fringe at the edges
                    sg.DrawImage(src, new Rectangle(0, 0, size, size), crop.X, crop.Y, crop.Width, crop.Height, GraphicsUnit.Pixel, ia);
                }
            }

            // Rounded corners like other app icons; a bit rounder when tiny so they still show.
            float rad = size * (size <= 24 ? 0.18f : 0.21f);
            float inset = size >= 32 ? size / 128f : 0f;
            using (var tile = Round(new RectangleF(inset, inset, size - 2 * inset, size - 2 * inset), rad))
            using (var tex = new TextureBrush(scaled))
            {
                g.FillPath(tex, tile);
                if (size >= 32)
                    using (var edge = new Pen(Color.FromArgb(60, 0, 0, 0), Math.Max(1f, size / 128f)))
                        g.DrawPath(edge, tile);
            }
        }
    }

    static byte[] Dib(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);
        bw.Write(40); bw.Write(w); bw.Write(h * 2);
        bw.Write((short)1); bw.Write((short)32);
        bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var row = new byte[w * 4];
        for (int y = h - 1; y >= 0; y--)
        {
            Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
            bw.Write(row);
        }
        bmp.UnlockBits(data);
        int maskStride = ((w + 31) / 32) * 4;
        bw.Write(new byte[maskStride * h]);
        bw.Flush();
        return ms.ToArray();
    }

    static int Main(string[] args)
    {
        if (args.Length < 1) { Console.WriteLine("usage: MakeIcon <out.ico> [preview.png] [source image]"); return 1; }
        Image src = args.Length > 2 && args[2].Length > 0 && File.Exists(args[2]) ? Image.FromFile(args[2]) : null;
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var frames = new List<byte[]>();
        foreach (int s in sizes)
        {
            using (var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp)) { if (src != null) DrawImage(g, s, src); else Draw(g, s); }
                if (s == 256)
                {
                    using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); frames.Add(ms.ToArray()); }
                    if (args.Length > 1) bmp.Save(args[1], ImageFormat.Png);
                }
                else frames.Add(Dib(bmp));
            }
        }
        using (var fs = File.Create(args[0]))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((short)1); bw.Write((short)32);
                bw.Write(frames[i].Length); bw.Write(offset);
                offset += frames[i].Length;
            }
            foreach (var f in frames) bw.Write(f);
        }
        return 0;
    }
}
