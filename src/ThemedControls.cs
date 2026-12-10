using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    internal enum ButtonKind { Subtle, Primary, Danger }

    /// <summary>Rounded Fluent button that matches the active theme and accent color.</summary>
    internal class ThemedButton : FlatControl
    {
        string text;
        ButtonKind kind;
        bool hover, pressed;

        public ThemedButton(string text, ButtonKind kind = ButtonKind.Subtle)
        {
            this.text = text ?? "";
            this.kind = kind;
            Cursor = Cursors.Hand;
            Height = S(32);
            ResizeToText();
        }

        public string LabelText
        {
            get { return text; }
            set { text = value ?? ""; ResizeToText(); Invalidate(); }
        }

        public void ResizeToText()
        {
            using (Graphics g = CreateGraphics())
            {
                int w = TextRenderer.MeasureText(g, text, Fonts.UiSemi, Size.Empty, TextFormatFlags.NoPadding).Width + S(24);
                Width = Math.Max(S(64), w);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            var r = new Rectangle(0, 0, Width, Height);

            Color fill, border, fg;
            if (kind == ButtonKind.Primary)
            {
                fill = pressed ? Theme.Blend(t.Accent, Color.Black, 0.12f) : hover ? Theme.Blend(t.Accent, t.Text, 0.12f) : t.Accent;
                border = fill;
                fg = t.AccentText;
            }
            else if (kind == ButtonKind.Danger)
            {
                fill = hover ? Theme.Blend(t.Surface, t.Danger, t.Dark ? 0.22f : 0.12f) : t.Input;
                border = hover ? t.Danger : t.Border;
                fg = t.Danger;
            }
            else
            {
                fill = pressed ? t.SurfaceSel : hover ? t.SurfaceHover : t.Input;
                border = hover ? t.Accent : t.Border;
                fg = t.Text;
            }

            Gfx.FillRound(g, fill, r, t.SmallRadius);
            if (kind != ButtonKind.Primary) Gfx.DrawRound(g, border, r, t.SmallRadius, 1f);
            TextRenderer.DrawText(g, text, kind == ButtonKind.Primary ? Fonts.UiSemi : Fonts.Ui, r, fg, Gfx.Center);
        }
    }

    /// <summary>Custom-painted themed dropdown selector replacing Win32 ComboBox.</summary>
    internal class ThemedSelect : FlatControl
    {
        readonly string[] values, labels;
        int selected;
        bool hover, menuOpen;
        public event Action<string> SelectedChanged;

        public ThemedSelect(string[] values, string[] labels, string current, int width = 220)
        {
            this.values = values ?? new string[0];
            this.labels = labels ?? this.values;
            selected = Math.Max(0, Array.IndexOf(this.values, current));
            Width = S(width);
            Height = S(32);
            Cursor = Cursors.Hand;
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (values.Length == 0) return;
                int next = Math.Max(0, Math.Min(values.Length - 1, value));
                if (next != selected) { selected = next; Invalidate(); }
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || values.Length == 0) return;
            var m = new ContextMenuStrip { Font = Fonts.Ui, ShowCheckMargin = true, ShowImageMargin = false };
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var mi = new ToolStripMenuItem(labels[i]) { Checked = idx == selected };
                mi.Click += (s, ev) =>
                {
                    if (selected != idx)
                    {
                        selected = idx;
                        Invalidate();
                        if (SelectedChanged != null) SelectedChanged(values[selected]);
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
            m.Show(PointToScreen(new Point(0, Height + S(3))));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Surface);
            var r = new Rectangle(0, 0, Width, Height);

            Color fill = (menuOpen || hover) ? t.SurfaceHover : t.Input;
            Color border = (menuOpen || hover) ? t.Accent : t.Border;
            Gfx.FillRound(g, fill, r, t.SmallRadius);
            Gfx.DrawRound(g, border, r, t.SmallRadius, menuOpen ? 1.5f : 1f);

            int cw = S(22);
            Gfx.Glyph(g, Glyphs.ChevronDown, Fonts.IconSmall, (menuOpen || hover) ? t.Accent : t.SubText, new Rectangle(Width - cw - S(4), 0, cw, Height));
            string txt = (selected >= 0 && selected < labels.Length) ? labels[selected] : "";
            TextRenderer.DrawText(g, txt, Fonts.Ui, new Rectangle(S(10), 0, Math.Max(0, Width - cw - S(16)), Height), t.Text, Gfx.Line);
        }
    }

    /// <summary>Custom accent-colored Fluent slider replacing Win32 TrackBar.</summary>
    internal class ThemedSlider : FlatControl
    {
        public int Minimum = 60, Maximum = 100;
        int val = 100;
        bool hover, dragging;
        public event Action<int> ValueChanged;

        public ThemedSlider(int min, int max, int initial, int width = 186)
        {
            Minimum = min;
            Maximum = max;
            val = Math.Max(min, Math.Min(max, initial));
            Width = S(width);
            Height = S(28);
            Cursor = Cursors.Hand;
        }

        public int Value
        {
            get { return val; }
            set
            {
                int next = Math.Max(Minimum, Math.Min(Maximum, value));
                if (next != val)
                {
                    val = next;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(val);
                }
            }
        }

        void SetFromX(int x)
        {
            int pad = S(10);
            int span = Math.Max(1, Width - pad * 2);
            double frac = Math.Max(0.0, Math.Min(1.0, (x - pad) / (double)span));
            Value = Minimum + (int)Math.Round(frac * (Maximum - Minimum));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { dragging = true; Capture = true; SetFromX(e.X); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) SetFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging) { dragging = false; Capture = false; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Value += e.Delta > 0 ? 5 : -5;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int pad = S(10);
            int th = S(4);
            int ty = (Height - th) / 2;
            int trackW = Math.Max(1, Width - pad * 2);
            double frac = Maximum > Minimum ? (val - Minimum) / (double)(Maximum - Minimum) : 0;
            int fillW = (int)Math.Round(trackW * frac);

            Gfx.FillRound(g, t.Track, new Rectangle(pad, ty, trackW, th), th / 2);
            if (fillW > 0) Gfx.FillRound(g, t.Accent, new Rectangle(pad, ty, Math.Max(th, fillW), th), th / 2);

            int cx = pad + fillW;
            int cy = Height / 2;
            int outerR = (dragging || hover) ? S(9) : S(8);
            int innerR = dragging ? S(5) : S(5);
            using (var ob = new SolidBrush(t.Surface))
                g.FillEllipse(ob, cx - outerR, cy - outerR, outerR * 2, outerR * 2);
            using (var op = new Pen(t.Border, 1f))
                g.DrawEllipse(op, cx - outerR, cy - outerR, outerR * 2, outerR * 2);
            using (var ib = new SolidBrush(t.Accent))
                g.FillEllipse(ib, cx - innerR, cy - innerR, innerR * 2, innerR * 2);
        }
    }

    /// <summary>Rounded themed text input replacing Win32 TextBox.</summary>
    internal class ThemedInput : FlatControl
    {
        public readonly TextBox Box = new TextBox();

        public ThemedInput(string text, int width = 220, bool password = false)
        {
            Box.BorderStyle = BorderStyle.None;
            Box.Font = Fonts.Ui;
            Box.Text = text ?? "";
            Box.UseSystemPasswordChar = password;
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            Controls.Add(Box);
            Width = S(width);
            Height = S(32);
            ApplyTheme();
        }

        public bool InputEnabled
        {
            get { return Box.Enabled; }
            set { Box.Enabled = value; Invalidate(); }
        }

        public void ApplyTheme()
        {
            Theme t = Theme.Current;
            Box.Font = Fonts.Ui;
            Box.BackColor = Box.Enabled ? t.Input : t.Surface;
            Box.ForeColor = Box.Enabled ? t.Text : t.SubText;
            PerformLayout();
            Invalidate(true);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Box.Left = S(10);
            Box.Width = Math.Max(S(20), Width - S(20));
            Box.Top = (Height - Box.Height) / 2;
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (Box.Enabled) Box.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Surface);
            var r = new Rectangle(0, 0, Width, Height);
            Color fill = Box.Enabled ? t.Input : t.Surface;
            Gfx.FillRound(g, fill, r, t.SmallRadius);
            Gfx.DrawRound(g, Box.Focused ? t.Accent : t.Border, r, t.SmallRadius, Box.Focused ? 1.5f : 1f);
        }
    }

    /// <summary>Custom themed numeric stepper replacing Win32 NumericUpDown.</summary>
    internal class ThemedNumber : FlatControl
    {
        public int Minimum = 1, Maximum = 5000, Step = 10;
        int val;
        readonly TextBox box = new TextBox();
        int hoverBtn; // 0 none, -1 minus, +1 plus
        public event Action<int> ValueChanged;

        public ThemedNumber(int min, int max, int step, int initial, int width = 128)
        {
            Minimum = min;
            Maximum = max;
            Step = step;
            val = Math.Max(min, Math.Min(max, initial));
            box.BorderStyle = BorderStyle.None;
            box.TextAlign = HorizontalAlignment.Center;
            box.Font = Fonts.Ui;
            box.Text = val.ToString();
            box.GotFocus += (s, e) => Invalidate();
            box.LostFocus += (s, e) => { CommitText(); Invalidate(); };
            box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { CommitText(); e.SuppressKeyPress = true; } };
            Controls.Add(box);
            Width = S(width);
            Height = S(32);
            ApplyTheme();
        }

        public int Value
        {
            get { return val; }
            set
            {
                int next = Math.Max(Minimum, Math.Min(Maximum, value));
                if (next != val)
                {
                    val = next;
                    box.Text = val.ToString();
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(val);
                }
                else
                {
                    box.Text = val.ToString();
                }
            }
        }

        void CommitText()
        {
            int parsed;
            if (int.TryParse(box.Text.Trim(), out parsed)) Value = parsed;
            else box.Text = val.ToString();
        }

        public void ApplyTheme()
        {
            Theme t = Theme.Current;
            box.Font = Fonts.Ui;
            box.BackColor = t.Input;
            box.ForeColor = t.Text;
            PerformLayout();
            Invalidate(true);
        }

        Rectangle MinusRect { get { return new Rectangle(S(2), S(2), S(28), Height - S(4)); } }
        Rectangle PlusRect { get { return new Rectangle(Width - S(30), S(2), S(28), Height - S(4)); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            box.Left = S(32);
            box.Width = Math.Max(S(24), Width - S(64));
            box.Top = (Height - box.Height) / 2;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = MinusRect.Contains(e.Location) ? -1 : PlusRect.Contains(e.Location) ? 1 : 0;
            Cursor = h != 0 ? Cursors.Hand : Cursors.IBeam;
            if (h != hoverBtn) { hoverBtn = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hoverBtn = 0; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (MinusRect.Contains(e.Location)) Value -= Step;
            else if (PlusRect.Contains(e.Location)) Value += Step;
            else box.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Surface);
            var r = new Rectangle(0, 0, Width, Height);
            Gfx.FillRound(g, t.Input, r, t.SmallRadius);
            Gfx.DrawRound(g, box.Focused ? t.Accent : t.Border, r, t.SmallRadius, box.Focused ? 1.5f : 1f);

            int rad = Math.Max(S(2), t.SmallRadius - S(1));
            if (hoverBtn == -1) Gfx.FillRound(g, t.SurfaceHover, MinusRect, rad);
            if (hoverBtn == 1) Gfx.FillRound(g, t.SurfaceHover, PlusRect, rad);
            TextRenderer.DrawText(g, "−", Fonts.UiSemi, MinusRect, hoverBtn == -1 ? t.Accent : t.SubText, Gfx.Center);
            TextRenderer.DrawText(g, "+", Fonts.UiSemi, PlusRect, hoverBtn == 1 ? t.Accent : t.SubText, Gfx.Center);
        }
    }

    /// <summary>Compact accent-lit pill toggle for shortcut modifier keys (Win, Ctrl, Alt, Shift).</summary>
    internal class ThemedChipToggle : FlatControl
    {
        readonly string text;
        public bool Checked;
        bool hover;
        public event Action Toggled;

        public ThemedChipToggle(string text, bool initial)
        {
            this.text = text;
            Checked = initial;
            Cursor = Cursors.Hand;
            Height = S(30);
            using (Graphics g = CreateGraphics())
                Width = TextRenderer.MeasureText(g, text, Fonts.UiSemi, Size.Empty, TextFormatFlags.NoPadding).Width + S(22);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            Checked = !Checked;
            Invalidate();
            if (Toggled != null) Toggled();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Surface);
            var r = new Rectangle(0, 0, Width, Height);
            Color fill = Checked ? (hover ? Theme.Blend(t.Accent, t.Text, 0.12f) : t.Accent) : (hover ? t.SurfaceHover : t.Input);
            Gfx.FillRound(g, fill, r, t.SmallRadius);
            if (!Checked) Gfx.DrawRound(g, hover ? t.Accent : t.Border, r, t.SmallRadius, 1f);
            TextRenderer.DrawText(g, text, Checked ? Fonts.UiSemi : Fonts.Ui, r, Checked ? t.AccentText : t.Text, Gfx.Center);
        }
    }

    /// <summary>Custom scrollable viewport with a thin Fluent themed scrollbar (replaces ugly Win32 AutoScroll).</summary>
    internal class ThemedScrollPane : Panel
    {
        public readonly Panel Inner = new Panel();
        int scrollY, maxScroll;
        bool draggingThumb, hoverBar;
        int dragStartY, dragStartScroll;

        static int S(int v) { return Theme.S(v); }

        public ThemedScrollPane()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Inner.Location = new Point(0, 0);
            Controls.Add(Inner);
        }

        public int ScrollbarWidth { get { return S(12); } }

        public void ResetScroll()
        {
            scrollY = 0;
            UpdateScroll();
        }

        public void UpdateScroll()
        {
            maxScroll = Math.Max(0, Inner.Height - Height);
            if (scrollY > maxScroll) scrollY = maxScroll;
            if (scrollY < 0) scrollY = 0;
            Inner.Top = -scrollY;
            Invalidate();
        }

        public void ScrollBy(int deltaPixels)
        {
            if (maxScroll <= 0) return;
            int next = Math.Max(0, Math.Min(maxScroll, scrollY + deltaPixels));
            if (next != scrollY)
            {
                scrollY = next;
                Inner.Top = -scrollY;
                Invalidate();
            }
        }

        Rectangle ThumbRect()
        {
            if (maxScroll <= 0 || Height <= 0) return Rectangle.Empty;
            int totalH = Height + maxScroll;
            int th = Math.Max(S(30), (int)((long)Height * Height / totalH));
            int ty = (int)((long)scrollY * (Height - th) / maxScroll);
            int w = (hoverBar || draggingThumb) ? S(6) : S(4);
            return new Rectangle(Width - w - S(3), ty + S(3), w, Math.Max(S(18), th - S(6)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScroll();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && maxScroll > 0 && e.X >= Width - S(16))
            {
                draggingThumb = true;
                dragStartY = e.Y;
                dragStartScroll = scrollY;
                Capture = true;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingThumb)
            {
                Rectangle tr = ThumbRect();
                int track = Math.Max(1, Height - tr.Height);
                int dy = e.Y - dragStartY;
                scrollY = Math.Max(0, Math.Min(maxScroll, dragStartScroll + (int)((long)dy * maxScroll / track)));
                Inner.Top = -scrollY;
                Invalidate();
                return;
            }
            bool hb = maxScroll > 0 && e.X >= Width - S(16);
            if (hb != hoverBar) { hoverBar = hb; Cursor = hb ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (draggingThumb) { draggingThumb = false; Capture = false; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverBar && !draggingThumb) { hoverBar = false; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            e.Graphics.Clear(t.Bg);
            Rectangle tr = ThumbRect();
            if (!tr.IsEmpty)
                Gfx.FillRound(e.Graphics, draggingThumb ? t.Accent : (hoverBar ? t.SubText : t.Track), tr, tr.Width / 2);
        }
    }

    /// <summary>Themed rounded checkbox matching the active accent color.</summary>
    internal class ThemedCheckBox : FlatControl
    {
        readonly string text;
        bool isChecked, hover;
        public event Action CheckedChanged;

        public ThemedCheckBox(string text, bool initial)
        {
            this.text = text ?? "";
            isChecked = initial;
            Cursor = Cursors.Hand;
            Height = S(24);
            using (Graphics g = CreateGraphics())
                Width = S(24) + TextRenderer.MeasureText(g, this.text, Fonts.Ui, Size.Empty, TextFormatFlags.NoPadding).Width + S(6);
        }

        public bool Checked
        {
            get { return isChecked; }
            set { if (isChecked != value) { isChecked = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(); } }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            int bs = S(16);
            var box = new Rectangle(0, (Height - bs) / 2, bs, bs);
            if (isChecked)
            {
                Color fill = hover ? Theme.Blend(t.Accent, t.Text, 0.12f) : t.Accent;
                Gfx.FillRound(g, fill, box, S(4));
                Gfx.Glyph(g, Glyphs.Check, Fonts.IconSmall, t.AccentText, box);
            }
            else
            {
                Gfx.FillRound(g, hover ? t.SurfaceHover : t.Input, box, S(4));
                Gfx.DrawRound(g, hover ? t.Accent : t.SubText, box, S(4), 1.2f);
            }
            TextRenderer.DrawText(g, text, Fonts.Ui, new Rectangle(bs + S(8), 0, Math.Max(0, Width - bs - S(8)), Height), t.Text, Gfx.Line);
        }
    }

    /// <summary>Rounded multiline editor with a custom thin Fluent scrollbar (no white Win32 scrollbars).</summary>
    internal class ThemedTextArea : FlatControl
    {
        public readonly TextBox Box = new TextBox();
        const int EM_LINESCROLL = 0x00B6;
        const int EM_GETLINECOUNT = 0x00BA;
        const int EM_GETFIRSTVISIBLELINE = 0x00CE;
        bool draggingThumb, hoverBar;
        int dragStartY, dragStartLine;
        readonly Timer syncTimer = new Timer { Interval = 100 };

        public ThemedTextArea(string text)
        {
            Box.Multiline = true;
            Box.WordWrap = true;
            Box.AcceptsReturn = true;
            Box.AcceptsTab = true;
            Box.ScrollBars = ScrollBars.None;
            Box.BorderStyle = BorderStyle.None;
            Box.Font = Fonts.Mono;
            Box.Text = text ?? "";
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            Box.TextChanged += (s, e) => Invalidate();
            Box.KeyUp += (s, e) => Invalidate();
            Box.MouseWheel += (s, e) =>
            {
                int lines = -e.Delta / 120 * 3;
                Native.SendMessage(Box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)lines);
                Invalidate();
            };
            Controls.Add(Box);
            syncTimer.Tick += (s, e) => { if (Visible && Box.Focused) Invalidate(); };
            syncTimer.Start();
            ApplyTheme();
        }

        public void ApplyTheme()
        {
            Theme t = Theme.Current;
            Box.Font = Fonts.Mono;
            Box.BackColor = t.Input;
            Box.ForeColor = t.Text;
            PerformLayout();
            Invalidate(true);
        }

        int LineHeight
        {
            get { return Math.Max(12, TextRenderer.MeasureText("Mg", Box.Font, Size.Empty, TextFormatFlags.NoPadding).Height); }
        }

        int TotalLines
        {
            get { return Box.IsHandleCreated ? Math.Max(1, (int)Native.SendMessage(Box.Handle, EM_GETLINECOUNT, IntPtr.Zero, IntPtr.Zero)) : 1; }
        }

        int FirstVisibleLine
        {
            get { return Box.IsHandleCreated ? Math.Max(0, (int)Native.SendMessage(Box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero)) : 0; }
        }

        int VisibleLines
        {
            get { return Math.Max(1, Box.ClientSize.Height / LineHeight); }
        }

        Rectangle ThumbRect()
        {
            int total = TotalLines;
            int vis = VisibleLines;
            if (total <= vis) return Rectangle.Empty;
            int trackTop = S(6), trackH = Math.Max(1, Height - S(12));
            int maxFirst = Math.Max(1, total - vis);
            int first = Math.Min(maxFirst, FirstVisibleLine);
            int th = Math.Max(S(26), (int)((long)trackH * vis / total));
            int ty = trackTop + (int)((long)first * (trackH - th) / maxFirst);
            int w = (hoverBar || draggingThumb) ? S(6) : S(4);
            return new Rectangle(Width - w - S(4), ty, w, th);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = S(10), bar = S(14);
            Box.SetBounds(pad, pad, Math.Max(S(40), Width - pad - bar), Math.Max(S(40), Height - pad * 2));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.X >= Width - S(16) && TotalLines > VisibleLines)
            {
                draggingThumb = true;
                dragStartY = e.Y;
                dragStartLine = FirstVisibleLine;
                Capture = true;
                Invalidate();
                return;
            }
            Box.Focus();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingThumb)
            {
                int total = TotalLines, vis = VisibleLines;
                int maxFirst = Math.Max(1, total - vis);
                Rectangle tr = ThumbRect();
                int track = Math.Max(1, Height - S(12) - tr.Height);
                int target = Math.Max(0, Math.Min(maxFirst, dragStartLine + (int)((long)(e.Y - dragStartY) * maxFirst / track)));
                int delta = target - FirstVisibleLine;
                if (delta != 0) Native.SendMessage(Box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)delta);
                Invalidate();
                return;
            }
            bool hb = TotalLines > VisibleLines && e.X >= Width - S(16);
            if (hb != hoverBar) { hoverBar = hb; Cursor = hb ? Cursors.Hand : Cursors.IBeam; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (draggingThumb) { draggingThumb = false; Capture = false; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverBar && !draggingThumb) { hoverBar = false; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            var r = new Rectangle(0, 0, Width, Height);
            Gfx.FillRound(g, t.Input, r, t.SmallRadius);
            Gfx.DrawRound(g, Box.Focused ? t.Accent : t.Border, r, t.SmallRadius, Box.Focused ? 1.5f : 1f);
            Rectangle tr = ThumbRect();
            if (!tr.IsEmpty)
                Gfx.FillRound(g, draggingThumb ? t.Accent : (hoverBar ? t.SubText : t.Track), tr, tr.Width / 2);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) syncTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
