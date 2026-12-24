using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SquadTunes
{
    // One sound of the board: a picture, a name and its shortcut. A click plays; the corner opens the editor.
    sealed class ClipTile : Button
    {
        public Image Picture;
        public string Shortcut = "";
        public bool Clash; // the shortcut is used by another program too
        public event EventHandler Edit;
        float progress = -1;
        bool hover, corner;
        public ClipTile() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; }

        // From 0 to 1 while playing, otherwise -1.
        public void ShowProgress(float p)
        {
            p = p < 0 ? -1 : (float)Math.Round(p * 60) / 60;
            if (p != progress) { progress = p; Invalidate(); }
        }

        int PictureHeight { get { return Width * 9 / 16; } }
        Rectangle Corner { get { int s = Look.S(28); return new Rectangle(Look.Rtl ? 0 : Width - s, 0, s, s); } }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = corner = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseMove(MouseEventArgs e) { bool c = Corner.Contains(e.Location); if (c != corner) { corner = c; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right && Edit != null) Edit(this, e);
            base.OnMouseUp(e);
        }
        protected override void OnClick(EventArgs e)
        {
            var m = e as MouseEventArgs;
            if (m != null && Corner.Contains(m.Location) && Edit != null) Edit(this, e); else base.OnClick(e);
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.F2 && Edit != null) { e.Handled = true; Edit(this, e); } else base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            var g = e.Graphics;
            var all = new RectangleF(0, 0, Width - 1, Height - 1);
            int h = PictureHeight;
            using (var shape = Look.Round(all, Look.S(10)))
            {
                using (var b = new SolidBrush(hover ? Look.Raised : Look.Panel)) g.FillPath(b, shape);
                g.SetClip(shape);
                DrawPicture(g, new Rectangle(0, 0, Width, h), Picture, Text, Font);
                if (progress >= 0)
                {
                    using (var b = new SolidBrush(Look.Raised)) g.FillRectangle(b, 0, h - Look.S(5), Width, Look.S(5));
                    using (var b = new SolidBrush(Look.Live)) { float w = Width * progress; g.FillRectangle(b, Look.Rtl ? Width - w : 0, h - Look.S(5), w, Look.S(5)); }
                }
                g.ResetClip();
                if (progress >= 0) using (var pen = new Pen(Look.Live, Look.S(2))) g.DrawPath(pen, shape);
            }
            int pad = Look.S(8);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(pad, h + Look.S(3), Width - 2 * pad, Look.S(23)), Look.Text, Look.Flags(false));
            using (var small = Look.Font(12, false)) TextRenderer.DrawText(g, Shortcut, small, new Rectangle(pad, h + Look.S(25), Width - 2 * pad, Look.S(18)), Clash ? Look.Live : Look.Dim, Look.Flags(false) & ~TextFormatFlags.RightToLeft);
            var c = Corner; c.Inflate(-Look.S(3), -Look.S(3));
            Look.Fill(g, c, Look.S(6), corner ? Look.Live : Color.FromArgb(190, Look.Back));
            float d = Look.S(3);
            for (int i = -1; i < 2; i++) Look.Fill(g, new RectangleF(c.X + c.Width / 2f - d / 2 + i * d * 1.8f, c.Y + c.Height / 2f - d / 2, d, d), d / 2, corner ? Look.Ink : Look.Text);
            Look.Focus(g, this, Look.S(10));
        }

        // Without a picture: a calm colour of its own and the first letter.
        public static void DrawPicture(Graphics g, Rectangle r, Image picture, string name, Font font)
        {
            if (picture != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(picture, r); return; }
            Color[] colors = { Color.FromArgb(58, 78, 96), Color.FromArgb(92, 62, 74), Color.FromArgb(56, 86, 74), Color.FromArgb(94, 78, 52), Color.FromArgb(74, 66, 100) };
            int sum = 0; foreach (char c in name) sum += c;
            using (var b = new SolidBrush(colors[sum % colors.Length])) g.FillRectangle(b, r);
            string first = name.Trim() == "" ? "♪" : System.Globalization.StringInfo.GetNextTextElement(name.Trim());
            using (var big = new Font(font.FontFamily, r.Height * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel)) TextRenderer.DrawText(g, first, big, r, Color.FromArgb(241, 239, 234), Look.Flags(true)); // on a dark colour in both looks
        }
    }

    // The drawing of a sound with a movable start and end. Time always runs from left to right.
    sealed class WaveView : Control
    {
        public const double MinLength = 0.2;
        const double Window = 90; // seconds shown at once
        float[] peaks = new float[0];
        float loudest = 1;
        double length, from, to, view, grab;
        int drag; // 1 start, 2 end, 3 both, 4 the strip below
        float cursor = -1;
        public event EventHandler Changed;
        public WaveView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            TabStop = true; AccessibleRole = AccessibleRole.Slider;
        }

        public double From { get { return from; } }
        public double To { get { return to; } }

        public void Show(float[] peaks, double length) { this.peaks = peaks; this.length = Math.Max(length, 0.01); loudest = 0.05f; foreach (float p in peaks) loudest = Math.Max(loudest, p); Invalidate(); }
        public void Select(double a, double b)
        {
            from = Math.Max(0, Math.Min(a, length - MinLength)); to = Math.Max(from + MinLength, Math.Min(Math.Min(b, length), from + ClipStore.MaxSeconds));
            if (from < view || from > view + Seen) view = Math.Max(0, Math.Min(from - Seen * 0.1, length - Seen));
            Invalidate();
        }
        // Where the listening is now, in the chosen part; below 0 when silent.
        public void ShowCursor(float p) { if (p != cursor) { cursor = p; Invalidate(); } }

        double Seen { get { return Math.Min(length, Window); } }
        bool Strip { get { return length > Window; } }
        int WaveHeight { get { return Strip ? Height - Look.S(34) : Height; } }
        double At(int x) { return view + Seen * x / Width; }
        float X(double t) { return (float)((t - view) / Seen * Width); }

        void Change(double a, double b)
        {
            from = a; to = b; AccessibleDescription = from.ToString("0.0") + " - " + to.ToString("0.0");
            Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty);
        }
        void MoveStart(double t) { t = Math.Max(0, Math.Min(t, length - MinLength)); Change(t, Math.Max(t + MinLength, Math.Min(to, t + ClipStore.MaxSeconds))); }
        void MoveEnd(double t) { t = Math.Max(MinLength, Math.Min(t, length)); Change(Math.Min(t - MinLength, Math.Max(from, t - ClipStore.MaxSeconds)), t); }
        void MoveBoth(double t) { double n = to - from; t = Math.Max(0, Math.Min(t, length - n)); Change(t, t + n); }

        int Part(MouseEventArgs e)
        {
            if (Strip && e.Y >= WaveHeight) return 4;
            float a = Math.Abs(e.X - X(from)), b = Math.Abs(e.X - X(to));
            if (Math.Min(a, b) <= Look.S(9)) return a < b || (a == b && e.X < X(from)) ? 1 : 2;
            return 3;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button != MouseButtons.Left || length <= 0.01) return;
            drag = Part(e);
            if (drag == 3) { double t = At(e.X); if (t < from || t > to) MoveBoth(t); grab = t - from; }
            Follow(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag != 0) { Follow(e); return; }
            int p = Part(e); Cursor = p == 1 || p == 2 ? Cursors.SizeWE : Cursors.Hand;
        }
        void Follow(MouseEventArgs e)
        {
            if (drag == 1) MoveStart(At(e.X)); else if (drag == 2) MoveEnd(At(e.X)); else if (drag == 3) MoveBoth(At(e.X) - grab);
            else if (drag == 4) { view = Math.Max(0, Math.Min(length * e.X / Width - Seen / 2, length - Seen)); Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { drag = 0; }
        protected override void OnMouseCaptureChanged(EventArgs e) { drag = 0; base.OnMouseCaptureChanged(e); }
        protected override bool IsInputKey(Keys k) { k &= Keys.KeyCode; return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            double step = e.KeyCode == Keys.Left ? -0.1 : e.KeyCode == Keys.Right ? 0.1 : 0;
            if (step != 0) { if (e.Shift) MoveEnd(to + step); else MoveStart(from + step); }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        void DrawPeaks(Graphics g, double start, double seen, int top, int height, Func<double, Color> color)
        {
            int bar = Look.S(2), step = Look.S(3);
            using (var b = new SolidBrush(Look.Dim))
                for (int x = 0; x < Width; x += step)
                {
                    double t = start + seen * x / Width;
                    int i = (int)(t * MediaFile.PeakRate), end = Math.Min(peaks.Length, Math.Max(i + 1, (int)((t + seen * step / Width) * MediaFile.PeakRate)));
                    float p = 0;
                    for (; i < end; i++) p = Math.Max(p, peaks[i]);
                    int h = Math.Max(bar, (int)(p / loudest * (height - Look.S(6))));
                    b.Color = color(t);
                    g.FillRectangle(b, x, top + (height - h) / 2, bar, h);
                }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Look.Back);
            int h = WaveHeight; float a = X(from), b = X(to);
            using (var br = new SolidBrush(Look.Raised)) g.FillRectangle(br, a, 0, b - a, h);
            DrawPeaks(g, view, Seen, 0, h, delegate(double t) { return t >= from && t <= to ? Look.Live : Look.Dim; });
            using (var br = new SolidBrush(Look.Text))
            {
                int w = Look.S(3), k = Look.S(11);
                g.FillRectangle(br, a - w / 2f, 0, w, h); g.FillRectangle(br, b - w / 2f, 0, w, h);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(br, a - k / 2f, h / 2f - k / 2f, k, k); g.FillEllipse(br, b - k / 2f, h / 2f - k / 2f, k, k);
                g.SmoothingMode = SmoothingMode.None;
                if (cursor >= 0) g.FillRectangle(br, a + (b - a) * cursor, 0, Look.S(1.5f), h);
            }
            if (Strip)
            {
                int top = h + Look.S(8), height = Height - top;
                float x = (float)(view / length * Width), w = Math.Max(Look.S(6), (float)(Seen / length * Width));
                using (var br = new SolidBrush(Look.Raised)) g.FillRectangle(br, x, top, w, height);
                DrawPeaks(g, 0, length, top, height, delegate(double t) { return t >= from && t <= to ? Look.Live : Look.Dim; });
            }
            if (Focused) using (var pen = new Pen(Look.Text, Look.S(1.5f))) g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
        }
    }

    sealed class PictureView : Control
    {
        public Image Picture;
        public PictureView() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false); TabStop = false; AccessibleRole = AccessibleRole.Graphic; }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            using (var shape = Look.Round(new RectangleF(0, 0, Width - 1, Height - 1), Look.S(8))) { e.Graphics.SetClip(shape); ClipTile.DrawPicture(e.Graphics, ClientRectangle, Picture, Text, Font); }
        }
    }
}
