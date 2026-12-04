// BryceScale: shows Bryce 3D / Bryce 4 (640x480, 1997) enlarged to fill the screen.
// How: copy Bryce's screen area each frame (our window is hidden from that copy),
// draw it scaled on a click-through full-screen layer, keep the real pointer inside
// Bryce's small area at a matching slower speed, and draw a big pointer where it maps.
// Hotkeys: Ctrl+Alt+B on/off, Ctrl+Alt+R re-measure Bryce's area, Ctrl+Alt+S crisp/smooth/sharp.
// Usage: BryceScale.exe ["C:\Bryce4\Bryce4.exe"]   (no argument = attach to a running Bryce)
//        BryceScale.exe --selftest
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static class N
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT pt; }
    [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    public delegate bool EnumProc(IntPtr h, IntPtr l);

    [DllImport("user32")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32")] public static extern bool ClipCursor(ref RECT r);
    [DllImport("user32")] public static extern bool ClipCursor(IntPtr none);
    [DllImport("user32")] public static extern bool SystemParametersInfo(int a, int b, ref int v, int f);
    [DllImport("user32")] public static extern bool SystemParametersInfo(int a, int b, IntPtr v, int f);
    [DllImport("user32")] public static extern bool GetCursorInfo(ref CURSORINFO ci);
    [DllImport("user32")] public static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
    [DllImport("user32")] public static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32")] public static extern bool SetProcessDPIAware();
    [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT pt; public int mouseData, flags, time; public IntPtr extra; }
    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
    [DllImport("user32")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] public static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("kernel32")] public static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("msvcrt", CallingConvention = CallingConvention.Cdecl)] public static extern int memcmp(IntPtr a, IntPtr b, UIntPtr n);
    [DllImport("magnification")] public static extern bool MagInitialize();
    [DllImport("magnification")] public static extern bool MagUninitialize();
    [DllImport("magnification")] public static extern bool MagShowSystemCursor(bool show);
}

static class Fit
{
    // Windows pointer-speed setting (1..20) -> movement multiplier
    static readonly double[] Mult = { 0, 1 / 32.0, 1 / 16.0, 1 / 8.0, 2 / 8.0, 3 / 8.0, 4 / 8.0, 5 / 8.0, 6 / 8.0, 7 / 8.0, 1,
                                      1.25, 1.5, 1.75, 2, 2.25, 2.5, 2.75, 3, 3.25, 3.5 };

    // Setting whose multiplier is closest to the original divided by the zoom.
    public static int SlowerSpeed(int orig, double scale)
    {
        orig = Math.Max(1, Math.Min(20, orig));
        double want = Mult[orig] / scale;
        int best = 1;
        for (int s = 1; s <= 20; s++)
            if (Math.Abs(Mult[s] - want) < Math.Abs(Mult[best] - want)) best = s;
        return best;
    }

    // Biggest zoom that fits; whole-number zoom (sharp pixels) when it loses under 10% of size.
    public static double Scale(Size src, Size screen)
    {
        double fit = Math.Min((double)screen.Width / src.Width, (double)screen.Height / src.Height);
        double whole = Math.Floor(fit);
        return (whole >= 1 && whole / fit >= 0.9) ? whole : fit;
    }

    // Crisp mode: blocky pixels up to this whole-number size, smoothing only the rest (about 1.5x).
    public static int CrispStep(double scale)
    {
        return Math.Max(1, (int)Math.Floor(scale) - 1);
    }

    // Bryce's picture area: the biggest rectangle inside `area` that none of its palettes cover.
    public static Rectangle LargestGap(Rectangle area, List<Rectangle> blocks)
    {
        var xs = new SortedSet<int> { area.Left, area.Right };
        var ys = new SortedSet<int> { area.Top, area.Bottom };
        foreach (var b in blocks)
        {
            foreach (var x in new[] { b.Left, b.Right }) if (x >= area.Left && x <= area.Right) xs.Add(x);
            foreach (var y in new[] { b.Top, b.Bottom }) if (y >= area.Top && y <= area.Bottom) ys.Add(y);
        }
        var X = new List<int>(xs); var Y = new List<int>(ys);
        Rectangle best = Rectangle.Empty;
        for (int a = 0; a < X.Count; a++) for (int b = a + 1; b < X.Count; b++)
        for (int c = 0; c < Y.Count; c++) for (int d = c + 1; d < Y.Count; d++)
        {
            var r = Rectangle.FromLTRB(X[a], Y[c], X[b], Y[d]);
            if ((long)r.Width * r.Height <= (long)best.Width * best.Height) continue;
            bool free = true;
            foreach (var k in blocks) if (k.IntersectsWith(r)) { free = false; break; }
            if (free) best = r;
        }
        return best;
    }

