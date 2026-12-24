using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SquadTunes
{
    // Fits the pages to any window: half a screen, a quarter, a narrow strip or all of it. Also follows the light or dark look of Windows.
    // Every control keeps its place in a drawing of W x H; from that drawing its real place is counted.
    sealed partial class MainForm
    {
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int cmd);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();

        const int OneColumn = 758, Widest = 1160, Gap = 12;

        sealed class Spot
        {
            public RectangleF Place;                   // in the drawing
            public float Start = -1, End = -1;         // how much of the added width moves each side; below 0: the near half stays, the far half moves
            public bool Spread;                        // the inside is spread over the height
            public bool Lines;                         // a long text gets several lines in one column
            public float SlimHeight = -1;              // in one column
            public RectangleF? Slim;                   // the place inside a card in one column; no width means up to the edge
        }

        sealed class Plan
        {
            public readonly List<Control[]> Rows = new List<Control[]>(); // one column, from top to bottom
            public Control Grows;                                         // takes the free height
            public float[][] Squeeze = new float[0][];                    // from, to, how much can be saved there
        }

        readonly ConditionalWeakTable<Control, Spot> spots = new ConditionalWeakTable<Control, Spot>();
        readonly Dictionary<Panel, Plan> plans = new Dictionary<Panel, Plan>();
        Size area;
        bool arranging;

        Spot SpotOf(Control c) { Spot s; return spots.TryGetValue(c, out s) ? s : null; }
        T1 Share<T1>(T1 c, float start, float end) where T1 : Control { var s = SpotOf(c); s.Start = start; s.End = end; return c; }
        T1 Slim<T1>(T1 c, float height) where T1 : Control { SpotOf(c).SlimHeight = height; return c; }
        T1 Slim<T1>(T1 c, float x, float y, float w, float h) where T1 : Control { SpotOf(c).Slim = new RectangleF(x, y, w, h); return c; }

        Label2 Lines(Label2 c) { SpotOf(c).Lines = true; return c; }

        static float Part(float v, float from, float to) { return Math.Max(0, Math.Min(1, (v - from) / (to - from))); }

        void ArrangeShown() { foreach (var p in new[] { main, options, phone, help, board, editor }) if (p != null && p.Visible) Arrange(p); }

        void Arrange(Panel page)
        {
            Plan plan;
            if (arranging || page == null || page.Controls.Count == 0 || !plans.TryGetValue(page, out plan)) return;
            arranging = true;
            page.SuspendLayout();
            float w = page.Width / Look.Scale, h = page.Height / Look.Scale, bar = SystemInformation.VerticalScrollBarWidth / Look.Scale;
            bool one = w < OneColumn;
            float total = one ? Column(page, plan, w, h, 0, false) : H - Saved(plan);
            bool scroll = total > h + 0.5f;
            var at = scroll ? page.AutoScrollPosition : Point.Empty;
            if (!scroll) { page.AutoScrollPosition = Point.Empty; page.AutoScroll = false; page.AutoScrollMinSize = Size.Empty; }
            if (scroll) w -= bar;
            if (one) Column(page, plan, w, h, at.Y, true);
            else
            {
                float across = Math.Min(w, Widest), left = (w - across) / 2, dx = across - W, tall = Math.Max(h, total);
                foreach (Control c in page.Controls)
                {
                    var s = SpotOf(c); if (s == null) continue;
                    float x0 = Across(s.Place.X, s.Place.Bottom, dx), x1 = Across(s.Place.Right, s.Place.Bottom, dx), y0 = Down(plan, s.Place.Y, tall), y1 = Down(plan, s.Place.Bottom, tall);
                    Set(c, new RectangleF(left + x0, y0, x1 - x0, y1 - y0), w, at.Y, false);
                }
            }
            // Only now, when nothing is wider than the page, so that no bar appears below.
            if (scroll) { page.AutoScroll = true; page.AutoScrollMinSize = new Size(0, Look.S(total)); }
            page.ResumeLayout();
            arranging = false;
        }

        // Both columns get the same part of the added width. Buttons of the title line keep their size.
        static float Across(float x, float bottom, float dx)
        {
            if (bottom <= 66) return x + (x > W / 2 ? dx : 0);
            return x + dx * (0.5f * Part(x, M, M + Col) + 0.5f * Part(x, Second, W - M));
        }

        static float Saved(Plan p) { float all = 0; foreach (var s in p.Squeeze) all += s[2]; return all; }

        // A higher window: the lists grow. A lower one: they shrink first, together with the empty space.
        static float Down(Plan p, float y, float h)
        {
            if (h >= H) return p.Grows != null && y > 240 ? y + h - H : y;
            float part = Math.Min(1, (H - h) / Math.Max(1, Saved(p))), less = 0;
            foreach (var s in p.Squeeze) less += s[2] * part * Part(y, s[0], s[1]);
            return y - less;
        }

        // One column. Returns its height; the places change only when asked.
        float Column(Panel page, Plan plan, float w, float h, int at, bool place)
        {
            float free = 0, y;
            if (place) free = Math.Max(0, h - Column(page, plan, w, h, 0, false));
            if (page == main)
            {
                y = 118;
                if (place) foreach (Control c in page.Controls)
                {
                    var r = SpotOf(c).Place;
                    if (r.Bottom > 66) continue;
                    if (c is FlatButton) continue;
                    Set(c, new RectangleF(r.X, r.Y, r.X > M ? w - M - r.X : r.Width, r.Height), w, at, true);
                }
                if (place) Row(titleButtons, w, 70, 36, at);
            }
            else
            {
                y = 70;
                if (place) foreach (Control c in page.Controls)
                {
                    var r = SpotOf(c).Place;
                    if (r.Bottom <= 66) Set(c, r.X > W / 2 ? new RectangleF(r.X + w - W, r.Y, r.Width, r.Height) : new RectangleF(r.X, r.Y, w - 2 * M - 112, r.Height), w, at, true);
                }
            }
            foreach (var row in plan.Rows)
            {
                float high = 0;
                foreach (var c in row) high = Math.Max(high, SlimHeight(c, w - 2 * M));
                if (Array.IndexOf(row, plan.Grows) >= 0) high += free;
                if (place) Row(row, w, y, high, at);
                y += high + Gap;
            }
            return y + M - Gap;
        }

        void Row(Control[] row, float w, float y, float high, int at)
        {
            float each = (w - 2 * M - 8 * (row.Length - 1)) / row.Length;
            for (int i = 0; i < row.Length; i++) Set(row[i], new RectangleF(M + i * (each + 8), y, each, high), w, at, true);
        }

        float SlimHeight(Control c, float wide)
        {
            var s = SpotOf(c);
            if (c == fixCard) // its text needs more lines there
                return 54 + TextRenderer.MeasureText(fixText.Text, fixText.Font, new Size(Look.S(wide - 32), 10000), Look.Flags(false) & ~(TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis) | TextFormatFlags.WordBreak).Height / Look.Scale;
            return s.SlimHeight >= 0 ? s.SlimHeight : s.Place.Height;
        }

        // r is counted from the reading side; w is the width it lies in.
        void Set(Control c, RectangleF r, float w, int at, bool one)
        {
            int left = Look.S(r.X), right = Look.S(r.Right), top = Look.S(r.Y), bottom = Look.S(r.Bottom);
            c.SetBounds(Look.Rtl ? Look.S(w) - right : left, top + at, right - left, bottom - top);
            if (c == shelf) { PlaceTiles(); return; }
            if (SpotOf(c).Lines) ((Label2)c).Wrap = one;
            if (!(c is Panel)) return;
            var s = SpotOf(c);
            float dx = r.Width - s.Place.Width, dy = r.Height - s.Place.Height;
            foreach (Control i in c.Controls)
            {
                var p = SpotOf(i); if (p == null) continue;
                var q = p.Place;
                if (one && p.Slim != null) { q = p.Slim.Value; if (q.Width == 0) q.Width = r.Width - 16 - q.X; Set(i, q, r.Width, 0, one); continue; }
                float a = p.Start >= 0 ? p.Start : q.X > s.Place.Width / 2 ? 1 : 0, b = p.End >= 0 ? p.End : q.Right > s.Place.Width / 2 ? 1 : 0;
                float x0 = q.X + dx * a, x1 = q.Right + dx * b, y0, y1;
                if (s.Spread) { float k = r.Height / s.Place.Height; y0 = q.Y * k; y1 = q.Bottom * k; }
                else { y0 = q.Y + (q.Y > s.Place.Height / 2 ? dy : 0); y1 = q.Bottom + (q.Bottom > s.Place.Height / 2 ? dy : 0); }
                var l = i as Label2; if (s.Spread && l != null && !l.Center) l.Wrap = one;
                Set(i, new RectangleF(x0, y0, x1 - x0, y1 - y0), r.Width, 0, one);
            }
        }

        // ---- the window's place and size --------------------------------------

        void RememberPlace()
        {
            // The title bar must stay reachable, also after a screen was disconnected.
            MinimumSize = SizeFromClientSize(new Size(Look.S(410), Look.S(360)));
            if (settings.Wide > 0 && settings.High > 0) Size = new Size(settings.Wide, settings.High);
            if (settings.X != int.MinValue)
            {
                var place = new Rectangle(settings.X, settings.Y, Width, Height);
                foreach (var screen in Screen.AllScreens)
                {
                    var room = screen.WorkingArea; room.Inflate(Look.S(12), Look.S(12)); // a window at the edge has an invisible frame outside
                    if (room.Contains(place)) { StartPosition = FormStartPosition.Manual; Location = place.Location; break; }
                }
            }
            if (StartPosition != FormStartPosition.Manual)
            {
                var room = Screen.PrimaryScreen.WorkingArea;
                Size = new Size(Math.Min(Width, room.Width), Math.Min(Height, room.Height));
            }
            area = ClientSize;
            if (settings.Full) WindowState = FormWindowState.Maximized;
        }

        void KeepPlace()
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            settings.Full = WindowState == FormWindowState.Maximized;
            var r = settings.Full ? RestoreBounds : Bounds;
            settings.X = r.X; settings.Y = r.Y; settings.Wide = r.Width; settings.High = r.Height;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized || ClientSize.Width == 0) { if (IsHandleCreated && musicSlider != null) SavePower(); return; }
            area = ClientSize;
            if (building || musicSlider == null) return;
            var all = new[] { main, options, phone, help, board, editor };
            foreach (var p in all) { p.SuspendLayout(); p.Bounds = new Rectangle(Point.Empty, area); }
            ArrangeShown();
            foreach (var p in all) p.ResumeLayout(p.Visible);
            if (IsHandleCreated) SavePower();
        }

        // ---- light and dark -----------------------------------------------------

        static bool SystemIsDark()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize")) return k == null || !(k.GetValue("AppsUseLightTheme") is int) || (int)k.GetValue("AppsUseLightTheme") == 0; }
            catch (System.Security.SecurityException) { return true; }
        }

        bool WantsDark { get { return settings.Theme == 0 ? SystemIsDark() : settings.Theme == 1; } }

        void UseLook()
        {
            Look.Use(WantsDark);
            BackColor = Look.Back; ForeColor = Look.Text;
            try { SetPreferredAppMode(Look.Dark ? 2 : 3); FlushMenuThemes(); } catch (EntryPointNotFoundException) { } // the menus too
            if (IsHandleCreated) PaintFrame();
        }

        void PaintFrame()
        {
            int on = Look.Dark ? 1 : 0, back = Look.Back.R | Look.Back.G << 8 | Look.Back.B << 16;
            DwmSetWindowAttribute(Handle, 20, ref on, 4);
            DwmSetWindowAttribute(Handle, 35, ref back, 4); // the title bar continues the window
        }

        void FollowLook()
        {
            if (WantsDark == Look.Dark) return;
            StopCapture(); UseLook(); Build();
        }

        static void ThemeBars(Control c) { SetWindowTheme(c.Handle, Look.Dark ? "DarkMode_Explorer" : "Explorer", null); }
    }
}
