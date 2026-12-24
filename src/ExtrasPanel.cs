using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>
    /// Scrollable owner-drawn picker for Emojis (full Windows color via Direct2D/DirectWrite),
    /// Kaomojis, Symbols, and Fancy Text, with top category tabs and section separator headers.
    /// </summary>
    internal class ExtrasPanel : FlatControl, IAnimated
    {
        public event Action<ExtraItem> ItemClicked;
        public event Action<ExtraItem> ItemPasteRequested;
        public event Action<ExtraItem> ItemCopyRequested;
        public event Action<ExtraItem> ItemFavoriteToggled;
        public event Action<ExtraItem> ItemDeleteRequested;
        public event Action<int> CategoryTabSelected;
        public event Action<ExtraItem, Rectangle> ZoomChanged;

        class SectionBlock
        {
            public string Title;
            public int HeaderY;
            public int GridTopY;
            public int StartIndex;
            public int Count;
            public int Rows;
        }

        AppMode mode = AppMode.Emoji;
        List<ExtraItem> items = new List<ExtraItem>();
        readonly List<SectionBlock> sections = new List<SectionBlock>();

        string[] tabLabels = new string[0];
        string[] tabIcons;
        int activeTab;
        readonly List<Rectangle> tabRects = new List<Rectangle>();
        int tabScrollX, maxTabScrollX, hoverTab = -1;

        int scrollY, maxScroll, hoverIndex = -1;
        int cols = 1, cellW = 44, cellH = 44, gap = 6, padX = 8, padY = 6;
        bool draggingThumb, zooming;
        int dragStartY, dragStartScroll, holdIndex = -1;
        readonly Timer holdTimer = new Timer { Interval = 210 };

        bool HasTabs { get { return tabLabels != null && tabLabels.Length > 0 && mode != AppMode.Fancy; } }
        int TabBarHeight { get { return HasTabs ? S(34) : 0; } }
        int SectionHeaderHeight { get { return S(26); } }

        /// <summary>One-line description of what is under the pointer, shown by the footer.</summary>
        public string Hint { get; private set; }
        public event Action HintChanged;

        readonly Confetti confetti = new Confetti();
        readonly Spring grow = new Spring(0, 420f, 14f), enter = new Spring(0, 170f, 17f);

        public ExtrasPanel()
        {
            Hint = "";
            Motion.Add(this);
            Cursor = Cursors.Hand;
            Toast = new Toast(this);
            ColorEmoji.FlagLoaded += OnFlagLoaded;
            holdTimer.Tick += (s, e) =>
            {
                holdTimer.Stop();
                if (holdIndex >= 0 && holdIndex < items.Count)
                {
                    zooming = true;
                    Capture = true;
                    if (ZoomChanged != null) ZoomChanged(items[holdIndex], RectangleToScreen(CellRectForIndex(holdIndex)));
                }
            };
        }

        public bool Step(float dt)
        {
            if (!(confetti.Step(dt) | grow.Step(dt) | enter.Step(dt))) return false;
            Invalidate();
            return true;
        }

        public void ReleaseGraphics() { confetti.Clear(); enter.Snap(0); grow.Snap(0); hoverIndex = -1; }

        public void PlayEntrance()
        {
            if (!Motion.Running || !Motion.Enabled) return;
            enter.Value = 1;
            Motion.Wake();
        }

        void HoverStarted()
        {
            grow.Value = 0;
            grow.Target = hoverIndex >= 0 ? 1 : 0;
            Motion.Wake();
        }

        Rectangle CellRectForIndex(int index)
        {
            int viewTop = TabBarHeight;
            int strideX = cellW + gap, strideY = cellH + gap;
            for (int s = 0; s < sections.Count; s++)
            {
                SectionBlock sec = sections[s];
                if (index >= sec.StartIndex && index < sec.StartIndex + sec.Count)
                {
                    int off = index - sec.StartIndex;
                    int r = off / cols, c = off % cols;
                    return new Rectangle(padX + c * strideX, viewTop + sec.GridTopY + r * strideY - scrollY, cellW, cellH);
                }
            }
            return new Rectangle(0, viewTop, cellW, cellH);
        }

        void OnFlagLoaded()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed && Visible) Invalidate(); }); }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ColorEmoji.FlagLoaded -= OnFlagLoaded;
                holdTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        public int ItemCount { get { return items.Count; } }
        public bool ClickPastes;
        public readonly Toast Toast;
        string ClickHint { get { return ClickPastes ? "Click to paste" : "Click to copy"; } }

        public ExtraItem FirstItem
        {
            get { return items.Count > 0 ? items[0] : null; }
        }

        public void SetCategories(string[] labels, string[] icons, int selected)
        {
            tabLabels = labels ?? new string[0];
            tabIcons = icons;
            activeTab = Math.Max(0, Math.Min(tabLabels.Length - 1, selected));
            hoverTab = -1;
            MeasureTabs();
            EnsureActiveTabVisible();
            Invalidate();
        }

        public void SetData(AppMode newMode, List<ExtraItem> newItems)
        {
            mode = newMode;
            items = newItems ?? new List<ExtraItem>();
            scrollY = 0;
            hoverIndex = -1;
            RecalcLayout();
            UpdateHint();
            Invalidate();
        }

        void MeasureTabs()
        {
            tabRects.Clear();
            if (!HasTabs) { maxTabScrollX = 0; tabScrollX = 0; return; }
            int x = padX;
            int innerH = TabBarHeight - S(6);
            int y = S(3);

            if (mode == AppMode.Emoji && tabIcons != null && tabIcons.Length == tabLabels.Length)
            {
                // Fit all emoji category icons evenly across the width
                int n = tabLabels.Length;
                int avail = Math.Min(S(64) * n, Math.Max(S(120), Width - padX * 2));
                int tw = Math.Max(S(26), avail / n);
                for (int i = 0; i < n; i++)
                {
                    int x1 = padX + (avail * i) / n;
                    int x2 = padX + (avail * (i + 1)) / n;
                    int w = Math.Max(tw, x2 - x1);
                    tabRects.Add(new Rectangle(x1, y, Math.Max(S(24), x2 - x1 - S(2)), innerH));
                }
                maxTabScrollX = 0;
                tabScrollX = 0;
                return;
            }

            // Text category tabs (Kaomoji / Symbols) — horizontally scrollable if wider than control
            using (Graphics g = CreateGraphics())
            {
                for (int i = 0; i < tabLabels.Length; i++)
                {
                    int w = TextRenderer.MeasureText(g, tabLabels[i], Fonts.UiTab, Size.Empty, TextFormatFlags.NoPadding).Width + S(14);
                    tabRects.Add(new Rectangle(x, y, w, innerH));
                    x += w + S(4);
                }
            }
            int totalW = x + padX;
            maxTabScrollX = Math.Max(0, totalW - Width);
            if (tabScrollX > maxTabScrollX) tabScrollX = maxTabScrollX;
            if (tabScrollX < 0) tabScrollX = 0;
        }

        void EnsureActiveTabVisible()
        {
            if (maxTabScrollX <= 0 || activeTab < 0 || activeTab >= tabRects.Count) return;
            Rectangle r = tabRects[activeTab];
            if (r.Left - tabScrollX < padX) tabScrollX = Math.Max(0, r.Left - padX);
            else if (r.Right - tabScrollX > Width - padX) tabScrollX = Math.Min(maxTabScrollX, r.Right - Width + padX);
        }

        /// <summary>Wide windows get bigger glyphs instead of just more of them.</summary>
        bool Roomy { get { return Width >= S(900); } }
        int EmojiSize { get { return S(Roomy ? 32 : 22); } }
        Font SymbolFace { get { return Roomy ? Fonts.SymbolLarge : Fonts.SymbolFont; } }

        void RecalcLayout()
        {
            padX = S(14);
            MeasureTabs();

            int barW = S(6);
            int availW = Math.Max(S(100), Width - padX * 2 - barW);
            gap = S(4);

            if (mode == AppMode.Emoji)
            {
                int target = S(Roomy ? 58 : 42);
                cols = Math.Max(5, (availW + gap) / (target + gap));
                cellW = (availW - gap * (cols - 1)) / cols;
                cellH = S(Roomy ? 56 : 42);
            }
            else if (mode == AppMode.Symbols)
            {
                int target = S(Roomy ? 56 : 42);
                cols = Math.Max(4, (availW + gap) / (target + gap));
                cellW = (availW - gap * (cols - 1)) / cols;
                cellH = S(Roomy ? 54 : 40);
            }
            else if (mode == AppMode.Kaomoji)
            {
                cols = Math.Max(availW >= S(460) ? 3 : 2, availW / S(210));
                cellW = (availW - gap * (cols - 1)) / cols;
                cellH = S(42);
            }
            else // Fancy
            {
                cols = Math.Max(1, availW / S(370));
                cellW = (availW - gap * (cols - 1)) / cols;
                cellH = S(52);
            }

            // Build sections (group by Category so "All" shows clean category separator headers)
            sections.Clear();
            bool showHeaders = mode != AppMode.Fancy && HasMultipleCategories();
            int y = padY;
            int idx = 0;
            while (idx < items.Count)
            {
                string cat = items[idx].Category ?? "";
                int start = idx;
                if (showHeaders)
                {
                    while (idx < items.Count && (items[idx].Category ?? "") == cat) idx++;
                }
                else
                {
                    idx = items.Count;
                }
                int count = idx - start;
                int rows = cols > 0 ? (count + cols - 1) / cols : 0;
                var sec = new SectionBlock
                {
                    Title = showHeaders ? cat : null,
                    HeaderY = y,
                    GridTopY = showHeaders ? y + SectionHeaderHeight : y,
                    StartIndex = start,
                    Count = count,
                    Rows = rows
                };
                sections.Add(sec);
                y = sec.GridTopY + rows * (cellH + gap) + (showHeaders ? S(6) : 0);
            }

            int contentH = y + padY;
            int viewH = Math.Max(1, Height - TabBarHeight);
            maxScroll = Math.Max(0, contentH - viewH);
            if (scrollY > maxScroll) scrollY = maxScroll;
            if (scrollY < 0) scrollY = 0;
        }

        bool HasMultipleCategories()
        {
            if (items.Count < 2) return false;
            string first = items[0].Category;
            for (int i = 1; i < items.Count; i++)
                if (items[i].Category != first) return true;
            return false;
        }

        int HitTestTab(Point pt)
        {
            if (!HasTabs || pt.Y < 0 || pt.Y >= TabBarHeight) return -1;
            Point shifted = new Point(pt.X + tabScrollX, pt.Y);
            for (int i = 0; i < tabRects.Count; i++)
                if (tabRects[i].Contains(shifted)) return i;
            return -1;
        }

        int HitTestCell(Point pt)
        {
            int viewTop = TabBarHeight;
            int viewBottom = Height;
            if (pt.Y < viewTop || pt.Y >= viewBottom) return -1;

            int contentY = pt.Y - viewTop + scrollY;
            int contentX = pt.X - padX;
            if (contentX < 0) return -1;

            int strideX = cellW + gap;
            int strideY = cellH + gap;
            int c = contentX / strideX;
            if (c < 0 || c >= cols || (contentX % strideX) > cellW) return -1;

            for (int s = 0; s < sections.Count; s++)
            {
                SectionBlock sec = sections[s];
                int gridBottom = sec.GridTopY + sec.Rows * strideY;
                if (contentY >= sec.GridTopY && contentY < gridBottom)
                {
                    int localY = contentY - sec.GridTopY;
                    int r = localY / strideY;
                    if ((localY % strideY) > cellH) return -1;
                    int offset = r * cols + c;
                    if (offset >= 0 && offset < sec.Count) return sec.StartIndex + offset;
                    return -1;
                }
            }
            return -1;
        }

        Rectangle ThumbRect()
        {
            int viewTop = TabBarHeight;
            int viewH = Math.Max(1, Height - viewTop);
            if (maxScroll <= 0) return Rectangle.Empty;
            int totalH = viewH + maxScroll;
            int th = Math.Max(S(26), (int)((long)viewH * viewH / totalH));
            int ty = viewTop + (int)((long)scrollY * (viewH - th) / maxScroll);
            return new Rectangle(Width - S(10), ty + S(2), S(4), Math.Max(S(16), th - S(4)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalcLayout();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Point pt = PointToClient(Cursor.Position);
            if (HasTabs && pt.Y < TabBarHeight && maxTabScrollX > 0)
            {
                int dx = -e.Delta / 120 * S(56);
                tabScrollX = Math.Max(0, Math.Min(maxTabScrollX, tabScrollX + dx));
                Invalidate(new Rectangle(0, 0, Width, TabBarHeight));
                return;
            }
            if (maxScroll <= 0) return;
            int delta = -e.Delta / 120 * S(60);
            int next = Math.Max(0, Math.Min(maxScroll, scrollY + delta));
            if (next != scrollY)
            {
                scrollY = next;
                hoverIndex = HitTestCell(pt);
                UpdateHint();
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && maxScroll > 0 && e.X >= Width - S(16) && e.Y >= TabBarHeight)
            {
                draggingThumb = true;
                dragStartY = e.Y;
                dragStartScroll = scrollY;
                Capture = true;
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                int idx = HitTestCell(e.Location);
                if (idx >= 0)
                {
                    holdIndex = idx;
                    zooming = false;
                    holdTimer.Stop();
                    holdTimer.Start();
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingThumb)
            {
                int viewH = Math.Max(1, Height - TabBarHeight);
                Rectangle tr = ThumbRect();
                int track = Math.Max(1, viewH - tr.Height);
                int dy = e.Y - dragStartY;
                scrollY = Math.Max(0, Math.Min(maxScroll, dragStartScroll + (int)((long)dy * maxScroll / track)));
                Invalidate();
                return;
            }
            if (zooming)
            {
                int idx = HitTestCell(e.Location);
                if (idx >= 0 && idx < items.Count && idx != holdIndex)
                {
                    holdIndex = idx;
                    hoverIndex = idx;
                    Invalidate();
                    if (ZoomChanged != null) ZoomChanged(items[idx], RectangleToScreen(CellRectForIndex(idx)));
                }
                return;
            }
            int ht = HitTestTab(e.Location);
            int hc = ht >= 0 ? -1 : HitTestCell(e.Location);
            Cursor = (ht >= 0 || hc >= 0) ? Cursors.Hand : Cursors.Default;
            if (ht != hoverTab || hc != hoverIndex)
            {
                bool cellChanged = hc != hoverIndex;
                hoverTab = ht;
                hoverIndex = hc;
                if (cellChanged) HoverStarted();
                UpdateHint();
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            holdTimer.Stop();
            if (zooming)
            {
                zooming = false;
                Capture = false;
                holdIndex = -1;
                if (ZoomChanged != null) ZoomChanged(null, Rectangle.Empty);
                return;
            }
            holdIndex = -1;
            if (draggingThumb) { draggingThumb = false; Capture = false; return; }
            int ht = HitTestTab(e.Location);
            if (ht >= 0 && e.Button == MouseButtons.Left)
            {
                if (ht != activeTab)
                {
                    activeTab = ht;
                    EnsureActiveTabVisible();
                    Invalidate();
                    if (CategoryTabSelected != null) CategoryTabSelected(ht);
                }
                return;
            }
            int idx = HitTestCell(e.Location);
            if (idx < 0 || idx >= items.Count) return;
            ExtraItem it = items[idx];
            if (e.Button == MouseButtons.Left)
            {
                confetti.Throw(e.X, e.Y, 14);
                grow.Velocity = 8f;
                if (ItemClicked != null) ItemClicked(it);
            }
            else if (e.Button == MouseButtons.Middle)
            {
                if (ItemFavoriteToggled != null) ItemFavoriteToggled(it);
                Invalidate();
            }
            else if (e.Button == MouseButtons.Right)
            {
                ShowItemMenu(it, PointToScreen(e.Location));
            }
        }

        string CurrentKindKey()
        {
            if (mode == AppMode.Emoji) return "emoji";
            if (mode == AppMode.Kaomoji) return "kaomoji";
            if (mode == AppMode.Symbols) return "symbol";
            return "fancy";
        }

        string FavKey(ExtraItem it)
        {
            return mode == AppMode.Fancy ? it.Name : it.Value;
        }

        void ShowItemMenu(ExtraItem it, Point screen)
        {
            bool isFav = ExtrasData.IsFavorite(CurrentKindKey(), FavKey(it));
            var m = new ContextMenuStrip { Font = Fonts.Ui, ShowImageMargin = false };
            var pasteMi = new ToolStripMenuItem("Paste") { Font = Fonts.UiSemi };
            pasteMi.Click += (s, ev) => { if (ItemPasteRequested != null) ItemPasteRequested(it); };
            m.Items.Add(pasteMi);

            var copyMi = new ToolStripMenuItem("Copy");
            copyMi.Click += (s, ev) => { if (ItemCopyRequested != null) ItemCopyRequested(it); };
            m.Items.Add(copyMi);

            m.Items.Add(new ToolStripSeparator());
            var favMi = new ToolStripMenuItem(isFav ? "Remove from favorites" : "Add to favorites");
            favMi.Click += (s, ev) => { if (ItemFavoriteToggled != null) ItemFavoriteToggled(it); Invalidate(); };
            m.Items.Add(favMi);

            if (it.IsCustom)
            {
                var delMi = new ToolStripMenuItem("Delete custom item");
                delMi.Click += (s, ev) => { if (ItemDeleteRequested != null) ItemDeleteRequested(it); };
                m.Items.Add(delMi);
            }

            m.Closed += (s, ev) => BeginInvoke((MethodInvoker)(() => m.Dispose()));
            m.Show(screen);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverTab != -1 || hoverIndex != -1) { hoverTab = -1; hoverIndex = -1; UpdateHint(); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.Bg);
            RecalcLayout();

            // 1. Scrollable content area with section separators (painted BEFORE top/bottom bars so GDI text can never bleed over chrome)
            int viewTop = TabBarHeight;
            int viewH = Math.Max(0, Height - viewTop);

            if (items.Count == 0)
            {
                var er = new Rectangle(S(20), viewTop + S(40), Math.Max(0, Width - S(40)), S(60));
                string title = mode == AppMode.Emoji ? "No matching emojis" :
                               mode == AppMode.Kaomoji ? "No matching kaomojis" :
                               mode == AppMode.Symbols ? "No matching symbols" : "Nothing to display";
                TextRenderer.DrawText(g, title, Fonts.UiSemi, er, t.SubText, Gfx.Center);
            }
            else
            {
                var clipState = g.Save();
                g.SetClip(new Rectangle(0, viewTop, Width, viewH));
                int strideX = cellW + gap;
                int strideY = cellH + gap;
                int emojiFontPx = EmojiSize;
                Rectangle hovered = Rectangle.Empty;

                for (int s = 0; s < sections.Count; s++)
                {
                    SectionBlock sec = sections[s];
                    int secTop = viewTop + sec.HeaderY - scrollY;
                    int secBottom = viewTop + sec.GridTopY + sec.Rows * strideY - scrollY;
                    if (secBottom < viewTop || secTop > viewTop + viewH) continue;

                    // Section header separator
                    if (!string.IsNullOrEmpty(sec.Title))
                    {
                        int hy = viewTop + sec.HeaderY - scrollY;
                        if (hy + SectionHeaderHeight >= viewTop && hy <= viewTop + viewH)
                        {
                            Size sz = TextRenderer.MeasureText(g, sec.Title, Fonts.UiTab, Size.Empty, TextFormatFlags.NoPadding);
                            var hr = new Rectangle(padX + S(2), hy, sz.Width + S(8), SectionHeaderHeight);
                            TextRenderer.DrawText(g, sec.Title, Fonts.UiTab, hr, t.SubText, Gfx.Line | TextFormatFlags.PreserveGraphicsClipping);
                        }
                    }

                    // Visible rows in this section
                    int localFirstRow = Math.Max(0, (scrollY - sec.GridTopY) / strideY);
                    int localLastRow = Math.Min(sec.Rows - 1, (scrollY + viewH - sec.GridTopY) / strideY + 1);
                    for (int r = localFirstRow; r <= localLastRow; r++)
                    {
                        int cellY = viewTop + sec.GridTopY + r * strideY - scrollY;
                        for (int c = 0; c < cols; c++)
                        {
                            int off = r * cols + c;
                            if (off >= sec.Count) break;
                            int idx = sec.StartIndex + off;
                            int rise = enter.Value == 0 ? 0 : (int)(enter.Value * (S(60) + (r - localFirstRow) * S(26) + c * S(10)));
                            var rect = new Rectangle(padX + c * strideX, cellY + rise, cellW, cellH);
                            bool hov = idx == hoverIndex;
                            if (hov) hovered = rect;
                            ExtraItem it = items[idx];

                            bool bare = mode == AppMode.Emoji || mode == AppMode.Symbols; // glyph grids sit straight on the window
                            if (!bare) Gfx.FillRound(g, t.Surface, rect, S(13));
                            if (!bare || t.ShowCardBorders) Gfx.DrawRound(g, t.Border, rect, S(13), 1.2f * Theme.Scale);

                            if (mode == AppMode.Emoji)
                            {
                                if (!ColorEmoji.Draw(g, it.Value, rect, emojiFontPx, t.Text))
                                    TextRenderer.DrawText(g, it.Value, Fonts.EmojiFont, rect, t.Text, Gfx.Center | TextFormatFlags.PreserveGraphicsClipping);
                            }
                            else if (mode == AppMode.Symbols)
                            {
                                TextRenderer.DrawText(g, it.Value, SymbolFace, rect, t.Text, Gfx.Center | TextFormatFlags.PreserveGraphicsClipping);
                            }
                            else if (mode == AppMode.Kaomoji)
                            {
                                var padR = new Rectangle(rect.X + S(6), rect.Y + S(2), rect.Width - S(12), rect.Height - S(4));
                                TextRenderer.DrawText(g, it.Value, Fonts.Ui, padR, t.Text, Gfx.Center | TextFormatFlags.PreserveGraphicsClipping);
                            }
                            else // Fancy
                                PaintFancy(g, it, rect, t.SubText, t.Text);

                            if (ExtrasData.IsFavorite(CurrentKindKey(), FavKey(it)))
                            {
                                int sz = S(10);
                                var sr = new Rectangle(rect.Right - sz - S(3), rect.Y + S(2), sz, sz);
                                TextRenderer.DrawText(g, "★", Fonts.UiSmall, sr, t.Bright, Gfx.Center | TextFormatFlags.PreserveGraphicsClipping);
                            }
                        }
                    }
                }

                if (!hovered.IsEmpty) PaintHovered(g, t, hovered);

                Rectangle tr = ThumbRect();
                if (!tr.IsEmpty) Gfx.FillRound(g, draggingThumb ? t.Bright : Theme.Blend(t.Track, t.Bright, 0.5f), tr, S(2));
                g.Restore(clipState);
            }

            // 2. Top category tab bar (opaque background covers any partial top overflow cleanly)
            if (HasTabs)
            {
                using (var bg = new SolidBrush(t.Bg)) g.FillRectangle(bg, 0, 0, Width, TabBarHeight);
                var tabClip = g.Save();
                g.SetClip(new Rectangle(0, 0, Width, TabBarHeight));
                bool isEmojiTabs = mode == AppMode.Emoji && tabIcons != null && tabIcons.Length == tabLabels.Length;

                for (int i = 0; i < tabRects.Count; i++)
                {
                    Rectangle r = tabRects[i];
                    r.Offset(-tabScrollX, 0);
                    if (r.Right < 0 || r.Left > Width) continue;

                    bool sel = i == activeTab;
                    bool hov = i == hoverTab;
                    if (sel) Gfx.FillRound(g, t.Bright, r, r.Height / 2);
                    else if (hov) Gfx.FillRound(g, t.Surface, r, r.Height / 2);

                    if (isEmojiTabs)
                    {
                        Gfx.Glyph(g, tabIcons[i], Fonts.Icon, sel ? t.Ink : (hov ? t.Text : t.SubText), r);
                    }
                    else
                    {
                        TextRenderer.DrawText(g, tabLabels[i], Fonts.UiTab, r, sel ? t.Ink : (hov ? t.Text : t.SubText), Gfx.Center | TextFormatFlags.PreserveGraphicsClipping);
                    }
                }
                g.Restore(tabClip);
            }

            confetti.Paint(g, t);
            Toast.Paint(g, t, 0);
        }

        void UpdateHint()
        {
            string hint;
            if (hoverTab >= 0 && hoverTab < tabLabels.Length) hint = tabLabels[hoverTab];
            else if (hoverIndex >= 0 && hoverIndex < items.Count)
            {
                ExtraItem hi = items[hoverIndex];
                hint = mode == AppMode.Fancy ? hi.Name : hi.Name + "  (" + hi.Category + ")";
            }
            else hint = ClickHint + "  \u00B7  Right-click for menu";
            if (hint == Hint) return;
            Hint = hint;
            if (HintChanged != null) HintChanged();
        }

        /// <summary>The hovered cell drawn over its neighbors, blown up by the spring.</summary>
        void PaintHovered(Graphics g, Theme t, Rectangle cell)
        {
            ExtraItem it = items[hoverIndex];
            bool wide = mode == AppMode.Kaomoji || mode == AppMode.Fancy;
            float lift = Math.Max(0f, grow.Value), scale = 1f + lift * (wide ? 0.05f : 0.24f);
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(cell.X + cell.Width / 2f, cell.Y + cell.Height / 2f);
            g.ScaleTransform(scale, scale);
            if (!wide) g.RotateTransform((1f - lift) * -14f);
            var r = new RectangleF(-cell.Width / 2f, -cell.Height / 2f, cell.Width, cell.Height);
            using (var path = Gfx.Round(r, S(13)))
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Theme.Blend(t.Bright, Color.White, 0.25f), t.Bright, 90f))
            {
                Gfx.Halo(g, path, t.Bright, S(5), 0.8f);
                g.FillPath(b, path);
            }
            if (mode == AppMode.Emoji)
            {
                if (!ColorEmoji.Draw(g, it.Value, Rectangle.Round(r), EmojiSize, t.Ink)) Gfx.FreeText(g, it.Value, Fonts.EmojiFont, t.Ink, 0, 0);
            }
            else if (mode == AppMode.Symbols) Gfx.FreeText(g, it.Value, SymbolFace, t.Ink, 0, 0);
            g.Restore(state);
            if (!wide) return;
            if (mode == AppMode.Kaomoji) TextRenderer.DrawText(g, it.Value, Fonts.Ui, cell, t.Ink, Gfx.Center | TextFormatFlags.PreserveGraphicsClipping);
            else PaintFancy(g, it, cell, t.Ink, t.Ink);
        }

        static void PaintFancy(Graphics g, ExtraItem it, Rectangle rect, Color label, Color value)
        {
            var labelR = new Rectangle(rect.X + S(14), rect.Y + S(6), rect.Width - S(34), S(16));
            var valR = new Rectangle(rect.X + S(14), rect.Y + S(22), rect.Width - S(28), rect.Height - S(27));
            TextRenderer.DrawText(g, it.Name, Fonts.UiSmall, labelR, label, Gfx.Line | TextFormatFlags.PreserveGraphicsClipping);
            TextRenderer.DrawText(g, it.Value, Fonts.UiSemi, valR, value, Gfx.Line | TextFormatFlags.PreserveGraphicsClipping);
        }
    }
}
