using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>Base for custom-painted controls that must never steal focus.</summary>
    internal class FlatControl : Control
    {
        public FlatControl()
        {
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected static int S(int v) { return Theme.S(v); }

        /// <summary>Hands the outermost strip of the window back to the form so it can still be grabbed to resize.</summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_NCHITTEST && Parent is MainForm)
            {
                long lp = m.LParam.ToInt64();
                Point p = Parent.PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                int edge = S(5);
                if (p.X < edge || p.Y < edge || p.X >= Parent.ClientSize.Width - edge || p.Y >= Parent.ClientSize.Height - edge)
                {
                    m.Result = (IntPtr)(-1); // HTTRANSPARENT
                    return;
                }
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>Status sticker that bounces up over the bottom of whichever panel is showing.</summary>
    internal class Toast : IAnimated
    {
        readonly Control owner;
        readonly Timer timer = new Timer { Interval = 1700 };
        readonly Spring rise = new Spring(0, 320f, 19f);
        string text;
        bool success;

        public Toast(Control owner)
        {
            this.owner = owner;
            timer.Tick += (s, e) => { timer.Stop(); rise.Target = 0; Motion.Wake(); if (!Motion.Running) Clear(); };
            Motion.Add(this);
        }

        public void Show(string message, bool ok)
        {
            text = message;
            success = ok;
            rise.Target = 1;
            timer.Stop();
            timer.Start();
            Motion.Wake();
            owner.Invalidate();
        }

        void Clear() { text = null; rise.Snap(0); }

        public bool Step(float dt)
        {
            if (text == null || !rise.Step(dt)) return false;
            if (rise.Target == 0 && rise.Value < 0.02f) Clear();
            owner.Invalidate();
            return true;
        }

        public void ReleaseGraphics() { timer.Stop(); Clear(); }

        public void Paint(Graphics g, Theme t, int bottomInset)
        {
            if (string.IsNullOrEmpty(text)) return;
            int icon = Theme.S(16), gap = Theme.S(6), h = Theme.S(34);
            float textW = Gfx.FreeSize(g, text, Fonts.Sticker).Width;
            float w = Math.Min(owner.Width - Theme.S(20), textW + Theme.S(32) + icon + gap);
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(owner.Width / 2f, owner.Height - bottomInset - (h / 2f + Theme.S(12)) * rise.Value + h * (1 - rise.Value));
            g.RotateTransform(-2.5f + (1 - rise.Value) * 14f);
            var r = new RectangleF(-w / 2, -h / 2f, w, h);
            using (var shadow = Gfx.Round(new RectangleF(r.X + Theme.S(2), r.Y + Theme.S(3), r.Width, r.Height), Theme.S(9)))
            using (var b = new SolidBrush(success ? t.Deep : t.Danger)) g.FillPath(b, shadow);
            using (var body = Gfx.Round(r, Theme.S(9)))
            using (var b = new SolidBrush(t.Cream)) g.FillPath(b, body);
            Gfx.FreeText(g, success ? Glyphs.Check : Glyphs.Info, Fonts.Icon, t.Ink, r.X + Theme.S(16) + icon / 2f, 0);
            float left = r.X + Theme.S(16) + icon + gap, room = r.Right - Theme.S(12) - left;
            using (var b = new SolidBrush(t.Ink))
            using (var f = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var path = new GraphicsPath())
            {
                path.AddString(text, Fonts.Sticker.FontFamily, (int)Fonts.Sticker.Style, Gfx.EmSize(g, Fonts.Sticker), new RectangleF(left, -h / 2f, room, h), f);
                g.FillPath(b, path);
            }
            g.Restore(state);
        }
    }

    internal class GlyphButton : FlatControl, IAnimated
    {
        string glyph;
        bool hover, toggled;
        readonly Spring pop = new Spring(1f, 420f, 15f);
        public Font GlyphFont = Fonts.Icon;
        public Color? BgOverride;

        public GlyphButton(string glyph)
        {
            this.glyph = glyph;
            Cursor = Cursors.Hand;
            Size = new Size(S(32), S(32));
        }

        public string Glyph { get { return glyph; } set { glyph = value; Invalidate(); } }
        public bool Toggled { get { return toggled; } set { toggled = value; Invalidate(); } }

        /// <summary>Opts in to the bounce; only buttons on the main window have a running clock.</summary>
        public GlyphButton Bouncy() { Motion.Add(this); return this; }

        public bool Step(float dt)
        {
            if (!pop.Step(dt)) return false;
            Invalidate();
            return true;
        }

        public void ReleaseGraphics() { hover = false; pop.Snap(1f); }

        void Bounce(float target) { pop.Target = target; Motion.Wake(); Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Bounce(1.18f); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Bounce(1f); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Bounce(0.8f); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Bounce(hover ? 1.18f : 1f); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            Color bg = BgOverride ?? (Parent != null ? Parent.BackColor : t.Bg);
            g.Clear(bg);
            if (hover) Gfx.FillRound(g, t.SurfaceHover, ClientRectangle, t.SmallRadius);
            Color ink = toggled ? t.Accent : hover ? t.Text : t.SubText;
            if (pop.Value == 1f) { Gfx.Glyph(g, glyph, GlyphFont, ink, ClientRectangle); return; }
            g.TranslateTransform(Width / 2f, Height / 2f);
            g.ScaleTransform(pop.Value, pop.Value);
            Gfx.FreeText(g, glyph, GlyphFont, ink, 0, 0);
            g.ResetTransform();
        }
    }

    /// <summary>Glowing search pill with a cue banner, a clear button and the Ctrl K shortcut hint.</summary>
    internal class SearchBox : FlatControl, IAnimated
    {
        static readonly string[] Caps = { "Ctrl", "K" };

        public readonly TextBox Box = new TextBox();
        readonly GlyphButton clear = new GlyphButton(Glyphs.Clear);
        readonly Spring glow = new Spring(0, 240f, 18f), lens = new Spring(0, 300f, 10f);
        string placeholder = "";

        public SearchBox()
        {
            Box.BorderStyle = BorderStyle.None;
            Box.HandleCreated += (s, e) => ApplyPlaceholder();
            Box.TextChanged += (s, e) => { clear.Visible = Box.TextLength > 0; lens.Velocity += 5f; Motion.Wake(); Invalidate(); };
            Box.GotFocus += (s, e) => { glow.Target = 1; Motion.Wake(); Invalidate(); };
            Box.LostFocus += (s, e) => { glow.Target = 0; Motion.Wake(); Invalidate(); };
            clear.GlyphFont = Fonts.IconSmall;
            clear.Visible = false;
            clear.Click += (s, e) => Box.Clear();
            Controls.Add(Box);
            Controls.Add(clear);
            ApplyTheme();
            Motion.Add(this);
        }

        public void SetPlaceholder(string text)
        {
            placeholder = text ?? "";
            ApplyPlaceholder();
        }

        void ApplyPlaceholder()
        {
            if (Box.IsHandleCreated)
                Native.SendMessage(Box.Handle, Native.EM_SETCUEBANNER, (IntPtr)1, placeholder);
        }

        public void ApplyTheme()
        {
            BackColor = Theme.Current.Input;
            Box.Font = Fonts.Ui;
            Box.BackColor = Theme.Current.Input;
            Box.ForeColor = Theme.Current.Text;
            clear.BgOverride = Theme.Current.Input;
            PerformLayout();
            Invalidate(true);
        }

        public bool Step(float dt)
        {
            if (!(glow.Step(dt) | lens.Step(dt))) return false;
            Invalidate();
            return true;
        }

        public void ReleaseGraphics() { glow.Snap(0); lens.Snap(0); }

        int CapsWidth { get { return S(78); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int cb = S(24);
            clear.Bounds = new Rectangle(Width - cb - S(14), (Height - cb) / 2, cb, cb);
            Box.Left = S(46);
            Box.Width = Math.Max(S(40), Width - CapsWidth - S(14) - Box.Left);
            Box.Top = (Height - Box.Height) / 2;
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float lit = Math.Max(0f, Math.Min(1f, glow.Value));
            float inset = S(4);
            var r = new RectangleF(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1);
            using (var path = Gfx.Round(r, r.Height / 2))
            {
                Gfx.Halo(g, path, t.Accent, S(4), 0.45f + 0.75f * lit);
                using (var b = new SolidBrush(t.Input)) g.FillPath(b, path);
                using (var edge = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), t.Accent, Theme.Blend(t.Border, t.Accent, 0.35f + 0.65f * lit), 60f))
                using (var pen = new Pen(edge, 1.5f * Theme.Scale)) g.DrawPath(pen, path);
            }

            GraphicsState state = g.Save();
            g.TranslateTransform(S(28), Height / 2f);
            g.RotateTransform(lens.Value * 60f);
            Gfx.FreeText(g, Glyphs.Search, Fonts.ShapeIcon, t.Text, 0, 0);
            g.Restore(state);

            if (Box.TextLength > 0) return;
            float x = Width - CapsWidth - S(8);
            using (var pen = new Pen(Theme.Blend(t.Input, t.Text, 0.55f), 1.2f * Theme.Scale)) g.DrawLine(pen, x, Height * 0.34f, x, Height * 0.66f);
            x += S(9);
            foreach (string cap in Caps)
            {
                float w = cap.Length > 1 ? S(34) : S(20), h = S(20);
                var key = new RectangleF(x, (Height - h) / 2f + lit * S(1), w, h);
                using (var path = Gfx.Round(key, S(6)))
                using (var b = new LinearGradientBrush(new RectangleF(key.X, key.Y - 1, key.Width, key.Height + 2), Theme.Blend(t.Bright, Color.White, 0.25f), t.Bright, 90f)) g.FillPath(b, path);
                Gfx.FreeText(g, cap, Fonts.Shape, t.Ink, key.X + w / 2, key.Y + h / 2);
                x += w + S(4);
            }
        }
    }

    /// <summary>Type / category dropdown at the right end of the heading row.</summary>
    internal class FilterSelector : FlatControl
    {
        public static readonly string[] ClipLabels = { "All types", "Text", "Code", "Images", "Files", "Links", "Pinned" };

        string[] labels = ClipLabels;
        public int Selected;
        public Func<int, int> CountProvider;
        public event Action Changed;
        bool hover, menuOpen;

        public FilterSelector()
        {
            Height = S(36);
            Width = S(112);
            Cursor = Cursors.Hand;
        }

        public string CurrentLabel
        {
            get { return (Selected >= 0 && Selected < labels.Length) ? labels[Selected] : ""; }
        }

        public void SetOptions(string[] newLabels, int selectedIndex)
        {
            labels = newLabels != null && newLabels.Length > 0 ? newLabels : ClipLabels;
            Selected = Math.Max(0, Math.Min(labels.Length - 1, selectedIndex));
            Invalidate();
        }

        public int IndexOf(string label) { return Array.IndexOf(labels, label); }

        public void Choose(int index)
        {
            if (index == Selected) return;
            Selected = index;
            Invalidate();
            if (Changed != null) Changed();
        }

        public void Cycle(int dir)
        {
            if (labels.Length == 0) return;
            Selected = (Selected + dir + labels.Length) % labels.Length;
            Invalidate();
            if (Changed != null) Changed();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                if (Selected != 0)
                {
                    Selected = 0;
                    Invalidate();
                    if (Changed != null) Changed();
                }
                return;
            }
            if (e.Button == MouseButtons.Left) ShowDropdown();
        }

        public void ShowDropdown()
        {
            if (labels.Length == 0) return;
            var m = new ContextMenuStrip { Font = Fonts.Ui, ShowCheckMargin = true, ShowImageMargin = false };
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                string text = labels[i];
                if (CountProvider != null)
                {
                    int c = CountProvider(idx);
                    if (c >= 0) text = text + "  (" + c + ")";
                }
                var mi = new ToolStripMenuItem(text) { Checked = idx == Selected };
                mi.Click += (s, ev) =>
                {
                    if (Selected != idx)
                    {
                        Selected = idx;
                        Invalidate();
                        if (Changed != null) Changed();
                    }
                };
                m.Items.Add(mi);
            }
            menuOpen = true;
            Invalidate();
            m.Closed += (s, ev) =>
            {
                menuOpen = false;
                Invalidate();
                BeginInvoke((MethodInvoker)(() => m.Dispose()));
            };
            Point pt = PointToScreen(new Point(0, Height + S(3)));
            m.Show(pt);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.Bg);
            bool active = Selected > 0;
            var r = new Rectangle(0, 0, Width, Height);
            Gfx.FillRound(g, active ? t.Bright : hover || menuOpen ? t.SurfaceHover : t.Surface, r, S(11));
            Gfx.DrawRound(g, active || menuOpen || hover ? t.Accent : t.Border, r, S(11), 1.3f * Theme.Scale);

            Color ink = active ? t.Ink : t.Text;
            int chevron = S(16);
            Gfx.Glyph(g, Glyphs.ChevronDown, Fonts.IconSmall, ink, new Rectangle(Width - chevron - S(8), 0, chevron, Height));
            var tr = new Rectangle(S(11), 0, Math.Max(0, Width - chevron - S(21)), Height);
            TextRenderer.DrawText(g, CurrentLabel, Fonts.UiTab, tr, ink, Gfx.Line);
        }
    }
}
