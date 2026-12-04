// Setup's windows in Bryce 4's look: stone panel, embossed title, the message, optional text fields,
// and capsule buttons with a ball that turns terracotta under the pointer. Enter = first button, Esc = last.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class BryceWindow : Form
{
    static readonly Font titleFont = new Font("Arial", 24f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel),
        textFont = new Font("Arial", 16f, FontStyle.Regular, GraphicsUnit.Pixel),
        labelFont = new Font("Arial", 15f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel),
        buttonFont = new Font("Arial", 17f, FontStyle.Bold, GraphicsUnit.Pixel);
    const int W = 540, Pad = 32, TextTop = 80, FieldH = 66, ButtonH = 44;

    readonly string title, text;
    readonly string[] buttons;
    readonly List<Rectangle> buttonRects = new List<Rectangle>();
    readonly List<KeyValuePair<string, int>> labels = new List<KeyValuePair<string, int>>(); // field label, its y
    readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 30 };
    int textH, fieldsH, hover = -1, phase;
    Bitmap bg;
    public bool Working; // "please wait": an animated groove instead of buttons
    public int Choice = -1;

    public BryceWindow(string title, string text, params string[] buttons)
    {
        this.title = title; this.text = text; this.buttons = buttons;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Bryce Setup";
        DoubleBuffered = true;
        BackColor = Color.FromArgb(210, 210, 212);
        using (var g = CreateGraphics()) textH = (int)Math.Ceiling(g.MeasureString(text, textFont, W - 2 * Pad).Height);
        Relayout();
        anim.Tick += (s, e) => { phase++; Invalidate(); };
    }

    public TextBox AddField(string label, string value, int maxLength)
    {
        int y = TextTop + textH + 18 + fieldsH;
        labels.Add(new KeyValuePair<string, int>(label, y));
        var box = new TextBox { Left = Pad, Top = y + 22, Width = W - 2 * Pad, MaxLength = maxLength, Text = value, Font = textFont,
                                BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(240, 240, 238), ForeColor = Look.Ink };
        Controls.Add(box);
        fieldsH += FieldH;
        Relayout();
        return box;
    }

    void Relayout()
    {
        int bottom = TextTop + textH + (fieldsH > 0 ? 18 + fieldsH : 0) + 28;
        ClientSize = new Size(W, bottom + ButtonH + 28);
        buttonRects.Clear();
        int x = W - Pad;
        using (var g = CreateGraphics())
            for (int i = buttons.Length - 1; i >= 0; i--) // laid out right to left, first button leftmost
            {
                int w = (int)g.MeasureString(buttons[i], buttonFont).Width + 62;
                x -= w;
                buttonRects.Insert(0, new Rectangle(x, bottom, w, ButtonH));
                x -= 14;
            }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        bg = Look.Stone(ClientSize);
        if (Working) anim.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        if (bg != null) g.DrawImageUnscaled(bg, 0, 0);
        Look.Emboss(g, title, titleFont, Look.Ink, Pad - 4, 24);
        Look.Arrow(g, Pad + (int)g.MeasureString(title, titleFont).Width + 2, 38, Look.Ink);
        using (var line = new Pen(Color.FromArgb(150, 150, 154))) g.DrawLine(line, Pad, 66, W - Pad, 66);
        using (var lit = new Pen(Color.FromArgb(245, 245, 245))) g.DrawLine(lit, Pad, 67, W - Pad, 67); // an engraved rule
        using (var ink = new SolidBrush(Look.Ink)) g.DrawString(text, textFont, ink, new RectangleF(Pad, TextTop, W - 2 * Pad, textH + 4));
        foreach (var l in labels) Look.Emboss(g, l.Key, labelFont, Look.Ink, Pad, l.Value);

        if (Working)
        {
            // Bryce's timeline groove with its pill gliding back and forth
            var gr = new Rectangle(Pad + 20, ClientSize.Height - 62, W - 2 * Pad - 40, 12);
            using (var path = Look.Round(gr, 6))
            using (var fill = new LinearGradientBrush(gr, Color.FromArgb(150, 150, 154), Color.FromArgb(205, 205, 208), 90f))
            using (var dark = new Pen(Color.FromArgb(105, 105, 110)))
            { g.FillPath(fill, path); g.DrawPath(dark, path); }
            double t = (Math.Sin(phase * 0.06) + 1) / 2;
            int tx = gr.Left + (int)(t * (gr.Width - 44));
            Look.Pill(g, new Rectangle(tx, gr.Y - 7, 44, gr.Height + 14), Look.Teal);
            return;
        }
        for (int i = 0; i < buttons.Length; i++)
        {
            var r = buttonRects[i];
            bool lit = i == hover;
            using (var path = Look.Round(r, r.Height / 2))
            using (var fill = new LinearGradientBrush(r, Color.FromArgb(lit ? 252 : 236, lit ? 252 : 236, lit ? 250 : 236), Color.FromArgb(188, 188, 192), 90f))
            using (var edge = new Pen(Color.FromArgb(130, 130, 136)))
            { g.FillPath(fill, path); g.DrawPath(edge, path); }
            Look.Ball(g, new Rectangle(r.X + 10, r.Y + (r.Height - 22) / 2, 22, 22), lit ? Look.Terra : Look.Teal);
            Look.Emboss(g, buttons[i], buttonFont, Look.Ink, r.X + 42, r.Y + (r.Height - 19) / 2);
        }
    }

    int ButtonAt(Point p) { for (int i = 0; i < buttonRects.Count; i++) if (buttonRects[i].Contains(p)) return i; return -1; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Working ? -1 : ButtonAt(e.Location);
        if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }

    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int i = Working ? -1 : ButtonAt(e.Location);
        if (i >= 0) { Choice = i; Close(); return; }
        if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); } // drag the window anywhere
        base.OnMouseDown(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (!Working && buttons.Length > 0 && (key == Keys.Enter || key == Keys.Escape))
        {
            Choice = key == Keys.Enter ? 0 : buttons.Length - 1;
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (Working && e.CloseReason == CloseReason.UserClosing && busy != null && busy.IsAlive) { e.Cancel = true; return; } // finish unpacking first
        anim.Stop();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { anim.Dispose(); if (bg != null) bg.Dispose(); }
        base.Dispose(disposing);
    }

    // A question: returns the index of the button chosen, -1 if the window was closed another way.
    public static int Ask(string title, string text, params string[] buttons)
    {
        using (var w = new BryceWindow(title, text, buttons)) { w.ShowDialog(); return w.Choice; }
    }

    Thread busy;

    // Runs `work` off the window's thread while the groove animates; rethrows its error here.
    public static void Busy(string title, string text, Action work)
    {
        Exception error = null;
        using (var w = new BryceWindow(title, text) { Working = true })
        {
            w.busy = new Thread(() => { try { work(); } catch (Exception e) { error = e; } }) { IsBackground = true };
            var watch = new System.Windows.Forms.Timer { Interval = 100 };
            watch.Tick += (s, e) => { if (!w.busy.IsAlive) { watch.Stop(); w.Close(); } };
            w.Shown += (s, e) => { w.busy.Start(); watch.Start(); };
            w.ShowDialog();
            watch.Dispose();
        }
        if (error != null) throw error;
    }
}