    // Zoom steps for the menu: 1x, 1.5x, 2x ... and last the biggest that fits the screen.
    public static double NextZoom(double now, double fit, int dir)
    {
        var steps = new List<double>();
        for (double z = 1; z < fit - 0.01; z += 0.5) steps.Add(z);
        steps.Add(fit);
        if (dir > 0) { foreach (var z in steps) if (z > now + 0.01) return z; return steps[steps.Count - 1]; }
        for (int i = steps.Count - 1; i >= 0; i--) if (steps[i] < now - 0.01) return steps[i];
        return steps[0];
    }

    public static Rectangle Centered(Size src, double scale, Rectangle screen)
    {
        int w = (int)Math.Round(src.Width * scale), h = (int)Math.Round(src.Height * scale);
        return new Rectangle(screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - h) / 2, w, h);
    }

    public static bool SelfTest()
    {
        bool ok = true;
        Action<bool, string> check = (c, m) => { if (!c) { ok = false; Console.Error.WriteLine("FAIL: " + m); } };
        check(Scale(new Size(640, 478), new Size(3440, 1440)) == 3, "ultrawide -> 3x");
        check(Scale(new Size(640, 480), new Size(1920, 1080)) == 2.25, "1080p 2.0/2.25 < 0.9 -> keep 2.25");
        check(Scale(new Size(640, 480), new Size(2560, 1440)) == 3, "1440p -> 3x");
        check(Scale(new Size(640, 480), new Size(1280, 1024)) == 2, "1280x1024 -> 2x");
        check(SlowerSpeed(10, 3) == 4 || SlowerSpeed(10, 3) == 5, "speed 10 at 3x -> 4 or 5");
        check(SlowerSpeed(10, 1) == 10, "no zoom keeps speed");
        check(SlowerSpeed(1, 4) == 1, "never below 1");
        var d = Centered(new Size(640, 478), 3, new Rectangle(0, 0, 3440, 1440));
        check(d.Width == 1920 && d.Height == 1434 && d.X == 760 && d.Y == 3, "centred 3x box");
        check(CrispStep(3) == 2 && CrispStep(2.25) == 1 && CrispStep(4) == 3, "crisp in-between size");
        check(NextZoom(1, 3, 1) == 1.5 && NextZoom(2.5, 3, 1) == 3 && NextZoom(3, 3, 1) == 3, "zoom in steps, stops at fit");
        check(NextZoom(3, 3, -1) == 2.5 && NextZoom(1, 3, -1) == 1 && NextZoom(2, 2.25, 1) == 2.25, "zoom out steps, stops at 1x");
        // Bryce 4's palettes as measured on 4 Dec 2026 -> the 480x360 picture in the middle
        var pal = new List<Rectangle> {
            Rectangle.FromLTRB(1400, 502, 1540, 980), Rectangle.FromLTRB(1540, 502, 2040, 582),
            Rectangle.FromLTRB(2020, 582, 2040, 942), Rectangle.FromLTRB(1540, 942, 2040, 980) };
        check(LargestGap(Rectangle.FromLTRB(1400, 502, 2040, 980), pal) == Rectangle.FromLTRB(1540, 582, 2020, 942), "picture area");
        return ok;
    }
}

class Overlay : Form
{
    const int HK_TOGGLE = 1, HK_REMEASURE = 2, HK_SMOOTH = 3, HK_ZOOMIN = 4, HK_ZOOMOUT = 5;
    readonly Process bryce;
    readonly Timer timer = new Timer { Interval = 15 };
    readonly string speedFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BryceScale", "speed.txt");
    readonly string settingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BryceScale", "settings.txt");
    string rendersFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Bryce Renders");
    bool bigCopy = false;
    Rectangle picture, panel, clipRect; // Bryce's render (screen), our menu (overlay), where the real pointer may go (screen)
    IntPtr hook; N.HookProc hookProc; // field keeps the delegate alive while Windows holds it
    int hover = -1;
    string toast = ""; DateTime toastUntil;
    // Bryce 4's own look: bold italic embossed Arial, grey stone, teal balls, terracotta when lit
    static readonly Font titleFont = new Font("Arial", 21f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel),
        headFont = new Font("Arial", 17f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel),
        menuFont = new Font("Arial", 17f, FontStyle.Bold, GraphicsUnit.Pixel),
        keyFont = new Font("Arial", 12f, FontStyle.Regular, GraphicsUnit.Pixel),
        toastFont = new Font("Arial", 14f, FontStyle.Italic, GraphicsUnit.Pixel);
    const int ItemH = 50, PanelW = 340, HeaderH = 58, SliderH = 88;
    Bitmap panelBg; // the stone texture, made once per size
    bool dragging; double dragZoom; // the zoom slider while its thumb is held
    Rectangle src, dst;
    double scale = 1, fit = 1, zoom = 1; // zoom in use, biggest that fits, the user's pick (starts at 1x)
    Rectangle pendingArea; int pendingCount, tickCount; // Bryce's area when it changes (splash, registration -> main screen)
    Bitmap frame, last, mid, scaled; // this copy, previous copy, crisp in-between size, enlarged picture
    const int MODE_CRISP = 0, MODE_SMOOTH = 1, MODE_SHARP = 2;
    static readonly string[] ModeNames = { "crisp", "smooth", "sharp" };
    int mode = MODE_CRISP;
    bool dirty = true;
    bool enabled = true, engaged = false;
    int origSpeed = 10;

