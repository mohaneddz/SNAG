using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>
    /// Owner-drawn, virtualized history list. Never takes keyboard focus on its own, so clicking
    /// an item leaves the app you are typing in focused and the paste lands there.
    /// </summary>
    internal class ClipList : Control
    {
        public List<ClipItem> Items = new List<ClipItem>();
        public readonly List<ClipItem> Selection = new List<ClipItem>(); // in the order the user picked them
        public int CursorIndex = -1;
        public bool KeyboardActive;
        public ClickAction ClickAction = ClickAction.Copy;
        public CardDensity Density = CardDensity.Comfortable;
        public string EmptyTitle = "", EmptyHint = "";

        public event Action<List<ClipItem>, bool> PasteRequested;     // items, plain text
        public event Action<ClipItem, Point> ContextRequested;          // item, screen point
        public event Action<ClipItem> ItemClicked;                      // plain click while ClickAction is Copy
        public event Action<ClipItem> CopyRequested, PinToggled, DeleteRequested, ThumbNeeded;
        public event Action<ClipItem, Rectangle> HoverChanged;          // item (or null), screen rect
        public event Action<ClipItem, Rectangle> ZoomChanged;           // hold-to-zoom item (or null), screen rect
        public event Action SelectionChanged;
        public Func<List<ClipItem>, DataObject> DragDataProvider;

        /// <summary>Section title for an item; a header is drawn wherever it changes.</summary>
        public Func<ClipItem, string> SectionOf;
        public const string PinnedSection = "Pinned";

        readonly List<int> tops = new List<int>(), heights = new List<int>();
        readonly List<string> headers = new List<string>();
        readonly Dictionary<string, bool> wraps = new Dictionary<string, bool>(); // preview text -> needs two lines
        int wrapWidth;
        Font wrapFont;
        int contentHeight;
        float scroll, targetScroll;
        readonly Timer anim = new Timer { Interval = 15 };
        readonly Timer copiedTimer = new Timer { Interval = 1200 };
        readonly Timer holdTimer = new Timer { Interval = 240 };
        readonly ToolTip itemTips = new ToolTip { ShowAlways = true, InitialDelay = 350 };
        string lastTip = "";
        public readonly Toast Toast;
        ClipItem copied;
        bool zooming;
        int hover = -1, hoverPart;   // hoverPart: 0 body, 1 copy/copy-path, 2 pin, 3 delete
        int anchor = -1, downIndex = -1, lastClickIndex = -1, lastClickTick;
        Point downPt;
        bool scrollDrag, overScrollbar;
        float scrollDragOffset;

        static int S(int v) { return Theme.S(v); }
        bool IsCompact { get { return Density == CardDensity.Compact; } }

        public ClipList()
        {
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            anim.Tick += (s, e) => Animate();
            Toast = new Toast(this);
            copiedTimer.Tick += (s, e) => { copiedTimer.Stop(); copied = null; Invalidate(); };
            holdTimer.Tick += (s, e) =>
            {
                holdTimer.Stop();
                if (downIndex >= 0 && downIndex < Items.Count)
                {
                    zooming = true;
                    Capture = true;
                    if (ZoomChanged != null) ZoomChanged(Items[downIndex], RectangleToScreen(ItemRect(downIndex)));
                }
            };
        }

        /// <summary>Briefly swaps the item's icon for a check mark.</summary>
        public void MarkCopied(ClipItem it)
        {
            copied = it;
            copiedTimer.Stop();
            copiedTimer.Start();
            Invalidate();
        }

        // ---------- data ----------

        public void SetItems(List<ClipItem> items)
        {
            ClipItem cur = CursorItem;
            Items = items;
            int before = Selection.Count;
            Selection.RemoveAll(x => !items.Contains(x));
            CursorIndex = cur != null ? items.IndexOf(cur) : -1;
            if (CursorIndex < 0 && KeyboardActive && items.Count > 0) CursorIndex = 0;
            if (anchor >= items.Count) anchor = -1;
            hover = -1;
            Relayout();
            if (before != Selection.Count) RaiseSelection();
        }

        public ClipItem CursorItem { get { return CursorIndex >= 0 && CursorIndex < Items.Count ? Items[CursorIndex] : null; } }

        public void Relayout()
        {
            tops.Clear(); heights.Clear(); headers.Clear();
            int gap = Theme.Current != null && Theme.Current.ShowCardBorders ? S(6) : S(2);
            int y = S(2);
            string section = null;
            foreach (var it in Items)
            {
                string title = SectionOf != null ? SectionOf(it) : null;
                bool starts = title != null && title != section;
                section = title;
                headers.Add(starts ? title : null);
                if (starts) y += HeaderHeight + (tops.Count > 0 ? S(6) : 0);
                int h = HeightOf(it);
                tops.Add(y); heights.Add(h);
                y += h + gap;
            }
            contentHeight = y + S(4);
            ClampScroll();
            Invalidate();
        }

        static int HeaderHeight { get { return S(26); } }
        static int MetaHeight { get { return S(16); } }

        int HeightOf(ClipItem it)
        {
            bool hasMeta = Theme.Current == null || Theme.Current.ShowMetadata;
            if (it.Kind == ClipKind.Image) return IsCompact ? S(56) : Density == CardDensity.Expanded ? S(116) : S(84);
            if (IsCompact) return hasMeta ? S(46) : S(36);
            int pad = Density == CardDensity.Expanded ? S(14) : S(9);
            return Math.Max(S(48), pad * 2 + TitleHeight(it) + (hasMeta ? S(3) + MetaHeight : 0));
        }

        bool NeedsTwoLines(ClipItem it, bool mono)
        {
            string s = it.Preview;
            if (mono) return s.IndexOf('\n') >= 0;
            if (s.Length < 24) return false;
            int width = TitleWidth(ItemWidth, S(10) + TileSize);
            if (width != wrapWidth || wrapFont != Fonts.Ui) { wraps.Clear(); wrapWidth = width; wrapFont = Fonts.Ui; }
            bool two;
            if (!wraps.TryGetValue(s, out two))
            {
                two = TextRenderer.MeasureText(s, Fonts.Ui, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width > width;
                wraps[s] = two;
            }
            return two;
        }

        int ItemWidth { get { return Width - S(14); } }
        int TileSize { get { return IsCompact ? S(28) : S(34); } }
        static int TitleWidth(int itemWidth, int visualRight) { return Math.Max(S(40), itemWidth - visualRight - S(12) - S(12)); }

        Rectangle ItemRect(int i)
        {
            return new Rectangle(S(7), tops[i] - (int)Math.Round(scroll), ItemWidth, heights[i]);
        }

        int HitTest(Point p)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                Rectangle r = ItemRect(i);
                if (r.Bottom < 0) continue;
                if (r.Top > Height) break;
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        /// <summary>Hover actions take the place of the timestamp, so the text never reflows under the pointer.</summary>
        Rectangle ActionButton(Rectangle r, int index)
        {
            int slot = S(26), gap = S(2);
            int x = r.Right - S(6) - (3 - index) * slot - (2 - index) * gap;
            bool hasMeta = Theme.Current == null || Theme.Current.ShowMetadata;
            return new Rectangle(x, hasMeta ? r.Bottom - S(3) - slot : r.Top + (r.Height - slot) / 2, slot, slot);
        }

        // ---------- scrolling ----------

        bool ScrollbarVisible { get { return contentHeight > Height; } }
        float MaxScroll { get { return Math.Max(0, contentHeight - Height); } }

        void ClampScroll()
        {
            targetScroll = Math.Max(0, Math.Min(MaxScroll, targetScroll));
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
        }

        void Animate()
        {
            float d = targetScroll - scroll;
            if (Math.Abs(d) < 0.6f) { scroll = targetScroll; anim.Stop(); }
            else scroll += d * 0.3f;
            Invalidate();
        }

        void ScrollTo(float y)
        {
            targetScroll = y;
            ClampScroll();
            anim.Start();
        }

        public void EnsureVisible(int i)
        {
            if (i < 0 || i >= tops.Count) return;
            int top = tops[i] - S(4) - (headers[i] != null ? HeaderHeight : 0), bottom = tops[i] + heights[i] + S(4);
            if (top < targetScroll) ScrollTo(top);
            else if (bottom > targetScroll + Height) ScrollTo(bottom - Height);
        }

        Rectangle ThumbRect()
        {
            float h = Height;
            int th = Math.Max(S(32), (int)(h * h / contentHeight));
            int ty = MaxScroll <= 0 ? 0 : (int)((h - th) * (scroll / MaxScroll));
            int w = overScrollbar || scrollDrag ? S(6) : S(3);
            return new Rectangle(Width - S(2) - w, ty, w, th);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            SetHover(-1, 0);
            ScrollTo(targetScroll - e.Delta / 120f * S(96));
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        // ---------- selection ----------

        void RaiseSelection() { if (SelectionChanged != null) SelectionChanged(); }

        public void ClearSelection()
        {
            if (Selection.Count == 0) return;
            Selection.Clear();
            Invalidate();
            RaiseSelection();
        }

        public void SelectAll()
        {
            foreach (var it in Items) if (!Selection.Contains(it)) Selection.Add(it);
            Invalidate();
            RaiseSelection();
        }

        void Toggle(ClipItem it)
        {
            if (!Selection.Remove(it)) Selection.Add(it);
        }

        public void ToggleCursor()
        {
            if (CursorItem == null) return;
            Toggle(CursorItem);
            anchor = CursorIndex;
            Invalidate();
            RaiseSelection();
        }

        void SelectRange(int from, int to)
        {
            int step = to >= from ? 1 : -1;
            for (int k = from; ; k += step)
            {
                if (!Selection.Contains(Items[k])) Selection.Add(Items[k]);
                if (k == to) break;
            }
        }

        /// <summary>Arrow-key navigation; with extend=true behaves like Shift+arrows in Explorer.</summary>
        public void MoveCursor(int delta, bool extend)
        {
            if (Items.Count == 0) return;
            int old = CursorIndex;
            int n = old < 0 ? (delta > 0 ? 0 : Items.Count - 1) : Math.Max(0, Math.Min(Items.Count - 1, old + delta));
            if (extend)
            {
                if (anchor < 0) anchor = old < 0 ? n : old;
                var keep = Selection.Where(x => { int ix = Items.IndexOf(x); return ix < Math.Min(anchor, old < 0 ? anchor : old) || ix > Math.Max(anchor, old < 0 ? anchor : old); }).ToList();
                Selection.Clear();
                Selection.AddRange(keep);
                SelectRange(anchor, n);
                RaiseSelection();
            }
            else anchor = n;
            CursorIndex = n;
            EnsureVisible(n);
            Invalidate();
        }

        // ---------- mouse ----------

        void SetHover(int idx, int part)
        {
            if (idx == hover && part == hoverPart) return;
            bool itemChanged = idx != hover;
            hover = idx; hoverPart = part;
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            UpdateHoverTooltip(idx, part);
            Invalidate();
            if (itemChanged && HoverChanged != null)
                HoverChanged(idx >= 0 ? Items[idx] : null, idx >= 0 ? RectangleToScreen(ItemRect(idx)) : Rectangle.Empty);
        }

        void UpdateHoverTooltip(int idx, int part)
        {
            string tip = "";
            if (idx >= 0 && idx < Items.Count && part > 0)
            {
                ClipItem it = Items[idx];
                if (part == 1) tip = it.HasPaths ? (it.Files.Length > 1 ? "Copy paths (Ctrl+Shift+C)" : "Copy path (Ctrl+Shift+C)") : "Copy to clipboard (Ctrl+C)";
                else if (part == 2) tip = it.Pinned ? "Unpin (Ctrl+P)" : "Pin (Ctrl+P)";
                else if (part == 3) tip = "Delete (Del)";
            }
            if (tip != lastTip)
            {
                lastTip = tip;
                itemTips.SetToolTip(this, string.IsNullOrEmpty(tip) ? null : tip);
            }
        }

        void UpdateHover(Point p)
        {
            bool sb = ScrollbarVisible && p.X >= Width - S(12);
            if (sb != overScrollbar) { overScrollbar = sb; Invalidate(); }
            int idx = sb ? -1 : HitTest(p);
            int part = 0;
            if (idx >= 0)
            {
                Rectangle r = ItemRect(idx);
                if (ActionButton(r, 0).Contains(p)) part = 1;
                else if (ActionButton(r, 1).Contains(p)) part = 2;
                else if (ActionButton(r, 2).Contains(p)) part = 3;
            }
            SetHover(idx, part);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (scrollDrag)
            {
                float track = Height - ThumbRect().Height;
                float y = e.Y - scrollDragOffset;
                scroll = targetScroll = track <= 0 ? 0 : y / track * MaxScroll;
                ClampScroll();
                Invalidate();
                return;
            }
            if (zooming)
            {
                int idx = HitTest(e.Location);
                if (idx >= 0 && idx < Items.Count && idx != downIndex)
                {
                    downIndex = idx;
                    hover = idx;
                    Invalidate();
                    if (ZoomChanged != null) ZoomChanged(Items[idx], RectangleToScreen(ItemRect(idx)));
                }
                return;
            }
            if (e.Button == MouseButtons.Left && downIndex >= 0 && downIndex < Items.Count)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - downPt.X) > ds.Width || Math.Abs(e.Y - downPt.Y) > ds.Height)
                {
                    holdTimer.Stop();
                    int idx = downIndex;
                    downIndex = -1;
                    StartDrag(idx);
                    return;
                }
            }
            UpdateHover(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!scrollDrag) { overScrollbar = false; SetHover(-1, 0); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && ScrollbarVisible && e.X >= Width - S(12))
            {
                Rectangle th = ThumbRect();
                if (e.Y >= th.Top && e.Y <= th.Bottom) scrollDragOffset = e.Y - th.Top;
                else
                {
                    scrollDragOffset = th.Height / 2f;
                    float track = Height - th.Height;
                    scroll = targetScroll = track <= 0 ? 0 : (e.Y - scrollDragOffset) / track * MaxScroll;
                    ClampScroll();
                }
                scrollDrag = true;
                Invalidate();
                return;
            }
            downPt = e.Location;
            downIndex = HitTest(e.Location);
            zooming = false;
            holdTimer.Stop();
            if (e.Button == MouseButtons.Left && downIndex >= 0 && downIndex < Items.Count && ModifierKeys == Keys.None)
            {
                Rectangle r = ItemRect(downIndex);
                if (!ActionButton(r, 0).Contains(e.Location) && !ActionButton(r, 1).Contains(e.Location) && !ActionButton(r, 2).Contains(e.Location))
                    holdTimer.Start();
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
                downIndex = -1;
                if (ZoomChanged != null) ZoomChanged(null, Rectangle.Empty);
                return;
            }
            if (scrollDrag) { scrollDrag = false; Invalidate(); return; }
            int idx = HitTest(e.Location);
            int down = downIndex;
            downIndex = -1;
            if (idx < 0 || idx != down) return;

            ClipItem it = Items[idx];
            Rectangle r = ItemRect(idx);
            Keys mods = ModifierKeys;
            bool ctrl = (mods & Keys.Control) != 0, alt = (mods & Keys.Alt) != 0, shift = (mods & Keys.Shift) != 0;

            if (e.Button == MouseButtons.Left)
            {
                if (mods == Keys.None && ActionButton(r, 0).Contains(e.Location)) { if (CopyRequested != null) CopyRequested(it); return; }
                if (mods == Keys.None && ActionButton(r, 1).Contains(e.Location)) { if (PinToggled != null) PinToggled(it); return; }
                if (mods == Keys.None && ActionButton(r, 2).Contains(e.Location)) { if (DeleteRequested != null) DeleteRequested(it); return; }

                if (shift || (ctrl && alt))
                {
                    SelectRange(anchor >= 0 && anchor < Items.Count ? anchor : idx, idx);
                    CursorIndex = idx;
                    RaiseSelection();
                }
                else if (ctrl)
                {
                    Toggle(it);
                    anchor = CursorIndex = idx;
                    RaiseSelection();
                }
                else if (ClickAction == ClickAction.Copy)
                {
                    anchor = CursorIndex = idx;
                    if (ItemClicked != null) ItemClicked(it);
                }
                else if (ClickAction == ClickAction.Paste)
                {
                    // Ignore the second click of a double-click so it doesn't paste twice.
                    bool isDouble = idx == lastClickIndex && unchecked(Environment.TickCount - lastClickTick) < SystemInformation.DoubleClickTime;
                    lastClickIndex = idx; lastClickTick = Environment.TickCount;
                    anchor = CursorIndex = idx;
                    if (!isDouble) RequestPaste(Selection.Contains(it) ? new List<ClipItem>(Selection) : new List<ClipItem> { it }, false);
                }
                else
                {
                    Selection.Clear();
                    Selection.Add(it);
                    anchor = CursorIndex = idx;
                    RaiseSelection();
                }
                Invalidate();
            }
            else if (e.Button == MouseButtons.Middle)
            {
                RequestPaste(new List<ClipItem> { it }, true);
            }
            else if (e.Button == MouseButtons.Right)
            {
                CursorIndex = idx;
                if (!Selection.Contains(it) && Selection.Count > 0) { Selection.Clear(); RaiseSelection(); }
                Invalidate();
                if (ContextRequested != null) ContextRequested(it, PointToScreen(e.Location));
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (ClickAction != ClickAction.Select || e.Button != MouseButtons.Left) return;
            int idx = HitTest(e.Location);
            if (idx >= 0) RequestPaste(Selection.Count > 1 && Selection.Contains(Items[idx]) ? new List<ClipItem>(Selection) : new List<ClipItem> { Items[idx] }, false);
        }

        void RequestPaste(List<ClipItem> items, bool plain)
        {
            if (PasteRequested != null) PasteRequested(items, plain);
        }

        public Rectangle CursorScreenRect()
        {
            return CursorIndex >= 0 && CursorIndex < tops.Count ? RectangleToScreen(ItemRect(CursorIndex)) : RectangleToScreen(ClientRectangle);
        }

        void StartDrag(int idx)
        {
            if (DragDataProvider == null) return;
            ClipItem it = Items[idx];
            var items = Selection.Count > 1 && Selection.Contains(it) ? new List<ClipItem>(Selection) : new List<ClipItem> { it };
            SetHover(-1, 0);
            DataObject d = DragDataProvider(items);
            if (d != null) DoDragDrop(d, DragDropEffects.Copy);
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme t = Theme.Current;
            g.Clear(t.Bg);

            if (Items.Count == 0) { PaintEmpty(g, t); Toast.Paint(g, t, 0); return; }

            for (int i = 0; i < Items.Count; i++)
            {
                Rectangle r = ItemRect(i);
                if (r.Bottom < 0) continue;
                if (r.Top - HeaderHeight > Height) break;
                if (headers[i] != null)
                    TextRenderer.DrawText(g, headers[i], Fonts.UiTab, new Rectangle(r.X + S(10), r.Y - HeaderHeight, r.Width - S(20), HeaderHeight), t.SubText, Gfx.Line);
                PaintItem(g, t, i, r);
            }

            if (ScrollbarVisible)
            {
                Rectangle th = ThumbRect();
                Gfx.FillRound(g, overScrollbar || scrollDrag ? t.SubText : t.Track, th, th.Width / 2);
            }
            Toast.Paint(g, t, 0);
        }

        void PaintEmpty(Graphics g, Theme t)
        {
            int cy = Height / 2 - S(40);
            Gfx.Glyph(g, Glyphs.Paste, Fonts.IconLarge, t.SubText, new Rectangle(0, cy - S(30), Width, S(60)));
            TextRenderer.DrawText(g, EmptyTitle, Fonts.UiSemi, new Rectangle(S(20), cy + S(36), Width - S(40), S(24)), t.Text, Gfx.Center);
            TextRenderer.DrawText(g, EmptyHint, Fonts.Ui, new Rectangle(S(28), cy + S(62), Width - S(56), S(60)), t.SubText,
                Gfx.Wrap | TextFormatFlags.HorizontalCenter);
        }

        void PaintItem(Graphics g, Theme t, int i, Rectangle r)
        {
            ClipItem it = Items[i];
            int selIndex = Selection.IndexOf(it);
            bool sel = selIndex >= 0, hov = i == hover, cur = KeyboardActive && i == CursorIndex;
            Color fill = sel ? t.SurfaceSel : hov ? t.SurfaceHover : cur || t.ShowCardBorders ? t.Surface : t.Bg;

            if (fill != t.Bg) Gfx.FillRound(g, fill, r, t.CardRadius);
            if (cur) Gfx.DrawRound(g, Theme.Blend(fill, t.Accent, 0.45f), r, t.CardRadius, Math.Max(1f, Theme.Scale));
            else if (t.ShowCardBorders) Gfx.DrawRound(g, t.Border, r, t.CardRadius, 1f);

            if (t.ShowTypeStripe)
            {
                int sw = S(3), sh = Math.Max(S(16), r.Height - S(22));
                Gfx.FillRound(g, sel || it.Pinned ? t.Accent : t.TypeColor(it), new Rectangle(r.Left + S(3), r.Top + (r.Height - sh) / 2, sw, sh), sw / 2);
            }

            Rectangle vis = VisualRect(it, r);
            if (it == copied)
            {
                Gfx.FillRound(g, t.Accent, vis, t.SmallRadius);
                Gfx.Glyph(g, Glyphs.Check, Fonts.Icon, t.AccentText, vis);
            }
            else PaintVisual(g, t, it, vis, fill);

            int tx = vis.Right + S(12);
            int titleW = TitleWidth(r.Width, vis.Right - r.Left);
            int metaH = t.ShowMetadata ? MetaHeight : 0;
            int textH = TitleHeight(it);
            int blockH = textH + (t.ShowMetadata ? S(3) + metaH : 0);
            int top = r.Top + (r.Height - blockH) / 2;
            if (hov && !t.ShowMetadata) titleW = Math.Max(S(40), ActionButton(r, 0).Left - S(6) - tx);
            PaintTitle(g, t, it, new Rectangle(tx, top, titleW, textH));
            if (t.ShowMetadata) PaintMeta(g, t, it, new Rectangle(tx, top + textH + S(3), r.Right - S(12) - tx, metaH), fill, hov ? ActionButton(r, 0).Left - S(6) : 0);

            if (sel)
            {
                // Selection order badge — this is the order multi-paste uses.
                var b = new Rectangle(vis.Left - S(5), vis.Top - S(5), S(18), S(18));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(t.Accent)) g.FillEllipse(br, b);
                g.SmoothingMode = SmoothingMode.None;
                TextRenderer.DrawText(g, (selIndex + 1).ToString(), Fonts.UiSmall, b, t.AccentText, Gfx.Center);
            }

            if (hov && !overScrollbar)
            {
                if (hoverPart > 0) Gfx.FillRound(g, Theme.Blend(fill, t.Text, 0.10f), ActionButton(r, hoverPart - 1), t.SmallRadius);
                Gfx.Glyph(g, Glyphs.Copy, Fonts.IconSmall, hoverPart == 1 ? t.Text : t.SubText, ActionButton(r, 0));
                Gfx.Glyph(g, it.Pinned ? Glyphs.Unpin : Glyphs.Pin, Fonts.IconSmall, hoverPart == 2 ? t.Text : it.Pinned ? t.Accent : t.SubText, ActionButton(r, 1));
                Gfx.Glyph(g, Glyphs.Delete, Fonts.IconSmall, hoverPart == 3 ? t.Danger : t.SubText, ActionButton(r, 2));
            }
        }

        /// <summary>"Link · Chrome" on the left, time on the right. rightEdge is non-zero when the hover actions replace the time.</summary>
        void PaintMeta(Graphics g, Theme t, ClipItem it, Rectangle r, Color fill, int rightEdge)
        {
            Color sub = fill == t.SurfaceSel ? Theme.Blend(t.SubText, t.Text, 0.4f) : t.SubText;
            int right = rightEdge;
            if (rightEdge == 0)
            {
                string time = ShellInfo.TimeAgo(it.Time);
                int tw = TextRenderer.MeasureText(g, time, Fonts.UiSmall, Size.Empty, TextFormatFlags.NoPadding).Width;
                TextRenderer.DrawText(g, time, Fonts.UiSmall, new Rectangle(r.Right - tw, r.Y, tw + S(2), r.Height), sub, Gfx.Line);
                right = r.Right - tw - S(8);
                if (it.Pinned && (SectionOf == null || SectionOf(it) != PinnedSection))
                {
                    Gfx.Glyph(g, Glyphs.Pin, Fonts.IconSmall, t.Accent, new Rectangle(right - S(12), r.Y, S(14), r.Height));
                    right -= S(20);
                }
            }

            int x = r.X;
            bool labeled = !string.IsNullOrEmpty(it.Label);
            if (labeled || t.ShowBadges)
            {
                string badge = labeled ? it.Label : it.KindLabel;
                int bw = Math.Min(r.Width / 2, TextRenderer.MeasureText(g, badge, Fonts.UiSmall, Size.Empty, TextFormatFlags.NoPadding).Width + S(12));
                var br = new Rectangle(x, r.Y, bw, r.Height);
                Gfx.FillRound(g, Theme.Blend(fill, labeled ? t.Accent : t.Text, labeled ? 0.18f : 0.09f), br, Math.Min(t.SmallRadius, S(5)));
                TextRenderer.DrawText(g, badge, Fonts.UiSmall, br, labeled ? t.Accent : sub, Gfx.Center | TextFormatFlags.EndEllipsis);
                x += bw + S(7);
            }
            var parts = new List<string>();
            if (it.Kind == ClipKind.Image) { if (it.ImageW > 0) parts.Add(it.ImageW + " \u00D7 " + it.ImageH); }
            else if (!labeled && !t.ShowBadges) parts.Add(it.KindLabel);
            if (!string.IsNullOrEmpty(it.Meta)) parts.Add(it.Meta);
            if (!string.IsNullOrEmpty(it.Source)) parts.Add(it.Source);
            if (t.ShowBadges && it.Uses > 1) parts.Add("\u00D7" + it.Uses);
            TextRenderer.DrawText(g, string.Join("  \u00B7  ", parts.ToArray()), Fonts.UiSmall, new Rectangle(x, r.Y, Math.Max(0, right - x), r.Height), sub, Gfx.Line);
        }

        /// <summary>Height of the title block, matching what HeightOf reserved for it.</summary>
        int TitleHeight(ClipItem it)
        {
            if (IsCompact) return S(18);
            if (it.Kind == ClipKind.Image) return S(18);
            if (it.Kind == ClipKind.Files || it.TextKind == TextKind.Color) return S(36);
            bool mono = it.TextKind == TextKind.Code || it.TextKind == TextKind.Json;
            return (mono ? Fonts.MonoLine : Fonts.UiLine) * (NeedsTwoLines(it, mono) ? 2 : 1);
        }

        Rectangle VisualRect(ClipItem it, Rectangle r)
        {
            if (it.Kind == ClipKind.Image)
            {
                int h = r.Height - S(18);
                return new Rectangle(r.Left + S(10), r.Top + S(9), (int)(h * 1.4), h);
            }
            int s = TileSize;
            return new Rectangle(r.Left + S(10), r.Top + (r.Height - s) / 2, s, s);
        }

        void PaintVisual(Graphics g, Theme t, ClipItem it, Rectangle vis, Color fill)
        {
            int rad = t.SmallRadius;
            if (it.Kind == ClipKind.Text && it.TextKind == TextKind.Color)
            {
                if (it.Swatch.A < 255) Gfx.DrawChecker(g, vis, fill);
                Gfx.FillRound(g, it.Swatch, vis, rad);
                Gfx.DrawRound(g, Color.FromArgb(60, t.Text), vis, rad, 1f);
                return;
            }

            if (it.Kind != ClipKind.Text && !it.ThumbRequested && ThumbNeeded != null) ThumbNeeded(it);

            if (it.Kind != ClipKind.Text && it.Thumb != null)
            {
                bool isPhoto = it.Kind == ClipKind.Image || it.Group == FileGroup.Video || it.Group == FileGroup.Image;
                if (isPhoto)
                {
                    Gfx.FillRound(g, Theme.Blend(fill, t.Bg, 0.6f), vis, rad);
                    Gfx.DrawImage(g, it.Thumb, vis, rad, true, null);
                }
                else Gfx.DrawImage(g, it.Thumb, Rectangle.Inflate(vis, -S(2), -S(2)), 0, false, null);

                if (it.Kind == ClipKind.Files && it.Group == FileGroup.Video)
                {
                    int ps = S(22);
                    var pr = new Rectangle(vis.X + (vis.Width - ps) / 2, vis.Y + (vis.Height - ps) / 2, ps, ps);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillEllipse(b, pr);
                    g.SmoothingMode = SmoothingMode.None;
                    Gfx.Glyph(g, Glyphs.Play, Fonts.IconSmall, Color.White, new Rectangle(pr.X + S(1), pr.Y, pr.Width, pr.Height));
                }
            }
            else
            {
                Gfx.FillRound(g, Theme.Blend(fill, t.Text, 0.07f), vis, rad);
                Gfx.Glyph(g, Glyphs.For(it), Fonts.Icon, t.SubText, vis);
            }

            if (it.Kind == ClipKind.Files && it.Files.Length > 1)
            {
                string n = it.Files.Length > 99 ? "99+" : it.Files.Length.ToString();
                Size sz = TextRenderer.MeasureText(n, Fonts.UiSmall);
                var b = new Rectangle(vis.Right - sz.Width - S(8), vis.Bottom - S(16), sz.Width + S(8), S(16));
                Gfx.FillRound(g, t.Accent, b, S(8));
                TextRenderer.DrawText(g, n, Fonts.UiSmall, b, t.AccentText, Gfx.Center);
            }
        }

        void PaintTitle(Graphics g, Theme t, ClipItem it, Rectangle r)
        {
            if (it.Kind == ClipKind.Files)
            {
                int lh = S(18);
                TextRenderer.DrawText(g, it.Preview, Fonts.UiSemi, new Rectangle(r.X, r.Y, r.Width, lh), t.Text, Gfx.Line | TextFormatFlags.PathEllipsis);
                if (!IsCompact)
                    TextRenderer.DrawText(g, it.FileSubtitle, Fonts.UiSmall, new Rectangle(r.X, r.Y + lh + S(2), r.Width, S(16)), t.SubText, Gfx.Line | TextFormatFlags.PathEllipsis);
                return;
            }
            if (it.Kind == ClipKind.Image)
            {
                string title = !string.IsNullOrEmpty(it.Label) ? it.Label : "Image";
                TextRenderer.DrawText(g, title, Fonts.UiSemi, new Rectangle(r.X, r.Y, r.Width, S(18)), t.Text, Gfx.Line);
                return;
            }
            switch (it.TextKind)
            {
                case TextKind.Code:
                case TextKind.Json:
                    string[] lines = it.Preview.Split('\n');
                    int lh = IsCompact ? r.Height : Fonts.MonoLine;
                    for (int n = 0; n < lines.Length && (n + 1) * lh <= r.Height; n++)
                        TextRenderer.DrawText(g, lines[n], Fonts.Mono, new Rectangle(r.X, r.Y + n * lh, r.Width, lh), t.Text, Gfx.Line);
                    break;
                case TextKind.Color:
                    TextRenderer.DrawText(g, it.Text.Trim(), Fonts.UiSemi, new Rectangle(r.X, r.Y, r.Width, S(18)), t.Text, Gfx.Line);
                    if (!IsCompact)
                        TextRenderer.DrawText(g, TextTools.ColorAs(it.Swatch, "RGB"), Fonts.UiSmall, new Rectangle(r.X, r.Y + S(20), r.Width, S(16)), t.SubText, Gfx.Line);
                    break;
                default:
                    TextRenderer.DrawText(g, it.Preview, Fonts.Ui, r, t.Text, IsCompact ? Gfx.Line : Gfx.Wrap);
                    break;
            }
        }
    }
}
