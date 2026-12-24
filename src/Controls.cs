using System;
using System.Collections.Generic;
using System.Drawing;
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
    }

    /// <summary>Short status message painted over the bottom of whichever panel is showing.</summary>
    internal class Toast
    {
        readonly Control owner;
        readonly Timer timer = new Timer { Interval = 1700 };
        string text;
        bool success;

        public Toast(Control owner)
        {
            this.owner = owner;
            timer.Tick += (s, e) => { timer.Stop(); text = null; owner.Invalidate(); };
        }

        public void Show(string message, bool ok)
        {
            text = message;
            success = ok;
            timer.Stop();
            timer.Start();
            owner.Invalidate();
        }

        public void Paint(Graphics g, Theme t, int bottomInset)
        {
            if (string.IsNullOrEmpty(text)) return;
            int padX = Theme.S(14), icon = Theme.S(16), gap = Theme.S(7), h = Theme.S(34);
            Size sz = TextRenderer.MeasureText(g, text, Fonts.UiSemi, Size.Empty, TextFormatFlags.NoPadding);
            int w = Math.Min(owner.Width - Theme.S(24), sz.Width + padX * 2 + icon + gap);
            var r = new Rectangle((owner.Width - w) / 2, owner.Height - bottomInset - h - Theme.S(10), w, h);
            // Inverted against the window so it reads as a layer above the list.
            Gfx.FillRound(g, t.Text, r, h / 2);
            Gfx.Glyph(g, success ? Glyphs.Check : Glyphs.Info, Fonts.IconSmall, t.Bg, new Rectangle(r.X + padX, r.Y, icon, h));
            int tx = r.X + padX + icon + gap;
            TextRenderer.DrawText(g, text, Fonts.UiSemi, new Rectangle(tx, r.Y, r.Right - padX - tx + Theme.S(4), h), t.Bg, Gfx.Line);
        }
    }

    internal class GlyphButton : FlatControl
    {
        string glyph;
        bool hover, toggled;
        public Font GlyphFont = Fonts.Icon;
        public Color? BgOverride;

        public GlyphButton(string glyph) { this.glyph = glyph; Cursor = Cursors.Hand; Size = new Size(S(32), S(32)); }

        public string Glyph { get { return glyph; } set { glyph = value; Invalidate(); } }
        public bool Toggled { get { return toggled; } set { toggled = value; Invalidate(); } }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Color bg = BgOverride ?? (Parent != null ? Parent.BackColor : t.Bg);
            e.Graphics.Clear(bg);
            if (hover) Gfx.FillRound(e.Graphics, t.SurfaceHover, ClientRectangle, t.SmallRadius);
            Gfx.Glyph(e.Graphics, glyph, GlyphFont, toggled ? t.Accent : hover ? t.Text : t.SubText, ClientRectangle);
        }
    }

    /// <summary>Rounded search field with a cue banner and clear button.</summary>
    internal class SearchBox : FlatControl
    {
        public readonly TextBox Box = new TextBox();
        readonly GlyphButton clear = new GlyphButton(Glyphs.Clear);
        string placeholder = "Search clips…";
        int rightInset;

        /// <summary>Room kept free on the right for the filter that sits inside the field.</summary>
        public int RightInset { set { if (rightInset != value) { rightInset = value; PerformLayout(); } } }

        public SearchBox()
        {
            Box.BorderStyle = BorderStyle.None;
            Box.Font = Fonts.Ui;
            Box.HandleCreated += (s, e) => ApplyPlaceholder();
            Box.TextChanged += (s, e) => { clear.Visible = Box.TextLength > 0; };
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            clear.GlyphFont = Fonts.IconSmall;
            clear.Visible = false;
            clear.Click += (s, e) => Box.Clear();
            Controls.Add(Box);
            Controls.Add(clear);
            Height = S(36);
            ApplyTheme();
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

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int cb = S(26);
            clear.Bounds = new Rectangle(Width - rightInset - cb - S(6), (Height - cb) / 2, cb, cb);
            Box.Left = S(38);
            Box.Width = clear.Left - Box.Left - S(4);
            Box.Top = (Height - Box.Height) / 2;
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            var r = new Rectangle(0, 0, Width, Height);
            Gfx.FillRound(g, t.Input, r, t.CardRadius);
            if (Box.Focused) Gfx.DrawRound(g, Theme.Blend(t.Input, t.Accent, 0.55f), r, t.CardRadius, 1f);
            Gfx.Glyph(g, Glyphs.Search, Fonts.IconSmall, Box.Focused ? t.Text : t.SubText, new Rectangle(S(11), 0, S(22), Height));
        }
    }

    internal enum AppMode { Clipboard, Emoji, Kaomoji, Symbols, Gifs, Fancy }

    /// <summary>Tab strip with a sliding highlight for Clipboard, Emoji, Kaomoji, Symbols, GIFs, and Fancy Text.</summary>
    internal class ModeBar : FlatControl
    {
        public static readonly string[] Labels = { "Clips", "Emoji", "Kaomoji", "Symbols", "GIFs", "Fancy" };
        public AppMode Selected = AppMode.Clipboard;
        public event Action Changed;
        readonly List<Rectangle> tabs = new List<Rectangle>();
        readonly Timer slide = new Timer { Interval = 15 };
        float thumbX = -1;
        int hover = -1;

        public ModeBar()
        {
            Height = S(32);
            Cursor = Cursors.Hand;
            slide.Tick += (s, e) =>
            {
                float d = tabs[(int)Selected].X - thumbX;
                if (Math.Abs(d) < 0.6f) { thumbX = tabs[(int)Selected].X; slide.Stop(); }
                else thumbX += d * 0.35f;
                Invalidate();
            };
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); thumbX = -1; }

        public void Select(AppMode mode)
        {
            if (Selected == mode) return;
            Selected = mode;
            if (tabs.Count > 0) slide.Start();
            Invalidate();
            if (Changed != null) Changed();
        }

        public void Cycle(int dir)
        {
            int count = Labels.Length;
            int next = ((int)Selected + dir + count) % count;
            Select((AppMode)next);
        }

        void Measure()
        {
            tabs.Clear();
            // Share the spare width equally so long labels keep the same breathing room as short ones.
            var widths = new int[Labels.Length];
            int total = 0;
            for (int i = 0; i < widths.Length; i++)
            {
                widths[i] = TextRenderer.MeasureText(Labels[i], Fonts.UiTab, Size.Empty, TextFormatFlags.NoPadding).Width;
                total += widths[i];
            }
            float spare = Math.Max(0, Width - total) / (float)widths.Length, x = 0;
            foreach (int w in widths)
            {
                int left = (int)Math.Round(x);
                x += w + spare;
                tabs.Add(new Rectangle(left, 0, Math.Max(1, (int)Math.Round(x) - left), Height));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = tabs.FindIndex(r => r.Contains(e.Location));
            if (h != hover) { hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int h = tabs.FindIndex(r => r.Contains(e.Location));
            if (h >= 0) Select((AppMode)h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            Measure();
            Rectangle thumb = tabs[(int)Selected];
            if (thumbX < 0) thumbX = thumb.X;
            thumb.X = (int)Math.Round(thumbX);
            Gfx.FillRound(g, t.SurfaceSel, thumb, t.SmallRadius);
            for (int i = 0; i < tabs.Count; i++)
            {
                Rectangle r = tabs[i];
                bool sel = i == (int)Selected;
                if (!sel && i == hover) Gfx.FillRound(g, t.Surface, r, t.SmallRadius);
                TextRenderer.DrawText(g, Labels[i], Fonts.UiTab, r, sel || i == hover ? t.Text : t.SubText, Gfx.Center);
            }
        }
    }

    /// <summary>Dropdown selector that sits inside the right end of the search field (works for clipboard filters and extra categories).</summary>
    internal class FilterSelector : FlatControl
    {
        public static readonly string[] ClipLabels = { "All", "Text", "Code", "Images", "Files", "Links", "Pinned" };
        public static readonly string[] ClipGlyphs = { Glyphs.Filter, Glyphs.Text, Glyphs.Code, Glyphs.Image, Glyphs.Folder, Glyphs.Link, Glyphs.Pin };

        string[] labels = ClipLabels;
        string[] glyphs = ClipGlyphs;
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

        public void SetOptions(string[] newLabels, string[] newGlyphs, int selectedIndex)
        {
            labels = newLabels != null && newLabels.Length > 0 ? newLabels : ClipLabels;
            glyphs = newGlyphs;
            Selected = Math.Max(0, Math.Min(labels.Length - 1, selectedIndex));
            Invalidate();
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
            g.Clear(t.Input);
            var r = new Rectangle(0, 0, Width, Height);
            bool active = Selected > 0;
            if (active || menuOpen || hover) Gfx.FillRound(g, active ? t.SurfaceSel : t.SurfaceHover, r, t.SmallRadius);

            string glyph = (glyphs != null && Selected >= 0 && Selected < glyphs.Length) ? glyphs[Selected] : Glyphs.Filter;
            int gx = S(8), gw = S(18);
            Gfx.Glyph(g, glyph, Fonts.IconSmall, active ? t.Accent : t.SubText, new Rectangle(gx, 0, gw, Height));

            int cw = S(18);
            Gfx.Glyph(g, Glyphs.ChevronDown, Fonts.IconSmall, active ? t.Accent : t.SubText, new Rectangle(Width - cw - S(5), 0, cw, Height));

            int tx = gx + gw + S(3);
            var tr = new Rectangle(tx, 0, Math.Max(0, Width - tx - cw - S(6)), Height);
            TextRenderer.DrawText(g, CurrentLabel, Fonts.UiTab, tr, active || hover ? t.Text : t.SubText, Gfx.Line);
        }
    }

    /// <summary>Status line; turns into the multi-paste action bar when items are selected.</summary>
    internal class BottomBar : FlatControl
    {
        public int SelectedCount, TotalCount;
        public bool Paused, SelectionAllFiles;
        public int Limit;
        public SortMode SortBy = SortMode.Recent;
        public string Hotkey = "";
        public event Action PasteClicked, PlainClicked, CopyPathsClicked, ClearClicked, ResumeClicked, SortClicked;
        /// <summary>Raised with the screen point to drop the history-limit menu at.</summary>
        public event Action<Point> LimitClicked;

        class Btn { public Rectangle R; public string Text; public bool Primary; public Action Click; }
        readonly List<Btn> buttons = new List<Btn>();
        int hover = -1;

        public BottomBar() { Height = S(46); }

        void LayoutButtons(Graphics g)
        {
            buttons.Clear();
            var defs = new List<Btn>();
            bool narrow = Width < S(385);
            if (SelectedCount > 0)
            {
                defs.Add(new Btn { Text = "Clear", Click = () => Fire(ClearClicked) });
                if (SelectionAllFiles)
                {
                    defs.Add(new Btn { Text = narrow ? "Copy path" : (SelectedCount > 1 ? "Copy paths" : "Copy path"), Click = () => Fire(CopyPathsClicked) });
                    defs.Add(new Btn { Text = narrow ? "As text" : (SelectedCount > 1 ? "Paste paths" : "Paste path"), Click = () => Fire(PlainClicked) });
                }
                else
                {
                    defs.Add(new Btn { Text = narrow ? "Plain" : "Plain text", Click = () => Fire(PlainClicked) });
                }
                defs.Add(new Btn { Text = SelectedCount > 1 ? "Paste " + SelectedCount : "Paste", Primary = true, Click = () => Fire(PasteClicked) });
            }
            else
            {
                if (!narrow)
                    defs.Add(new Btn { Text = SortBy == SortMode.MostUsed ? "Most used" : "Recent", Click = () => Fire(SortClicked) });
                Btn limit = new Btn { Text = "Limit " + Limit + " \u25BE" };
                limit.Click = () => { if (LimitClicked != null) LimitClicked(PointToScreen(new Point(limit.R.Left, limit.R.Top))); };
                defs.Add(limit);
                if (Paused) defs.Add(new Btn { Text = "Resume", Primary = true, Click = () => Fire(ResumeClicked) });
            }

            int h = S(28), x = Width - S(7), y = (Height - h) / 2;
            for (int i = defs.Count - 1; i >= 0; i--)
            {
                int w = TextRenderer.MeasureText(g, defs[i].Text, Fonts.UiTab, Size.Empty, TextFormatFlags.NoPadding).Width + S(20);
                x -= w;
                defs[i].R = new Rectangle(x, y, w, h);
                x -= S(4);
            }
            buttons.AddRange(defs);
        }

        static void Fire(Action a) { if (a != null) a(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = buttons.FindIndex(b => b.R.Contains(e.Location));
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            if (h != hover) { hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Btn b = buttons.Find(x => x.R.Contains(e.Location));
            if (b != null && e.Button == MouseButtons.Left) b.Click();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.HeaderBg);
            using (var p = new Pen(t.Border)) g.DrawLine(p, S(9), 0, Width - S(9), 0);
            LayoutButtons(g);

            int textRight = buttons.Count > 0 ? buttons[0].R.Left - S(8) : Width - S(12);
            var tr = new Rectangle(S(14), 0, Math.Max(0, textRight - S(14)), Height);
            if (SelectedCount > 0)
            {
                TextRenderer.DrawText(g, SelectedCount + " selected", Fonts.UiSemi, tr, t.Text, Gfx.Line);
            }
            else if (Paused)
            {
                TextRenderer.DrawText(g, "Capture paused", Fonts.UiSemi, tr, t.Danger, Gfx.Line);
            }
            else
            {
                string s = TotalCount == 1 ? "1 item" : TotalCount + " items";
                Size sz = TextRenderer.MeasureText(g, s, Fonts.UiSmall, Size.Empty, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, s, Fonts.UiSmall, tr, t.SubText, Gfx.Line);
                if (tr.Width - sz.Width > S(50))
                {
                    var hr = new Rectangle(tr.X + sz.Width + S(10), 0, tr.Width - sz.Width - S(10), Height);
                    TextRenderer.DrawText(g, Hotkey, Fonts.UiSmall, hr, t.SubText, Gfx.Line);
                }
            }

            for (int i = 0; i < buttons.Count; i++)
            {
                Btn b = buttons[i];
                Color fill = b.Primary ? (i == hover ? Theme.Blend(t.Accent, t.Text, 0.12f) : t.Accent) : (i == hover ? t.SurfaceHover : t.HeaderBg);
                Gfx.FillRound(g, fill, b.R, t.SmallRadius);
                TextRenderer.DrawText(g, b.Text, Fonts.UiTab, b.R, b.Primary ? t.AccentText : i == hover || SelectedCount > 0 ? t.Text : t.SubText, Gfx.Center);
            }
        }
    }
}
