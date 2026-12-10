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
    /// <summary>Modern Windows 11-style card-based settings window. Every change applies immediately.</summary>
    internal class SettingsForm : Form
    {
        readonly AppSettings s;
        readonly List<ClipItem> items;
        readonly Func<bool> apply;          // applies settings, returns whether the hotkey registered
        readonly Action clearHistory, exportHistory, exitApp;
        readonly Panel sidebar, content, footer;
        readonly Panel pageStack;
        readonly List<NavButton> navButtons = new List<NavButton>();
        Label hotkeyStatus, opacityLabel, statsLabel;
        TextBox customSep;
        AccentPicker accentPicker;
        int currentTab;
        Font pageTitleFont;

        static int S(int v) { return Theme.S(v); }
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

            Text = "Smart Clipboard settings";
            Icon = icon;
            Font = Fonts.Ui;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ClientSize = new Size(S(780), S(600));
            MinimumSize = new Size(S(680), S(480));

            sidebar = new Panel { Dock = DockStyle.Left, Width = S(188), Padding = new Padding(S(10), S(14), S(10), S(12)) };
            sidebar.Paint += (o, e) =>
            {
                using (var p = new Pen(Theme.Current.Border))
                    e.Graphics.DrawLine(p, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
            };

            content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(S(24), S(16), S(24), S(20)) };
            pageStack = new Panel { Location = new Point(S(24), S(16)), Width = S(520), Height = S(100) };
            content.Controls.Add(pageStack);
            content.Resize += (o, e) => LayoutPageStack();

            footer = new Panel { Dock = DockStyle.Bottom, Height = S(56), Padding = new Padding(S(18), S(10), S(18), S(10)) };
            footer.Paint += (o, e) =>
            {
                using (var p = new Pen(Theme.Current.Border))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };
            var footerLeft = new FlowLayoutPanel { Dock = DockStyle.Left, FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false };
            var exitBtn = MakeButton("Exit app", false);
            exitBtn.Tag = "dangerbtn";
            exitBtn.Margin = new Padding(0);
            exitBtn.Click += (o, e) => { Close(); if (exitApp != null) exitApp(); };
            footerLeft.Controls.Add(exitBtn);

            var footerFlow = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false };
            var done = MakeButton("Done", true);
            done.Margin = new Padding(0);
            done.Click += (o, e) => Close();
            footerFlow.Controls.Add(done);

            footer.Controls.Add(footerLeft);
            footer.Controls.Add(footerFlow);

            Controls.Add(content);
            Controls.Add(sidebar);
            Controls.Add(footer);
            AcceptButton = done;
            CancelButton = done;

            BuildSidebar();
            SelectTab(0);
            ApplyTheme();
        }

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

        void BuildTab(int tab)
        {
            content.SuspendLayout();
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
            content.ResumeLayout(true);
            content.AutoScrollPosition = new Point(0, 0);
        }

        void LayoutPageStack()
        {
            int padX = S(24);
            int padTop = S(16);
            int availW = Math.Max(S(380), content.ClientSize.Width - padX * 2 - S(6));
            pageStack.Left = padX;
            pageStack.Top = padTop - content.VerticalScroll.Value;
            pageStack.Width = availW;

            int y = 0;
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
            pageStack.Height = Math.Max(S(40), y + S(12));
        }

        // ---------- Page 1: Appearance ----------

        void BuildAppearance()
        {
            PageHeader("Appearance", "Customize the color palette, density, and visual details of Smart Clipboard.");

            GroupHeader("Theme & Colors");
            var c1 = AddCard();
            c1.AddControl("Color theme", "Follow Windows or choose a built-in palette",
                MakeCombo(AppSettings.ThemeNames, AppSettings.ThemeLabels, s.Theme.ToString(),
                    v => { s.Theme = (ThemeMode)Enum.Parse(typeof(ThemeMode), v); }, true));

            accentPicker = new AccentPicker(s, () => Changed(true));
            c1.AddControl("Accent color", "Highlight color for active tabs, selection, and buttons", accentPicker);

            var opRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var opacity = new TrackBar { Minimum = 60, Maximum = 100, TickFrequency = 10, SmallChange = 5, LargeChange = 10, Value = Math.Max(60, Math.Min(100, s.Opacity)), Width = S(180), AutoSize = false, Height = S(36), Margin = new Padding(0) };
            opacityLabel = new Label { Text = opacity.Value + "%", AutoSize = true, Tag = "sub", Margin = new Padding(S(8), S(8), 0, 0) };
            opacity.ValueChanged += (o, e) => { s.Opacity = opacity.Value; if (opacityLabel != null) opacityLabel.Text = opacity.Value + "%"; Changed(false); };
            opRow.Controls.Add(opacity);
            opRow.Controls.Add(opacityLabel);
            c1.AddControl("Window opacity", "Adjust transparency of the main clipboard window", opRow);

            GroupHeader("Layout & Typography");
            var c2 = AddCard();
            c2.AddControl("Card density", "Control spacing and preview lines per clipboard item",
                MakeCombo(new[] { "Compact", "Comfortable", "Expanded" }, new[] { "Compact", "Comfortable", "Expanded" },
                    s.Density.ToString(), v => { s.Density = (CardDensity)Enum.Parse(typeof(CardDensity), v); }, true));
            c2.AddControl("Corner style", "Sharp, standard rounded, or extra-rounded corners",
                MakeCombo(new[] { "Sharp", "Rounded", "Pill" }, new[] { "Sharp", "Rounded", "Extra rounded" },
                    s.CornerStyle.ToString(), v => { s.CornerStyle = (CornerStyle)Enum.Parse(typeof(CornerStyle), v); }, true));
            c2.AddControl("Text size", "Scale UI and item preview typography",
                MakeCombo(new[] { "Small", "Normal", "Large" }, new[] { "Small", "Normal", "Large" },
                    s.FontScale.ToString(), v => { s.FontScale = (FontScale)Enum.Parse(typeof(FontScale), v); }, true));

            GroupHeader("Card Details & Window");
            var c3 = AddCard();
            c3.AddToggle("Color accent stripe", "Show a type-colored left bar on each clipboard item", s.ShowTypeStripe, v => { s.ShowTypeStripe = v; Changed(true); });
            c3.AddToggle("Card borders", "Draw subtle outlines around items and tiles", s.ShowCardBorders, v => { s.ShowCardBorders = v; Changed(true); });
            c3.AddToggle("Type badges & usage counts", "Show content labels and paste counts on items", s.ShowBadges, v => { s.ShowBadges = v; Changed(true); });
            c3.AddToggle("Source app & timestamp", "Show where and when each item was copied", s.ShowMetadata, v => { s.ShowMetadata = v; Changed(true); });
            c3.AddToggle("Always on top", "Keep Smart Clipboard above other windows", s.TopMost, v => { s.TopMost = v; Changed(false); });
        }

        // ---------- Page 2: Pasting ----------

        void BuildPasting()
        {
            PageHeader("Pasting", "Configure single-click pasting, multi-select behavior, and file path formatting.");

            GroupHeader("Click & Multi-Paste");
            var c1 = AddCard();
            c1.AddControl("Clicking an item", "Choose whether left-click pastes or selects",
                MakeCombo(new[] { "paste", "select" }, new[] { "Pastes right away", "Selects (double-click pastes)" },
                    s.ClickToPaste ? "paste" : "select", v => s.ClickToPaste = v == "paste", false));
            c1.AddControl("Multi-paste order", "Order used when pasting several selected items",
                MakeCombo(new[] { "selection", "list" }, new[] { "Selection order", "List order" },
                    s.SelectionOrder ? "selection" : "list", v => s.SelectionOrder = v == "selection", false));
            c1.AddControl("Multi-paste separator", "Inserted between multiple selected text items",
                MakeCombo(AppSettings.SeparatorNames, AppSettings.SeparatorLabels, s.Separator, v =>
                {
                    s.Separator = v;
                    if (customSep != null) customSep.Enabled = v == "Custom";
                }, false));
            customSep = new TextBox { Text = (s.CustomSeparator ?? "").Replace("\r\n", "\\n").Replace("\t", "\\t"), Width = S(220), Enabled = s.Separator == "Custom" };
            customSep.TextChanged += (o, e) => { s.CustomSeparator = customSep.Text.Replace("\\n", "\r\n").Replace("\\t", "\t"); Changed(false); };
            c1.AddControl("Custom separator", "Use \\n for new line and \\t for tab", customSep);

            GroupHeader("Formatting & Window Behavior");
            var c2 = AddCard();
            c2.AddToggle("Keep rich formatting", "Preserve HTML and RTF styling when pasting", s.KeepFormatting, v => { s.KeepFormatting = v; Changed(false); });
            c2.AddToggle("Hide window after pasting", "Automatically close the panel after each paste", s.HideAfterPaste, v => { s.HideAfterPaste = v; Changed(false); });
            c2.AddToggle("Move pasted items to top", "Bump recently pasted items back to the top of history", s.MovePastedToTop, v => { s.MovePastedToTop = v; Changed(false); });

            GroupHeader("File Paths");
            var c3 = AddCard();
            c3.AddControl("Path copy format", "Formatting used when copying or pasting file paths",
                MakeCombo(new[] { "Standard", "Quoted", "ForwardSlashes" },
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
            var max = new NumericUpDown { Minimum = 1, Maximum = 5000, Increment = 10, Value = Math.Max(1, Math.Min(5000, s.MaxItems)), Width = S(110) };
            max.ValueChanged += (o, e) => { s.MaxItems = (int)max.Value; Changed(false); };
            c1.AddControl("Items to keep", "Oldest unpinned items are removed first; pinned items always stay", max);
            c1.AddControl("Default sort order", "Order items by recency or paste frequency",
                MakeCombo(new[] { "Recent", "MostUsed" }, new[] { "Most recently copied", "Most frequently used" },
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
            PageHeader("System & Privacy", "Set your global shortcut, protect private content, and configure background behavior.");

            GroupHeader("Global Shortcut");
            var c1 = AddCard();
            var hk = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            hk.Controls.Add(Mod("Win", s.HotkeyWin, v => s.HotkeyWin = v));
            hk.Controls.Add(Mod("Ctrl", s.HotkeyCtrl, v => s.HotkeyCtrl = v));
            hk.Controls.Add(Mod("Alt", s.HotkeyAlt, v => s.HotkeyAlt = v));
            hk.Controls.Add(Mod("Shift", s.HotkeyShift, v => s.HotkeyShift = v));
            var key = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = S(86), Margin = new Padding(S(4), S(1), 0, 0) };
            foreach (string k in HotkeyKeys) key.Items.Add(AppSettings.KeyLabel(k));
            key.SelectedIndex = Math.Max(0, Array.IndexOf(HotkeyKeys, s.HotkeyKey));
            key.SelectedIndexChanged += (o, e) => { s.HotkeyKey = HotkeyKeys[key.SelectedIndex]; Changed(false); };
            hk.Controls.Add(key);
            c1.AddFullWidth("Show / hide shortcut", "Press anywhere to open or close Smart Clipboard", hk);
            hotkeyStatus = new Label { AutoSize = true, Margin = new Padding(0) };
            c1.AddFullWidth(null, null, hotkeyStatus);
            UpdateHotkeyStatus(true);

            GroupHeader("Privacy");
            var c2 = AddCard();
            c2.AddToggle("Skip private content", "Ignore passwords and content marked private by password managers", s.RespectPrivacy, v => { s.RespectPrivacy = v; Changed(false); });
            var ignored = new TextBox { Text = s.IgnoredApps, Width = S(220) };
            ignored.TextChanged += (o, e) => { s.IgnoredApps = ignored.Text; Changed(false); };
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
                MakeCombo(new[] { "KLIPY", "GIPHY" }, new[] { "KLIPY (Free tier)", "GIPHY" }, curGifProv, v => s.GifProvider = v, false));

            var keyRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var gifKey = new TextBox { Text = s.GifApiKey ?? "", Width = S(176), UseSystemPasswordChar = true, Margin = new Padding(0, S(2), S(6), 0) };
            gifKey.TextChanged += (o, e) => { s.GifApiKey = gifKey.Text.Trim(); Changed(false); };
            var revealBtn = MakeButton("Show", false);
            revealBtn.Margin = new Padding(0);
            revealBtn.Click += (o, e) =>
            {
                gifKey.UseSystemPasswordChar = !gifKey.UseSystemPasswordChar;
                revealBtn.Text = gifKey.UseSystemPasswordChar ? "Show" : "Hide";
            };
            keyRow.Controls.Add(gifKey);
            keyRow.Controls.Add(revealBtn);
            c1.AddControl("API key", "Optional — local GIFs always work offline without a key", keyRow);

            var links = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0) };
            var klipyBtn = MakeButton("Get KLIPY key…", false);
            klipyBtn.Click += (o, e) => { try { Process.Start(new ProcessStartInfo("https://partner.klipy.com") { UseShellExecute = true }); } catch { } };
            var giphyBtn = MakeButton("Get GIPHY key…", false);
            giphyBtn.Click += (o, e) => { try { Process.Start(new ProcessStartInfo("https://developers.giphy.com") { UseShellExecute = true }); } catch { } };
            var gifFolderBtn = MakeButton("Open local GIFs folder", false);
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
            var exportBtn = MakeButton("Export text history…", false);
            exportBtn.Click += (o, e) => { if (exportHistory != null) exportHistory(); };
            var folderBtn = MakeButton("Open data folder", false);
            folderBtn.Click += (o, e) => { try { Process.Start("explorer.exe", "\"" + Program.DataDir + "\""); } catch { } };
            var resetBtn = MakeButton("Reset appearance", false);
            resetBtn.Click += (o, e) =>
            {
                s.Theme = ThemeMode.System;
                s.Accent = "System";
                s.Opacity = 100;
                s.Density = CardDensity.Comfortable;
                s.CornerStyle = CornerStyle.Rounded;
                s.FontScale = FontScale.Normal;
                s.ShowTypeStripe = true;
                s.ShowCardBorders = true;
                s.ShowBadges = true;
                s.ShowMetadata = true;
                Changed(true);
            };
            var clearBtn = MakeButton("Clear unpinned history", false);
            clearBtn.Tag = "dangerbtn";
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
                new[] { "Ctrl + N", "New snippet or add custom Emoji / Kaomoji / Symbol / GIF" },
                new[] { "Ctrl + C / Ctrl + Shift + C", "Copy item(s) / copy paths or plain text" },
                new[] { "Ctrl + E / F2", "Edit text item / rename item label" },
                new[] { "Ctrl + P / Middle-click", "Pin clipboard item / favorite extra item" },
                new[] { "Ctrl + 1..9", "Quick paste item 1–9" }
            };
            foreach (var p in pairs)
            {
                var kLbl = new Label { Text = p[0], AutoSize = true, Font = Fonts.Mono, Tag = "accent" };
                c3.AddShortcutRow(p[0], p[1]);
            }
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
            var l = new Label { Text = title, AutoSize = true, Font = Fonts.UiSemi, Tag = "groupheader", Height = S(20) };
            pageStack.Controls.Add(l);
        }

        SettingsCard AddCard()
        {
            var c = new SettingsCard();
            pageStack.Controls.Add(c);
            return c;
        }

        ComboBox MakeCombo(string[] values, string[] labels, string current, Action<string> set, bool rethemes)
        {
            var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = S(220) };
            cb.Items.AddRange(labels);
            cb.SelectedIndex = Math.Max(0, Array.IndexOf(values, current));
            cb.SelectedIndexChanged += (o, e) => { set(values[cb.SelectedIndex]); Changed(rethemes); };
            return cb;
        }

        Button MakeButton(string text, bool primary)
        {
            return new Button
            {
                Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat,
                Padding = new Padding(S(10), S(4), S(10), S(4)),
                Margin = new Padding(0, 0, S(8), S(6)),
                Tag = primary ? "primary" : null,
                Cursor = Cursors.Hand
            };
        }

        CheckBox Mod(string text, bool value, Action<bool> set)
        {
            var cb = new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(0, S(4), S(10), 0) };
            cb.CheckedChanged += (o, e) => { set(cb.Checked); Changed(false); };
            return cb;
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
            hotkeyStatus.Text = ok ? "Active: press " + s.HotkeyText + " anywhere to show or hide Smart Clipboard."
                                   : s.HotkeyText + " is unavailable (used by another app, or needs a modifier). Try another.";
            hotkeyStatus.ForeColor = ok ? Theme.Current.SubText : Theme.Current.Danger;
            hotkeyStatus.Tag = ok ? "sub" : "danger";
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDwm(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, Theme.Current.Dark ? 1 : 0);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LayoutPageStack();
            ActiveControl = (Control)AcceptButton;
        }

        void ApplyTheme()
        {
            Theme t = Theme.Current;
            if (IsHandleCreated) Native.SetDwm(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, t.Dark ? 1 : 0);
            Font = Fonts.Ui;
            BackColor = t.Bg;
            ForeColor = t.Text;
            sidebar.BackColor = t.HeaderBg;
            footer.BackColor = t.HeaderBg;
            content.BackColor = t.Bg;
            pageStack.BackColor = t.Bg;
            ThemeControls(content, t);
            ThemeControls(footer, t);
            foreach (var nb in navButtons) nb.Invalidate();
            if (accentPicker != null) accentPicker.Invalidate();
            Invalidate(true);
        }

        void ThemeControls(Control parent, Theme t)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is AccentPicker) { c.BackColor = parent.BackColor; c.Invalidate(); continue; }
                if (c is ToggleSwitch) { c.BackColor = parent.BackColor; c.Invalidate(); continue; }
                if (c is SettingsCard) { c.BackColor = t.Surface; ThemeControls(c, t); c.Invalidate(); continue; }
                string tag = c.Tag as string;
                if (c is TextBox || c is ComboBox || c is NumericUpDown)
                {
                    c.BackColor = t.Input;
                    c.ForeColor = t.Text;
                }
                else if (c is Button)
                {
                    var b = (Button)c;
                    bool primary = tag == "primary";
                    bool danger = tag == "dangerbtn";
                    b.BackColor = primary ? t.Accent : t.SurfaceHover;
                    b.ForeColor = primary ? t.AccentText : danger ? t.Danger : t.Text;
                    b.FlatAppearance.BorderColor = primary ? t.Accent : t.Border;
                    b.FlatAppearance.MouseOverBackColor = primary ? Theme.Blend(t.Accent, t.Text, 0.12f) : Theme.Blend(t.SurfaceHover, t.Text, 0.06f);
                }
                else
                {
                    c.BackColor = parent.BackColor;
                    c.ForeColor = tag == "accent" ? t.Accent : tag == "sub" ? t.SubText : tag == "danger" ? t.Danger : t.Text;
                }
                if (tag == "pagetitle") c.Font = pageTitleFont;
                else if (tag == "groupheader") c.Font = Fonts.UiSemi;
                else if (tag == "rowtitle") c.Font = Fonts.Ui;
                else if (tag == "sub") c.Font = Fonts.UiSmall;
                else if (tag == "mono") c.Font = Fonts.Mono;
                else if (!(c is Button)) c.Font = Fonts.Ui;
                ThemeControls(c, t);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && pageTitleFont != null) pageTitleFont.Dispose();
            base.Dispose(disposing);
        }

        // ---------- Custom Settings Controls ----------

        /// <summary>Rounded Windows 11 settings card containing cleanly separated rows.</summary>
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
                    Title = new Label { Text = title, AutoSize = true, Tag = "rowtitle" },
                    Sub = string.IsNullOrEmpty(subtitle) ? null : new Label { Text = subtitle, AutoSize = true, Tag = "sub" },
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
                    if (i > 0) r.DividerY = y;
                    else r.DividerY = -1;

                    int rowTop = y + padY;
                    if (r.Shortcut)
                    {
                        int keyW = S(178);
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
                            if (r.Right is Label) r.Right.MaximumSize = new Size(innerW, 0);
                            else if (r.Right is FlowLayoutPanel) r.Right.MaximumSize = new Size(innerW, 0);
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

        /// <summary>Fluent Windows 11 pill toggle switch.</summary>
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

    /// <summary>Editor for changing a text item or creating a new snippet.</summary>
    internal class EditForm : Form
    {
        public readonly TextBox Box;
        public readonly TextBox LabelBox;
        public readonly CheckBox PinBox;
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

            var topBar = new Panel { Dock = DockStyle.Top, Height = Theme.S(42), Padding = new Padding(Theme.S(14), Theme.S(8), Theme.S(14), Theme.S(4)) };
            var lblHint = new Label { Text = "Label (optional):", AutoSize = true, Dock = DockStyle.Left, ForeColor = t.SubText, TextAlign = ContentAlignment.MiddleLeft };
            LabelBox = new TextBox
            {
                Text = initialLabel ?? "", Dock = DockStyle.Fill, Font = Fonts.Ui, BackColor = t.Input, ForeColor = t.Text,
                BorderStyle = BorderStyle.FixedSingle
            };
            topBar.Controls.Add(LabelBox);
            topBar.Controls.Add(lblHint);

            Box = new TextBox
            {
                Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, AcceptsReturn = true, AcceptsTab = true,
                Dock = DockStyle.Fill, Text = text ?? "", Font = Fonts.Mono, BackColor = t.Input, ForeColor = t.Text, BorderStyle = BorderStyle.None
            };
            var holder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.S(14), Theme.S(8), Theme.S(14), 0) };
            holder.Controls.Add(Box);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = Theme.S(50), Padding = new Padding(Theme.S(14), Theme.S(10), Theme.S(14), Theme.S(10)) };
            countLabel = new Label { AutoSize = true, Dock = DockStyle.Left, ForeColor = t.SubText, Font = Fonts.UiSmall, TextAlign = ContentAlignment.MiddleLeft };
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false };
            var save = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = t.Accent, ForeColor = t.AccentText, Padding = new Padding(Theme.S(12), Theme.S(3), Theme.S(12), Theme.S(3)) };
            save.FlatAppearance.BorderColor = t.Accent;
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = t.Surface, ForeColor = t.Text, Padding = new Padding(Theme.S(12), Theme.S(3), Theme.S(12), Theme.S(3)) };
            cancel.FlatAppearance.BorderColor = t.Border;
            right.Controls.Add(save);
            right.Controls.Add(cancel);

            if (showSnippetOptions)
            {
                PinBox = new CheckBox { Text = "Pin snippet", Checked = true, AutoSize = true, ForeColor = t.Text, Margin = new Padding(0, Theme.S(5), Theme.S(12), 0) };
                right.Controls.Add(PinBox);
            }

            footer.Controls.Add(countLabel);
            footer.Controls.Add(right);
            Controls.Add(holder);
            Controls.Add(topBar);
            Controls.Add(footer);
            CancelButton = cancel;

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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDwm(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, Theme.Current.Dark ? 1 : 0);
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
            ClientSize = new Size(Theme.S(380), Theme.S(136));
            BackColor = t.Bg;
            ForeColor = t.Text;

            var lbl = new Label { Text = "Label (leave empty to remove):", AutoSize = true, Location = new Point(Theme.S(16), Theme.S(14)), ForeColor = t.SubText };
            Box = new TextBox
            {
                Text = current ?? "", Location = new Point(Theme.S(16), Theme.S(38)), Width = Theme.S(348),
                BackColor = t.Input, ForeColor = t.Text, Font = Fonts.Ui
            };
            var btnFlow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.S(48), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.S(16), Theme.S(8), Theme.S(16), Theme.S(10)), WrapContents = false };
            var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = t.Accent, ForeColor = t.AccentText, Padding = new Padding(Theme.S(10), Theme.S(2), Theme.S(10), Theme.S(2)), Margin = new Padding(Theme.S(8), 0, 0, 0) };
            ok.FlatAppearance.BorderColor = t.Accent;
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = t.Surface, ForeColor = t.Text, Padding = new Padding(Theme.S(10), Theme.S(2), Theme.S(10), Theme.S(2)), Margin = new Padding(0) };
            cancel.FlatAppearance.BorderColor = t.Border;
            btnFlow.Controls.Add(ok);
            btnFlow.Controls.Add(cancel);

            Controls.AddRange(new Control[] { lbl, Box, btnFlow });
            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDwm(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, Theme.Current.Dark ? 1 : 0);
        }
    }

    /// <summary>Compact modal for adding a custom Emoji, Kaomoji, or Symbol.</summary>
    internal class CustomExtraForm : Form
    {
        public readonly TextBox ValueBox, NameBox;
        public readonly CheckBox FavBox;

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
            ClientSize = new Size(Theme.S(390), Theme.S(210));
            BackColor = t.Bg;
            ForeColor = t.Text;

            var lblVal = new Label { Text = "Content (paste or type your " + kindLabel + "):", AutoSize = true, Location = new Point(Theme.S(16), Theme.S(14)), ForeColor = t.SubText };
            ValueBox = new TextBox { Location = new Point(Theme.S(16), Theme.S(36)), Width = Theme.S(358), BackColor = t.Input, ForeColor = t.Text, Font = Fonts.Ui };

            var lblName = new Label { Text = "Name / search keyword (optional):", AutoSize = true, Location = new Point(Theme.S(16), Theme.S(74)), ForeColor = t.SubText };
            NameBox = new TextBox { Location = new Point(Theme.S(16), Theme.S(96)), Width = Theme.S(358), BackColor = t.Input, ForeColor = t.Text, Font = Fonts.Ui };

            FavBox = new CheckBox { Text = "Also add to favorites", Checked = true, AutoSize = true, Location = new Point(Theme.S(16), Theme.S(134)), ForeColor = t.Text };

            var btnFlow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.S(48), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.S(16), Theme.S(8), Theme.S(16), Theme.S(10)), WrapContents = false };
            var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = t.Accent, ForeColor = t.AccentText, Padding = new Padding(Theme.S(10), Theme.S(2), Theme.S(10), Theme.S(2)), Margin = new Padding(Theme.S(8), 0, 0, 0) };
            ok.FlatAppearance.BorderColor = t.Accent;
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = t.Surface, ForeColor = t.Text, Padding = new Padding(Theme.S(10), Theme.S(2), Theme.S(10), Theme.S(2)), Margin = new Padding(0) };
            cancel.FlatAppearance.BorderColor = t.Border;
            btnFlow.Controls.Add(ok);
            btnFlow.Controls.Add(cancel);

            Controls.AddRange(new Control[] { lblVal, ValueBox, lblName, NameBox, FavBox, btnFlow });
            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDwm(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, Theme.Current.Dark ? 1 : 0);
        }
    }
}
