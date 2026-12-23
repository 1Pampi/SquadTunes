using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SquadTunes
{
    static class Look
    {
        public static readonly Color Back = Color.FromArgb(22, 24, 26), Panel = Color.FromArgb(32, 35, 38), Raised = Color.FromArgb(46, 50, 54),
            Text = Color.FromArgb(241, 239, 234), Dim = Color.FromArgb(160, 165, 168), Live = Color.FromArgb(255, 107, 74), Ink = Color.FromArgb(28, 14, 10);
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
        bool hover;
        public FlatButton() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            Look.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Look.S(Corner), hover && Enabled ? ControlPaint.Light(Fill, 0.15f) : Fill);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? Ink : Look.Dim, Look.Flags(true));
            Look.Focus(e.Graphics, this, Look.S(Corner));
        }
    }

    // Two-way switch with a label. Based on CheckBox so keyboard and screen readers work.
    sealed class Toggle : CheckBox
    {
        public Toggle() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = false; Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            int w = Look.S(38), h = Look.S(20), x = Look.Rtl ? Look.S(4) : Width - w - Look.S(5), y = (Height - h) / 2;
            Look.Fill(e.Graphics, new RectangleF(x, y, w, h), h / 2f, Checked ? Look.Live : Look.Raised);
            float d = h - Look.S(6);
            bool right = Checked != Look.Rtl;
            Look.Fill(e.Graphics, new RectangleF(right ? x + w - d - Look.S(3) : x + Look.S(3), y + Look.S(3), d, d), d / 2, Checked ? Look.Ink : Look.Dim);
            var r = Look.Rtl ? new Rectangle(w + Look.S(16), 0, Width - w - Look.S(20), Height) : new Rectangle(Look.S(4), 0, Width - w - Look.S(20), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, r, Look.Text, Look.Flags(false));
            Look.Focus(e.Graphics, this, Look.S(6));
        }
    }

    sealed class Choice : RadioButton
    {
        public Choice() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = false; Cursor = Cursors.Hand; }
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
        public float Max = 1f;
        public event EventHandler Changed;
        public Slider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Slider;
        }
        public float Value
        {
            get { return value; }
            set { this.value = Math.Max(0, Math.Min(Max, value)); AccessibleDescription = Math.Round(this.value * 100) + "%"; Invalidate(); }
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
        public Label2() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false); TabStop = false; ForeColor = Look.Text; AccessibleRole = AccessibleRole.StaticText; }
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
        public Card() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); BackColor = Look.Panel; }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Look.Prepare(e, Parent.BackColor);
            Look.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Look.S(10), BackColor);
        }
    }

    sealed class ProgramList : ListBox
    {
        public string PlayingText = "";
        public Func<ProgramInfo, Image> IconOf;
        public ProgramList()
        {
            DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; BackColor = Look.Panel; ForeColor = Look.Text; IntegralHeight = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var p = (ProgramInfo)Items[e.Index];
            bool on = (e.State & DrawItemState.Selected) != 0;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.Bounds;
            if (on) Look.Fill(e.Graphics, new RectangleF(r.X + Look.S(2), r.Y + 1, r.Width - Look.S(4), r.Height - 3), Look.S(7), Look.Raised);
            int icon = Look.S(20), pad = Look.S(12), tag = Look.S(92);
            int ix = Look.Rtl ? r.Right - pad - icon : r.X + pad, iy = r.Y + (r.Height - icon) / 2;
            Image img = IconOf == null ? null : IconOf(p);
            if (img != null) { e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic; e.Graphics.DrawImage(img, ix, iy, icon, icon); }
            else Look.Fill(e.Graphics, new RectangleF(ix, iy, icon, icon), Look.S(5), Look.Dim);
            int textWidth = r.Width - icon - pad * 3 - tag;
            var tr = new Rectangle(Look.Rtl ? r.X + pad + tag : ix + icon + pad, r.Y, textWidth, r.Height);
            TextRenderer.DrawText(e.Graphics, p.Name, Font, tr, Look.Text, Look.Flags(false));
            if (p.Playing)
            {
                var f = Look.Flags(false) & ~TextFormatFlags.Right;
                if (!Look.Rtl) f |= TextFormatFlags.Right;
                TextRenderer.DrawText(e.Graphics, PlayingText, Font, new Rectangle(Look.Rtl ? r.X + pad : r.Right - pad - tag, r.Y, tag, r.Height), Look.Live, f);
            }
            if (on && Focused && ShowFocusCues) Look.Focus(e.Graphics, this, 0);
        }
    }
}
