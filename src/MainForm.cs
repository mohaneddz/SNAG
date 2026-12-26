using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace SmartClipboard
{
    /// <summary>
    /// The clipboard window. Clicking an item copies it (or pastes, if set that way). By default the window never
    /// takes focus (WS_EX_NOACTIVATE), so the app you were typing in stays active and the window stays open. It switches to "keyboard mode"
    /// (focusable) when opened with the hotkey, when you click the search box, or when you start a
    /// Ctrl/Shift multi-selection; pasting then hands focus back to the previous app first.
    /// </summary>
    internal partial class MainForm : Form, IMessageFilter
    {
        readonly AppSettings settings;
        readonly List<ClipItem> items;
        readonly ClipList list;
        readonly ExtrasPanel extrasPanel;
        readonly GifPanel gifPanel;
        readonly SearchBox search;
        readonly ModeBar modeBar;
        readonly FilterSelector filters;
        readonly StackBar stackBar;
        readonly FooterBar footer;
        readonly HeaderScene scene;
        readonly FilterState[] modeFilters = Enumerable.Range(0, 6).Select(i => new FilterState()).ToArray();
        readonly float displayScale;
        float zoom = 1f;
        readonly GlyphButton btnAdd, btnTop, btnSettings, btnEnlarge, btnClose;
        readonly ToolTip tips = new ToolTip { ShowAlways = true, InitialDelay = 400 };
        readonly Worker worker = new Worker();
        readonly PreviewForm preview;
        readonly ZoomPopup zoomPopup;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem trayPause;
        readonly Timer hoverTimer = new Timer { Interval = 450 };
        readonly Timer saveTimer = new Timer { Interval = 1500 };
        readonly Timer captureTimer = new Timer { Interval = 60 };
        readonly Timer pasteTimer = new Timer();
        readonly Timer clockTimer = new Timer { Interval = 30000 };
        readonly Timer trimTimer = new Timer { Interval = 1500 };
        readonly Queue<DataObject> pasteQueue = new Queue<DataObject>();
        readonly Icon appIcon;
        bool iconHover;
        readonly uint myPid = (uint)Process.GetCurrentProcess().Id;
        readonly Native.WinEventProc winEventProc;
        readonly WinVHook winVHook = new WinVHook();
        IntPtr winEventHook, lastExternal;
        ClipItem pendingHover;
        Rectangle pendingHoverRect;
        SettingsForm settingsForm;
        bool extrasReleased, keyboardMode, exiting, startHidden, openSettingsOnStart, enlarged;
        Rectangle restoreBounds;
        Point lastPointer;
        int pasteWaitStart;
        const int HotkeyId = 1;

        static int S(int v) { return Theme.S(v); }
        static int HeaderHeight { get { return HeaderScene.Height; } }

        public MainForm(bool hidden, bool openSettingsOnStart)
        {
            startHidden = hidden;
            this.openSettingsOnStart = openSettingsOnStart;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = displayScale = g.DpiX / 96f;
            settings = AppSettings.Load();
            Fonts.Init(settings.FontScale);
            Theme.Current = Theme.Build(settings);
            items = HistoryStore.Load();
            appIcon = LoadAppIcon(32);

            Text = "SNAG";
            Icon = appIcon;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(S(360), S(440));
            Bounds = InitialBounds();

            modeBar = new ModeBar();
            search = new SearchBox();
            filters = new FilterSelector();
            list = new ClipList();
            extrasPanel = new ExtrasPanel { Visible = false };
            gifPanel = new GifPanel(settings) { Visible = false };
            stackBar = new StackBar();
            footer = new FooterBar();
            scene = new HeaderScene(this);
            btnAdd = HeaderButton(Glyphs.Add, "New snippet (Ctrl+N)", OnAddClicked);
            btnTop = HeaderButton(Glyphs.Pin, "Keep on top", () => { settings.TopMost = !settings.TopMost; settings.Save(); ApplySettings(); });
            btnSettings = HeaderButton(Glyphs.Settings, "Settings (Ctrl+,)", OpenSettings);
            btnEnlarge = HeaderButton(Glyphs.Maximize, "Enlarge", ToggleEnlarge);
            btnClose = HeaderButton(Glyphs.Close, "Hide (Esc / " + settings.HotkeyText + ")", HideWindow);
            preview = new PreviewForm(worker);
            zoomPopup = new ZoomPopup();

            filters.CountProvider = CountOfType;
            modeBar.Changed += OnModeChanged;
            search.Box.TextChanged += (s, e) => RefreshActiveView(false);
            filters.Changed += () => { SyncExtrasTabs(); RefreshActiveView(true); };
            extrasPanel.ItemClicked += it => { if (settings.ClickAction == ClickAction.Paste) OnExtraPaste(it); else OnExtraCopy(it); };
            extrasPanel.ItemPasteRequested += OnExtraPaste;
            extrasPanel.ItemCopyRequested += OnExtraCopy;
            extrasPanel.ItemFavoriteToggled += OnExtraFavorite;
            extrasPanel.ItemDeleteRequested += OnExtraDelete;
            extrasPanel.ZoomChanged += (it, rect) => { if (it == null) zoomPopup.HideZoom(); else zoomPopup.ShowExtra(modeBar.Selected, it, rect, Bounds); };
            extrasPanel.CategoryToggled += filters.Toggle;
            extrasPanel.CategoryPickedAlone += filters.PickOnly;
            gifPanel.PasteFileRequested += PasteGifFile;
            gifPanel.CopyFileRequested += CopyGifFile;
            gifPanel.PasteUrlRequested += PasteText;
            gifPanel.CopyUrlRequested += url => CopyTextValue(url, "Copied GIF URL");
            gifPanel.OpenSettingsRequested += OpenSettings;
            gifPanel.ToastRequested += msg => ShowToast(msg);
            gifPanel.ZoomChanged += (ge, rect) => { if (ge == null) zoomPopup.HideZoom(); else zoomPopup.ShowGif(ge, rect, Bounds); };
            list.PasteRequested += PasteItems;
            list.ItemClicked += CopyClicked;
            list.ContextRequested += ShowItemMenu;
            list.CopyRequested += it => CopyItemOrPath(new List<ClipItem> { it });
            list.PinToggled += it => TogglePin(new List<ClipItem> { it });
            list.DeleteRequested += it => DeleteItems(new List<ClipItem> { it });
            list.ThumbNeeded += RequestThumb;
            list.HoverChanged += OnHoverChanged;
            list.ZoomChanged += (it, rect) => { hoverTimer.Stop(); if (it == null || it.Secret) preview.HidePreview(); else preview.ShowFor(it, rect, Bounds); };
            list.SelectionChanged += UpdateBottom;
            list.DragDataProvider = its => { preview.HidePreview(); return ClipData.BuildDragData(Order(its), settings); };
            list.OpenRequested += OpenItem;
            list.Scrolled += footer.SetScroll;
            footer.PasteClicked += () => PasteItems(new List<ClipItem>(list.Selection), false);
            footer.PlainClicked += () => PasteItems(new List<ClipItem>(list.Selection), true);
            footer.CopyPathsClicked += () => CopyPaths(new List<ClipItem>(list.Selection), null);
            footer.ClearClicked += list.ClearSelection;
            footer.ResumeClicked += TogglePause;
            footer.JumpRequested += list.ScrollToFraction;
            stackBar.SortClicked += ToggleSort;
            stackBar.ShelfClicked += ToggleShelf;
            stackBar.CountClicked += ShowLimitMenu;
            extrasPanel.HintChanged += UpdateFooterHint;
            gifPanel.HintChanged += UpdateFooterHint;
            list.SectionOf = SectionTitle;
            InitFolders();
            Controls.AddRange(new Control[] { modeBar, filters, stackBar, search, viewBar, shelf, list, grid, extrasPanel, gifPanel, footer, dock });
            Application.AddMessageFilter(this);

            // Tray icon
            var menu = new ContextMenuStrip { Font = Fonts.Ui };
            AddMenu(menu.Items, "Show / hide", null, ToggleVisible).Font = Fonts.UiSemi;
            AddMenu(menu.Items, "New snippet…", null, CreateSnippet);
            AddMenu(menu.Items, "Settings…", null, OpenSettings);
            trayPause = AddMenu(menu.Items, "Pause capture", null, TogglePause);
            menu.Items.Add(new ToolStripSeparator());
            AddMenu(menu.Items, "Clear history", null, ConfirmClearHistory);
            menu.Items.Add(new ToolStripSeparator());
            AddMenu(menu.Items, "Exit", null, ExitApp);
            tray = new NotifyIcon { Icon = SnagLogo.RenderIcon(SystemInformation.SmallIconSize.Width, Color.White, Theme.Current.Accent, true), Text = "SNAG", ContextMenuStrip = menu, Visible = !settings.HideTrayIcon };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleVisible(); };

            hoverTimer.Tick += (s, e) => ShowPreviewNow();
            saveTimer.Tick += (s, e) => { saveTimer.Stop(); HistoryStore.Save(items, settings.PersistHistory); TrimSoon(); };
            captureTimer.Tick += (s, e) => CaptureClipboard();
            pasteTimer.Tick += PasteTick;
            clockTimer.Tick += (s, e) => list.Invalidate();
            trimTimer.Tick += (s, e) => TrimMemory();

            winEventProc = OnForegroundChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            ApplySettings();
            OnModeChanged();
        }

        // ---------- window plumbing ----------

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= Native.WS_THICKFRAME;          // native resize + DWM shadow and rounded corners
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;     // keep out of Alt+Tab and the taskbar
                if (!keyboardMode) cp.ExStyle |= Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden)
            {
                startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                TrimSoon();
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.AddClipboardFormatListener(Handle);
            RegisterHotkey();
            ApplyDwm();
            if (winEventHook == IntPtr.Zero)
                winEventHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, winEventProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
            IntPtr fg = Native.GetForegroundWindow();
            if (!IsOurs(fg)) lastExternal = fg;
            if (items.Count == 0) captureTimer.Start(); // pick up what's on the clipboard right now
            if (openSettingsOnStart) BeginInvoke((MethodInvoker)OpenSettings);
            if (settings.FirstRun)
            {
                settings.FirstRun = false;
                settings.Save();
                if (tray.Visible)
                    tray.ShowBalloonTip(6000, "SNAG is running",
                        "Press " + settings.HotkeyText + " to open it. Everything you copy shows up there.", ToolTipIcon.None);
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            winVHook.Uninstall();
            Native.RemoveClipboardFormatListener(Handle);
            Native.UnregisterHotKey(Handle, HotkeyId);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_NCCALCSIZE:
                    if (m.WParam != IntPtr.Zero) { m.Result = IntPtr.Zero; return; }
                    break;
                case Native.WM_NCHITTEST:
                    m.Result = (IntPtr)NonClientHitTest(m.LParam);
                    return;
                case Native.WM_NCLBUTTONDBLCLK:
                    if (m.WParam == (IntPtr)Native.HTCAPTION) ToggleEnlarge();
                    return;
                case Native.WM_NCACTIVATE:
                    // lParam = -1 updates the active state without repainting the old system
                    // title bar/frame over our custom header (the white bar on focus change).
                    m.LParam = (IntPtr)(-1);
                    base.WndProc(ref m);
                    Invalidate();
                    return;
                case Native.WM_NCPAINT:
                case Native.WM_NCUAHDRAWCAPTION:
                case Native.WM_NCUAHDRAWFRAME:
                    m.Result = IntPtr.Zero; // DWM draws the border and shadow; nothing else to paint
                    return;
                case Native.WM_MOUSEACTIVATE:
                    if (!keyboardMode)
                    {
                        if (WantsActivation()) { EnterKeyboardMode(); m.Result = (IntPtr)Native.MA_ACTIVATE; }
                        else m.Result = (IntPtr)Native.MA_NOACTIVATE;
                        return;
                    }
                    break;
                case Native.WM_CLIPBOARDUPDATE:
                    captureTimer.Stop();
                    captureTimer.Start(); // debounce bursts of updates
                    TrimSoon();
                    break;
                case Native.WM_HOTKEY:
                    if ((int)m.WParam == HotkeyId) { OnHotkey(); return; }
                    break;
            }
            if (m.Msg == Program.ShowMessage) { ShowWindow(true); return; }
            if (m.Msg == Program.WinVMessage) { OnHotkey(); return; }
            if (m.Msg == Program.TaskbarCreatedMessage) OnExplorerRestarted();
            base.WndProc(ref m);
        }

        int NonClientHitTest(IntPtr lParam)
        {
            long lp = lParam.ToInt64();
            var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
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
            if (p.Y < HeaderHeight) return LogoHitRect.Contains(p) || scene.JackRect.Contains(p) ? Native.HTCLIENT : Native.HTCAPTION;
            return Native.HTCLIENT;
        }

        Rectangle LogoHitRect { get { Rectangle r = scene.LogoRect; return new Rectangle(r.X, r.Y, S(34), r.Height); } }

        /// <summary>Any input anywhere in the app keeps the ambient motion going.</summary>
        public bool PreFilterMessage(ref Message m)
        {
            const int MouseMove = 0x0200, NonClientMouseMove = 0x00A0, MouseWheel = 0x020A;
            bool acted = m.Msg == MouseWheel || m.Msg == Native.WM_KEYDOWN;
            if ((m.Msg == MouseMove || m.Msg == NonClientMouseMove) && Cursor.Position != lastPointer)
            {
                lastPointer = Cursor.Position; // Windows also sends moves for a pointer that is standing still
                acted = true;
            }
            if (acted) Motion.Nudge();
            return false;
        }

        /// <summary>Hiding the window by any route stops the clock and frees everything that was only needed for drawing.</summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                trimTimer.Stop();
                clockTimer.Start();
                if (extrasReleased)
                {
                    extrasReleased = false;
                    if (extrasPanel.Visible) extrasPanel.Restore(() => RefreshActiveView(true));
                }
                KeepPaintBuffer();
                Motion.Resume();
                PlayEntrance();
                return;
            }
            clockTimer.Stop();
            Motion.Suspend();
            ColorEmoji.ClearCache();
            foreach (ClipItem it in items.Concat(store.AllItems))
            {
                if (it.Thumb == null) continue;
                it.Thumb.Dispose();
                it.Thumb = null;
                it.ThumbRequested = false;
            }
            BufferedGraphicsManager.Current.Invalidate();
            TrimSoon();
        }

        /// <summary>
        /// Double-buffered painting only reuses a buffer up to 225×96 by default; anything bigger gets a new bitmap,
        /// window-sized, on every frame. One screen-sized buffer is kept instead and dropped when the window hides.
        /// </summary>
        static void KeepPaintBuffer()
        {
            Size largest = Size.Empty;
            foreach (Screen screen in Screen.AllScreens)
                largest = new Size(Math.Max(largest.Width, screen.Bounds.Width), Math.Max(largest.Height, screen.Bounds.Height));
            BufferedGraphicsManager.Current.MaximumBuffer = new Size(largest.Width + 1, largest.Height + 1);
        }

        /// <summary>Called after hiding and after any work done while hidden, such as saving a new copy.</summary>
        void TrimSoon()
        {
            if (Visible) return;
            trimTimer.Stop();
            trimTimer.Start();
        }

        /// <summary>Runs once the window has stayed hidden for a moment, so quick toggling stays instant.</summary>
        void TrimMemory()
        {
            trimTimer.Stop();
            if (Visible) return;
            extrasReleased = true;
            extrasPanel.ReleaseItems();
            ExtrasData.Release();
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Native.TrimWorkingSet();
        }

        void PlayEntrance()
        {
            scene.PlayEntrance();
            modeBar.PlayEntrance();
            list.PlayEntrance();
            grid.PlayEntrance();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hov = LogoHitRect.Contains(e.Location);
            Cursor = hov || scene.JackRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
            if (hov != iconHover)
            {
                iconHover = hov;
                tips.SetToolTip(this, hov ? (settings.Paused ? "Capture paused — click to resume" : "Click to pause capture") : null);
                Invalidate(scene.LogoRect);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (iconHover)
            {
                iconHover = false;
                Cursor = Cursors.Default;
                tips.SetToolTip(this, null);
                Invalidate(scene.LogoRect);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (LogoHitRect.Contains(e.Location)) TogglePause();
            else if (scene.JackRect.Contains(e.Location)) scene.PokeJack();
        }

        bool WantsActivation()
        {
            Point p = PointToClient(Cursor.Position);
            if (search.Bounds.Contains(p)) return true;
            bool mods = (ModifierKeys & (Keys.Control | Keys.Shift)) != 0;
            return mods && list.Bounds.Contains(p);
        }

        bool IsOurs(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            return pid == myPid;
        }

        void OnForegroundChanged(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (hwnd != IntPtr.Zero && !IsOurs(hwnd)) lastExternal = hwnd;
        }

        void EnterKeyboardMode()
        {
            if (!keyboardMode)
            {
                keyboardMode = true;
                Native.SetExStyle(Handle, Native.GetExStyle(Handle) & ~Native.WS_EX_NOACTIVATE);
            }
            list.KeyboardActive = true;
            if (list.CursorIndex < 0 && list.Items.Count > 0) list.CursorIndex = 0;
            list.Invalidate();
            BeginInvoke((MethodInvoker)delegate
            {
                Native.SetForegroundWindow(Handle);
                Activate();
                search.Box.Focus();
            });
        }

        void LeaveKeyboardMode(bool restoreFocus)
        {
            if (keyboardMode)
            {
                keyboardMode = false;
                Native.SetExStyle(Handle, Native.GetExStyle(Handle) | Native.WS_EX_NOACTIVATE);
                list.KeyboardActive = false;
                list.Invalidate();
            }
            if (restoreFocus && lastExternal != IntPtr.Zero && Native.IsWindow(lastExternal))
                Native.SetForegroundWindow(lastExternal);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (keyboardMode) LeaveKeyboardMode(false);
        }

        void OnHotkey()
        {
            if (!Visible) { ShowWindow(true); return; }
            if (keyboardMode && Native.GetForegroundWindow() == Handle) { HideWindow(); return; }
            EnterKeyboardMode();
        }

        void ShowWindow(bool keyboard)
        {
            if (!Visible) Show();
            if (gifPanel != null && modeBar != null) gifPanel.SetActive(modeBar.Selected == AppMode.Gifs);
            if (keyboard) EnterKeyboardMode();
        }

        void HideWindow()
        {
            preview.HidePreview();
            if (zoomPopup != null) zoomPopup.HideZoom();
            hoverTimer.Stop();
            if (gifPanel != null) gifPanel.SetActive(false);
            LeaveKeyboardMode(keyboardMode);
            Hide();
        }

        void ToggleEnlarge()
        {
            btnEnlarge.Glyph = enlarged ? Glyphs.Maximize : Glyphs.Restore;
            tips.SetToolTip(btnEnlarge, enlarged ? "Enlarge" : "Restore size");
            if (!enlarged)
            {
                restoreBounds = Bounds;
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                enlarged = true;
                Bounds = wa;
            }
            else
            {
                enlarged = false;
                if (restoreBounds.Width >= MinimumSize.Width && restoreBounds.Height >= MinimumSize.Height)
                    Bounds = restoreBounds;
                else
                    Bounds = InitialBounds();
            }
            LayoutUi();
            Invalidate(true);
        }

        void ToggleVisible()
        {
            if (Visible) HideWindow(); else ShowWindow(false);
        }

        void ExitApp()
        {
            exiting = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideWindow();
                return;
            }
            settings.Bounds = enlarged && !restoreBounds.IsEmpty ? restoreBounds : Bounds;
            settings.Save();
            HistoryStore.Save(items, settings.PersistHistory);
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            winVHook.Dispose();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            if (winEventHook != IntPtr.Zero) Native.UnhookWinEvent(winEventHook);
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            enlarged = false;
            btnEnlarge.Glyph = Glyphs.Maximize;
            settings.Bounds = Bounds;
            settings.Save();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutUi();
            Invalidate();
        }

        void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (settings.Theme == ThemeMode.System || settings.Accent == "System")
                BeginInvoke((MethodInvoker)delegate { ApplySettings(); });
        }

        Rectangle InitialBounds()
        {
            Rectangle b = settings.Bounds;
            if (b.Width >= MinimumSize.Width && b.Height >= MinimumSize.Height && Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(b)))
                return b;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = S(440), h = Math.Min(S(700), wa.Height - S(24));
            return new Rectangle(wa.Right - w - S(12), wa.Bottom - h - S(12), w, h);
        }

        static Icon LoadAppIcon(int size)
        {
            using (Stream s = typeof(MainForm).Assembly.GetManifestResourceStream("SmartClipboard.app.ico"))
                return s != null ? new Icon(s, size, size) : (Icon)SystemIcons.Application.Clone();
        }

        GlyphButton HeaderButton(string glyph, string tip, Action click)
        {
            var b = new GlyphButton(glyph).Bouncy();
            b.Click += (s, e) => click();
            tips.SetToolTip(b, tip);
            Controls.Add(b);
            return b;
        }

        static ToolStripMenuItem AddMenu(ToolStripItemCollection c, string text, string keys, Action click)
        {
            var mi = new ToolStripMenuItem(text);
            if (keys != null) mi.ShortcutKeyDisplayString = keys;
            if (click != null) mi.Click += (s, e) => click();
            c.Add(mi);
            return mi;
        }

        // ---------- settings / theme ----------

        bool ApplySettings()
        {
            Fonts.Init(settings.FontScale, zoom);
            SyncButtonFonts();
            Theme.Current = Theme.Build(settings);
            ToolStripManager.Renderer = new MenuRenderer(Theme.Current);
            BackColor = Theme.Current.Bg;
            TopMost = settings.TopMost;
            double op = Math.Max(60, Math.Min(100, settings.Opacity)) / 100.0;
            if (Math.Abs(Opacity - op) > 0.001) Opacity = op;
            list.ClickAction = settings.ClickAction;
            extrasPanel.ClickPastes = settings.ClickAction == ClickAction.Paste;
            list.Density = settings.Density;
            Motion.Configure(settings.Animations);
            foreach (var b in new[] { btnAdd, btnTop, btnSettings, btnEnlarge, btnClose }) b.BgOverride = Theme.Current.HeaderBg;
            search.ApplyTheme();
            scene.ApplyTheme();
            modeBar.ApplyTheme();
            footer.ApplyTheme();
            viewBar.ApplyTheme();
            tips.SetToolTip(btnClose, "Hide (Esc / " + settings.HotkeyText + ")");
            tray.Text = "SNAG  ·  " + settings.HotkeyText;
            tray.Visible = !settings.HideTrayIcon;
            try
            {
                Icon oldTray = tray.Icon;
                tray.Icon = SnagLogo.RenderIcon(SystemInformation.SmallIconSize.Width, Color.White, Theme.Current.Accent, true);
                if (oldTray != null) oldTray.Dispose();
            }
            catch { }
            bool ok = !IsHandleCreated || RegisterHotkey();
            if (IsHandleCreated) ApplyDwm();
            TrimHistory();
            UpdateChrome();
            RefreshActiveView(true);
            Invalidate(true);
            return ok;
        }

        void ApplyDwm()
        {
            Native.SetDwm(Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, Theme.Current.Dark ? 1 : 0);
            Native.SetDwm(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, 2);
            Native.SetDwm(Handle, Native.DWMWA_BORDER_COLOR, Theme.ColorRef(Theme.Current.Border));
        }

        bool RegisterHotkey()
        {
            Native.UnregisterHotKey(Handle, HotkeyId);
            WindowsWinV.Owned = false;
            if (settings.ReplaceWinV)
            {
                WindowsWinV.SetDisabled(true);
                if (AppSettings.WindowsClipboardHistoryEnabled) AppSettings.WindowsClipboardHistoryEnabled = false;
                WindowsWinV.Owned = Native.RegisterHotKey(Handle, HotkeyId, Native.MOD_WIN | Native.MOD_NOREPEAT, (uint)Keys.V);
                WindowsWinV.RestartPending = !WindowsWinV.Owned;
                return winVHook.Install(Handle, Program.WinVMessage) || WindowsWinV.Owned;
            }

            winVHook.Uninstall();
            Keys key;
            if (!Enum.TryParse(settings.HotkeyKey, out key)) key = Keys.V;
            uint mods = settings.HotkeyModifiers;
            bool fkey = key >= Keys.F1 && key <= Keys.F24;
            if (!fkey && (mods == 0 || mods == Native.MOD_SHIFT)) return false; // would hijack normal typing
            return Native.RegisterHotKey(Handle, HotkeyId, mods | Native.MOD_NOREPEAT, (uint)key);
        }

        /// <summary>Explorer reads its disabled shortcuts when it starts, so this is the moment Win+V becomes free or goes back to Windows.</summary>
        void OnExplorerRestarted()
        {
            WindowsWinV.RestartPending = false;
            RegisterHotkey();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshSystemPage();
        }

        void UpdateChrome()
        {
            btnTop.Toggled = settings.TopMost;
            if (iconHover) tips.SetToolTip(this, settings.Paused ? "Capture paused — click to resume" : "Click to pause capture");
            trayPause.Checked = settings.Paused;
            footer.Paused = settings.Paused;
            Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
        }

        void TogglePause()
        {
            settings.Paused = !settings.Paused;
            settings.Save();
            UpdateChrome();
            ShowToast(settings.Paused ? "Capture paused" : "Capture resumed", !settings.Paused);
        }

        void ToggleSort()
        {
            settings.SortBy = settings.SortBy == SortMode.Recent ? SortMode.MostUsed : SortMode.Recent;
            settings.Save();
            RefreshView();
            SyncStackBar();
            ShowToast(settings.SortBy == SortMode.MostUsed ? "Sorted by most used" : "Sorted by recent");
        }

        void ShowToast(string message, bool success = true)
        {
            if (!settings.ShowToast) return;
            Toast toast = extrasPanel.Visible ? extrasPanel.Toast : gifPanel.Visible ? gifPanel.Toast : GridShowing ? grid.Toast : shelfFull ? shelf.Toast : list.Toast;
            toast.Show(message, success);
        }

        void OpenSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed) { settingsForm.Activate(); return; }
            preview.HidePreview();
            settingsForm = new SettingsForm(settings, items, ApplySettings, ClearHistory, ExportHistory, ExitApp, appIcon);
            settingsForm.FormClosed += (s, e) => { settingsForm = null; };
            settingsForm.Show();
            settingsForm.Activate();
        }

        // ---------- layout & painting ----------

        /// <summary>Large windows draw everything bigger, in steps so that dragging an edge doesn't rebuild the fonts all the time.</summary>
        static float ZoomFor(float width, float height)
        {
            float fit = Math.Min(width / 1500f, height / 860f);
            return Math.Max(1f, Math.Min(1.6f, (float)Math.Floor(fit * 10f + 0.01f) / 10f));
        }

        void ApplyZoom()
        {
            float wanted = ZoomFor(ClientSize.Width / displayScale, ClientSize.Height / displayScale);
            if (wanted == zoom) return;
            zoom = wanted;
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close(); // it was laid out for the old size
            Theme.Scale = displayScale * zoom;
            Fonts.Init(settings.FontScale, zoom);
            Theme.Current = Theme.Build(settings);
            SyncButtonFonts();
            search.ApplyTheme();
            scene.ApplyTheme();
            modeBar.ApplyTheme();
            footer.ApplyTheme();
            viewBar.ApplyTheme();
        }

        void SyncButtonFonts()
        {
            foreach (var b in new[] { btnAdd, btnTop, btnSettings }) b.GlyphFont = Fonts.Icon;
            foreach (var b in new[] { btnEnlarge, btnClose }) b.GlyphFont = Fonts.IconSmall;
        }

        void LayoutUi()
        {
            if (search == null || btnClose == null) return;
            ApplyZoom();
            int w = ClientSize.Width, h = ClientSize.Height;
            bool wide = w >= S(1100);
            scene.Wide = wide;
            if (wide) LayoutWide(w); else LayoutTall(w);
            footer.SetBounds(0, h - S(54), w, S(54));
            int top = stackBar.Bottom;
            if (OnClips)
            {
                viewBar.SetBounds(0, top, w, S(42));
                top = viewBar.Bottom;
            }
            var content = new Rectangle(0, top, w, Math.Max(0, footer.Top - top));
            contentArea = content;
            LayoutContent();
            extrasPanel.Bounds = content;
            gifPanel.Bounds = content;
            list.Relayout();
        }

        /// <summary>Two rows: logo, search and buttons, then heading, tabs and filters.</summary>
        void LayoutWide(int w)
        {
            int bs = S(34), x = w - S(12), middle = S(48);
            foreach (var b in new[] { btnClose, btnEnlarge, btnSettings, btnTop, btnAdd })
            {
                x -= bs;
                b.SetBounds(x, middle - bs / 2, bs, bs);
                x -= S(2);
            }
            int side = Math.Max(scene.LogoRect.Right + S(30), w - scene.StickersStart + S(16)), sw = Math.Min(S(820), w - side * 2);
            search.SetBounds((w - sw) / 2, middle - S(24), sw, S(48));

            int row = S(100), tabs = Math.Min(S(690), w - S(290) * 2), fw = S(120), fh = S(34);
            modeBar.SetBounds((w - tabs) / 2, HeaderHeight, tabs, row);
            stackBar.SetBounds(0, HeaderHeight, modeBar.Selected != AppMode.Fancy ? w - fw - S(20) : w - S(14), row);
            filters.SetBounds(w - fw - S(18), HeaderHeight + (row - fh) / 2, fw, fh);
        }

        void LayoutTall(int w)
        {
            int bs = S(24), x = w - S(8);
            foreach (var b in new[] { btnClose, btnEnlarge, btnSettings, btnTop, btnAdd })
            {
                x -= bs;
                b.SetBounds(x, S(5), bs, bs);
                x -= S(2);
            }
            search.SetBounds(S(8), HeaderHeight, w - S(16), S(44));
            modeBar.SetBounds(0, search.Bottom, w, S(74));
            int fw = S(98), fh = S(28);
            bool showFilter = modeBar.Selected != AppMode.Fancy;
            stackBar.SetBounds(0, modeBar.Bottom, showFilter ? w - fw - S(14) : w - S(8), S(40));
            filters.SetBounds(w - fw - S(14), stackBar.Top + (stackBar.Height - fh) / 2, fw, fh);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Current.Bg);
            if (e.ClipRectangle.Top < HeaderHeight) scene.Paint(e.Graphics, settings.Paused, iconHover);
        }

        // ---------- history ----------

        void OnModeChanged()
        {
            preview.HidePreview();
            if (zoomPopup != null) zoomPopup.HideZoom();
            hoverTimer.Stop();
            AppMode m = modeBar.Selected;
            extrasPanel.Visible = m == AppMode.Emoji || m == AppMode.Kaomoji || m == AppMode.Symbols || m == AppMode.Fancy;
            gifPanel.Visible = m == AppMode.Gifs;
            gifPanel.SetActive(m == AppMode.Gifs);

            switch (m)
            {
                case AppMode.Clipboard:
                    filters.CountProvider = CountOfType;
                    break;
                case AppMode.Emoji:
                    filters.Visible = true;
                    filters.CountProvider = null;
                    filters.SetOptions(ExtrasData.EmojiCategories, Filter);
                    extrasPanel.SetCategories(ExtrasData.EmojiCategories, ExtrasData.EmojiCategoryIcons, Filter);
                    search.SetPlaceholder("Find a feeling...");
                    tips.SetToolTip(btnAdd, "Add custom emoji (Ctrl+N)");
                    break;
                case AppMode.Kaomoji:
                    filters.Visible = true;
                    filters.CountProvider = null;
                    filters.SetOptions(ExtrasData.KaomojiCategories, Filter);
                    extrasPanel.SetCategories(ExtrasData.KaomojiCategories, null, Filter);
                    search.SetPlaceholder("Find a face...");
                    tips.SetToolTip(btnAdd, "Add custom kaomoji (Ctrl+N)");
                    break;
                case AppMode.Symbols:
                    filters.Visible = true;
                    filters.CountProvider = null;
                    filters.SetOptions(ExtrasData.SymbolCategories, Filter);
                    extrasPanel.SetCategories(ExtrasData.SymbolCategories, null, Filter);
                    search.SetPlaceholder("Find a symbol...");
                    tips.SetToolTip(btnAdd, "Add custom symbol (Ctrl+N)");
                    break;
                case AppMode.Gifs:
                    filters.Visible = true;
                    filters.CountProvider = null;
                    filters.SetOptions(GifPanel.FilterLabels, Filter);
                    search.SetPlaceholder("Find a GIF...");
                    tips.SetToolTip(btnAdd, "Add local GIF (Ctrl+N)");
                    break;
                case AppMode.Fancy:
                    filters.Visible = false;
                    filters.CountProvider = null;
                    extrasPanel.SetCategories(null, null, Filter);
                    search.SetPlaceholder("Type something to dress up...");
                    tips.SetToolTip(btnAdd, "New snippet (Ctrl+N)");
                    break;
            }
            SyncClipsViews();
            LayoutUi();
            RefreshActiveView(true);
            SyncStackBar();
            UpdateFooterHint();
            if (m == AppMode.Clipboard) list.PlayEntrance();
            else extrasPanel.PlayEntrance();
        }

        static readonly string[] Headlines = { "The Stack.", "The Feels.", "The Faces.", "The Signs.", "The Loops.", "The Drip." };

        /// <summary>What the current tab is filtered to.</summary>
        FilterState Filter { get { return OnClips && foldersView ? folderFilter : modeFilters[(int)modeBar.Selected]; } }

        int CountOfType(int type) { return (InFolder ? openFolder.Items : items).Count(it => MatchesType(it, type)); }

        static Shelves ShelvesFor(AppMode m)
        {
            if (m == AppMode.Fancy) return Shelves.None;
            return m == AppMode.Clipboard || m == AppMode.Gifs ? Shelves.Starred : Shelves.Starred | Shelves.Recent | Shelves.Custom;
        }

        void SyncStackBar()
        {
            stackBar.SetTitle(OnClips ? ClipsHeadline : Headlines[(int)modeBar.Selected], GridShowing ? Shelves.None : ShelvesFor(modeBar.Selected),
                OnClips && !foldersView, OnClips);
            stackBar.SetState(Filter.Shelves, settings.SortBy == SortMode.MostUsed);
        }

        void ToggleShelf(Shelves shelf)
        {
            Filter.Shelves ^= shelf;
            RefreshActiveView(true);
            SyncStackBar();
        }

        void UpdateFooterHint()
        {
            AppMode m = modeBar.Selected; // not Visible: that is false for every panel until the window is shown
            footer.SetHint(GridShowing || shelfFull ? "Drag to reorder \u00B7 right-click for more" : m == AppMode.Clipboard ? null : m == AppMode.Gifs ? gifPanel.Hint : extrasPanel.Hint);
        }

        void SyncExtrasTabs()
        {
            AppMode m = modeBar.Selected;
            if (m == AppMode.Emoji) extrasPanel.SetCategories(ExtrasData.EmojiCategories, ExtrasData.EmojiCategoryIcons, Filter);
            else if (m == AppMode.Kaomoji) extrasPanel.SetCategories(ExtrasData.KaomojiCategories, null, Filter);
            else if (m == AppMode.Symbols) extrasPanel.SetCategories(ExtrasData.SymbolCategories, null, Filter);
        }

        void RefreshActiveView(bool immediate)
        {
            if (modeBar == null) return;
            AppMode m = modeBar.Selected;
            if (m == AppMode.Clipboard) { RefreshView(); return; }
            string q = search.Box.Text;
            if (m == AppMode.Emoji)
            {
                extrasPanel.SetData(m, ExtrasData.Filter(ExtrasData.Emojis, "emoji", ExtrasData.EmojiCategories, Filter, q), Filter.Shelves == Shelves.None);
            }
            else if (m == AppMode.Kaomoji)
            {
                extrasPanel.SetData(m, ExtrasData.Filter(ExtrasData.Kaomojis, "kaomoji", ExtrasData.KaomojiCategories, Filter, q), Filter.Shelves == Shelves.None);
            }
            else if (m == AppMode.Symbols)
            {
                extrasPanel.SetData(m, ExtrasData.Filter(ExtrasData.Symbols, "symbol", ExtrasData.SymbolCategories, Filter, q), Filter.Shelves == Shelves.None);
            }
            else if (m == AppMode.Fancy)
            {
                string src = !string.IsNullOrWhiteSpace(q) ? q : LatestTextClip();
                extrasPanel.SetData(m, ExtrasData.GenerateFancy(src), false);
            }
            else if (m == AppMode.Gifs)
            {
                gifPanel.RefreshGifs(q, Filter, immediate);
            }
            UpdateBottom();
        }

        string LatestTextClip()
        {
            var t = items.FirstOrDefault(x => x.Kind == ClipKind.Text && !string.IsNullOrWhiteSpace(x.Text));
            if (t == null) return "Smart Clipboard";
            string firstLine = t.Text.Replace("\r", "").Split('\n')[0].Trim();
            return firstLine.Length > 48 ? firstLine.Substring(0, 48) : firstLine;
        }

        void OnExtraPaste(ExtraItem it)
        {
            if (it == null) return;
            RecordExtra(it);
            PasteText(it.Value);
        }

        void OnExtraCopy(ExtraItem it)
        {
            if (it == null) return;
            RecordExtra(it);
            CopyTextValue(it.Value, "Copied " + it.Name);
        }

        void OnExtraFavorite(ExtraItem it)
        {
            if (it == null) return;
            string kind = modeBar.Selected == AppMode.Emoji ? "emoji" :
                          modeBar.Selected == AppMode.Kaomoji ? "kaomoji" :
                          modeBar.Selected == AppMode.Symbols ? "symbol" : "fancy";
            string key = modeBar.Selected == AppMode.Fancy ? it.Name : it.Value;
            bool added = ExtrasData.ToggleFavorite(kind, key);
            ShowToast(added ? "Added to favorites" : "Removed from favorites");
            if (Filter.Has(Shelves.Starred) || modeBar.Selected == AppMode.Fancy) RefreshActiveView(true);
        }

        void OnExtraDelete(ExtraItem it)
        {
            if (it == null || !it.IsCustom) return;
            string kind = modeBar.Selected == AppMode.Emoji ? "emoji" :
                          modeBar.Selected == AppMode.Kaomoji ? "kaomoji" : "symbol";
            if (ExtrasData.DeleteCustom(kind, it.Value))
            {
                ShowToast("Deleted custom item");
                RefreshActiveView(true);
            }
        }

        void OnAddClicked()
        {
            AppMode m = modeBar.Selected;
            if (GridShowing) { PromptNewFolder(null, null); return; }
            if (m == AppMode.Clipboard || m == AppMode.Fancy) { CreateSnippet(); return; }
            if (m == AppMode.Gifs) { gifPanel.PromptAddGif(); return; }
            string kind = m == AppMode.Emoji ? "emoji" : m == AppMode.Kaomoji ? "kaomoji" : "symbol";
            preview.HidePreview();
            using (var f = new CustomExtraForm(kind, appIcon))
            {
                if (f.ShowDialog(this) == DialogResult.OK && f.ValueBox.Text.Trim().Length > 0)
                {
                    ExtrasData.AddCustom(kind, f.ValueBox.Text, f.NameBox.Text, f.FavBox.Checked);
                    ShowToast("Saved custom " + kind);
                    RefreshActiveView(true);
                }
            }
        }

        void RecordExtra(ExtraItem it)
        {
            if (modeBar.Selected == AppMode.Emoji) ExtrasData.RecordRecent("emoji", it.Value);
            else if (modeBar.Selected == AppMode.Kaomoji) ExtrasData.RecordRecent("kaomoji", it.Value);
            else if (modeBar.Selected == AppMode.Symbols) ExtrasData.RecordRecent("symbol", it.Value);
        }

        void PasteGifFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            DataObject d = ClipData.FileData(new[] { path });
            if (d != null) RunPaste(new List<DataObject> { d });
        }

        void CopyGifFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            if (SetClipboard(ClipData.FileData(new[] { path }))) ShowToast("Copied GIF");
        }

        void RefreshView()
        {
            if (search == null) return;
            string[] terms = search.Box.Text.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (GridShowing) { RefreshGrid(terms); return; }
            FilterState f = Filter;
            IEnumerable<ClipItem> q = (InFolder ? openFolder.Items : items).Where(it => MatchesFilter(it, f) && terms.All(term => it.SearchText.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0));
            if (settings.SortBy == SortMode.MostUsed) q = q.OrderByDescending(x => x.Uses);
            if (settings.PinnedOnTop) q = q.Where(x => x.Pinned).Concat(q.Where(x => !x.Pinned));
            var view = q.ToList();

            bool filtered = terms.Length > 0 || !f.IsEmpty;
            list.EmptyTitle = !filtered ? (settings.Paused ? "Capture is paused" : "Your clipboard is empty") : "Nothing matches";
            list.EmptyHint = !filtered ? "Copy some text, a screenshot or a few files — they'll show up here." : "Try another search or filter.";
            if (InFolder && !filtered)
            {
                list.EmptyTitle = "Empty folder";
                list.EmptyHint = "Press New item, or right-click a clip and pick Save to folder. You can also drag one in.";
            }
            list.SetItems(view);
            if (InFolder) shelf.SetFolders(openFolder.Children.Where(c => Matches(c, terms)).ToList(), false);
            LayoutContent();
            if (OnClips) UpdateFooterHint();
            UpdateBottom();
        }

        string SectionTitle(ClipItem it)
        {
            if (it.Pinned && settings.PinnedOnTop) return ClipList.PinnedSection;
            if (it.Folder != null) return it.Folder.Items.Any(x => x.Pinned) && settings.PinnedOnTop ? "Everything else" : null;
            if (settings.SortBy == SortMode.MostUsed) return "Most used";
            int days = (DateTime.Today - it.Time.Date).Days;
            return days <= 0 ? ClipList.TodaySection : days == 1 ? "Yesterday" : days < 7 ? "Last 7 days" : "Older";
        }

        static bool MatchesFilter(ClipItem it, FilterState f)
        {
            return (it.Pinned || !f.Has(Shelves.Starred)) && (f.Picks.Count == 0 || f.Picks.Any(type => MatchesType(it, type)));
        }

        /// <summary>Whether a clip belongs to an entry of FilterSelector.ClipLabels.</summary>
        static bool MatchesType(ClipItem it, int type)
        {
            switch (type)
            {
                case 1: return it.Kind == ClipKind.Text && it.TextKind != TextKind.Link && it.TextKind != TextKind.Email;
                case 2: return it.Kind == ClipKind.Text && (it.TextKind == TextKind.Code || it.TextKind == TextKind.Json);
                case 3: return it.Kind == ClipKind.Image || (it.Kind == ClipKind.Files && (it.Group == FileGroup.Image || it.Group == FileGroup.Video));
                case 4: return it.Kind == ClipKind.Files;
                case 5: return it.Kind == ClipKind.Text && (it.TextKind == TextKind.Link || it.TextKind == TextKind.Email);
                default: return true;
            }
        }

        void UpdateBottom()
        {
            bool clips = modeBar.Selected == AppMode.Clipboard;
            footer.SetSelection(clips ? list.Selection.Count : 0, list.Selection.Count > 0 && list.Selection.All(x => x.HasPaths));
            if (GridShowing) stackBar.SetCount(grid.FolderCount, "folder");
            else if (InFolder && list.Items.Count == 0 && shelf.FolderCount > 0) stackBar.SetCount(shelf.FolderCount, "folder");
            else stackBar.SetCount(clips ? list.Items.Count : modeBar.Selected == AppMode.Gifs ? gifPanel.ItemCount : extrasPanel.ItemCount);
        }

        void ScheduleSave()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        static readonly int[] LimitChoices = { 10, 25, 50, 100, 200, 500, 1000, 2000 };

        /// <summary>Quick menu for how many (unpinned) items to keep; the oldest unpinned ones are dropped first.</summary>
        void ShowLimitMenu(Point screen)
        {
            preview.HidePreview();
            var m = new ContextMenuStrip { Font = Fonts.Ui };
            var title = new ToolStripMenuItem("Keep the newest… (pinned items always stay)") { Enabled = false };
            m.Items.Add(title);
            m.Items.Add(new ToolStripSeparator());
            var choices = LimitChoices.ToList();
            if (!choices.Contains(settings.MaxItems)) { choices.Add(settings.MaxItems); choices.Sort(); }
            foreach (int n in choices)
            {
                int limit = n;
                var mi = AddMenu(m.Items, limit + " items", null, () => SetLimit(limit));
                mi.Checked = limit == settings.MaxItems;
            }
            m.Items.Add(new ToolStripSeparator());
            AddMenu(m.Items, "Custom…", null, OpenSettings);
            m.Closed += (s, e) => BeginInvoke((MethodInvoker)(() => m.Dispose()));
            m.Show(new Point(screen.X, screen.Y + S(4)));
        }

        void SetLimit(int limit)
        {
            int unpinned = items.Count(x => !x.Pinned);
            if (unpinned > limit &&
                MessageBox.Show(this, "This removes the " + (unpinned - limit) + " oldest unpinned item" + (unpinned - limit == 1 ? "" : "s") +
                    ". Pinned items are kept.", "Smart Clipboard", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;
            settings.MaxItems = limit;
            settings.Save();
            TrimHistory();
            RefreshView();
            ScheduleSave();
        }

        /// <summary>Drops the oldest unpinned items until at most MaxItems unpinned items remain.</summary>
        void TrimHistory()
        {
            int unpinned = items.Count(x => !x.Pinned);
            for (int i = items.Count - 1; i >= 0 && unpinned > settings.MaxItems; i--)
            {
                if (items[i].Pinned) continue;
                HistoryStore.DeleteFiles(items[i]);
                items.RemoveAt(i);
                unpinned--;
            }
        }

        void CaptureClipboard()
        {
            captureTimer.Stop();
            if (settings.Paused) return;

            IntPtr owner = Native.GetClipboardOwner();
            uint pid = 0;
            if (owner != IntPtr.Zero)
            {
                Native.GetWindowThreadProcessId(owner, out pid);
                if (pid == myPid) return; // we put it there (pasting) — don't reorder history
            }
            if (pid == 0 && lastExternal != IntPtr.Zero) Native.GetWindowThreadProcessId(lastExternal, out pid);
            string exe = Native.GetProcessPath(pid);
            if (IsIgnoredApp(exe)) return;

            IDataObject d = null;
            for (int i = 0; i < 6 && d == null; i++)
            {
                try { d = Clipboard.GetDataObject(); }
                catch (ExternalException) { Thread.Sleep(30); }
            }
            if (d == null) return;

            ClipItem it;
            try
            {
                if (settings.RespectPrivacy && ClipData.IsPrivate(d)) return;
                it = ClipData.Read(d, settings);
            }
            catch { return; }
            if (it == null) return;
            it.Source = ShellInfo.AppName(exe);
            AddItem(it);
        }

        bool IsIgnoredApp(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || string.IsNullOrWhiteSpace(settings.IgnoredApps)) return false;
            string exe = Path.GetFileNameWithoutExtension(exePath), friendly = ShellInfo.AppName(exePath);
            foreach (string raw in settings.IgnoredApps.Split(',', ';'))
            {
                string n = raw.Trim();
                if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                if (n.Length == 0) continue;
                if (exe.Equals(n, StringComparison.OrdinalIgnoreCase) || friendly.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        void AddItem(ClipItem it)
        {
            ClipItem existing = items.FirstOrDefault(x => x.Hash == it.Hash);
            if (existing != null)
            {
                existing.Time = DateTime.Now;
                if (!string.IsNullOrEmpty(it.Source)) existing.Source = it.Source;
                existing.Invalidate();
                items.Remove(existing);
                items.Insert(0, existing);
                if (it.Thumb != null) it.Thumb.Dispose();
            }
            else
            {
                if (it.Kind == ClipKind.Image && it.PngBytes != null)
                {
                    try
                    {
                        Directory.CreateDirectory(HistoryStore.ImagesDir);
                        it.ImageFile = it.Id + ".png";
                        File.WriteAllBytes(HistoryStore.ImagePath(it), it.PngBytes);
                    }
                    catch { return; }
                    it.PngBytes = null;
                }
                items.Insert(0, it);
                TrimHistory();
            }
            RefreshView();
            ScheduleSave();
        }

        void RequestThumb(ClipItem it)
        {
            if (it.ThumbRequested) return;
            it.ThumbRequested = true;
            if (it.Kind == ClipKind.Image)
            {
                string path = HistoryStore.ImagePath(it);
                int w = S(208), h = S(152);
                worker.Enqueue(() =>
                {
                    Bitmap b = null;
                    try { using (var src = Gfx.LoadBitmap(path)) b = Gfx.Thumb(src, w, h); } catch { }
                    Deliver(it, b, null);
                });
            }
            else if (it.Kind == ClipKind.Files && it.Files.Length > 0)
            {
                string first = it.Files[0];
                string[] files = it.Files;
                int px = S(112);
                worker.Enqueue(() => Deliver(it, ShellInfo.GetThumbnail(first, px), ShellInfo.Describe(files)));
            }
        }

        void Deliver(ClipItem it, Bitmap b, string meta)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (it.Thumb != null && b != null) it.Thumb.Dispose();
                    bool first = b != null && !it.HasThumb;
                    if (b != null) { it.Thumb = b; it.HasThumb = true; }
                    if (meta != null) it.Meta = meta;
                    if (b != null && !Visible) { it.Thumb.Dispose(); it.Thumb = null; it.ThumbRequested = false; }
                    if (first && it.Kind == ClipKind.Files) list.Relayout(); // a thumbnail turns the card into a picture card
                    else list.Invalidate();
                });
            }
            catch { if (b != null) b.Dispose(); }
        }

        // ---------- pasting ----------

        List<ClipItem> Order(List<ClipItem> sel)
        {
            if (settings.SelectionOrder || sel.Count < 2) return new List<ClipItem>(sel);
            return sel.OrderBy(x => { int i = list.Items.IndexOf(x); return i < 0 ? int.MaxValue : i; }).ToList();
        }

        void PasteItems(List<ClipItem> sel, bool plain)
        {
            if (sel == null || sel.Count == 0) return;
            sel = Order(sel);
            List<DataObject> steps;
            try { steps = ClipData.BuildPasteSteps(sel, plain, settings); }
            catch { return; }
            if (steps.Count == 0) return;

            foreach (var it in sel)
            {
                it.Uses++;
                if (settings.MovePastedToTop && it.Folder == null) { it.Time = DateTime.Now; items.Remove(it); items.Insert(0, it); }
            }
            if (sel.Any(x => x.Folder != null)) SaveFolders();
            list.ClearSelection();
            if (settings.MovePastedToTop) RefreshView();
            ScheduleSave();
            RunPaste(steps);
        }

        void PasteText(string text)
        {
            DataObject d = ClipData.TextData(text, null);
            if (d != null) RunPaste(new List<DataObject> { d });
        }

        /// <summary>Puts each payload on the clipboard and sends Ctrl+V to the app that had focus.</summary>
        void RunPaste(List<DataObject> steps)
        {
            preview.HidePreview();
            hoverTimer.Stop();
            bool refocus = keyboardMode;
            if (keyboardMode) LeaveKeyboardMode(true);
            if (settings.HideAfterPaste) Hide();
            pasteTimer.Stop();
            pasteQueue.Clear();
            foreach (var d in steps) pasteQueue.Enqueue(d);
            pasteWaitStart = Environment.TickCount;

            // Fast path: the target app already has focus and no modifier keys are held, so paste right now.
            if (!refocus && !Native.ModifiersDown())
            {
                PasteNext();
                if (pasteQueue.Count == 0) return;
            }
            pasteTimer.Interval = refocus ? 30 : 15; // refocus: give Windows a moment to switch the foreground app
            pasteTimer.Start();
        }

        void PasteTick(object sender, EventArgs e)
        {
            // The previous app can take a moment to come back to the front; until then Ctrl+V would hit our search box.
            if (IsOurs(Native.GetForegroundWindow()) && unchecked(Environment.TickCount - pasteWaitStart) < 600) return;
            // Wait (briefly) until the user lets go of Shift/Ctrl/Alt so they don't mix into our Ctrl+V.
            if (Native.ModifiersDown() && unchecked(Environment.TickCount - pasteWaitStart) < 1500) return;
            PasteNext();
            if (pasteQueue.Count == 0) pasteTimer.Stop();
            else pasteTimer.Interval = 150; // let the target read the clipboard before the next item replaces it
        }

        /// <summary>Puts the next payload on the clipboard and sends Ctrl+V. SetDataObject(copy: true) flushes synchronously.</summary>
        void PasteNext()
        {
            if (pasteQueue.Count == 0) return;
            if (!SetClipboard(pasteQueue.Dequeue())) { pasteQueue.Clear(); return; }
            if (IsOurs(Native.GetForegroundWindow()))
            {
                pasteQueue.Clear();
                ShowToast("Copied. Click into an app to paste it");
                return;
            }
            Native.SendCtrlV();
        }

        static bool SetClipboard(DataObject d)
        {
            if (d == null) return false;
            try { Clipboard.SetDataObject(d, true, 6, 40); return true; }
            catch { return false; }
        }

        void CopyClicked(ClipItem it)
        {
            it.Uses++;
            if (it.Folder != null) SaveFolders(); else ScheduleSave();
            CopyOnly(new List<ClipItem> { it });
        }

        void CopyOnly(List<ClipItem> targets, bool forceFiles = false)
        {
            if (targets == null || targets.Count == 0) return;
            var ordered = Order(targets);
            List<DataObject> steps;
            if (forceFiles && ordered.All(x => x.Kind == ClipKind.Files))
            {
                var paths = ordered.SelectMany(x => x.Files).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var d = ClipData.FileData(paths);
                if (ordered.Any(x => x.Secret)) d = SecretClipboard.Guard(d);
                steps = d != null ? new List<DataObject> { d } : new List<DataObject>();
            }
            else
            {
                steps = ClipData.BuildPasteSteps(ordered, false, settings);
            }
            if (steps.Count > 0 && SetClipboard(steps[0]))
                ShowCopied(ordered);
            else ShowToast("Couldn't copy. Try again", false);
        }

        void ShowCopied(List<ClipItem> ordered)
        {
            if (ordered.Count == 1) list.MarkCopied(ordered[0]);
            string what = ordered.Count == 1 ? "Copied to clipboard" : "Copied " + ordered.Count + " items";
            ShowToast(ordered.Any(x => x.Secret) ? "Copied, kept out of history" : what);
        }

        void CopyItemOrPath(List<ClipItem> targets)
        {
            if (targets == null || targets.Count == 0) return;
            if (targets.All(x => x.HasPaths)) CopyPaths(targets, null);
            else CopyOnly(targets);
        }

        void CopyPaths(List<ClipItem> targets, PathFormat? overrideFormat)
        {
            if (targets == null || targets.Count == 0) return;
            var paths = Order(targets).SelectMany(x => x.GetPaths()).Where(p => !string.IsNullOrEmpty(p))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (paths.Count == 0) return;
            string formatted = ClipData.FormatPaths(paths, overrideFormat ?? settings.PathFormat, "\r\n");
            DataObject data = ClipData.TextData(formatted, null);
            if (targets.Any(x => x.Secret)) data = SecretClipboard.Guard(data);
            if (SetClipboard(data))
                ShowToast(paths.Count == 1 ? "Copied path" : "Copied " + paths.Count + " paths");
        }

        void CopyTextValue(string text, string toast)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (SetClipboard(ClipData.TextData(text, null))) ShowToast(toast);
        }

        List<ClipItem> KeyboardTargets()
        {
            if (GridShowing) return new List<ClipItem>();
            if (list.Selection.Count > 0) return Order(list.Selection);
            return list.CursorItem != null ? new List<ClipItem> { list.CursorItem } : new List<ClipItem>();
        }

        // ---------- item actions ----------

        void TogglePin(List<ClipItem> targets)
        {
            bool pin = !targets.All(x => x.Pinned);
            foreach (var it in targets) it.Pinned = pin;
            RefreshView();
            if (targets.Any(x => x.Folder != null)) SaveFolders();
            ScheduleSave();
            ShowToast(pin ? "Pinned" : "Unpinned");
        }

        void DeleteItems(List<ClipItem> targets)
        {
            if (targets.Contains(preview.Item)) preview.HidePreview();
            var saved = targets.Where(x => x.Folder != null).ToList();
            if (saved.Count > 0 && !ConfirmDeleteSaved(saved)) return;
            foreach (var it in targets.ToList())
            {
                if (it.Folder != null) { store.Remove(it); continue; }
                items.Remove(it);
                HistoryStore.DeleteFiles(it);
            }
            if (saved.Count > 0) SaveFolders();
            RefreshView();
            ScheduleSave();
        }

        void OpenItem(ClipItem it)
        {
            if (it.Kind == ClipKind.Files) { Open(it.Files[0]); return; }
            if (it.Kind == ClipKind.Image)
            {
                string file = ClipData.ExportImageToTemp(it);
                if (file != null) Open(file);
                return;
            }
            OpenLink(it.Text.Trim());
        }

        static void OpenLink(string link)
        {
            Open(link.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + link : link);
        }

        void ClearHistory()
        {
            DeleteItems(items.Where(x => !x.Pinned).ToList());
            ShowToast("Cleared unpinned history");
        }

        void ConfirmClearHistory()
        {
            if (MessageBox.Show("Delete all clipboard history except pinned items?", "Smart Clipboard",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) ClearHistory();
        }

        void Merge(List<ClipItem> targets)
        {
            var it = new ClipItem { Kind = ClipKind.Text, Text = string.Join(settings.SeparatorText, targets.Select(x => x.Text).ToArray()), Source = "Smart Clipboard" };
            it.TextChangedReset();
            list.ClearSelection();
            SavedFolder home = targets[0].Folder;
            if (home != null)
            {
                store.Add(home, it);
                SaveFolders();
                RefreshView();
            }
            else AddItem(it);
            ShowToast("Merged " + targets.Count + " items");
        }

        void CreateSnippet()
        {
            preview.HidePreview();
            SavedFolder home = Visible && InFolder ? openFolder : null;
            using (var f = new EditForm("", appIcon, home == null ? "New snippet" : "New snippet in " + home.Name, home == null))
            {
                if (f.ShowDialog(this) == DialogResult.OK && f.Box.Text.Trim().Length > 0)
                {
                    var it = new ClipItem
                    {
                        Kind = ClipKind.Text,
                        Text = f.Box.Text,
                        Label = f.LabelBox.Text.Trim(),
                        Pinned = f.PinBox != null && f.PinBox.Checked,
                        Source = "Smart Clipboard"
                    };
                    it.TextChangedReset();
                    if (home != null)
                    {
                        store.Add(home, it);
                        SaveFolders();
                        RefreshView();
                    }
                    else AddItem(it);
                    ShowToast("Snippet added");
                }
            }
        }

        void EditItem(ClipItem it)
        {
            using (var f = new EditForm(it.Text, appIcon, "Edit clipboard item", false, it.Label))
            {
                if (f.ShowDialog(this) == DialogResult.OK && f.Box.Text.Trim().Length > 0)
                {
                    it.Text = f.Box.Text;
                    it.Label = f.LabelBox.Text.Trim();
                    it.TextChangedReset();
                    RefreshView();
                    if (it.Folder != null) SaveFolders(); else ScheduleSave();
                    ShowToast("Item updated");
                }
            }
        }

        void LabelItem(ClipItem it)
        {
            using (var f = new LabelForm(it.Label, appIcon))
            {
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    it.Label = f.Box.Text.Trim();
                    it.Invalidate();
                    RefreshView();
                    if (it.Folder != null) SaveFolders(); else ScheduleSave();
                    ShowToast(string.IsNullOrEmpty(it.Label) ? "Label removed" : "Label saved");
                }
            }
        }

        void SaveTextAs(ClipItem it)
        {
            string ext = it.TextKind == TextKind.Json ? "json" : "txt";
            using (var dlg = new SaveFileDialog
            {
                Filter = "Text file|*.txt|JSON file|*.json|Markdown|*.md|All files|*.*",
                FilterIndex = it.TextKind == TextKind.Json ? 2 : 1,
                FileName = "Clipboard " + it.Time.ToString("yyyy-MM-dd HHmmss") + "." + ext,
                Title = "Save text as"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dlg.FileName, it.Text ?? "");
                    ShowToast("Saved file");
                }
                catch (Exception ex) { MessageBox.Show(this, "Couldn't save file: " + ex.Message, "Smart Clipboard"); }
            }
        }

        void ExportHistory()
        {
            using (var dlg = new SaveFileDialog
            {
                Filter = "Text file|*.txt|Markdown|*.md",
                FileName = "SmartClipboard-export-" + DateTime.Now.ToString("yyyy-MM-dd") + ".txt",
                Title = "Export clipboard text history"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var lines = new List<string>();
                    foreach (var it in items)
                    {
                        string head = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] ({1}{2})",
                            it.Time, it.KindLabel, string.IsNullOrEmpty(it.Label) ? "" : " - " + it.Label);
                        lines.Add(head);
                        if (it.Kind == ClipKind.Text) lines.Add(it.Text ?? "");
                        else if (it.Kind == ClipKind.Files) lines.Add(string.Join(Environment.NewLine, it.Files));
                        else lines.Add(string.Format("<Image {0}x{1}>", it.ImageW, it.ImageH));
                        lines.Add(new string('-', 40));
                    }
                    File.WriteAllLines(dlg.FileName, lines.ToArray());
                    ShowToast("Exported history");
                }
                catch (Exception ex) { MessageBox.Show(this, "Couldn't export history: " + ex.Message, "Smart Clipboard"); }
            }
        }

        void SaveImageAs(ClipItem it)
        {
            using (var dlg = new SaveFileDialog
            {
                Filter = "PNG image|*.png|JPEG image|*.jpg|Bitmap|*.bmp",
                FileName = "Clipboard image " + it.Time.ToString("yyyy-MM-dd HHmmss"),
                Title = "Save image"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (Bitmap b = Gfx.LoadBitmap(HistoryStore.ImagePath(it)))
                    {
                        if (dlg.FilterIndex == 1) { b.Save(dlg.FileName, ImageFormat.Png); return; }
                        using (var flat = new Bitmap(b.Width, b.Height))
                        {
                            using (var g = Graphics.FromImage(flat)) { g.Clear(Color.White); g.DrawImage(b, 0, 0, b.Width, b.Height); }
                            flat.Save(dlg.FileName, dlg.FilterIndex == 2 ? ImageFormat.Jpeg : ImageFormat.Bmp);
                        }
                    }
                    ShowToast("Image saved");
                }
                catch (Exception ex) { MessageBox.Show(this, "Couldn't save the image: " + ex.Message, "Smart Clipboard"); }
            }
        }

        static void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
        }

        static void ShowInFolder(string path)
        {
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { }
        }

        void ShowItemMenu(ClipItem it, Point screen)
        {
            preview.HidePreview();
            hoverTimer.Stop();
            List<ClipItem> targets = list.Selection.Count > 1 && list.Selection.Contains(it) ? Order(list.Selection) : new List<ClipItem> { it };
            bool multi = targets.Count > 1;
            bool secret = targets.Any(x => x.Secret);
            bool allPaths = !secret && targets.All(x => x.HasPaths);

            var m = new ContextMenuStrip { Font = Fonts.Ui, ShowImageMargin = false };
            AddMenu(m.Items, multi ? "Paste " + targets.Count + " items" : "Paste", "Enter", () => PasteItems(targets, false)).Font = Fonts.UiSemi;
            if (allPaths)
            {
                int totalPaths = targets.Sum(x => x.GetPaths().Count());
                AddMenu(m.Items, totalPaths > 1 ? "Paste paths as text" : "Paste path as text", "Shift+Enter", () => PasteItems(targets, true));
                AddMenu(m.Items, totalPaths > 1 ? "Copy paths" : "Copy path", "Ctrl+Shift+C", () => CopyPaths(targets, null));
                var pathSub = AddMenu(m.Items, "Copy path as", null, null);
                AddMenu(pathSub.DropDownItems, @"Standard (C:\...)", null, () => CopyPaths(targets, PathFormat.Standard));
                AddMenu(pathSub.DropDownItems, "Quoted (\"C:\\...\")", null, () => CopyPaths(targets, PathFormat.Quoted));
                AddMenu(pathSub.DropDownItems, "Forward slashes (C:/...)", null, () => CopyPaths(targets, PathFormat.ForwardSlashes));
                var allP = targets.SelectMany(x => x.GetPaths()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                AddMenu(pathSub.DropDownItems, "File name(s) only", null, () => CopyTextValue(string.Join("\r\n", allP.Select(p => Path.GetFileName(p.TrimEnd('\\'))).ToArray()), "Copied file name"));
                AddMenu(pathSub.DropDownItems, "Folder path(s)", null, () => CopyTextValue(string.Join("\r\n", allP.Select(p => Path.GetDirectoryName(p.TrimEnd('\\')) ?? p).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()), "Copied folder path"));
                if (targets.All(x => x.Kind == ClipKind.Files))
                    AddMenu(m.Items, multi ? "Copy files to clipboard" : "Copy file to clipboard", null, () => CopyOnly(targets, true));
            }
            else
            {
                if (!secret && targets.Any(x => x.Kind != ClipKind.Image)) AddMenu(m.Items, "Paste as plain text", "Shift+Enter", () => PasteItems(targets, true));
                AddMenu(m.Items, "Copy to clipboard", "Ctrl+C", () => CopyOnly(targets));
            }
            m.Items.Add(new ToolStripSeparator());

            if (secret)
            {
                if (!multi && it.Kind == ClipKind.Text)
                {
                    AddMenu(m.Items, "Reveal and edit\u2026", "Ctrl+E", () => EditItem(it));
                    m.Items.Add(new ToolStripSeparator());
                }
            }
            else if (!multi) AddSmartActions(m.Items, it);
            else if (targets.All(x => x.Kind == ClipKind.Text))
            {
                AddMenu(m.Items, "Merge into one item", null, () => Merge(targets));
                m.Items.Add(new ToolStripSeparator());
            }

            if (!multi) AddMenu(m.Items, string.IsNullOrEmpty(it.Label) ? "Add label…" : "Rename label…", "F2", () => LabelItem(it));
            AddFolderChoices(AddMenu(m.Items, it.Folder == null ? "Save to folder" : "Move to folder", it.Folder == null ? "Ctrl+S" : null, null).DropDownItems, targets);
            AddMenu(m.Items, targets.All(x => x.Pinned) ? "Unpin" : "Pin", "Ctrl+P", () => TogglePin(targets));
            AddMenu(m.Items, multi ? "Delete " + targets.Count + " items" : "Delete", "Del", () => DeleteItems(targets));
            m.Closed += (s, e) => BeginInvoke((MethodInvoker)(() => m.Dispose()));
            m.Show(screen);
        }

        void AddSmartActions(ToolStripItemCollection c, ClipItem it)
        {
            int before = c.Count;
            if (it.Kind == ClipKind.Text)
            {
                string t = it.Text.Trim();
                switch (it.TextKind)
                {
                    case TextKind.Link:
                        AddMenu(c, "Open link", null, () => OpenLink(t));
                        break;
                    case TextKind.Email:
                        AddMenu(c, "Write an email", null, () => Open("mailto:" + t));
                        break;
                    case TextKind.Color:
                        var sub = AddMenu(c, "Paste color as", null, null);
                        foreach (string fmt in new[] { "HEX", "RGB", "HSL" })
                        {
                            string v = TextTools.ColorAs(it.Swatch, fmt);
                            AddMenu(sub.DropDownItems, v, fmt, () => PasteText(v));
                        }
                        break;
                    case TextKind.Path:
                        if (File.Exists(t) || Directory.Exists(t))
                        {
                            AddMenu(c, "Open", null, () => Open(t));
                            AddMenu(c, "Show in folder", null, () => ShowInFolder(t));
                        }
                        break;
                }
                var tr = AddMenu(c, "Transform and paste", null, null);
                foreach (string name in TextTools.Names)
                {
                    string n = name;
                    AddMenu(tr.DropDownItems, n, null, () => PasteText(TextTools.Apply(n, it.Text)));
                }
                AddMenu(c, "Edit…", "Ctrl+E", () => EditItem(it));
                AddMenu(c, "Save text as…", null, () => SaveTextAs(it));
                if (it.TextKind != TextKind.Link && t.Length < 300)
                    AddMenu(c, "Search the web", null, () => Open("https://www.google.com/search?q=" + Uri.EscapeDataString(t)));
            }
            else if (it.Kind == ClipKind.Image)
            {
                AddMenu(c, "Open image", null, () => { string f = ClipData.ExportImageToTemp(it); if (f != null) Open(f); });
                AddMenu(c, "Save image as…", null, () => SaveImageAs(it));
                AddMenu(c, "Copy as file", null, () => { string f = ClipData.ExportImageToTemp(it); if (f != null && SetClipboard(ClipData.FileData(new[] { f }))) ShowToast("Copied image as file"); });
                AddMenu(c, "Copy temp file path", null, () => { string f = ClipData.ExportImageToTemp(it); if (f != null) CopyTextValue(ClipData.FormatPath(f, settings.PathFormat), "Copied image path"); });
            }
            else if (it.Kind == ClipKind.Files && it.Files.Length > 0)
            {
                string first = it.Files[0];
                if (it.Files.Length == 1) AddMenu(c, "Open", null, () => Open(first));
                AddMenu(c, "Show in folder", null, () => ShowInFolder(first));
            }
            if (c.Count > before) c.Add(new ToolStripSeparator());
        }

        // ---------- hover preview ----------

        void OnHoverChanged(ClipItem it, Rectangle rect)
        {
            hoverTimer.Stop();
            pendingHover = it;
            pendingHoverRect = rect;
            if (it == null) { preview.HidePreview(); return; }
            if (!settings.HoverPreview) return;
            if (preview.Visible) ShowPreviewNow(); else hoverTimer.Start();
        }

        void ShowPreviewNow()
        {
            hoverTimer.Stop();
            if (pendingHover != null && !pendingHover.Secret && Visible && settings.HoverPreview && list.Items.Contains(pendingHover))
                preview.ShowFor(pendingHover, pendingHoverRect, Bounds);
        }

        // ---------- keyboard ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            bool shift = (keyData & Keys.Shift) != 0, ctrl = (keyData & Keys.Control) != 0;
            bool searchEmpty = search.Box.TextLength == 0;
            if (FolderKeys(key, ctrl, shift)) return true;
            if (GridShowing && !ctrl && key != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
            switch (key)
            {
                case Keys.Down: list.MoveRows(1, shift); return true;
                case Keys.Up: list.MoveRows(-1, shift); return true;
                case Keys.PageDown: list.MoveRows(6, shift); return true;
                case Keys.PageUp: list.MoveRows(-6, shift); return true;
                case Keys.Left:
                case Keys.Right:
                    if (searchEmpty && !ctrl && list.Visible && list.Columns > 1) { list.MoveCursor(key == Keys.Left ? -1 : 1, shift); return true; }
                    break;
                case Keys.Home:
                    if (ctrl || searchEmpty) { list.MoveCursor(-1000000, shift); return true; }
                    break;
                case Keys.End:
                    if (ctrl || searchEmpty) { list.MoveCursor(1000000, shift); return true; }
                    break;
                case Keys.Enter:
                    if (modeBar.Selected != AppMode.Clipboard)
                    {
                        if (extrasPanel.Visible && extrasPanel.FirstItem != null) OnExtraPaste(extrasPanel.FirstItem);
                        return true;
                    }
                    PasteItems(KeyboardTargets(), shift);
                    return true;
                case Keys.Space:
                    if (ctrl || searchEmpty) { list.ToggleCursor(); return true; }
                    break;
                case Keys.Escape:
                    if (!searchEmpty) search.Box.Clear();
                    else if (list.Selection.Count > 0) list.ClearSelection();
                    else LeaveKeyboardMode(true);
                    return true;
                case Keys.Delete:
                    if (searchEmpty || ctrl)
                    {
                        var tg = KeyboardTargets();
                        if (tg.Count > 0) DeleteItems(tg);
                        return true;
                    }
                    break;
                case Keys.A:
                    if (ctrl && searchEmpty) { list.SelectAll(); return true; }
                    break;
                case Keys.C:
                    if (ctrl && shift)
                    {
                        var tg = KeyboardTargets();
                        if (tg.Count > 0)
                        {
                            if (tg.Any(x => x.Secret)) CopyOnly(tg);
                            else if (tg.All(x => x.HasPaths)) CopyPaths(tg, null);
                            else CopyTextValue(string.Join(settings.SeparatorText, tg.Where(x => x.Kind == ClipKind.Text).Select(x => x.Text).ToArray()), "Copied plain text");
                            return true;
                        }
                    }
                    else if (ctrl && (!search.Box.Focused || search.Box.SelectionLength == 0))
                    {
                        var tg = KeyboardTargets();
                        if (tg.Count > 0) { CopyOnly(tg); return true; }
                    }
                    break;
                case Keys.E:
                    if (ctrl && list.CursorItem != null && list.CursorItem.Kind == ClipKind.Text)
                    {
                        EditItem(list.CursorItem);
                        return true;
                    }
                    break;
                case Keys.N:
                    if (ctrl) { OnAddClicked(); return true; }
                    break;
                case Keys.S:
                    if (ctrl && OnClips && !GridShowing)
                    {
                        Rectangle at = list.CursorScreenRect();
                        ShowFolderChoices(KeyboardTargets(), new Point(at.Left + S(40), at.Top + S(20)));
                        return true;
                    }
                    break;
                case Keys.F2:
                    if (list.CursorItem != null) { LabelItem(list.CursorItem); return true; }
                    break;
                case Keys.P:
                    if (ctrl) { var tg = KeyboardTargets(); if (tg.Count > 0) TogglePin(tg); return true; }
                    break;
                case Keys.F:
                case Keys.K:
                    if (ctrl) { search.Box.Focus(); search.Box.SelectAll(); return true; }
                    break;
                case Keys.Tab:
                    if (ctrl) modeBar.Cycle(shift ? -1 : 1);
                    else if (filters.Visible) filters.Cycle(shift ? -1 : 1);
                    return true;
                case Keys.Oemcomma:
                    if (ctrl) { OpenSettings(); return true; }
                    break;
                case Keys.Apps:
                    if (list.CursorItem != null)
                    {
                        Rectangle r = list.CursorScreenRect();
                        ShowItemMenu(list.CursorItem, new Point(r.Left + S(40), r.Top + r.Height / 2));
                    }
                    return true;
            }
            if (ctrl && key >= Keys.D1 && key <= Keys.D9 && !GridShowing)
            {
                int n = key - Keys.D1;
                if (n < list.Items.Count) PasteItems(new List<ClipItem> { list.Items[n] }, shift);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
