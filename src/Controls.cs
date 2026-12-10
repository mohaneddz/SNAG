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
        string placeholder = "Search clipboard, apps, or labels…";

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
            int cb = Height - S(10);
            clear.Bounds = new Rectangle(Width - cb - S(5), S(5), cb, cb);
            Box.Left = S(34);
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
            int rad = t.SmallRadius;
            Gfx.FillRound(g, t.Input, r, rad);
            Gfx.DrawRound(g, Box.Focused ? t.Accent : t.Border, r, rad, Box.Focused ? 1.5f : 1f);
            Gfx.Glyph(g, Glyphs.Search, Fonts.IconSmall, Box.Focused ? t.Accent : t.SubText, new Rectangle(S(8), 0, S(22), Height));
        }
    }

    internal enum AppMode { Clipboard, Emoji, Kaomoji, Symbols, Gifs, Fancy }

    /// <summary>Compact segmented mode switcher for Clipboard, Emoji, Kaomoji, Symbols, GIFs, and Fancy Text.</summary>
    internal class ModeBar : FlatControl
    {
        public static readonly string[] Labels = { "Clips", "Emoji", "Kaomoji", "Symbols", "GIFs", "Fancy" };
        public AppMode Selected = AppMode.Clipboard;
        public event Action Changed;
        readonly List<Rectangle> tabs = new List<Rectangle>();
        int hover = -1;

        public ModeBar() { Height = S(32); Cursor = Cursors.Hand; }

        public void Select(AppMode mode)
        {
            if (Selected == mode) return;
            Selected = mode;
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
            int pad = S(3);
            int innerW = Math.Max(0, Width - pad * 2);
            int innerH = Math.Max(0, Height - pad * 2);
            int n = Labels.Length;
            for (int i = 0; i < n; i++)
            {
                int x1 = pad + (innerW * i) / n;
                int x2 = pad + (innerW * (i + 1)) / n;
                tabs.Add(new Rectangle(x1, pad, Math.Max(1, x2 - x1), innerH));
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
            var outer = new Rectangle(0, 0, Width, Height);
            Gfx.FillRound(g, t.Input, outer, t.SmallRadius);
            Gfx.DrawRound(g, t.Border, outer, t.SmallRadius, 1f);
            for (int i = 0; i < tabs.Count; i++)
            {
                Rectangle r = tabs[i];
                bool sel = i == (int)Selected;
                int rad = Math.Max(S(2), t.SmallRadius - S(2));
                if (sel) Gfx.FillRound(g, t.Accent, r, rad);
                else if (i == hover) Gfx.FillRound(g, t.SurfaceHover, r, rad);
                TextRenderer.DrawText(g, Labels[i], sel ? Fonts.UiSmall : Fonts.UiSmall, r, sel ? t.AccentText : (i == hover ? t.Text : t.SubText), Gfx.Center);
            }
        }
    }

    /// <summary>Dropdown selector control replacing filter pills (works for clipboard filters and extra categories).</summary>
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
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            var r = new Rectangle(0, 0, Width, Height);
            bool active = Selected > 0;
            Color fill = menuOpen ? t.SurfaceHover : active ? t.SurfaceSel : (hover ? t.SurfaceHover : t.Input);
            Color border = (menuOpen || active || hover) ? t.Accent : t.Border;
            Gfx.FillRound(g, fill, r, t.SmallRadius);
            Gfx.DrawRound(g, border, r, t.SmallRadius, (menuOpen || active) ? 1.5f : 1f);

            string glyph = (glyphs != null && Selected >= 0 && Selected < glyphs.Length) ? glyphs[Selected] : Glyphs.Filter;
            int gx = S(8), gw = S(18);
            Gfx.Glyph(g, glyph, Fonts.IconSmall, active ? t.Accent : t.SubText, new Rectangle(gx, 0, gw, Height));

            int cw = S(18);
            Gfx.Glyph(g, Glyphs.ChevronDown, Fonts.IconSmall, active ? t.Accent : t.SubText, new Rectangle(Width - cw - S(5), 0, cw, Height));

            int tx = gx + gw + S(3);
            var tr = new Rectangle(tx, 0, Math.Max(0, Width - tx - cw - S(6)), Height);
            TextRenderer.DrawText(g, CurrentLabel, active ? Fonts.UiSemi : Fonts.UiSmall, tr, t.Text, Gfx.Line);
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

            int h = S(30), x = Width - S(10), y = (Height - h) / 2;
            for (int i = defs.Count - 1; i >= 0; i--)
            {
                int w = TextRenderer.MeasureText(g, defs[i].Text, Fonts.UiSemi, Size.Empty, TextFormatFlags.NoPadding).Width + S(20);
                x -= w;
                defs[i].R = new Rectangle(x, y, w, h);
                x -= S(6);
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
            using (var p = new Pen(t.Border)) g.DrawLine(p, 0, 0, Width, 0);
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
                Size sz = TextRenderer.MeasureText(g, s, Fonts.UiSemi, Size.Empty, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, s, Fonts.UiSemi, tr, t.Text, Gfx.Line);
                if (tr.Width - sz.Width > S(50))
                {
                    var hr = new Rectangle(tr.X + sz.Width + S(10), 0, tr.Width - sz.Width - S(10), Height);
                    TextRenderer.DrawText(g, Hotkey, Fonts.UiSmall, hr, t.SubText, Gfx.Line);
                }
            }

            for (int i = 0; i < buttons.Count; i++)
            {
                Btn b = buttons[i];
                Color fill = b.Primary ? (i == hover ? Theme.Blend(t.Accent, t.Text, 0.12f) : t.Accent) : (i == hover ? t.SurfaceHover : t.Surface);
                Gfx.FillRound(g, fill, b.R, t.SmallRadius);
                if (!b.Primary) Gfx.DrawRound(g, t.Border, b.R, t.SmallRadius, 1f);
                TextRenderer.DrawText(g, b.Text, Fonts.UiSemi, b.R, b.Primary ? t.AccentText : t.Text, Gfx.Center);
            }
        }
    }
}