    public Overlay(Process p)
    {
        bryce = p;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        Text = "BryceScale";
        timer.Tick += (s, e) => Tick();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // layered + transparent = clicks fall through to Bryce; noactivate/toolwindow = never takes focus or a taskbar slot
            cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        N.SetLayeredWindowAttributes(Handle, 0, 255, 2);
        N.SetWindowDisplayAffinity(Handle, 0x11); // WDA_EXCLUDEFROMCAPTURE: our copy of the screen sees Bryce, not us
        N.RegisterHotKey(Handle, HK_TOGGLE, 0x1 | 0x2 | 0x4000, (uint)Keys.B);   // Ctrl+Alt+B, no repeat
        N.RegisterHotKey(Handle, HK_REMEASURE, 0x1 | 0x2 | 0x4000, (uint)Keys.R); // Ctrl+Alt+R
        N.RegisterHotKey(Handle, HK_SMOOTH, 0x1 | 0x2 | 0x4000, (uint)Keys.S);    // Ctrl+Alt+S
        N.RegisterHotKey(Handle, HK_ZOOMIN, 0x1 | 0x2, 0xBB);  // Ctrl+Alt+= (repeat allowed)
        N.RegisterHotKey(Handle, HK_ZOOMOUT, 0x1 | 0x2, 0xBD); // Ctrl+Alt+-
        LoadSettings();
    }

