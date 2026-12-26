using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>Modern Windows 11-style fully-themed settings window. Every change applies immediately.</summary>
    internal class SettingsForm : Form, IMessageFilter
    {
        readonly AppSettings s;
        readonly List<ClipItem> items;
        readonly Func<bool> apply;
        readonly Action clearHistory, exportHistory, exitApp;
        readonly Panel header, sidebar, footer;
        readonly ThemedScrollPane scrollPane;
        readonly Panel pageStack;
        readonly GlyphButton btnClose;
        readonly Bitmap headerIcon;
        readonly List<NavButton> navButtons = new List<NavButton>();
        Label hotkeyStatus, opacityLabel, statsLabel;
        ThemedInput customSep;
        AccentPicker accentPicker;
        int currentTab;
        bool enlarged;
        Rectangle restoreBounds;
        Font pageTitleFont;

        static int S(int v) { return Theme.S(v); }
        int HeaderHeight { get { return S(46); } }
        static readonly string[] HotkeyKeys = BuildKeyList();

        static string[] BuildKeyList()
        {
            var keys = new List<string>();
            for (char c = 'A'; c <= 'Z'; c++) keys.Add(c.ToString());
            for (int i = 0; i <= 9; i++) keys.Add("D" + i);
            for (int i = 1; i <= 12; i++) keys.Add("F" + i);
            keys.Add("Space"); keys.Add("Insert"); keys.Add("Oemtilde");
            return keys.ToArray();
        }

        public SettingsForm(AppSettings settings, List<ClipItem> items, Func<bool> apply, Action clearHistory, Action exportHistory, Action exitApp, Icon icon)
        {
            s = settings;
            this.items = items;
            this.apply = apply;
            this.clearHistory = clearHistory;
            this.exportHistory = exportHistory;
            this.exitApp = exitApp;
            pageTitleFont = new Font(Fonts.Title.FontFamily, Fonts.Title.Size + 3.5f, FontStyle.Bold);
            headerIcon = null;

            Text = "SNAG Settings";
            Icon = icon;
            Font = Fonts.Ui;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ClientSize = new Size(S(780), S(610));
            MinimumSize = new Size(S(680), S(480));

            // Custom frameless themed titlebar
            header = new Panel { Dock = DockStyle.Top, Height = HeaderHeight };
            header.Paint += PaintHeader;
            header.MouseDown += (o, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (EdgeHitAtClient(e.Location) != Native.HTCLIENT) return;
                if (e.Clicks == 2) { ToggleEnlarge(); return; }
                enlarged = false;
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0x00A1, (IntPtr)Native.HTCAPTION, IntPtr.Zero);
            };
            btnClose = new GlyphButton(Glyphs.Close) { GlyphFont = Fonts.IconSmall };
            btnClose.Click += (o, e) => Close();
            header.Controls.Add(btnClose);
            header.Resize += (o, e) =>
            {
                int bs = S(30);
                btnClose.SetBounds(header.Width - bs - S(8), (HeaderHeight - bs) / 2, bs, bs);
            };

            sidebar = new Panel { Dock = DockStyle.Left, Width = S(190), Padding = new Padding(S(10), S(14), S(10), S(12)) };
            sidebar.Paint += (o, e) =>
            {
                using (var p = new Pen(Theme.Current.Border))
                    e.Graphics.DrawLine(p, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
            };

            scrollPane = new ThemedScrollPane { Dock = DockStyle.Fill };
            pageStack = scrollPane.Inner;
            scrollPane.Resize += (o, e) => LayoutPageStack();

            footer = new Panel { Dock = DockStyle.Bottom, Height = S(56), Padding = new Padding(S(18), S(12), S(18), S(12)) };
            footer.Paint += (o, e) =>
            {
                using (var p = new Pen(Theme.Current.Border))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            var exitBtn = new ThemedButton("Exit app", ButtonKind.Danger);
            exitBtn.Click += (o, e) => { Close(); if (exitApp != null) exitApp(); };
            var doneBtn = new ThemedButton("Done", ButtonKind.Primary);
            doneBtn.Click += (o, e) => Close();
            footer.Controls.Add(exitBtn);
            footer.Controls.Add(doneBtn);
            footer.Resize += (o, e) =>
            {
                int fy = (footer.Height - exitBtn.Height) / 2;
                exitBtn.Location = new Point(S(18), fy);
                doneBtn.Location = new Point(footer.Width - doneBtn.Width - S(18), fy);
            };

            Controls.Add(scrollPane);
            Controls.Add(sidebar);
            Controls.Add(footer);
            Controls.Add(header);
            foreach (Control edgeCtrl in new Control[] { header, sidebar, footer, scrollPane }) EnableEdgeResize(edgeCtrl);

            BuildSidebar();
            SelectTab(0);
            ApplyTheme();
        }

        // ---------- Frameless DWM Window Plumbing ----------

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= Native.WS_THICKFRAME;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDwm();
        }

        void ApplyDwm()
        {
            if (!IsHandleCreated) return;
            Native.SetDwm(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, Theme.Current.Dark ? 1 : 0);
            Native.SetDwm(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, 2);
            Native.SetDwm(Handle, Native.DWMWA_BORDER_COLOR, Theme.ColorRef(Theme.Current.Border));
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_NCCALCSIZE:
                    if (m.WParam != IntPtr.Zero) { m.Result = IntPtr.Zero; return; }
                    break;
                case Native.WM_NCHITTEST:
                    m.Result = (IntPtr)HitTestNonClient(m.LParam);
                    return;
                case Native.WM_NCLBUTTONDBLCLK:
                    if (m.WParam == (IntPtr)Native.HTCAPTION) ToggleEnlarge();
                    return;
                case Native.WM_NCACTIVATE:
                    m.LParam = (IntPtr)(-1);
                    base.WndProc(ref m);
                    Invalidate();
                    return;
                case Native.WM_NCPAINT:
                case Native.WM_NCUAHDRAWCAPTION:
                case Native.WM_NCUAHDRAWFRAME:
                    m.Result = IntPtr.Zero;
                    return;
            }
            base.WndProc(ref m);
        }

        int EdgeHitAtClient(Point p)
        {
            int g = S(6);
            bool l = p.X < g, r = p.X >= ClientSize.Width - g, t = p.Y < g, b = p.Y >= ClientSize.Height - g;
            if (t && l) return Native.HTTOPLEFT;
            if (t && r) return Native.HTTOPRIGHT;
            if (b && l) return Native.HTBOTTOMLEFT;
            if (b && r) return Native.HTBOTTOMRIGHT;
            if (l) return Native.HTLEFT;
            if (r) return Native.HTRIGHT;
            if (t) return Native.HTTOP;
            if (b) return Native.HTBOTTOM;
            return Native.HTCLIENT;
        }

        void EnableEdgeResize(Control c)
        {
            c.MouseMove += (o, e) =>
            {
                Point p = PointToClient(c.PointToScreen(e.Location));
                int ht = EdgeHitAtClient(p);
                if (ht == Native.HTLEFT || ht == Native.HTRIGHT) c.Cursor = Cursors.SizeWE;
                else if (ht == Native.HTTOP || ht == Native.HTBOTTOM) c.Cursor = Cursors.SizeNS;
                else if (ht == Native.HTTOPLEFT || ht == Native.HTBOTTOMRIGHT) c.Cursor = Cursors.SizeNWSE;
                else if (ht == Native.HTTOPRIGHT || ht == Native.HTBOTTOMLEFT) c.Cursor = Cursors.SizeNESW;
                else if (c.Cursor != Cursors.Default && c != scrollPane) c.Cursor = Cursors.Default;
            };
            c.MouseDown += (o, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                Point p = PointToClient(c.PointToScreen(e.Location));
                int ht = EdgeHitAtClient(p);
                if (ht != Native.HTCLIENT)
                {
                    enlarged = false;
                    Native.ReleaseCapture();
                    Native.SendMessage(Handle, 0x00A1, (IntPtr)ht, IntPtr.Zero);
                }
            };
        }

        int HitTestNonClient(IntPtr lParam)
        {
            long lp = lParam.ToInt64();
            var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int edge = EdgeHitAtClient(p);
            if (edge != Native.HTCLIENT) return edge;
            if (p.Y < HeaderHeight && !btnClose.Bounds.Contains(p)) return Native.HTCAPTION;
            return Native.HTCLIENT;
        }

        void ToggleEnlarge()
        {
            if (!enlarged)
            {
                restoreBounds = Bounds;
                enlarged = true;
                Bounds = Screen.FromControl(this).WorkingArea;
            }
            else
            {
                enlarged = false;
                if (restoreBounds.Width >= MinimumSize.Width && restoreBounds.Height >= MinimumSize.Height)
                    Bounds = restoreBounds;
            }
            LayoutPageStack();
        }

        void PaintHeader(object sender, PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.HeaderBg);
            using (var p = new Pen(t.Border)) g.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
            int tx = S(14), ic = S(20);
            SnagLogo.Draw(g, new Rectangle(tx, (HeaderHeight - ic) / 2, ic, ic), t.Text, t.Accent, false);
            tx += ic + S(9);
            TextRenderer.DrawText(g, "SNAG Settings", Fonts.Title, new Rectangle(tx, 0, Math.Max(0, btnClose.Left - tx - S(8)), HeaderHeight), t.Text, Gfx.Line);
        }

        // Route mouse wheel smoothly to scrollPane regardless of which child control is hovered
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg == 0x020A && Visible) // WM_MOUSEWHEEL
            {
                Point pt = scrollPane.PointToClient(Cursor.Position);
                if (scrollPane.ClientRectangle.Contains(pt))
                {
                    int delta = (short)((long)m.WParam >> 16);
                    scrollPane.ScrollBy(-delta / 120 * S(56));
                    return true;
                }
            }
            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Application.AddMessageFilter(this);
            LayoutPageStack();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Application.RemoveMessageFilter(this);
            base.OnFormClosed(e);
        }

        // ---------- Sidebar & Pages ----------

        void BuildSidebar()
        {
            var tabs = new[]
            {
                new { Glyph = Glyphs.Palette, Text = "Appearance" },
                new { Glyph = Glyphs.Paste, Text = "Pasting" },
                new { Glyph = Glyphs.History, Text = "History" },
                new { Glyph = Glyphs.Shield, Text = "System & Privacy" },
                new { Glyph = Glyphs.Emoji, Text = "Extras & GIFs" },
                new { Glyph = Glyphs.Info, Text = "Data & Shortcuts" }
            };
            int y = S(14);
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                var nb = new NavButton(tabs[i].Glyph, tabs[i].Text)
                {
                    Bounds = new Rectangle(S(10), y, sidebar.Width - S(20), S(36)),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };
                nb.Click += (o, e) => SelectTab(idx);
                navButtons.Add(nb);
                sidebar.Controls.Add(nb);
                y += S(42);
            }
        }

        void SelectTab(int index)
        {
            currentTab = index;
            for (int i = 0; i < navButtons.Count; i++) navButtons[i].Active = i == index;
            BuildTab(index);
            ApplyTheme();
        }

        /// <summary>Shows the new Win+V state after Explorer has restarted.</summary>
        public void RefreshSystemPage() { if (currentTab == 3) SelectTab(3); }

        void BuildTab(int tab)
        {
            pageStack.SuspendLayout();
            pageStack.Controls.Clear();
            hotkeyStatus = null;
            opacityLabel = null;
            statsLabel = null;
            customSep = null;
            accentPicker = null;

            switch (tab)
            {
                case 0: BuildAppearance(); break;
                case 1: BuildPasting(); break;
                case 2: BuildHistory(); break;
                case 3: BuildSystemPrivacy(); break;
                case 4: BuildExtrasGifs(); break;
                case 5: BuildDataShortcuts(); break;
            }

            pageStack.ResumeLayout(true);
            LayoutPageStack();
            scrollPane.ResetScroll();
        }

        void LayoutPageStack()
        {
            int padX = S(24);
            int padTop = S(18);
            int availW = Math.Max(S(380), scrollPane.ClientSize.Width - padX * 2 - scrollPane.ScrollbarWidth);
            pageStack.Left = padX;
            pageStack.Width = availW;

            int y = padTop;
            for (int i = 0; i < pageStack.Controls.Count; i++)
            {
                Control c = pageStack.Controls[i];
                int topGap = (c.Tag as string) == "groupheader" ? S(14) : 0;
                int botGap = (c.Tag as string) == "pageheader" ? S(12) :
                             (c.Tag as string) == "groupheader" ? S(6) : S(10);
                y += topGap;
                c.Left = 0;
                c.Top = y;
                c.Width = availW;
                if (c is SettingsCard) ((SettingsCard)c).LayoutRows(availW);
                else if (c is Label) c.MaximumSize = new Size(availW, 0);
                y += c.Height + botGap;
            }
            pageStack.Height = Math.Max(S(40), y + S(18));
            scrollPane.UpdateScroll();
        }

        // ---------- Page 1: Appearance ----------

        void BuildAppearance()
        {
            PageHeader("Appearance", "Customize the color palette, density, and visual details of SNAG.");

            GroupHeader("Theme & Colors");
            var c1 = AddCard();
            c1.AddControl("Color theme", "Follow Windows or choose a built-in palette",
                MakeSelect(AppSettings.ThemeNames, AppSettings.ThemeLabels, s.Theme.ToString(),
                    v => { s.Theme = (ThemeMode)Enum.Parse(typeof(ThemeMode), v); }, true));

            accentPicker = new AccentPicker(s, () => Changed(true));
            c1.AddControl("Accent color", "Highlight color for active tabs, sliders, switches, and buttons", accentPicker);

            var opRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
            var slider = new ThemedSlider(60, 100, s.Opacity, 178) { Margin = new Padding(0) };
            opacityLabel = new Label { Text = slider.Value + "%", AutoSize = true, Tag = "sub", Margin = new Padding(S(8), S(6), 0, 0) };
            slider.ValueChanged += v => { s.Opacity = v; if (opacityLabel != null) opacityLabel.Text = v + "%"; Changed(false); };
            opRow.Controls.Add(slider);
            opRow.Controls.Add(opacityLabel);
            c1.AddControl("Window opacity", "Adjust transparency of the main clipboard window", opRow);

            GroupHeader("Layout & Typography");
            var c2 = AddCard();
            c2.AddControl("Card density", "Control spacing and preview lines per clipboard item",
                MakeSelect(new[] { "Compact", "Comfortable", "Expanded" }, new[] { "Compact", "Comfortable", "Expanded" },
                    s.Density.ToString(), v => { s.Density = (CardDensity)Enum.Parse(typeof(CardDensity), v); }, true));
            c2.AddControl("Corner style", "Sharp, standard rounded, or extra-rounded corners",
                MakeSelect(new[] { "Sharp", "Rounded", "Pill" }, new[] { "Sharp", "Rounded", "Extra rounded" },
                    s.CornerStyle.ToString(), v => { s.CornerStyle = (CornerStyle)Enum.Parse(typeof(CornerStyle), v); }, true));
            c2.AddControl("Text size", "Scale UI and item preview typography",
                MakeSelect(new[] { "Small", "Normal", "Large" }, new[] { "Small", "Normal", "Large" },
                    s.FontScale.ToString(), v => { s.FontScale = (FontScale)Enum.Parse(typeof(FontScale), v); }, true));

            GroupHeader("Card Details & Window");
            var c3 = AddCard();
            c3.AddToggle("Color accent stripe", "Show a type-colored left bar on each clipboard item", s.ShowTypeStripe, v => { s.ShowTypeStripe = v; Changed(true); });
            c3.AddToggle("Card borders", "Draw subtle outlines around items and tiles", s.ShowCardBorders, v => { s.ShowCardBorders = v; Changed(true); });
            c3.AddToggle("Type badges & usage counts", "Show content labels and paste counts on items", s.ShowBadges, v => { s.ShowBadges = v; Changed(true); });
            c3.AddToggle("Source app & timestamp", "Show where and when each item was copied", s.ShowMetadata, v => { s.ShowMetadata = v; Changed(true); });
            c3.AddToggle("Animations", "3D shapes, bounces and confetti. They stop by themselves while SNAG is hidden", s.Animations, v => { s.Animations = v; Changed(false); });
            c3.AddToggle("Always on top", "Keep Smart Clipboard above other windows", s.TopMost, v => { s.TopMost = v; Changed(false); });
        }

        // ---------- Page 2: Pasting ----------

        void BuildPasting()
        {
            PageHeader("Pasting", "Choose what a click does, plus multi-select behavior, and file path formatting.");

            GroupHeader("Click & Multi-Paste");
            var c1 = AddCard();
            c1.AddControl("Clicking an item", "What a left-click does in every tab",
                MakeSelect(new[] { "Copy", "Paste", "Select" }, new[] { "Copies it", "Pastes right away", "Selects (double-click pastes)" },
                    s.ClickAction.ToString(), v => s.ClickAction = (ClickAction)Enum.Parse(typeof(ClickAction), v), false));
            c1.AddControl("Multi-paste order", "Order used when pasting several selected items",
                MakeSelect(new[] { "selection", "list" }, new[] { "Selection order", "List order" },
                    s.SelectionOrder ? "selection" : "list", v => s.SelectionOrder = v == "selection", false));
            c1.AddControl("Multi-paste separator", "Inserted between multiple selected text items",
                MakeSelect(AppSettings.SeparatorNames, AppSettings.SeparatorLabels, s.Separator, v =>
                {
                    s.Separator = v;
                    if (customSep != null) { customSep.InputEnabled = v == "Custom"; customSep.ApplyTheme(); }
                }, false));
            customSep = new ThemedInput((s.CustomSeparator ?? "").Replace("\r\n", "\\n").Replace("\t", "\\t"), 220);
            customSep.InputEnabled = s.Separator == "Custom";
            customSep.Box.TextChanged += (o, e) => { s.CustomSeparator = customSep.Box.Text.Replace("\\n", "\r\n").Replace("\\t", "\t"); Changed(false); };
            c1.AddControl("Custom separator", "Use \\n for new line and \\t for tab", customSep);

            GroupHeader("Formatting & Window Behavior");
            var c2 = AddCard();
            c2.AddToggle("Keep rich formatting", "Preserve HTML and RTF styling when pasting", s.KeepFormatting, v => { s.KeepFormatting = v; Changed(false); });
            c2.AddToggle("Hide window after pasting", "Automatically close the panel after each paste", s.HideAfterPaste, v => { s.HideAfterPaste = v; Changed(false); });
            c2.AddToggle("Move pasted items to top", "Bump recently pasted items back to the top of history", s.MovePastedToTop, v => { s.MovePastedToTop = v; Changed(false); });

            GroupHeader("File Paths");
            var c3 = AddCard();
            c3.AddControl("Path copy format", "Formatting used when copying or pasting file paths",
                MakeSelect(new[] { "Standard", "Quoted", "ForwardSlashes" },
                    new[] { @"Standard (C:\folder\file.txt)", "Quoted (\"C:\\folder\\file.txt\")", "Forward slashes (C:/folder/file.txt)" },
                    s.PathFormat.ToString(), v => { s.PathFormat = (PathFormat)Enum.Parse(typeof(PathFormat), v); }, false));
            c3.AddToggle("Paste files as text paths", "Paste copied files as plain paths instead of file objects", s.PasteFilesAsPaths, v => { s.PasteFilesAsPaths = v; Changed(false); });
        }

        // ---------- Page 3: History ----------

        void BuildHistory()
        {
            PageHeader("History", "Control how many items are stored, how they are sorted, and what gets captured.");

            GroupHeader("Storage & Sorting");
            var c1 = AddCard();
            var max = new ThemedNumber(1, 5000, 10, s.MaxItems, 132);
            max.ValueChanged += v => { s.MaxItems = v; Changed(false); };
            c1.AddControl("Items to keep", "Oldest unpinned items are removed first; pinned items always stay", max);
            c1.AddControl("Default sort order", "Order items by recency or paste frequency",
                MakeSelect(new[] { "Recent", "MostUsed" }, new[] { "Most recently copied", "Most frequently used" },
                    s.SortBy.ToString(), v => { s.SortBy = (SortMode)Enum.Parse(typeof(SortMode), v); }, false));
            c1.AddToggle("Keep pinned items on top", "Always pin starred entries above regular history", s.PinnedOnTop, v => { s.PinnedOnTop = v; Changed(false); });
            c1.AddToggle("Remember history after restart", "Persist clipboard history locally on disk", s.PersistHistory, v => { s.PersistHistory = v; Changed(false); });

            GroupHeader("Capture & Feedback");
            var c2 = AddCard();
            c2.AddToggle("Capture images", "Save screenshots and copied pictures to history", s.CaptureImages, v => { s.CaptureImages = v; Changed(false); });
            c2.AddToggle("Capture files & media", "Track copied files, photos, videos, and folders", s.CaptureFiles, v => { s.CaptureFiles = v; Changed(false); });
            c2.AddToggle("Hover previews", "Show a large preview popup when hovering over items", s.HoverPreview, v => { s.HoverPreview = v; Changed(false); });
            c2.AddToggle("Confirmation toasts", "Show brief notifications for copy, pin, and favorite actions", s.ShowToast, v => { s.ShowToast = v; Changed(false); });
        }

        // ---------- Page 4: System & Privacy ----------

        void BuildSystemPrivacy()
        {
            PageHeader("System & Privacy", "Replace Windows Win+V, set your shortcut, and configure privacy & startup.");

            GroupHeader("Windows Clipboard (Win+V)");
            var cWinV = AddCard();
            if (s.ReplaceWinV)
            {
                var revertBtn = new ThemedButton("Revert to Windows Win+V", ButtonKind.Danger);
                revertBtn.Click += (o, e) =>
                {
                    WindowsWinV.RestartPending = WindowsWinV.Owned;
                    WindowsWinV.SetDisabled(false);
                    s.ReplaceWinV = false;
                    AppSettings.WindowsClipboardHistoryEnabled = true;
                    Changed(false);
                    SelectTab(3);
                };
                cWinV.AddControl(
                    WindowsWinV.RestartPending ? "SNAG is replacing Windows Win+V" : "Windows Win+V is completely off",
                    WindowsWinV.RestartPending
                        ? "Windows can still answer Win+V while an administrator window is focused, until Explorer restarts."
                        : "Win+V only ever opens SNAG, and stays off for Windows even while SNAG is closed. Revert brings it back.",
                    revertBtn);
            }
            else
            {
                var replaceBtn = new ThemedButton("Replace Windows Win+V", ButtonKind.Primary);
                replaceBtn.Click += (o, e) =>
                {
                    s.ReplaceWinV = true;
                    AppSettings.WindowsClipboardHistoryEnabled = false;
                    AppSettings.StartWithWindows = true;
                    Changed(false);
                    SelectTab(3);
                };
                cWinV.AddControl(
                    "Use SNAG as your official Win+V",
                    "Turns the Windows clipboard panel off completely, gives Win+V to SNAG, and enables Start with Windows.",
                    replaceBtn);
            }
            if (WindowsWinV.RestartPending)
            {
                var restartBtn = new ThemedButton("Restart Explorer", ButtonKind.Primary);
                restartBtn.Click += (o, e) => { restartBtn.Enabled = false; WindowsWinV.RestartExplorer(); };
                cWinV.AddControl(
                    s.ReplaceWinV ? "Finish turning Windows Win+V off" : "Finish bringing Windows Win+V back",
                    "The taskbar blinks and open folder windows close. Signing out and back in does the same.",
                    restartBtn);
            }

            GroupHeader("Fallback Shortcut");
            var c1 = AddCard();
            var hk = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            hk.Controls.Add(ModChip("Win", s.HotkeyWin, v => s.HotkeyWin = v));
            hk.Controls.Add(ModChip("Ctrl", s.HotkeyCtrl, v => s.HotkeyCtrl = v));
            hk.Controls.Add(ModChip("Alt", s.HotkeyAlt, v => s.HotkeyAlt = v));
            hk.Controls.Add(ModChip("Shift", s.HotkeyShift, v => s.HotkeyShift = v));
            var keyLabels = HotkeyKeys.Select(k => AppSettings.KeyLabel(k)).ToArray();
            var keySel = new ThemedSelect(HotkeyKeys, keyLabels, s.HotkeyKey, 92) { Margin = new Padding(S(4), 0, 0, 0) };
            keySel.SelectedChanged += v => { s.HotkeyKey = v; Changed(false); };
            hk.Controls.Add(keySel);
            c1.AddFullWidth("Show / hide shortcut", "Press anywhere to open or close Smart Clipboard", hk);
            hotkeyStatus = new Label { AutoSize = true, Margin = new Padding(0) };
            c1.AddFullWidth(null, null, hotkeyStatus);
            UpdateHotkeyStatus(true);

            GroupHeader("Privacy");
            var c2 = AddCard();
            c2.AddToggle("Skip private content", "Ignore passwords and content marked private by password managers", s.RespectPrivacy, v => { s.RespectPrivacy = v; Changed(false); });
            var ignored = new ThemedInput(s.IgnoredApps, 220);
            ignored.Box.TextChanged += (o, e) => { s.IgnoredApps = ignored.Box.Text; Changed(false); };
            c2.AddControl("Ignored apps", "Comma-separated names, e.g. KeePass, 1Password", ignored);
            c2.AddToggle("Pause capturing", "Temporarily stop recording new clipboard items", s.Paused, v => { s.Paused = v; Changed(false); });

            GroupHeader("Windows Integration");
            var c3 = AddCard();
            c3.AddToggle("Start with Windows", "Launch Smart Clipboard silently when you sign in", AppSettings.StartWithWindows, v => { AppSettings.StartWithWindows = v; });
            c3.AddToggle("Hide system tray icon", "Stay running silently in background — use shortcut to reopen", s.HideTrayIcon, v => { s.HideTrayIcon = v; Changed(false); });
        }

        // ---------- Page 5: Extras & GIFs ----------

        void BuildExtrasGifs()
        {
            PageHeader("Extras & GIFs", "Configure online GIF search and manage your local GIFs, favorites, and custom items.");

            GroupHeader("Online GIF Search");
            var c1 = AddCard();
            string curGifProv = (string.IsNullOrEmpty(s.GifProvider) || s.GifProvider == "Tenor") ? "KLIPY" : s.GifProvider;
            c1.AddControl("GIF provider", "Tenor was discontinued by Google in 2026; KLIPY offers a free tier",
                MakeSelect(new[] { "KLIPY", "GIPHY" }, new[] { "KLIPY (Free tier)", "GIPHY" }, curGifProv, v => s.GifProvider = v, false));

            var keyRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var gifKey = new ThemedInput(s.GifApiKey ?? "", 162, true) { Margin = new Padding(0, 0, S(6), 0) };
            gifKey.Box.TextChanged += (o, e) => { s.GifApiKey = gifKey.Box.Text.Trim(); Changed(false); };
            var revealBtn = new ThemedButton("Show", ButtonKind.Subtle) { Margin = new Padding(0) };
            revealBtn.Click += (o, e) =>
            {
                gifKey.Box.UseSystemPasswordChar = !gifKey.Box.UseSystemPasswordChar;
                revealBtn.LabelText = gifKey.Box.UseSystemPasswordChar ? "Show" : "Hide";
            };
            keyRow.Controls.Add(gifKey);
            keyRow.Controls.Add(revealBtn);
            c1.AddControl("API key", "Optional — local GIFs always work offline without a key", keyRow);

            var links = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0) };
            var klipyBtn = new ThemedButton("Get KLIPY key…") { Margin = new Padding(0, 0, S(8), S(4)) };
            klipyBtn.Click += (o, e) => { try { Process.Start(new ProcessStartInfo("https://partner.klipy.com") { UseShellExecute = true }); } catch { } };
            var giphyBtn = new ThemedButton("Get GIPHY key…") { Margin = new Padding(0, 0, S(8), S(4)) };
            giphyBtn.Click += (o, e) => { try { Process.Start(new ProcessStartInfo("https://developers.giphy.com") { UseShellExecute = true }); } catch { } };
            var gifFolderBtn = new ThemedButton("Open local GIFs folder") { Margin = new Padding(0, 0, S(8), S(4)) };
            gifFolderBtn.Click += (o, e) => { try { Directory.CreateDirectory(GifPanel.LocalGifsDir); Process.Start("explorer.exe", "\"" + GifPanel.LocalGifsDir + "\""); } catch { } };
            links.Controls.Add(klipyBtn);
            links.Controls.Add(giphyBtn);
            links.Controls.Add(gifFolderBtn);
            c1.AddFullWidth("Quick actions", "Open provider portals or drop .gif files directly into your local library", links);

            GroupHeader("Saved Favorites & Custom Items");
            var c2 = AddCard();
            int favCount = ExtrasData.GetFavorites("emoji").Count + ExtrasData.GetFavorites("kaomoji").Count +
                           ExtrasData.GetFavorites("symbol").Count + ExtrasData.GetFavorites("fancy").Count +
                           ExtrasData.GetFavorites("gif").Count;
            int customCount = ExtrasData.GetCustoms("emoji").Count + ExtrasData.GetCustoms("kaomoji").Count +
                              ExtrasData.GetCustoms("symbol").Count;
            var sumLbl = new Label
            {
                AutoSize = true,
                Tag = "sub",
                Text = string.Format("Favorites: {0} saved   ·   Custom items: {1} saved\r\n" +
                    "Tips: Hold left-click on any item to zoom outside the window  ·  Middle-click or right-click to favorite  ·  Click + to add custom items.",
                    favCount, customCount)
            };
            c2.AddFullWidth(null, null, sumLbl);
        }

        // ---------- Page 6: Data & Shortcuts ----------

        void BuildDataShortcuts()
        {
            PageHeader("Data & Shortcuts", "All history, images, and preferences stay locally on your PC.");

            GroupHeader("Storage Summary");
            var c1 = AddCard();
            statsLabel = new Label { AutoSize = true, Tag = "sub" };
            c1.AddFullWidth(null, null, statsLabel);
            UpdateStats();

            GroupHeader("Maintenance");
            var c2 = AddCard();
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0) };
            var exportBtn = new ThemedButton("Export text history…") { Margin = new Padding(0, 0, S(8), S(6)) };
            exportBtn.Click += (o, e) => { if (exportHistory != null) exportHistory(); };
            var folderBtn = new ThemedButton("Open data folder") { Margin = new Padding(0, 0, S(8), S(6)) };
            folderBtn.Click += (o, e) => { try { Process.Start("explorer.exe", "\"" + Program.DataDir + "\""); } catch { } };
            var resetBtn = new ThemedButton("Reset appearance") { Margin = new Padding(0, 0, S(8), S(6)) };
            resetBtn.Click += (o, e) =>
            {
                s.Theme = ThemeMode.Pop;
                s.Accent = "Purple";
                s.Opacity = 100;
                s.Density = CardDensity.Comfortable;
                s.CornerStyle = CornerStyle.Rounded;
                s.FontScale = FontScale.Normal;
                s.ShowTypeStripe = false;
                s.ShowCardBorders = false;
                s.ShowBadges = false;
                s.ShowMetadata = true;
                Changed(true);
            };
            var clearBtn = new ThemedButton("Clear unpinned history", ButtonKind.Danger) { Margin = new Padding(0, 0, S(8), S(6)) };
            clearBtn.Click += (o, e) =>
            {
                if (MessageBox.Show(this, "Delete all clipboard history except pinned items?", "Smart Clipboard",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                {
                    clearHistory();
                    UpdateStats();
                }
            };
            actions.Controls.Add(exportBtn);
            actions.Controls.Add(folderBtn);
            actions.Controls.Add(resetBtn);
            actions.Controls.Add(clearBtn);
            c2.AddFullWidth(null, null, actions);

            GroupHeader("Keyboard & Mouse Shortcuts");
            var c3 = AddCard();
            var pairs = new[]
            {
                new[] { "Hold left-click", "Zoom item outside the window (glide to preview neighbors)" },
                new[] { "Double-click titlebar", "Enlarge window to working area / restore" },
                new[] { "Ctrl + Tab", "Switch mode (Clips, Emoji, Kaomoji, Symbols, GIFs, Fancy)" },
                new[] { "Tab / Shift + Tab", "Cycle active filter or category" },
                new[] { "Click / Right-click a category", "Add or remove it / show only that one" },
                new[] { "Ctrl + N", "New snippet or add custom Emoji / Kaomoji / Symbol / GIF" },
                new[] { "Ctrl + C / Ctrl + Shift + C", "Copy item(s) / copy paths or plain text" },
                new[] { "Ctrl + E / F2", "Edit text item / rename item label" },
                new[] { "Ctrl + P / Middle-click", "Pin clipboard item / favorite extra item" },
                new[] { "Ctrl + 1..9", "Quick paste item 1–9" }
            };
            foreach (var p in pairs) c3.AddShortcutRow(p[0], p[1]);
        }

        void UpdateStats()
        {
            if (statsLabel == null) return;
            int total = items.Count;
            int pinned = items.Count(x => x.Pinned);
            int texts = items.Count(x => x.Kind == ClipKind.Text);
            int imgs = items.Count(x => x.Kind == ClipKind.Image);
            int files = items.Count(x => x.Kind == ClipKind.Files);
            long imgBytes = 0;
            try
            {
                if (Directory.Exists(HistoryStore.ImagesDir))
                    foreach (string f in Directory.GetFiles(HistoryStore.ImagesDir, "*.png"))
                        imgBytes += new FileInfo(f).Length;
            }
            catch { }
            statsLabel.Text = string.Format(
                "Total items: {0} ({1} pinned)   ·   {2} text  ·  {3} images  ·  {4} file entries\r\nImage cache: {5}   ·   Folder: {6}",
                total, pinned, texts, imgs, files, ShellInfo.FormatSize(imgBytes), Program.DataDir);
        }

        // ---------- Page Building Helpers ----------

        void PageHeader(string title, string subtitle)
        {
            var p = new Panel { Tag = "pageheader", Height = S(46) };
            var l = new Label { Text = title, AutoSize = true, Font = pageTitleFont, Location = new Point(0, 0), Tag = "pagetitle" };
            var sub = new Label { Text = subtitle, AutoSize = true, Location = new Point(0, S(26)), Tag = "sub" };
            p.Controls.Add(l);
            p.Controls.Add(sub);
            pageStack.Controls.Add(p);
        }

        void GroupHeader(string title)
        {
            var l = new Label { Text = title, AutoSize = true, UseMnemonic = false, Font = Fonts.UiSemi, Tag = "groupheader", Height = S(20) };
            pageStack.Controls.Add(l);
        }

        SettingsCard AddCard()
        {
            var c = new SettingsCard();
            pageStack.Controls.Add(c);
            return c;
        }

        ThemedSelect MakeSelect(string[] values, string[] labels, string current, Action<string> set, bool rethemes)
        {
            var sel = new ThemedSelect(values, labels, current, 224);
            sel.SelectedChanged += v => { set(v); Changed(rethemes); };
            return sel;
        }

        ThemedChipToggle ModChip(string text, bool value, Action<bool> set)
        {
            var ch = new ThemedChipToggle(text, value) { Margin = new Padding(0, 0, S(6), 0) };
            ch.Toggled += () => { set(ch.Checked); Changed(false); };
            return ch;
        }

        void Changed(bool rethemes)
        {
            bool ok = apply();
            s.Save();
            UpdateHotkeyStatus(ok);
            if (rethemes) ApplyTheme();
        }

        void UpdateHotkeyStatus(bool ok)
        {
            if (hotkeyStatus == null) return;
            if (s.ReplaceWinV)
            {
                hotkeyStatus.Text = ok
                    ? "Win+V replacement is active. The fallback shortcut above is only used if you revert."
                    : "Could not install the Win+V keyboard hook. Try restarting Smart Clipboard.";
                hotkeyStatus.ForeColor = ok ? Theme.Current.Accent : Theme.Current.Danger;
                hotkeyStatus.Tag = ok ? "accent" : "danger";
                return;
            }
            hotkeyStatus.Text = ok ? "Active: press " + s.HotkeyText + " anywhere to show or hide Smart Clipboard."
                                   : s.HotkeyText + " is unavailable (used by another app, or needs a modifier). Try another.";
            hotkeyStatus.ForeColor = ok ? Theme.Current.SubText : Theme.Current.Danger;
            hotkeyStatus.Tag = ok ? "sub" : "danger";
        }

        void ApplyTheme()
        {
            Theme t = Theme.Current;
            ApplyDwm();
            Font = Fonts.Ui;
            BackColor = t.Bg;
            ForeColor = t.Text;
            header.BackColor = t.HeaderBg;
            btnClose.BgOverride = t.HeaderBg;
            sidebar.BackColor = t.HeaderBg;
            footer.BackColor = t.HeaderBg;
            scrollPane.BackColor = t.Bg;
            pageStack.BackColor = t.Bg;
            ThemeControls(scrollPane, t);
            ThemeControls(footer, t);
            foreach (var nb in navButtons) nb.Invalidate();
            if (accentPicker != null) accentPicker.Invalidate();
            header.Invalidate(true);
            footer.Invalidate(true);
            scrollPane.Invalidate(true);
            Invalidate(true);
        }

        void ThemeControls(Control parent, Theme t)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is ThemedInput) { ((ThemedInput)c).ApplyTheme(); continue; }
                if (c is ThemedNumber) { ((ThemedNumber)c).ApplyTheme(); continue; }
                if (c is FlatControl) { c.BackColor = parent.BackColor; c.Invalidate(); continue; }
                if (c is SettingsCard) { c.BackColor = t.Surface; ThemeControls(c, t); c.Invalidate(); continue; }
                string tag = c.Tag as string;
                c.BackColor = parent.BackColor;
                c.ForeColor = tag == "accent" ? t.Accent : tag == "sub" ? t.SubText : tag == "danger" ? t.Danger : t.Text;
                if (tag == "pagetitle") c.Font = pageTitleFont;
                else if (tag == "groupheader") c.Font = Fonts.UiSemi;
                else if (tag == "rowtitle") c.Font = Fonts.Ui;
                else if (tag == "sub") c.Font = Fonts.UiSmall;
                else if (tag == "mono") c.Font = Fonts.Mono;
                else c.Font = Fonts.Ui;
                ThemeControls(c, t);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (pageTitleFont != null) pageTitleFont.Dispose();
                if (headerIcon != null) headerIcon.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------- Custom Settings Controls ----------

        class SettingsCard : Panel
        {
            class RowDef
            {
                public Label Title, Sub;
                public Control Right;
                public bool FullWidth, Shortcut;
                public int DividerY;
            }

            readonly List<RowDef> rows = new List<RowDef>();

            public SettingsCard()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            public void AddControl(string title, string subtitle, Control right)
            {
                var r = new RowDef
                {
                    Title = new Label { Text = title, AutoSize = true, UseMnemonic = false, Tag = "rowtitle" },
                    Sub = string.IsNullOrEmpty(subtitle) ? null : new Label { Text = subtitle, AutoSize = true, UseMnemonic = false, Tag = "sub" },
                    Right = right
                };
                Controls.Add(r.Title);
                if (r.Sub != null) Controls.Add(r.Sub);
                if (right != null) Controls.Add(right);
                rows.Add(r);
            }

            public void AddToggle(string title, string subtitle, bool value, Action<bool> onChanged)
            {
                var sw = new ToggleSwitch(value);
                sw.Toggled += () => { if (onChanged != null) onChanged(sw.Checked); };
                AddControl(title, subtitle, sw);
            }

            public void AddFullWidth(string title, string subtitle, Control body)
            {
                var r = new RowDef
                {
                    Title = string.IsNullOrEmpty(title) ? null : new Label { Text = title, AutoSize = true, Tag = "rowtitle" },
                    Sub = string.IsNullOrEmpty(subtitle) ? null : new Label { Text = subtitle, AutoSize = true, Tag = "sub" },
                    Right = body,
                    FullWidth = true
                };
                if (r.Title != null) Controls.Add(r.Title);
                if (r.Sub != null) Controls.Add(r.Sub);
                if (body != null) Controls.Add(body);
                rows.Add(r);
            }

            public void AddShortcutRow(string keys, string desc)
            {
                var r = new RowDef
                {
                    Title = new Label { Text = keys, AutoSize = true, Tag = "mono" },
                    Right = new Label { Text = desc, AutoSize = true, Tag = "sub" },
                    Shortcut = true
                };
                Controls.Add(r.Title);
                Controls.Add(r.Right);
                rows.Add(r);
            }

            public void LayoutRows(int width)
            {
                Width = width;
                int padX = S(16), padY = S(11);
                int y = S(2);

                for (int i = 0; i < rows.Count; i++)
                {
                    RowDef r = rows[i];
                    r.DividerY = i > 0 ? y : -1;

                    int rowTop = y + padY;
                    if (r.Shortcut)
                    {
                        int keyW = S(182);
                        r.Title.Location = new Point(padX, rowTop);
                        r.Right.MaximumSize = new Size(Math.Max(S(120), width - padX * 2 - keyW), 0);
                        r.Right.Location = new Point(padX + keyW, rowTop + S(1));
                        int rh = Math.Max(r.Title.Height, r.Right.Height);
                        y = rowTop + rh + padY;
                    }
                    else if (r.FullWidth)
                    {
                        int cy = rowTop;
                        int innerW = Math.Max(S(160), width - padX * 2);
                        if (r.Title != null)
                        {
                            r.Title.MaximumSize = new Size(innerW, 0);
                            r.Title.Location = new Point(padX, cy);
                            cy += r.Title.Height + S(2);
                        }
                        if (r.Sub != null)
                        {
                            r.Sub.MaximumSize = new Size(innerW, 0);
                            r.Sub.Location = new Point(padX, cy);
                            cy += r.Sub.Height + S(6);
                        }
                        if (r.Right != null)
                        {
                            if (r.Right is Label || r.Right is FlowLayoutPanel) r.Right.MaximumSize = new Size(innerW, 0);
                            r.Right.Location = new Point(padX, cy);
                            cy += r.Right.Height;
                        }
                        y = cy + padY;
                    }
                    else
                    {
                        int rightW = r.Right != null ? r.Right.Width : 0;
                        int leftMaxW = Math.Max(S(120), width - padX * 2 - rightW - S(16));
                        r.Title.MaximumSize = new Size(leftMaxW, 0);
                        int leftH = r.Title.Height;
                        if (r.Sub != null)
                        {
                            r.Sub.MaximumSize = new Size(leftMaxW, 0);
                            leftH += S(2) + r.Sub.Height;
                        }
                        int rightH = r.Right != null ? r.Right.Height : 0;
                        int rowH = Math.Max(leftH, rightH);

                        int leftTop = rowTop + (rowH - leftH) / 2;
                        r.Title.Location = new Point(padX, leftTop);
                        if (r.Sub != null) r.Sub.Location = new Point(padX, leftTop + r.Title.Height + S(2));
                        if (r.Right != null) r.Right.Location = new Point(width - padX - rightW, rowTop + (rowH - rightH) / 2);

                        y = rowTop + rowH + padY;
                    }
                }
                Height = y + S(2);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Theme t = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Parent != null ? Parent.BackColor : t.Bg);
                var rect = new Rectangle(0, 0, Width, Height);
                Gfx.FillRound(g, t.Surface, rect, t.CardRadius);
                Gfx.DrawRound(g, t.Border, rect, t.CardRadius, 1f);
                using (var p = new Pen(t.Border))
                {
                    for (int i = 0; i < rows.Count; i++)
                        if (rows[i].DividerY > 0) g.DrawLine(p, S(14), rows[i].DividerY, Width - S(14), rows[i].DividerY);
                }
            }
        }

        class ToggleSwitch : FlatControl
        {
            public bool Checked;
            public event Action Toggled;
            bool hover;

            public ToggleSwitch(bool initial)
            {
                Checked = initial;
                Cursor = Cursors.Hand;
                Size = new Size(S(42), S(22));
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
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var track = new Rectangle(1, 1, Width - 2, Height - 2);
                int rad = track.Height / 2;
                if (Checked)
                {
                    Color fill = hover ? Theme.Blend(t.Accent, t.Text, 0.12f) : t.Accent;
                    Gfx.FillRound(g, fill, track, rad);
                    int kd = track.Height - S(6);
                    var knob = new Rectangle(track.Right - kd - S(3), track.Top + S(3), kd, kd);
                    using (var b = new SolidBrush(t.AccentText)) g.FillEllipse(b, knob);
                }
                else
                {
                    Color fill = hover ? t.SurfaceHover : t.Input;
                    Gfx.FillRound(g, fill, track, rad);
                    Gfx.DrawRound(g, hover ? t.Text : t.SubText, track, rad, 1.2f);
                    int kd = track.Height - S(8);
                    var knob = new Rectangle(track.Left + S(4), track.Top + S(4), kd, kd);
                    using (var b = new SolidBrush(hover ? t.Text : t.SubText)) g.FillEllipse(b, knob);
                }
            }
        }

        class NavButton : FlatControl
        {
            readonly string glyph, text;
            bool hover;
            public bool Active;

            public NavButton(string glyph, string text)
            {
                this.glyph = glyph;
                this.text = text;
                Cursor = Cursors.Hand;
            }

            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Theme t = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(t.HeaderBg);
                if (Active || hover)
                    Gfx.FillRound(g, Active ? t.SurfaceSel : t.SurfaceHover, ClientRectangle, t.SmallRadius);
                if (Active)
                {
                    int ph = S(16);
                    Gfx.FillRound(g, t.Accent, new Rectangle(S(2), (Height - ph) / 2, S(3), ph), S(2));
                }
                Gfx.Glyph(g, glyph, Fonts.Icon, Active ? t.Accent : t.SubText, new Rectangle(S(8), 0, S(24), Height));
                TextRenderer.DrawText(g, text, Active ? Fonts.UiSemi : Fonts.Ui,
                    new Rectangle(S(34), 0, Width - S(38), Height), Active ? t.Text : t.SubText, Gfx.Line);
            }
        }

        class AccentPicker : FlatControl
        {
            readonly AppSettings s;
            readonly Action changed;
            readonly List<Rectangle> swatches = new List<Rectangle>();
            int hover = -1;

            public AccentPicker(AppSettings s, Action changed)
            {
                this.s = s;
                this.changed = changed;
                Cursor = Cursors.Hand;
                Height = S(32);
                int pad = S(4), d = S(21), gap = S(6);
                Width = pad * 2 + Theme.AccentNames.Length * d + (Theme.AccentNames.Length - 1) * gap;
            }

            void LayoutSwatches()
            {
                swatches.Clear();
                int d = S(21), gap = S(6), x = S(4), y = (Height - d) / 2;
                for (int i = 0; i < Theme.AccentNames.Length; i++)
                {
                    swatches.Add(new Rectangle(x, y, d, d));
                    x += d + gap;
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int h = swatches.FindIndex(r => r.Contains(e.Location));
                if (h != hover) { hover = h; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                int h = swatches.FindIndex(r => r.Contains(e.Location));
                if (h < 0) return;
                string name = Theme.AccentNames[h];
                if (name == "Custom")
                {
                    using (var cd = new ColorDialog { FullOpen = true, Color = Theme.AccentSwatchColor("Custom", Theme.Current.Dark, s.CustomAccentHex) })
                    {
                        if (cd.ShowDialog(FindForm()) != DialogResult.OK) return;
                        s.CustomAccentHex = string.Format("#{0:X2}{1:X2}{2:X2}", cd.Color.R, cd.Color.G, cd.Color.B);
                    }
                }
                s.Accent = name;
                Invalidate();
                if (changed != null) changed();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Theme t = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(Parent != null ? Parent.BackColor : t.Surface);
                LayoutSwatches();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                for (int i = 0; i < Theme.AccentNames.Length; i++)
                {
                    string name = Theme.AccentNames[i];
                    Rectangle r = swatches[i];
                    Color c = Theme.AccentSwatchColor(name, t.Dark, s.CustomAccentHex);
                    bool sel = string.Equals(s.Accent, name, StringComparison.OrdinalIgnoreCase);

                    using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
                    if (sel || i == hover)
                    {
                        var ring = Rectangle.Inflate(r, S(2), S(2));
                        using (var p = new Pen(sel ? t.Text : t.SubText, 1.5f)) g.DrawEllipse(p, ring);
                    }
                    if (name == "Custom" && !sel)
                    {
                        Gfx.Glyph(g, Glyphs.Palette, Fonts.IconSmall, Theme.Luma(c) > 0.55 ? Color.Black : Color.White, r);
                    }
                    else if (sel)
                    {
                        Gfx.Glyph(g, Glyphs.Check, Fonts.IconSmall, Theme.Luma(c) > 0.55 ? Color.Black : Color.White, r);
                    }
                }
            }
        }
    }

    internal static class DialogTheme
    {
        public static void ApplyDwm(IntPtr handle)
        {
            Theme t = Theme.Current;
            Native.SetDwm(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, t.Dark ? 1 : 0);
            Native.SetDwm(handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, 2);
            Native.SetDwm(handle, Native.DWMWA_CAPTION_COLOR, Theme.ColorRef(t.HeaderBg));
            Native.SetDwm(handle, Native.DWMWA_TEXT_COLOR, Theme.ColorRef(t.Text));
            Native.SetDwm(handle, Native.DWMWA_BORDER_COLOR, Theme.ColorRef(t.Border));
        }
    }

    /// <summary>Editor for changing a text item or creating a new snippet.</summary>
    internal class EditForm : Form
    {
        public readonly TextBox Box;
        public readonly TextBox LabelBox;
        public readonly ThemedCheckBox PinBox;
        readonly Label countLabel;

        public EditForm(string text, Icon icon, string title = "Edit clipboard item", bool showSnippetOptions = false, string initialLabel = "")
        {
            Theme t = Theme.Current;
            Text = title;
            Icon = icon;
            Font = Fonts.Ui;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(Theme.S(580), Theme.S(410));
            BackColor = t.Bg;
            ForeColor = t.Text;

            var topBar = new Panel { Dock = DockStyle.Top, Height = Theme.S(46), Padding = new Padding(Theme.S(14), Theme.S(8), Theme.S(14), Theme.S(6)) };
            var lblHint = new Label { Text = "Label (optional):  ", AutoSize = true, Dock = DockStyle.Left, ForeColor = t.SubText, TextAlign = ContentAlignment.MiddleLeft };
            var lblWrap = new ThemedInput(initialLabel ?? "", 200) { Dock = DockStyle.Fill };
            LabelBox = lblWrap.Box;
            topBar.Controls.Add(lblWrap);
            topBar.Controls.Add(lblHint);

            var editor = new ThemedTextArea(text ?? "") { Dock = DockStyle.Fill };
            Box = editor.Box;
            var holder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.S(14), Theme.S(6), Theme.S(14), 0) };
            holder.Controls.Add(editor);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = Theme.S(52), Padding = new Padding(Theme.S(14), Theme.S(10), Theme.S(14), Theme.S(10)) };
            countLabel = new Label { AutoSize = true, Dock = DockStyle.Left, ForeColor = t.SubText, Font = Fonts.UiSmall, TextAlign = ContentAlignment.MiddleLeft };
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false };
            var save = new ThemedButton("Save", ButtonKind.Primary) { Margin = new Padding(Theme.S(8), 0, 0, 0) };
            save.Click += (o, e) => { DialogResult = DialogResult.OK; Close(); };
            var cancel = new ThemedButton("Cancel", ButtonKind.Subtle) { Margin = new Padding(0) };
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            right.Controls.Add(save);
            right.Controls.Add(cancel);

            if (showSnippetOptions)
            {
                PinBox = new ThemedCheckBox("Pin snippet", true) { Margin = new Padding(0, Theme.S(4), Theme.S(14), 0) };
                right.Controls.Add(PinBox);
            }

            footer.Controls.Add(countLabel);
            footer.Controls.Add(right);
            Controls.Add(holder);
            Controls.Add(topBar);
            Controls.Add(footer);

            Box.TextChanged += (o, e) => UpdateCounts();
            Box.KeyDown += (o, e) => { if (e.Control && e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); } };
            UpdateCounts();
        }

        void UpdateCounts()
        {
            string s = Box.Text ?? "";
            int lines = s.Length == 0 ? 0 : s.Split('\n').Length;
            countLabel.Text = s.Length.ToString("N0") + " chars  ·  " + lines + (lines == 1 ? " line" : " lines") + "  ·  Ctrl+Enter to save";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogTheme.ApplyDwm(Handle);
        }
    }

    /// <summary>Compact modal for setting or clearing an item's custom label.</summary>
    internal class LabelForm : Form
    {
        public readonly TextBox Box;

        public LabelForm(string current, Icon icon)
        {
            Theme t = Theme.Current;
            Text = "Set item label";
            Icon = icon;
            Font = Fonts.Ui;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(390), Theme.S(142));
            BackColor = t.Bg;
            ForeColor = t.Text;

            var lbl = new Label { Text = "Label (leave empty to remove):", AutoSize = true, Location = new Point(Theme.S(16), Theme.S(14)), ForeColor = t.SubText };
            var inp = new ThemedInput(current ?? "", 358) { Location = new Point(Theme.S(16), Theme.S(38)) };
            Box = inp.Box;
            var btnFlow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.S(50), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.S(16), Theme.S(8), Theme.S(16), Theme.S(10)), WrapContents = false };
            var ok = new ThemedButton("Save", ButtonKind.Primary) { Margin = new Padding(Theme.S(8), 0, 0, 0) };
            ok.Click += (o, e) => { DialogResult = DialogResult.OK; Close(); };
            var cancel = new ThemedButton("Cancel", ButtonKind.Subtle) { Margin = new Padding(0) };
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            btnFlow.Controls.Add(ok);
            btnFlow.Controls.Add(cancel);

            Controls.AddRange(new Control[] { lbl, inp, btnFlow });
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter) { DialogResult = DialogResult.OK; Close(); return true; }
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogTheme.ApplyDwm(Handle);
        }
    }

    /// <summary>Compact modal for adding a custom Emoji, Kaomoji, or Symbol.</summary>
    internal class CustomExtraForm : Form
    {
        public readonly TextBox ValueBox, NameBox;
        public readonly ThemedCheckBox FavBox;

        public CustomExtraForm(string kindLabel, Icon icon)
        {
            Theme t = Theme.Current;
            Text = "Add custom " + kindLabel;
            Icon = icon;
            Font = Fonts.Ui;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(400), Theme.S(224));
            BackColor = t.Bg;
            ForeColor = t.Text;

            var lblVal = new Label { Text = "Content (paste or type your " + kindLabel + "):", AutoSize = true, Location = new Point(Theme.S(16), Theme.S(14)), ForeColor = t.SubText };
            var valInp = new ThemedInput("", 368) { Location = new Point(Theme.S(16), Theme.S(36)) };
            ValueBox = valInp.Box;

            var lblName = new Label { Text = "Name / search keyword (optional):", AutoSize = true, Location = new Point(Theme.S(16), Theme.S(78)), ForeColor = t.SubText };
            var nameInp = new ThemedInput("", 368) { Location = new Point(Theme.S(16), Theme.S(100)) };
            NameBox = nameInp.Box;

            FavBox = new ThemedCheckBox("Also add to favorites", true) { Location = new Point(Theme.S(16), Theme.S(142)) };

            var btnFlow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.S(50), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.S(16), Theme.S(8), Theme.S(16), Theme.S(10)), WrapContents = false };
            var ok = new ThemedButton("Save", ButtonKind.Primary) { Margin = new Padding(Theme.S(8), 0, 0, 0) };
            ok.Click += (o, e) => { DialogResult = DialogResult.OK; Close(); };
            var cancel = new ThemedButton("Cancel", ButtonKind.Subtle) { Margin = new Padding(0) };
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            btnFlow.Controls.Add(ok);
            btnFlow.Controls.Add(cancel);

            Controls.AddRange(new Control[] { lblVal, valInp, lblName, nameInp, FavBox, btnFlow });
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter) { DialogResult = DialogResult.OK; Close(); return true; }
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogTheme.ApplyDwm(Handle);
        }
    }
}
