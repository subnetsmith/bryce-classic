// Bryce 4's own look, shared by BryceScale and BryceSetup: grey stone, embossed bold italic Arial,
// teal balls and pills that turn terracotta when lit. Everything is drawn in code, no image files.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

static class Look
{
    public static readonly Color Ink = Color.FromArgb(62, 64, 68), Teal = Color.FromArgb(38, 112, 118), Terra = Color.FromArgb(214, 124, 92);

    // Bryce's palettes: light grey stone with fine grain, a soft white swoosh and a bevelled edge.
    public static Bitmap Stone(Size size)
    {
        var bmp = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        var rnd = new Random(1999); // same grain every time
        var data = bmp.LockBits(new Rectangle(Point.Empty, size), System.Drawing.Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat);
        var px = new int[size.Width * size.Height];
        for (int i = 0; i < px.Length; i++)
        {
            int y = i / size.Width;
            int v = 214 - y * 30 / size.Height + rnd.Next(-9, 10); // a touch darker towards the bottom
            px[i] = (255 << 24) | (v << 16) | (v << 8) | Math.Min(255, v + 3);
        }
        Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var swoosh = new GraphicsPath())
            {
                swoosh.AddEllipse(-size.Width * 0.6f, -size.Height * 0.25f, size.Width * 1.5f, size.Height * 0.7f);
                using (var b = new PathGradientBrush(swoosh) { CenterColor = Color.FromArgb(120, 255, 255, 255), SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) } })
                    g.FillPath(b, swoosh);
            }
            using (var lt = new Pen(Color.FromArgb(250, 250, 250), 2)) { g.DrawLine(lt, 1, 1, size.Width - 2, 1); g.DrawLine(lt, 1, 1, 1, size.Height - 2); }
            using (var dk = new Pen(Color.FromArgb(120, 120, 124), 2)) { g.DrawLine(dk, 1, size.Height - 1, size.Width - 1, size.Height - 1); g.DrawLine(dk, size.Width - 1, 1, size.Width - 1, size.Height - 1); }
        }
        return bmp;
    }

    // Bryce's headings: dark text with a white emboss below-right.
    public static void Emboss(Graphics g, string s, Font f, Color ink, int x, int y)
    {
        using (var w = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.DrawString(s, f, w, x + 1, y + 1);
        using (var b = new SolidBrush(ink)) g.DrawString(s, f, b, x, y);
    }

    // the little ▸ after Bryce's palette names
    public static void Arrow(Graphics g, int x, int y, Color c)
    {
        using (var b = new SolidBrush(Color.FromArgb(150, c))) g.FillPolygon(b, new[] { new Point(x, y - 5), new Point(x + 7, y), new Point(x, y + 5) });
    }

    // a shiny ball like Bryce's render buttons
    public static void Ball(Graphics g, Rectangle r, Color c)
    {
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(r);
            using (var b = new PathGradientBrush(path)
            {
                CenterPoint = new PointF(r.X + r.Width * 0.35f, r.Y + r.Height * 0.3f),
                CenterColor = Mix(c, Color.White, 0.65),
                SurroundColors = new[] { Mix(c, Color.Black, 0.35) }
            })
                g.FillPath(b, path);
        }
        using (var hi = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
            g.FillEllipse(hi, r.X + r.Width * 0.24f, r.Y + r.Height * 0.16f, r.Width * 0.3f, r.Height * 0.22f);
    }

    // the timeline's capsule thumb
    public static void Pill(Graphics g, Rectangle r, Color c)
    {
        using (var shadow = Round(new Rectangle(r.X + 2, r.Y + 3, r.Width, r.Height), r.Height / 2))
        using (var sb = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillPath(sb, shadow);
        using (var path = Round(r, r.Height / 2))
        using (var b = new LinearGradientBrush(r, Mix(c, Color.White, 0.55), Mix(c, Color.Black, 0.3), 90f))
        using (var edge = new Pen(Mix(c, Color.Black, 0.45)))
        {
            g.FillPath(b, path);
            g.DrawPath(edge, path);
        }
        using (var hi = new SolidBrush(Color.FromArgb(170, 255, 255, 255)))
            g.FillEllipse(hi, r.X + 6, r.Y + 3, r.Width - 12, r.Height * 0.35f);
    }

    public static GraphicsPath Round(Rectangle r, int radius)
    {
        int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Mix(Color a, Color b, double t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
}
