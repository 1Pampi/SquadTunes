// Draws the SquadTunes mark (sound bars in a speech bubble) and writes every icon size. Run make-icons.cmd after changing it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcons
{
    static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };

    static void Main()
    {
        File.WriteAllBytes("src\\app.ico", Ico(false));
        File.WriteAllBytes("src\\live.ico", Ico(true));
        using (var b = Draw(256, false)) b.Save("docs\\logo.png", ImageFormat.Png);
        Preview();
    }

    static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath(); float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    static Bitmap Draw(int size, bool live)
    {
        var b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        float u = size / 16f;
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var coral = new LinearGradientBrush(new RectangleF(0, -1, size, size + 2), Color.FromArgb(255, 134, 98), Color.FromArgb(246, 82, 48), 90f))
            {
                using (var body = Round(0, 0, size, (float)Math.Round(13 * u), 4 * u)) g.FillPath(coral, body);
                g.FillPolygon(coral, new[] { new PointF(3 * u, 12 * u), new PointF(3 * u, 16 * u), new PointF(8 * u, 12 * u) });
            }
            // Bars sit on whole pixels so that they stay sharp in the 16 px tray icon.
            int bar = Math.Max(2, (int)Math.Round(2.2f * u)), gap = Math.Max(2, (int)Math.Round(1.7f * u));
            int left = (size - 3 * bar - 2 * gap) / 2; float middle = (float)Math.Round(13 * u) / 2;
            float[] heights = { 4.4f, 8.6f, 6f };
            using (var ink = new SolidBrush(Color.FromArgb(34, 14, 9)))
                for (int i = 0; i < 3; i++)
                {
                    float h = (float)Math.Round(heights[i] * u), y = (float)Math.Round(middle - h / 2);
                    using (var p = Round(left + i * (bar + gap), y, bar, h, bar / 2f)) g.FillPath(ink, p);
                }
            if (live)
            {
                float d = 6.6f * u, x = size - d;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillEllipse(Brushes.Transparent, x - 1.3f * u, x - 1.3f * u, d + 2.6f * u, d + 2.6f * u);
                g.CompositingMode = CompositingMode.SourceOver;
                using (var green = new SolidBrush(Color.FromArgb(52, 224, 126))) g.FillEllipse(green, x, x, d, d);
            }
        }
        return b;
    }

    static byte[] Ico(bool live)
    {
        var images = new List<byte[]>();
        foreach (int s in Sizes) using (var b = Draw(s, live)) images.Add(s == 256 ? Png(b) : Dib(b));
        var m = new MemoryStream(); var w = new BinaryWriter(m);
        w.Write((short)0); w.Write((short)1); w.Write((short)Sizes.Length);
        int offset = 6 + 16 * Sizes.Length;
        for (int i = 0; i < Sizes.Length; i++)
        {
            w.Write((byte)Sizes[i]); w.Write((byte)Sizes[i]); w.Write((short)0); w.Write((short)1); w.Write((short)32); // 256 is stored as 0
            w.Write(images[i].Length); w.Write(offset); offset += images[i].Length;
        }
        foreach (var i in images) w.Write(i);
        return m.ToArray();
    }

    static byte[] Png(Bitmap b) { var m = new MemoryStream(); b.Save(m, ImageFormat.Png); return m.ToArray(); }

    static byte[] Dib(Bitmap b)
    {
        int s = b.Width; var m = new MemoryStream(); var w = new BinaryWriter(m);
        w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = s - 1; y >= 0; y--) for (int x = 0; x < s; x++) w.Write(b.GetPixel(x, y).ToArgb());
        w.Write(new byte[(s + 31) / 32 * 4 * s]);
        return m.ToArray();
    }

    // Loads the finished files the way Windows does, on a dark and a light taskbar.
    static void Preview()
    {
        using (var sheet = new Bitmap(900, 420)) using (var g = Graphics.FromImage(sheet))
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            for (int row = 0; row < 2; row++)
            {
                using (var back = new SolidBrush(row == 0 ? Color.FromArgb(58, 32, 52) : Color.FromArgb(238, 240, 244))) g.FillRectangle(back, 0, row * 210, 900, 210);
                int x = 15;
                foreach (string f in new[] { "src\\app.ico", "src\\live.ico" })
                {
                    using (var small = new Icon(f, 16, 16)) using (var b = small.ToBitmap()) { g.DrawImage(b, new Rectangle(x, row * 210 + 20, 160, 160)); g.DrawImage(b, new Rectangle(x + 170, row * 210 + 20, 16, 16)); }
                    using (var mid = new Icon(f, 24, 24)) using (var b = mid.ToBitmap()) g.DrawImage(b, new Rectangle(x + 200, row * 210 + 20, 24, 24));
                    using (var big = new Icon(f, 48, 48)) using (var b = big.ToBitmap()) g.DrawImage(b, new Rectangle(x + 170, row * 210 + 60, 48, 48));
                    using (var b = Draw(180, f.Contains("live"))) g.DrawImage(b, new Rectangle(x + 245, row * 210 + 15, 180, 180));
                    x += 440;
                }
            }
            sheet.Save("build\\icons.png", ImageFormat.Png);
        }
    }
}