    void LoadSettings()
    {
        try
        {
            foreach (var line in File.ReadAllLines(settingsFile))
            {
                int i = line.IndexOf('=');
                if (i < 1) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1).Trim();
                if (k == "mode") mode = Math.Max(0, Array.IndexOf(ModeNames, v));
                else if (k == "folder" && Path.IsPathRooted(v)) rendersFolder = v;
                else if (k == "big") bigCopy = v == "1";
                else if (k == "zoom") { double z; if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z) && z >= 1 && z <= 20) zoom = z; }
            }
        }
        catch (IOException) { } // first run: defaults
        catch (UnauthorizedAccessException) { }
    }

    void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
            File.WriteAllLines(settingsFile, new[] { "mode=" + ModeNames[mode], "folder=" + rendersFolder, "big=" + (bigCopy ? "1" : "0"), "zoom=" + zoom.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        }
        catch (IOException) { Toast("Could not save settings."); }
        catch (UnauthorizedAccessException) { Toast("Could not save settings."); }
    }

    void Toast(string msg) { toast = msg; toastUntil = DateTime.Now.AddSeconds(6); }

    string[] Items()
    {
        return new[] { // label \t key
            "Render\tCtrl+R",
            "Save render to PC\t",
            "Open renders folder\t",
            "Change renders folder\t",
            "Picture: " + ModeNames[mode] + "\tCtrl+Alt+S",
            "Big copy too: " + (bigCopy ? "on" : "off") + "\t",
            "Pause scaling\tCtrl+Alt+B",
            "Close Bryce\tAlt+F4" };
    }

    Rectangle ItemRect(int i) { return new Rectangle(panel.X + 12, panel.Y + HeaderH + SliderH + i * ItemH, panel.Width - 24, ItemH - 6); }

    // The zoom slider: a groove from 1x to the biggest zoom that fits.
    Rectangle Groove() { return new Rectangle(panel.X + 36, panel.Y + HeaderH + 46, panel.Width - 72, 12); }
    bool OnSlider(Point p) { var r = Groove(); r.Inflate(16, 16); return fit > 1 && r.Contains(p); }
    double SliderValue(int x)
    {
        var r = Groove();
        double v = 1 + (fit - 1) * Math.Max(0, Math.Min(1, (x - r.Left) / (double)r.Width));
        return Math.Abs(v - fit) < 0.125 ? fit : Math.Max(1, Math.Min(fit, Math.Round(v * 4) / 4)); // quarter steps
    }
    int ThumbX(double z) { var r = Groove(); return r.Left + (fit > 1 ? (int)Math.Round((z - 1) / (fit - 1) * r.Width) : 0); }

    Point ToOverlay(int x, int y)
    {
        return new Point(dst.X + (int)Math.Round((x - src.X) * scale), dst.Y + (int)Math.Round((y - src.Y) * scale));
    }

    int ItemAt(Point p)
    {
        if (!panel.Contains(p)) return -1;
        for (int i = 0; i < Items().Length; i++) if (ItemRect(i).Contains(p)) return i;
        return -1;
    }

    // Clicks outside Bryce's picture (on our menu or the black bars) must not reach Bryce's backdrop underneath.
    IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && engaged)
        {
            int msg = wParam.ToInt32();
            bool button = msg >= 0x201 && msg <= 0x20E; // buttons and wheel, not plain moves (0x200)
            if (dragging)
            {
                var s = (N.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(N.MSLLHOOKSTRUCT));
                var p = ToOverlay(s.pt.X, s.pt.Y);
                if (msg == 0x200) dragZoom = SliderValue(p.X); // the pointer itself still moves
                else
                {
                    if (msg == 0x202) { dragging = false; double z = dragZoom; BeginInvoke(new Action(() => SlideTo(z))); }
                    return new IntPtr(1);
                }
            }
            else if (button)
            {
                var s = (N.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(N.MSLLHOOKSTRUCT));
                var p = ToOverlay(s.pt.X, s.pt.Y);
                if (msg == 0x201 && OnSlider(p)) { dragging = true; dragZoom = SliderValue(p.X); return new IntPtr(1); }
                int item = ItemAt(p);
                if (item >= 0 || !dst.Contains(p))
                {
                    if (msg == 0x202 && item >= 0) BeginInvoke(new Action(() => DoItem(item)));
                    return new IntPtr(1);
                }
            }
        }
        return N.CallNextHookEx(hook, code, wParam, lParam);
    }

    void DoItem(int i)
    {
        switch (i)
        {
            case 0: // Bryce's own key: Resume Render (starts one if nothing is rendered)
                N.keybd_event(0x11, 0, 0, IntPtr.Zero); N.keybd_event(0x52, 0, 0, IntPtr.Zero);
                N.keybd_event(0x52, 0, 2, IntPtr.Zero); N.keybd_event(0x11, 0, 2, IntPtr.Zero);
                Toast("Rendering. Click the picture to stop it.");
                break;
            case 1: SaveRender(); break;
            case 2:
                Directory.CreateDirectory(rendersFolder);
                Process.Start("explorer.exe", "\"" + rendersFolder + "\"");
                break;
            case 3:
                using (var dlg = new FolderBrowserDialog { Description = "Where should BryceScale save your renders?", SelectedPath = rendersFolder })
                    if (dlg.ShowDialog() == DialogResult.OK) { rendersFolder = dlg.SelectedPath; SaveSettings(); Toast("Renders now go to " + rendersFolder); }
                break;
            case 4: mode = (mode + 1) % ModeNames.Length; dirty = true; SaveSettings(); break;
            case 5: bigCopy = !bigCopy; SaveSettings(); break;
            case 6: enabled = false; break;
            case 7: // Bryce is in front (we never take focus): its own Alt+F4, so it still asks to save
                N.keybd_event(0x12, 0, 0, IntPtr.Zero); N.keybd_event(0x73, 0, 0, IntPtr.Zero);
                N.keybd_event(0x73, 0, 2, IntPtr.Zero); N.keybd_event(0x12, 0, 2, IntPtr.Zero);
                break;
        }
    }

    void SetZoom(double z)
    {
        zoom = z;
        SaveSettings();
        Apply(src);
        if (engaged) N.SystemParametersInfo(0x71, 0, new IntPtr(Fit.SlowerSpeed(origSpeed, scale)), 0); // pointer speed for the new zoom
    }

    // Slider let go: zoom, then put the pointer back on the thumb (the picture and menu moved under it).
    void SlideTo(double z)
    {
        SetZoom(z);
        var g = Groove();
        int ox = ThumbX(scale), oy = g.Y + g.Height / 2;
        int x = src.X + (int)Math.Round((ox - dst.X) / scale), y = src.Y + (int)Math.Round((oy - dst.Y) / scale);
        Cursor.Position = new Point(Math.Max(clipRect.Left, Math.Min(clipRect.Right - 1, x)), Math.Max(clipRect.Top, Math.Min(clipRect.Bottom - 1, y)));
    }

    string ZoomText() { return scale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x"; }

    void SaveRender()
    {
        if (picture.IsEmpty) { Toast("Could not find Bryce's picture area. Try Ctrl+Alt+R."); return; }
        try
        {
            Directory.CreateDirectory(rendersFolder);
            string name = "Bryce render " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
            using (var img = new Bitmap(picture.Width, picture.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(img)) g.CopyFromScreen(picture.Location, Point.Empty, picture.Size);
                img.Save(Path.Combine(rendersFolder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                if (bigCopy)
                {
                    int k = (int)Math.Max(1, Math.Round(scale));
                    using (var big = new Bitmap(img.Width * k, img.Height * k, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                    {
                        Draw(img, big, k > 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic);
                        big.Save(Path.Combine(rendersFolder, name + " (big).png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
            Toast("Saved " + name + ".png\nin " + rendersFolder);
        }
        catch (Exception e) // disk full, no permission, bad folder: tell the user, keep running
        {
            Toast("Could not save: " + e.Message);
        }
    }

    public bool Begin()
    {
        RestoreSpeedAfterCrash();
        var unused = Handle; // create the window (and hotkeys) without showing it
        if (!Measure()) { MessageBox.Show("Could not find Bryce's window.", "BryceScale"); Shutdown(); return false; }
        hookProc = OnMouse;
        hook = N.SetWindowsHookEx(14, hookProc, N.GetModuleHandle(null), 0); // WH_MOUSE_LL: menu clicks
        timer.Start();
        return true;
    }

    bool shutDown;
    public void Shutdown()
    {
        if (shutDown) return;
        shutDown = true;
        timer.Stop();
        if (engaged) Disengage();
        N.UnregisterHotKey(Handle, HK_TOGGLE);
        N.UnregisterHotKey(Handle, HK_REMEASURE);
        N.UnregisterHotKey(Handle, HK_SMOOTH);
        N.UnregisterHotKey(Handle, HK_ZOOMIN);
        N.UnregisterHotKey(Handle, HK_ZOOMOUT);
        if (hook != IntPtr.Zero) N.UnhookWindowsHookEx(hook);
        Application.ExitThread();
    }

    // Bryce's area = all its visible windows except the full-screen black backdrop and off-screen ones.
    // Waits until that area stops changing (splash screen) for ~1.5 s, up to 60 s.
    bool Measure()
    {
        Rectangle seen = Rectangle.Empty; int stable = 0;
        for (int i = 0; i < 600 && !bryce.HasExited; i++)
        {
            var r = BryceArea();
            if (!r.IsEmpty && r == seen) { if (++stable >= 15) break; } else stable = 0;
            seen = r;
            Application.DoEvents();
            System.Threading.Thread.Sleep(100);
        }
        if (seen.IsEmpty) return false;
        Apply(seen);
        return true;
    }

    // Size everything for Bryce's area `area` at the user's zoom.
    void Apply(Rectangle area)
    {
        src = area;
        var screen = Screen.FromRectangle(src).Bounds;
        Bounds = screen;
        fit = Fit.Scale(src.Size, screen.Size);
        scale = Math.Min(zoom, fit);
        // 1x: draw Bryce exactly where it is, so the pointer never jumps and can go anywhere
        dst = scale == 1 ? new Rectangle(src.X - screen.X, src.Y - screen.Y, src.Width, src.Height)
                         : Fit.Centered(src.Size, scale, new Rectangle(0, 0, screen.Width, screen.Height));
        foreach (var b in new Bitmap[] { frame, last, mid, scaled }) if (b != null) b.Dispose();
        frame = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        last = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        scaled = new Bitmap(dst.Width, dst.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        int k = Fit.CrispStep(scale);
        mid = k > 1 ? new Bitmap(src.Width * k, src.Height * k, System.Drawing.Imaging.PixelFormat.Format32bppRgb) : null;
        dirty = true;

        picture = Fit.LargestGap(src, BryceWindows());
        // menu in the black bar left of the picture; on screens with no bar, over the picture's left edge
        int h = HeaderH + SliderH + Items().Length * ItemH + 84;
        int left = dst.X - PanelW - 24;
        panel = new Rectangle(left >= 12 ? left : dst.X + 12, Math.Max(12, Math.Min(dst.Y + 24, screen.Height - h - 12)), PanelW, h);
        if (panelBg != null) panelBg.Dispose();
        panelBg = Look.Stone(panel.Size);
        if (scale == 1) clipRect = screen; // nothing to map: the pointer is free
        else
        {
            // the real pointer stays in Bryce's area (it is drawn enlarged), plus enough room left and down to reach the menu
            int extra = Math.Max(0, (int)Math.Ceiling((dst.X - panel.X) / scale));
            int below = (int)Math.Ceiling((panel.Bottom - dst.Y) / scale);
            clipRect = Rectangle.FromLTRB(Math.Max(screen.Left, src.Left - extra), src.Top, src.Right, Math.Min(screen.Bottom, Math.Max(src.Bottom, src.Top + below)));
        }
        Log("sized    area=" + src + " picture=" + picture + " zoom=" + ZoomText() + " of max " + fit);
    }

    Rectangle BryceArea()
    {
        var area = Rectangle.Empty;
        foreach (var r in BryceWindows()) area = area.IsEmpty ? r : Rectangle.Union(area, r);
        return area;
    }

    List<Rectangle> BryceWindows()
    {
        var list = new List<Rectangle>();
        uint id = (uint)bryce.Id;
        N.EnumWindows((h, l) =>
        {
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            if (pid != id || !N.IsWindowVisible(h)) return true;
            N.RECT r; N.GetWindowRect(h, out r);
            var rect = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
            if (rect.Width <= 0 || rect.Height <= 0 || rect.Right < -1000) return true;
            if (rect == Screen.FromRectangle(rect).Bounds) return true; // the black backdrop
            list.Add(rect);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // Scale while Bryce (or one of its own boxes that fits inside its area) is in front.
    // Step aside for other programs and for Windows boxes bigger than Bryce's area (Open/Save).
    string why = "";
    bool BryceInFront()
    {
        IntPtr fg = N.GetForegroundWindow();
        if (fg == IntPtr.Zero) { why = "no foreground (switching)"; return engaged; } // mid-switch: keep as is
        uint pid; N.GetWindowThreadProcessId(fg, out pid);
        var cls = new StringBuilder(64); N.GetClassName(fg, cls, 64);
        N.RECT r; N.GetWindowRect(fg, out r);
        var rect = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        why = string.Format("pid={0} class={1} rect={2}", pid, cls, rect);
        if (pid != (uint)bryce.Id) return false;
        if (cls.ToString() != "#32770") return true;
        // Bryce's editor rooms (the pen buttons) are full-screen #32770 boxes with the same black backdrop
        if (rect == Screen.FromRectangle(rect).Bounds) return true;
        var area = src; area.Inflate(8, 8);
        return area.Contains(rect);
    }

    void Log(string msg)
    {
        try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(speedFile), "log.txt"), DateTime.Now.ToString("HH:mm:ss ") + msg + Environment.NewLine); }
        catch (IOException) { }
    }

    void Tick()
    {
        if (bryce.HasExited) { Shutdown(); return; }
        // Bryce's area changed and stayed so for ~1.2 s (registration box or splash gone): size for the new one
        if (++tickCount % 20 == 0)
        {
            var a = BryceArea();
            if (a.IsEmpty || a == src) pendingCount = 0;
            else if (a != pendingArea) { pendingArea = a; pendingCount = 0; }
            else if (++pendingCount >= 4)
            {
                pendingCount = 0;
                Log("re-measure " + src + " -> " + a);
                if (engaged) Disengage();
                Apply(a);
            }
        }
        bool want = enabled && BryceInFront();
        if (want != engaged) Log((want ? "engage   " : "step aside ") + (enabled ? why : "Ctrl+Alt+B off"));
        if (want && !engaged) Engage();
        else if (!want && engaged) Disengage();
        if (!engaged) return;
        using (var g = Graphics.FromImage(frame))
            g.CopyFromScreen(src.Location, Point.Empty, src.Size);
        if (dirty || !SameAsLast())
        {
            // enlarging (esp. smooth) is slow, so only redo it when Bryce's picture changed
            if (mode == MODE_CRISP && mid != null)
            {
                Draw(frame, mid, InterpolationMode.NearestNeighbor); // blocky pixels at a whole-number size...
                Draw(mid, scaled, InterpolationMode.HighQualityBicubic); // ...then only the last step is smoothed
            }
            else Draw(frame, scaled, mode == MODE_SHARP ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic);
            var t = last; last = frame; frame = t;
            dirty = false;
        }
        var r = new N.RECT { L = clipRect.Left, T = clipRect.Top, R = clipRect.Right, B = clipRect.Bottom };
        N.ClipCursor(ref r); // other programs can reset the clip, so re-apply every frame
        N.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x2 | 0x1 | 0x10); // stay above Bryce's own topmost windows
        Invalidate();
    }

    static void Draw(Bitmap from, Bitmap to, InterpolationMode how)
    {
        using (var g = Graphics.FromImage(to))
        using (var wrap = new System.Drawing.Imaging.ImageAttributes())
        {
            g.InterpolationMode = how;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingMode = CompositingMode.SourceCopy;
            wrap.SetWrapMode(WrapMode.TileFlipXY); // stops the smooth filter darkening the outer edge
            g.DrawImage(from, new Rectangle(0, 0, to.Width, to.Height), 0, 0, from.Width, from.Height, GraphicsUnit.Pixel, wrap);
        }
    }

    bool SameAsLast()
    {
        var rect = new Rectangle(0, 0, src.Width, src.Height);
        var fmt = System.Drawing.Imaging.PixelFormat.Format32bppRgb;
        var a = frame.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, fmt);
        var b = last.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, fmt);
        try { return N.memcmp(a.Scan0, b.Scan0, new UIntPtr((uint)(a.Stride * a.Height))) == 0; }
        finally { frame.UnlockBits(a); last.UnlockBits(b); }
    }

    void Engage()
    {
        engaged = true;
        N.SystemParametersInfo(0x70, 0, ref origSpeed, 0);
        Directory.CreateDirectory(Path.GetDirectoryName(speedFile));
        File.WriteAllText(speedFile, origSpeed.ToString());
        N.SystemParametersInfo(0x71, 0, new IntPtr(Fit.SlowerSpeed(origSpeed, scale)), 0);
        N.MagInitialize();
        N.MagShowSystemCursor(false);
        Show();
    }

    void Disengage()
    {
        engaged = false;
        Hide();
        N.ClipCursor(IntPtr.Zero);
        N.SystemParametersInfo(0x71, 0, new IntPtr(origSpeed), 0);
        try { File.Delete(speedFile); } catch (IOException) { }
        N.MagShowSystemCursor(true);
        N.MagUninitialize();
    }

    // If BryceScale was killed while engaged, the pointer would stay slow: put it back.
    void RestoreSpeedAfterCrash()
    {
        int v;
        if (File.Exists(speedFile) && int.TryParse(File.ReadAllText(speedFile).Trim(), out v) && v >= 1 && v <= 20)
        {
            N.SystemParametersInfo(0x71, 0, new IntPtr(v), 0);
            File.Delete(speedFile);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!engaged || scaled == null) return;
        var g = e.Graphics;
        g.DrawImageUnscaled(scaled, dst.X, dst.Y);

        var ci = new N.CURSORINFO { cbSize = Marshal.SizeOf(typeof(N.CURSORINFO)) };
        bool haveCursor = N.GetCursorInfo(ref ci) && ci.hCursor != IntPtr.Zero;
        cursorAt = haveCursor ? ToOverlay(ci.pt.X, ci.pt.Y) : new Point(-9999, -9999);
        hover = ItemAt(cursorAt);
        DrawPanel(g);
        if (!haveCursor) return;
        N.ICONINFO ii;
        int hx = 0, hy = 0;
        if (N.GetIconInfo(ci.hCursor, out ii))
        {
            hx = ii.xHotspot; hy = ii.yHotspot;
            if (ii.hbmMask != IntPtr.Zero) N.DeleteObject(ii.hbmMask);
            if (ii.hbmColor != IntPtr.Zero) N.DeleteObject(ii.hbmColor);
        }
        int size = (int)Math.Round(N.GetSystemMetrics(13) * scale); // SM_CXCURSOR
        int x = dst.X + (int)Math.Round((ci.pt.X - src.X - hx) * scale);
        int y = dst.Y + (int)Math.Round((ci.pt.Y - src.Y - hy) * scale);
        IntPtr hdc = g.GetHdc();
        try { N.DrawIconEx(hdc, x, y, ci.hCursor, size, size, 0, IntPtr.Zero, 3); }
        finally { g.ReleaseHdc(hdc); }
    }

    void DrawPanel(Graphics g)
    {
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImageUnscaled(panelBg, panel.X, panel.Y);
        Look.Emboss(g, "BryceScale", titleFont, Look.Ink, panel.X + 18, panel.Y + 18);
        Look.Arrow(g, panel.X + 152, panel.Y + 26, Look.Ink);

        // zoom: heading, groove, pill thumb, 1x / max marks
        double z = dragging ? dragZoom : scale;
        Look.Emboss(g, "Zoom   " + z.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x", headFont, Look.Ink, panel.X + 22, panel.Y + HeaderH + 4);
        var gr = Groove();
        using (var path = Look.Round(gr, gr.Height / 2))
        using (var fill = new LinearGradientBrush(gr, Color.FromArgb(150, 150, 154), Color.FromArgb(205, 205, 208), 90f))
        using (var dark = new Pen(Color.FromArgb(105, 105, 110)))
        {
            g.FillPath(fill, path);
            g.DrawPath(dark, path);
        }
        using (var hi = new Pen(Color.FromArgb(245, 245, 245))) g.DrawLine(hi, gr.Left + 6, gr.Bottom + 1, gr.Right - 6, gr.Bottom + 1); // groove's lit lower lip
        using (var mark = new SolidBrush(Color.FromArgb(120, Look.Ink)))
        {
            g.DrawString("1x", keyFont, mark, gr.Left - 6, gr.Bottom + 6);
            string mx = fit.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x";
            g.DrawString(mx, keyFont, mark, gr.Right - g.MeasureString(mx, keyFont).Width + 6, gr.Bottom + 6);
        }
        int tx = ThumbX(z);
        var thumb = new Rectangle(tx - 17, gr.Y - 7, 34, gr.Height + 14);
        Look.Pill(g, thumb, OnSlider(cursorAt) || dragging ? Look.Terra : Look.Teal);

        // items: a ball and embossed text, the ball glows terracotta under the pointer
        var items = Items();
        for (int i = 0; i < items.Length; i++)
        {
            var r = ItemRect(i);
            string[] part = items[i].Split('\t');
            if (i == hover)
                using (var path = Look.Round(r, r.Height / 2))
                using (var glow = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                    g.FillPath(glow, path);
            Look.Ball(g, new Rectangle(r.X + 8, r.Y + (r.Height - 22) / 2, 22, 22), i == hover ? Look.Terra : Look.Teal);
            Look.Emboss(g, part[0], menuFont, i == hover ? Color.FromArgb(30, 30, 34) : Look.Ink, r.X + 40, r.Y + (r.Height - 19) / 2);
            if (part.Length > 1 && part[1].Length > 0)
                using (var k = new SolidBrush(Color.FromArgb(125, 125, 130)))
                    g.DrawString(part[1], keyFont, k, r.Right - g.MeasureString(part[1], keyFont).Width - 8, r.Y + (r.Height - 13) / 2);
        }
        if (toast.Length > 0 && DateTime.Now < toastUntil)
        {
            var tr = new RectangleF(panel.X + 22, panel.Y + HeaderH + SliderH + items.Length * ItemH + 6, panel.Width - 44, 76);
            using (var t = new SolidBrush(Look.Ink)) g.DrawString(toast, toastFont, t, tr);
        }
    }

    Point cursorAt; // pointer on the overlay, for the slider's lit thumb

    // --preview: the menu drawn to a PNG (the live menu is hidden from screenshots)
    public void Preview(string file)
    {
        fit = 3; scale = zoom = 1.5; hover = 1;
        panel = new Rectangle(24, 24, PanelW, HeaderH + SliderH + Items().Length * ItemH + 84);
        panelBg = Look.Stone(panel.Size);
        toast = "Saved Bryce render 2026-12-04.png"; toastUntil = DateTime.Now.AddMinutes(1);
        using (var bmp = new Bitmap(panel.Right + 24, panel.Bottom + 24))
        {
            using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Black); DrawPanel(g); }
            bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
        }
    }


    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) // WM_HOTKEY
        {
            if (m.WParam.ToInt32() == HK_TOGGLE) enabled = !enabled;
            else if (m.WParam.ToInt32() == HK_REMEASURE) { if (engaged) Disengage(); Measure(); }
            else if (m.WParam.ToInt32() == HK_ZOOMIN) SetZoom(Fit.NextZoom(scale, fit, 1));
            else if (m.WParam.ToInt32() == HK_ZOOMOUT) SetZoom(Fit.NextZoom(scale, fit, -1));
            else if (m.WParam.ToInt32() == HK_SMOOTH)
            {
                mode = (mode + 1) % ModeNames.Length;
                dirty = true;
                SaveSettings();
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Shutdown(); // e.g. Windows signing out: put the pointer back first
        base.OnFormClosing(e);
    }
}

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--selftest") return Fit.SelfTest() ? 0 : 1;
        if (args.Length == 2 && args[0] == "--preview") { new Overlay(null).Preview(args[1]); return 0; }

        // Work in real pixels so our sizes match Bryce's on scaled (125%/150%) screens.
        try { N.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { N.SetProcessDPIAware(); }
        Application.EnableVisualStyles();

        Process bryce = null;
        string mounted = null;
        if (args.Length >= 1)
        {
            string exe = args[0];
            if (!File.Exists(exe)) { MessageBox.Show("Not found: " + exe, "BryceScale"); return 2; }
            mounted = MountDisc(exe);
            bryce = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true });
            if (bryce != null) N.AllowSetForegroundWindow(bryce.Id); // pass our right to come to the front on to Bryce
        }
        else
        {
            foreach (var name in new[] { "Bryce4", "Bryce 3D" })
            {
                var found = Process.GetProcessesByName(name);
                if (found.Length > 0) { bryce = found[0]; break; }
            }
            if (bryce == null) { MessageBox.Show("Start Bryce first, or pass the path to Bryce's exe.", "BryceScale"); return 2; }
        }

        var overlay = new Overlay(bryce);
        try { return Run(overlay, bryce, args); }
        finally
        {
            // even if scaling stops early, Bryce keeps its disc until it closes
            if (mounted != null && bryce != null) bryce.WaitForExit();
            if (mounted != null) PowerShell("Dismount-DiskImage -ImagePath '" + mounted.Replace("'", "''") + "' | Out-Null");
        }
    }

    // Bryce wants its CD in the drive (Bryce 4's CD check after registering, and the content libraries).
    // Setup leaves disc.txt with the path of the user's own ISO; mount it while Bryce runs if it isn't already.
    static string MountDisc(string exe)
    {
        string note = Path.Combine(Path.GetDirectoryName(exe), "disc.txt");
        if (!File.Exists(note)) return null;
        string iso = File.ReadAllText(note).Trim();
        if (!File.Exists(iso)) return null; // moved or deleted: start Bryce anyway, it says what it misses
        string q = iso.Replace("'", "''");
        string r = PowerShell("if (-not (Get-DiskImage -ImagePath '" + q + "').Attached) { Mount-DiskImage -ImagePath '" + q + "' | Out-Null; 'mounted' }");
        return r.Trim() == "mounted" ? iso : null; // only dismount later what we mounted
    }

    static string PowerShell(string command)
    {
        var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command -") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        using (var p = Process.Start(psi))
        {
            p.StandardInput.WriteLine(command); p.StandardInput.Close();
            string output = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            return output;
        }
    }

    static int Run(Overlay overlay, Process bryce, string[] args)
    {
        if (!overlay.Begin()) return 3;
        // Bryce can open behind other windows (started from Setup or a slow shortcut); the scaler only shows while it is in front
        bryce.Refresh();
        if (args.Length >= 1 && bryce.MainWindowHandle != IntPtr.Zero) N.SetForegroundWindow(bryce.MainWindowHandle);
        try { Application.Run(); }
        finally { overlay.Shutdown(); }
        return 0;
    }
}
