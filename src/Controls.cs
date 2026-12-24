using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SquadTunes
{
    static class Look
    {
        public static Color Back, Panel, Line, Raised, Text, Dim, Live, Ink, Good;
        public static bool Dark;
        static Look() { Use(true); }
        public static void Use(bool dark)
        {
            Dark = dark;
            int[] c = dark ? new[] { 0x121417, 0x1c1f23, 0x282c31, 0x32373d, 0xf1efea, 0xa0a5a8, 0xff6b4a, 0x1c0e0a, 0x4ede8c }
                : new[] { 0xf3f1ed, 0xffffff, 0xdcd8d1, 0xe4e0d9, 0x1c1f23, 0x595e62, 0xc43a18, 0xffffff, 0x0b7540 };
            Back = Of(c[0]); Panel = Of(c[1]); Line = Of(c[2]); Raised = Of(c[3]); Text = Of(c[4]); Dim = Of(c[5]); Live = Of(c[6]); Ink = Of(c[7]); Good = Of(c[8]);
        }
        static Color Of(int c) { return Color.FromArgb(255, c >> 16, c >> 8 & 255, c & 255); }
        public static float Scale = 1f;
        public static bool Rtl = true;
        public static int S(float v) { return (int)Math.Round(v * Scale); }
        public static Font Font(float px, bool bold) { return new Font("Segoe UI", px * Scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static void Fill(Graphics g, RectangleF r, float radius, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var p = Round(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }
        public static void Switch(Graphics g, int x, int y, int w, int h, bool on, Color off)
        {
            Fill(g, new RectangleF(x, y, w, h), h / 2f, on ? Live : off);
            float d = h - S(6);
            Fill(g, new RectangleF(on != Rtl ? x + w - d - S(3) : x + S(3), y + S(3), d, d), d / 2, on ? Ink : Dim);
        }
        public static void Focus(Graphics g, Control c, float radius)
        {
            if (!c.Focused) return;
            using (var p = Round(new RectangleF(1, 1, c.Width - 3, c.Height - 3), radius)) using (var pen = new Pen(Text, S(1.5f))) g.DrawPath(pen, p);
        }
        public static TextFormatFlags Flags(bool center)
        {
            var f = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (center) f |= TextFormatFlags.HorizontalCenter; else if (Rtl) f |= TextFormatFlags.Right;
            if (Rtl) f |= TextFormatFlags.RightToLeft;
            return f;
        }
        public static void Prepare(PaintEventArgs e, Color back) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.Clear(back); }
    }

    sealed class FlatButton : Button
    {
        public Color Fill = Look.Raised, Ink = Look.Text;
        public float Corner = 8;
        // From 0 to 1, drawn as sound moving inside the button. Below 0: a plain button.
        float level = -1;
        bool hover, down;
        public void ShowLevel(float peak)
        {
            float db = peak < 0 ? -1 : peak < 0.001f ? 0 : 1 + (float)Math.Log10(peak) / 3, v = db < 0 ? -1 : (float)Math.Round(Math.Min(1, db) * 20) / 20;
            if (v == level) return; // repaint only on visible change
            level = v; Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        public FlatButton() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            Look.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Look.S(Corner), down ? ControlPaint.Dark(Fill, 0.02f) : hover && Enabled ? ControlPaint.Light(Fill, 0.15f) : Fill);
            if (level >= 0) DrawBars(e.Graphics);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? Ink : Look.Dim, Look.Flags(true));
            Look.Focus(e.Graphics, this, Look.S(Corner));
        }
        // The bars of the logo, on both sides of the text.
        void DrawBars(Graphics g)
        {
            float[] shape = { 0.45f, 0.8f, 1f, 0.7f, 0.9f, 0.5f };
            float bar = Look.S(4), gap = Look.S(5), max = Height * 0.55f;
            for (int i = 0; i < shape.Length; i++)
            {
                float h = Math.Max(bar, max * shape[i] * level), x = Look.S(22) + i * (bar + gap);
                Look.Fill(g, new RectangleF(x, (Height - h) / 2, bar, h), bar / 2, Look.Live);
                Look.Fill(g, new RectangleF(Width - x - bar, (Height - h) / 2, bar, h), bar / 2, Look.Live);
            }
        }
    }

    // Two-way switch with a label. Based on CheckBox so keyboard and screen readers work.
    sealed class Toggle : CheckBox
    {
        public Toggle() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = false; Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            int w = Look.S(38), h = Look.S(20), x = Look.Rtl ? Look.S(4) : Width - w - Look.S(5), y = (Height - h) / 2;
            Look.Switch(e.Graphics, x, y, w, h, Checked, Look.Raised);
            var r = Look.Rtl ? new Rectangle(w + Look.S(16), 0, Width - w - Look.S(20), Height) : new Rectangle(Look.S(4), 0, Width - w - Look.S(20), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, r, Look.Text, Look.Flags(false));
            Look.Focus(e.Graphics, this, Look.S(6));
        }
    }

    sealed class Choice : RadioButton
    {
        public Choice() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = false; Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            if (Checked) Look.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Look.S(7), Look.Text);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Checked ? Look.Back : Look.Dim, Look.Flags(true));
            if (!Checked) Look.Focus(e.Graphics, this, Look.S(7));
        }
    }

    // Volume slider with the live sound level drawn inside its track.
    sealed class Slider : Control
    {
        float value;
        int shownLevel = -1;
        float level;
        public float Min, Max = 1f;
        public event EventHandler Changed;
        public Slider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Slider;
        }
        public float Value
        {
            get { return value; }
            set { this.value = Math.Max(Min, Math.Min(Max, value)); AccessibleDescription = Math.Round(this.value * 100) + "%"; Invalidate(); }
        }
        public void ShowLevel(float peak)
        {
            float db = peak < 0.001f ? 0 : 1 + (float)Math.Log10(peak) / 3;
            int step = (int)(Math.Min(1, Math.Max(0, db)) * 60);
            if (step == shownLevel) return; // repaint only on visible change
            shownLevel = step; level = step / 60f; Invalidate();
        }
        void Set(float v) { Value = v; if (Changed != null) Changed(this, EventArgs.Empty); }
        int Pad { get { return Look.S(10); } }
        void FromMouse(int x) { float p = (x - Pad) / (float)(Width - 2 * Pad); Set((Look.Rtl ? 1 - p : p) * Max); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) FromMouse(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) FromMouse(e.X); }
        protected override void OnMouseWheel(MouseEventArgs e) { Set(value + Math.Sign(e.Delta) * 0.05f); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int side = Look.Rtl ? -1 : 1;
            if (e.KeyCode == Keys.Up) Set(value + 0.05f);
            else if (e.KeyCode == Keys.Down) Set(value - 0.05f);
            else if (e.KeyCode == Keys.Right) Set(value + 0.05f * side);
            else if (e.KeyCode == Keys.Left) Set(value - 0.05f * side);
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            float w = Width - 2 * Pad, h = Look.S(6), y = (Height - h) / 2f, p = value / Max;
            Look.Fill(e.Graphics, new RectangleF(Pad, y, w, h), h / 2, Look.Raised);
            Look.Fill(e.Graphics, new RectangleF(Look.Rtl ? Pad + w * (1 - p) : Pad, y, w * p, h), h / 2, Look.Dim);
            Look.Fill(e.Graphics, new RectangleF(Look.Rtl ? Pad + w * (1 - level * p) : Pad, y, w * level * p, h), h / 2, Look.Live);
            float d = Look.S(16), x = Pad + w * (Look.Rtl ? 1 - p : p) - d / 2;
            Look.Fill(e.Graphics, new RectangleF(x, (Height - d) / 2f, d, d), d / 2, Look.Text);
            if (Focused) using (var pen = new Pen(Look.Live, Look.S(2))) e.Graphics.DrawEllipse(pen, x, (Height - d) / 2f, d, d);
        }
    }

    sealed class Label2 : Control
    {
        public bool Center;
        public Label2() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false); TabStop = false; ForeColor = Look.Text; AccessibleRole = AccessibleRole.StaticText; }
        public bool Wrap;
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            var f = Look.Flags(Center);
            if (Wrap) f = (f & ~(TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis)) | TextFormatFlags.WordBreak;
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, f);
        }
    }

    sealed class Card : Panel
    {
        public Card() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true); BackColor = Look.Panel; }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            Look.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Look.S(12), Look.Line);
            Look.Fill(e.Graphics, new RectangleF(1, 1, Width - 3, Height - 3), Look.S(11), BackColor);
        }
    }

    // Programs with a switch on each row. Any number can be on.
    sealed class ProgramList : ListBox
    {
        public Func<ProgramInfo, Image> IconOf;
        public Func<ProgramInfo, bool> IsOn;
        public Func<ProgramInfo, string> Note;
        public Func<ProgramInfo, Color> NoteInk;
        public Action<ProgramInfo> Switched;
        public Func<ProgramInfo, bool> HasHelp; // draws a "?" that opens help for this program
        public Action<ProgramInfo> Help;
        public string EmptyText = "";
        int hover = -1;

        public ProgramList()
        {
            DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; BackColor = Look.Panel; ForeColor = Look.Text; IntegralHeight = false; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }

        void Switch(int i) { if (i < 0 || i >= Items.Count || Switched == null) return; Switched((ProgramInfo)Items[i]); Invalidate(); }
        int At(Point p) { int i = IndexFromPoint(p); return i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(p) ? i : -1; }
        void Hover(int i)
        {
            if (i == hover) return;
            int old = hover; hover = i;
            if (old >= 0 && old < Items.Count) Invalidate(GetItemRectangle(old));
            if (i >= 0) Invalidate(GetItemRectangle(i));
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; int i = At(e.Location); if (i >= 0 && Asks(i) && HelpBox(GetItemRectangle(i)).Contains(e.Location)) Help((ProgramInfo)Items[i]); else Switch(i); }
        bool Asks(int i) { return HasHelp != null && HasHelp((ProgramInfo)Items[i]); }
        // The whole height is clickable, so that the small circle is easy to hit.
        static int NoteWidth { get { return Look.Rtl ? 84 : 98; } } // "Not connected" is longer than the Hebrew text
        static Rectangle HelpBox(Rectangle r) { int w = Look.S(30), x = Look.S(12 + 34 + 10 + NoteWidth); return new Rectangle(Look.Rtl ? r.X + x : r.Right - x - w, r.Y, w, r.Height); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Hover(At(e.Location)); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(-1); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Switch(SelectedIndex); e.Handled = true; }
            if (e.KeyCode == Keys.F1 && SelectedIndex >= 0 && Asks(SelectedIndex)) { Help((ProgramInfo)Items[SelectedIndex]); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F || Items.Count > 0 || EmptyText == "") return;
            using (var g = CreateGraphics()) TextRenderer.DrawText(g, EmptyText, Font, ClientRectangle, Look.Dim, Look.Flags(true));
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var g = e.Graphics;
            var p = (ProgramInfo)Items[e.Index];
            bool on = IsOn != null && IsOn(p);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.Bounds;
            if (on || e.Index == hover) Look.Fill(g, new RectangleF(r.X + Look.S(2), r.Y + 1, r.Width - Look.S(4), r.Height - 3), Look.S(8), on ? Look.Raised : Look.Line);
            int icon = Look.S(22), pad = Look.S(12), sw = Look.S(34), sh = Look.S(18), note = Look.S(NoteWidth);
            int ix = Look.Rtl ? r.Right - pad - icon : r.X + pad, iy = r.Y + (r.Height - icon) / 2 - 1;
            Image img = IconOf == null ? null : IconOf(p);
            if (img != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(img, ix, iy, icon, icon); }
            else
            {
                Look.Fill(g, new RectangleF(ix, iy, icon, icon), Look.S(6), on ? Look.Line : Look.Raised);
                TextRenderer.DrawText(g, p.Name.Substring(0, 1), Font, new Rectangle(ix, iy, icon, icon), Look.Dim, Look.Flags(true));
            }
            int sx = Look.Rtl ? r.X + pad : r.Right - pad - sw;
            Look.Switch(g, sx, r.Y + (r.Height - sh) / 2 - 1, sw, sh, on, on ? Look.Panel : Look.Raised);
            int nx = Look.Rtl ? sx + sw + Look.S(10) : sx - Look.S(10) - note;
            var f = Look.Flags(false) & ~TextFormatFlags.Right;
            if (!Look.Rtl) f |= TextFormatFlags.Right;
            if (Note != null) TextRenderer.DrawText(g, Note(p), Font, new Rectangle(nx, r.Y, note, r.Height - 2), NoteInk == null ? Look.Dim : NoteInk(p), f);
            if (Asks(e.Index))
            {
                var box = HelpBox(r); int d = Look.S(20); note += box.Width; if (!Look.Rtl) nx -= box.Width;
                var circle = new Rectangle(box.X + (box.Width - d) / 2, r.Y + (r.Height - d) / 2 - 1, d, d);
                Look.Fill(g, circle, d / 2f, Look.Line); TextRenderer.DrawText(g, "?", Font, circle, NoteInk == null ? Look.Text : NoteInk(p), Look.Flags(true));
            }
            int left = Look.Rtl ? nx + note + Look.S(4) : ix + icon + pad, right = Look.Rtl ? ix - pad : nx - Look.S(4);
            TextRenderer.DrawText(g, p.Name, Font, new Rectangle(left, r.Y, right - left, r.Height - 2), Look.Text, Look.Flags(false));
            if ((e.State & DrawItemState.Selected) != 0 && Focused && ShowFocusCues)
                using (var path = Look.Round(new RectangleF(r.X + Look.S(2), r.Y + 1, r.Width - Look.S(5), r.Height - 4), Look.S(8))) using (var pen = new Pen(Look.Text, Look.S(1.5f))) g.DrawPath(pen, path);
        }
    }
}