using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>
    /// Owner-drawn, virtualized history list that flows into columns when it is wide. Never takes keyboard focus on its own, so clicking
    /// an item leaves the app you are typing in focused and the paste lands there.
    /// </summary>
    internal class ClipList : FlatControl, IAnimated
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
        public event Action<ClipItem> CopyRequested, OpenRequested, PinToggled, DeleteRequested, ThumbNeeded;
        public event Action<ClipItem, Rectangle> HoverChanged;          // item (or null), screen rect
        public event Action<ClipItem, Rectangle> ZoomChanged;           // hold-to-zoom item (or null), screen rect
        public event Action SelectionChanged;
        public event Action<float, int> Scrolled;                     // 0 at the top to 1 at the end, and how many screens of cards there are
        public Func<List<ClipItem>, DataObject> DragDataProvider;
        public event Action<List<ClipItem>> DragStarted;
        public event Action DragEnded;

        /// <summary>Section title for an item; a header is drawn wherever it changes.</summary>
        public Func<ClipItem, string> SectionOf;
        public const string PinnedSection = "Pinned", TodaySection = "Today";

        readonly List<int> tops = new List<int>(), heights = new List<int>(), columnOf = new List<int>();
        int columns = 1, cardWidth;
        readonly List<string> headers = new List<string>();
        readonly Dictionary<string, bool> wraps = new Dictionary<string, bool>(); // preview text -> needs two lines
        int wrapWidth;
        Font wrapFont;
        int contentHeight;
        float scroll, targetScroll;
        readonly Timer copiedTimer = new Timer { Interval = 1200 };
        readonly Timer holdTimer = new Timer { Interval = 240 };
        readonly ToolTip itemTips = new ToolTip { ShowAlways = true, InitialDelay = 350 };
        string lastTip = "";
        public readonly Toast Toast;
        ClipItem copied;
        bool zooming;
        enum Part { Body, Quick, Pin, Delete, More, Paste }

        /// <summary>Per-item motion, kept only for items that are on screen.</summary>
        class CardMotion
        {
            public readonly Spring Heat = new Spring(0, 260f, 24f);     // 0 resting card, 1 lit up
            public readonly Spring Shift = new Spring(0, 190f, 19f);    // offset from its slot while the list reorders
            public readonly Spring Slide = new Spring(0, 190f, 19f);    // the same, sideways
            public readonly Spring Squash = new Spring(0, 420f, 14f);
        }

        /// <summary>A resting card drawn once. Scrolling and reordering only move these pictures about.</summary>
        class CardImage
        {
            public Bitmap Bitmap;
            public string Key;
            public int Frame;
        }

        readonly Dictionary<ClipItem, CardImage> images = new Dictionary<ClipItem, CardImage>();
        int paintFrame;

        readonly Dictionary<ClipItem, CardMotion> motions = new Dictionary<ClipItem, CardMotion>();
        readonly Confetti confetti = new Confetti();
        readonly Spring lean = new Spring(0, 170f, 12f);                // cards tilt with scroll speed
        readonly PuffySurface emptyShape = new PuffySurface();
        bool enterPending;
        int hover = -1;
        Part hoverPart;
        int anchor = -1, downIndex = -1, lastClickIndex = -1, lastClickTick;
        Point downPt;
        bool scrollDrag, overScrollbar;
        float scrollDragOffset;

        bool IsCompact { get { return Density == CardDensity.Compact; } }

        public ClipList()
        {
            Toast = new Toast(this);
            Motion.Add(this);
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
            CardMotion m;
            if (motions.TryGetValue(it, out m)) m.Squash.Velocity = 9f;
            int at = Items.IndexOf(it);
            if (at >= 0)
            {
                Rectangle tile = VisualRect(it, ItemRect(at));
                confetti.Throw(tile.X + tile.Width / 2f, tile.Y + tile.Height / 2f, 18);
            }
            copiedTimer.Stop();
            copiedTimer.Start();
            Invalidate();
        }

        // ---------- data ----------

        public void SetItems(List<ClipItem> items)
        {
            Dictionary<ClipItem, PointF> before = Positions();
            ClipItem cur = CursorItem;
            Items = items;
            int selected = Selection.Count;
            Selection.RemoveAll(x => !items.Contains(x));
            CursorIndex = cur != null ? items.IndexOf(cur) : -1;
            if (CursorIndex < 0 && KeyboardActive && items.Count > 0) CursorIndex = 0;
            if (anchor >= items.Count) anchor = -1;
            hover = -1;
            Relayout();
            Glide(before);
            if (selected != Selection.Count) RaiseSelection();
        }

        /// <summary>Where every card on or near the screen is drawn right now.</summary>
        Dictionary<ClipItem, PointF> Positions()
        {
            var at = new Dictionary<ClipItem, PointF>();
            for (int i = 0; i < Items.Count && i < tops.Count; i++)
            {
                Rectangle r = ItemRect(i);
                if (r.Top > Height * 1.5f) break;
                PointF shift = ShiftOf(Items[i]);
                at[Items[i]] = new PointF(r.X + shift.X, r.Y + shift.Y);
            }
            return at;
        }

        PointF ShiftOf(ClipItem it)
        {
            CardMotion m;
            return motions.TryGetValue(it, out m) ? new PointF(m.Slide.Value, m.Shift.Value) : PointF.Empty;
        }

        CardMotion MotionOf(ClipItem it)
        {
            CardMotion m;
            if (!motions.TryGetValue(it, out m)) motions[it] = m = new CardMotion();
            return m;
        }

        /// <summary>Starts every visible card where it was before the change and lets it spring into its new slot.</summary>
        void Glide(Dictionary<ClipItem, PointF> before)
        {
            if (!Motion.Running || !Motion.Enabled) return;
            for (int i = 0; i < Items.Count; i++)
            {
                float top = tops[i] - scroll;
                PointF old;
                if (top > Height) break;
                if (top + heights[i] < 0) continue;
                CardMotion m = MotionOf(Items[i]);
                if (enterPending) m.Shift.Value = Height * 0.45f + i / columns * S(34) + columnOf[i] * S(60);
                else if (before.TryGetValue(Items[i], out old))
                {
                    m.Shift.Value = Math.Max(-Height, Math.Min(Height, old.Y - top));
                    m.Slide.Value = old.X - ItemRect(i).X;
                }
                else m.Shift.Value = i == 0 ? -heights[i] - S(20) : S(46);
                m.Shift.Target = m.Slide.Target = 0;
            }
            enterPending = false;
            Motion.Wake();
        }

        /// <summary>Cards spring up from below, one after another.</summary>
        public void PlayEntrance()
        {
            enterPending = true;
            Glide(new Dictionary<ClipItem, PointF>());
            Invalidate();
        }

        public ClipItem CursorItem { get { return CursorIndex >= 0 && CursorIndex < Items.Count ? Items[CursorIndex] : null; } }

        public void Relayout()
        {
            tops.Clear(); heights.Clear(); headers.Clear(); columnOf.Clear();
            int gap = IsCompact ? S(5) : S(7), room = Width - S(29);
            columns = Math.Max(1, (room + ColumnGap) / (S(MinCardWidth) + ColumnGap));
            cardWidth = (room - ColumnGap * (columns - 1)) / columns;
            int y = S(8), rowHeight = 0, column = 0;
            string section = null;
            foreach (var it in Items)
            {
                string title = SectionOf != null ? SectionOf(it) : null;
                // The newest items need no heading; the big title already covers them.
                bool starts = title != null && title != section && !(section == null && title == TodaySection);
                section = title;
                headers.Add(starts ? title : null);
                if (tops.Count > 0 && (starts || column == columns))
                {
                    CloseRow(column, rowHeight);
                    y += rowHeight + gap;
                    rowHeight = column = 0;
                }
                if (starts) y += HeaderHeight + (tops.Count > 0 ? S(6) : 0);
                int h = HeightOf(it);
                rowHeight = Math.Max(rowHeight, h);
                tops.Add(y); heights.Add(h); columnOf.Add(column++);
            }
            CloseRow(column, rowHeight);
            contentHeight = y + rowHeight + gap + S(26);
            ClampScroll();
            RaiseScrolled();
            Invalidate();
        }

        /// <summary>Stretches the last cards to the height of the tallest one beside them.</summary>
        void CloseRow(int count, int height)
        {
            for (int i = heights.Count - count; i < heights.Count; i++) heights[i] = height;
        }

        const int MinCardWidth = 360;
        static int ColumnGap { get { return S(9); } }
        static int HeaderHeight { get { return S(26); } }
        static int MetaHeight { get { return S(16); } }

        /// <summary>Images and single photo or video files get a picture beside the text.</summary>
        static bool HasPicture(ClipItem it)
        {
            return !it.Secret && (it.Kind == ClipKind.Image || (it.Kind == ClipKind.Files && it.Files.Length == 1 && it.HasThumb
                && (it.Group == FileGroup.Image || it.Group == FileGroup.Video)));
        }

        int HeightOf(ClipItem it)
        {
            bool hasMeta = Theme.Current == null || Theme.Current.ShowMetadata;
            if (HasPicture(it)) return IsCompact ? S(52) : Density == CardDensity.Expanded ? S(104) : S(74);
            if (IsCompact) return hasMeta ? S(46) : S(38);
            int pad = Density == CardDensity.Expanded ? S(13) : S(9);
            return Math.Max(S(54), pad * 2 + TitleHeight(it) + (hasMeta ? S(3) + MetaHeight : 0));
        }

        static bool IsMono(ClipItem it) { return it.TextKind == TextKind.Code || it.TextKind == TextKind.Json; }

        bool NeedsTwoLines(ClipItem it)
        {
            string s = it.Preview;
            if (IsMono(it)) return s.IndexOf('\n') >= 0;
            if (s.Length < 20) return false;
            int width = TitleWidth(ItemWidth, TextLeft(it, 0));
            if (width != wrapWidth || wrapFont != Fonts.Card) { wraps.Clear(); wrapWidth = width; wrapFont = Fonts.Card; }
            bool two;
            if (!wraps.TryGetValue(s, out two))
            {
                two = TextRenderer.MeasureText(s, Fonts.Card, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width > width;
                wraps[s] = two;
            }
            return two;
        }

        int ItemWidth { get { return cardWidth; } }
        int TileSize { get { return IsCompact ? S(28) : S(38); } }

        /// <summary>Where the text starts: after the tile, the divider and, for pictures, the thumbnail.</summary>
        int TextLeft(ClipItem it, int cardLeft)
        {
            int x = cardLeft + S(9) + TileSize + S(19);
            if (!HasPicture(it)) return x;
            int picture = PictureWidth(HeightOf(it)) + S(10);
            return ItemWidth >= S(400) ? x + picture : cardLeft + S(9) + picture;
        }

        static int PictureWidth(int cardHeight) { return (int)((cardHeight - S(16)) * 1.55f); }

        /// <summary>Titles stop short of the action icons, so nothing reflows when a card lights up.</summary>
        int TitleWidth(int itemWidth, int textLeft)
        {
            return Math.Max(S(40), itemWidth - textLeft - S(IsCompact ? 108 : 84));
        }

        Rectangle ItemRect(int i)
        {
            return new Rectangle(S(11) + columnOf[i] * (cardWidth + ColumnGap), tops[i] - (int)Math.Round(scroll), ItemWidth, heights[i]);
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

        /// <summary>
        /// Two rows of actions on the right edge: delete, pin and more on top; paste and the quick action below.
        /// Compact cards fit everything but paste into one row.
        /// </summary>
        Rectangle PartRect(Rectangle r, Part part)
        {
            int slot = S(24), right = r.Right - S(8);
            if (IsCompact)
            {
                int fromRight = part == Part.More ? 0 : part == Part.Quick ? 1 : part == Part.Pin ? 2 : 3;
                if (part == Part.Paste) return Rectangle.Empty;
                return new Rectangle(right - slot * (fromRight + 1), r.Top + (r.Height - slot) / 2, slot, slot);
            }
            int upper = r.Top + S(4), lower = r.Bottom - S(5) - slot;
            switch (part)
            {
                case Part.More: return new Rectangle(right - slot, upper, slot, slot);
                case Part.Pin: return new Rectangle(right - slot * 2, upper, slot, slot);
                case Part.Delete: return new Rectangle(right - slot * 3, upper, slot, slot);
                case Part.Quick: return new Rectangle(right - slot, lower, slot, slot);
                default: return new Rectangle(right - slot - S(68), lower - S(1), S(64), slot + S(1));
            }
        }

        static readonly Part[] actionParts = { Part.Paste, Part.Quick, Part.Pin, Part.Delete, Part.More };

        Part HitPart(Rectangle r, Point p)
        {
            foreach (Part part in actionParts) if (PartRect(r, part).Contains(p)) return part;
            return Part.Body;
        }

        /// <summary>Links and pictures open; everything else copies.</summary>
        static bool QuickOpens(ClipItem it)
        {
            return !it.Secret && (it.Kind == ClipKind.Image || (it.Kind == ClipKind.Text && it.TextKind == TextKind.Link) || HasPicture(it));
        }

        // ---------- scrolling ----------

        bool ScrollbarVisible { get { return contentHeight > Height; } }
        float MaxScroll { get { return Math.Max(0, contentHeight - Height); } }

        void ClampScroll()
        {
            targetScroll = Math.Max(0, Math.Min(MaxScroll, targetScroll));
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
        }

        public bool Step(float dt)
        {
            bool moving = confetti.Step(dt);   // anything that needs the whole list redrawn
            float d = targetScroll - scroll;
            if (d != 0)
            {
                float before = scroll;
                if (Math.Abs(d) < 0.6f || !Motion.Enabled) scroll = targetScroll;
                else scroll += d * (1f - (float)Math.Exp(-dt * 20f));
                lean.Target = Math.Max(-1f, Math.Min(1f, (scroll - before) / S(26)));
                RaiseScrolled();
                moving = true;
            }
            else lean.Target = 0;
            bool leaning = lean.Step(dt);

            int lit = LitIndex;
            List<ClipItem> settled = null;
            bool cardsMoving = false;
            foreach (var pair in motions)
            {
                CardMotion m = pair.Value;
                m.Heat.Target = lit >= 0 && lit < Items.Count && Items[lit] == pair.Key ? 1f : 0f;
                bool travels = m.Shift.Step(dt) | m.Slide.Step(dt), busy = m.Heat.Step(dt) | m.Squash.Step(dt) | travels;
                moving |= travels;
                cardsMoving |= busy;
                if (busy && !moving) InvalidateCard(Items.IndexOf(pair.Key));
                if (!busy && m.Heat.Value == 0) (settled ?? (settled = new List<ClipItem>())).Add(pair.Key);
            }
            if (settled != null) foreach (ClipItem it in settled) motions.Remove(it);
            if (leaning && !moving) InvalidateCard(LitIndex);
            if (moving || (Items.Count == 0 && Motion.AmbientFrame)) Invalidate();
            return moving || cardsMoving || leaning;
        }

        /// <summary>Redraws one card and its glow. A full window of cards is too much to repaint for every hover.</summary>
        void InvalidateCard(int i)
        {
            if (i < 0 || i >= tops.Count) return;
            Rectangle r = ItemRect(i);
            r.Inflate(S(12), S(12));
            Invalidate(r);
        }

        public void ReleaseGraphics()
        {
            motions.Clear();
            confetti.Clear();
            emptyShape.Release();
            lean.Snap(0);
            hover = -1;
            scroll = targetScroll;
            DropImages(int.MaxValue);
        }

        /// <summary>Frees the pictures of cards last drawn before the given frame.</summary>
        void DropImages(int before)
        {
            foreach (var pair in images.Where(p => p.Value.Frame < before).ToList())
            {
                pair.Value.Bitmap.Dispose();
                images.Remove(pair.Key);
            }
        }

        /// <summary>The card under the pointer, the lit one and any that is moving in itself are drawn live.</summary>
        void DrawCard(Graphics g, Theme t, int i, Rectangle r, bool lit)
        {
            ClipItem it = Items[i];
            CardMotion m;
            if (lit || i == hover || (motions.TryGetValue(it, out m) && (m.Heat.Value > 0.005f || m.Squash.Value != 0 || m.Squash.Target != 0)))
            {
                PaintItem(g, t, i, r, lit);
                return;
            }

            int pad = S(3);
            string key = string.Concat(r.Width, "|", r.Height, "|", Selection.IndexOf(it), "|", it.Uses, "|", it.Pinned, it == copied, "|",
                ShellInfo.TimeAgo(it.Time), "|", it.Label, "|", it.Source, "|", it.Meta, "|", it.Preview, "|",
                RuntimeHelpers.GetHashCode(it.Thumb), "|", RuntimeHelpers.GetHashCode(t), "|", RuntimeHelpers.GetHashCode(Fonts.Card), "|", Density);
            CardImage image;
            if (!images.TryGetValue(it, out image)) images[it] = image = new CardImage();
            image.Frame = paintFrame;
            if (image.Key != key)
            {
                if (image.Bitmap != null) image.Bitmap.Dispose();
                image.Bitmap = new Bitmap(r.Width + pad * 2, r.Height + pad * 2, PixelFormat.Format32bppRgb);
                using (Graphics card = Graphics.FromImage(image.Bitmap))
                {
                    card.Clear(t.Bg);
                    PaintItem(card, t, i, new Rectangle(pad, pad, r.Width, r.Height), false);
                }
                // Asking for the thumbnail happens while painting, so the key is still right.
                image.Key = key;
            }
            // A straight copy: the picture is opaque and drawn at its own size, so there is nothing to blend or resample.
            CompositingMode compositing = g.CompositingMode;
            InterpolationMode interpolation = g.InterpolationMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(image.Bitmap, r.X - pad, r.Y - pad, image.Bitmap.Width, image.Bitmap.Height);
            g.CompositingMode = compositing;
            g.InterpolationMode = interpolation;
        }

        /// <summary>The card that is lit up: under the pointer, else the keyboard cursor, else the newest.</summary>
        int LitIndex
        {
            get { return hover >= 0 ? hover : KeyboardActive && CursorIndex >= 0 ? CursorIndex : Selection.Count > 0 ? -1 : 0; }
        }

        void RaiseScrolled()
        {
            if (Scrolled != null) Scrolled(MaxScroll <= 0 ? 0 : scroll / MaxScroll, MaxScroll <= 0 || Height <= 0 ? 1 : (int)Math.Ceiling(contentHeight / (float)Height));
        }

        public void ScrollToFraction(float fraction) { ScrollTo(MaxScroll * fraction); }

        void ScrollTo(float y)
        {
            targetScroll = y;
            ClampScroll();
            Motion.Wake();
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
            int w = overScrollbar || scrollDrag ? S(7) : S(4);
            return new Rectangle(Width - S(6) - w, ty, w, th);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            SetHover(-1, Part.Body);
            ScrollTo(targetScroll - e.Delta / 120f * S(96));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Dictionary<ClipItem, PointF> before = Positions();
            int had = columns;
            Relayout();
            if (columns != had) Glide(before);
        }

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

        public int Columns { get { return columns; } }

        /// <summary>Up or down by whole rows, keeping to the same column where the row is long enough.</summary>
        public void MoveRows(int rows, bool extend)
        {
            int at = CursorIndex, dir = Math.Sign(rows);
            if (columns == 1 || at < 0 || at >= tops.Count) { MoveCursor(rows, extend); return; }
            int column = columnOf[at];
            for (int n = Math.Abs(rows); n > 0; n--)
            {
                int next = at;
                while (next >= 0 && next < tops.Count && tops[next] == tops[at]) next += dir;
                if (next < 0 || next >= tops.Count) break;
                int row = tops[next];
                while (next > 0 && tops[next - 1] == row) next--;
                while (next + 1 < tops.Count && tops[next + 1] == row && columnOf[next] < column) next++;
                at = next;
            }
            if (at != CursorIndex) MoveCursor(at - CursorIndex, extend);
        }

        // ---------- mouse ----------

        void SetHover(int idx, Part part)
        {
            if (idx == hover && part == hoverPart) return;
            bool itemChanged = idx != hover;
            InvalidateCard(hover);
            InvalidateCard(LitIndex);
            hover = idx; hoverPart = part;
            InvalidateCard(hover);
            InvalidateCard(LitIndex);
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            UpdateHoverTooltip(idx, part);
            if (idx >= 0 && Motion.Running) MotionOf(Items[idx]);
            Motion.Wake();
            if (itemChanged && HoverChanged != null)
                HoverChanged(idx >= 0 ? Items[idx] : null, idx >= 0 ? RectangleToScreen(ItemRect(idx)) : Rectangle.Empty);
        }

        void UpdateHoverTooltip(int idx, Part part)
        {
            string tip = "";
            if (idx >= 0 && idx < Items.Count && part != Part.Body)
            {
                ClipItem it = Items[idx];
                if (part == Part.Quick) tip = QuickOpens(it) ? "Open" : it.HasPaths ? (it.Files.Length > 1 ? "Copy paths (Ctrl+Shift+C)" : "Copy path (Ctrl+Shift+C)") : "Copy to clipboard (Ctrl+C)";
                else if (part == Part.Pin) tip = it.Pinned ? "Unpin (Ctrl+P)" : "Pin (Ctrl+P)";
                else if (part == Part.Delete) tip = "Delete (Del)";
                else if (part == Part.More) tip = "More actions";
                else if (part == Part.Paste) tip = "Paste into the app you were using";
            }
            if (tip != lastTip)
            {
                lastTip = tip;
                itemTips.SetToolTip(this, string.IsNullOrEmpty(tip) ? null : tip);
            }
        }

        void UpdateHover(Point p)
        {
            bool sb = ScrollbarVisible && p.X >= Width - S(16);
            if (sb != overScrollbar) { overScrollbar = sb; Invalidate(); }
            int idx = sb ? -1 : HitTest(p);
            Part part = idx >= 0 ? HitPart(ItemRect(idx), p) : Part.Body;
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
                RaiseScrolled();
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
            if (!scrollDrag) { overScrollbar = false; SetHover(-1, Part.Body); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && ScrollbarVisible && e.X >= Width - S(16))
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
                if (Motion.Running) MotionOf(Items[downIndex]).Squash.Target = 1;
                Motion.Wake();
                if (HitPart(ItemRect(downIndex), e.Location) == Part.Body)
                    holdTimer.Start();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            holdTimer.Stop();
            foreach (CardMotion m in motions.Values) m.Squash.Target = 0;
            Motion.Wake();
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
                Part part = mods == Keys.None ? HitPart(r, e.Location) : Part.Body;
                switch (part)
                {
                    case Part.Quick:
                        Action<ClipItem> quick = QuickOpens(it) ? OpenRequested : CopyRequested;
                        if (quick != null) quick(it);
                        return;
                    case Part.Pin: if (PinToggled != null) PinToggled(it); return;
                    case Part.Delete: if (DeleteRequested != null) DeleteRequested(it); return;
                    case Part.More: if (ContextRequested != null) ContextRequested(it, PointToScreen(e.Location)); return;
                    case Part.Paste: RequestPaste(new List<ClipItem> { it }, false); return;
                }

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
            foreach (CardMotion m in motions.Values) m.Squash.Target = 0;
            SetHover(-1, Part.Body);
            DataObject d = DragDataProvider(items);
            if (d == null) return;
            if (DragStarted != null) DragStarted(items);
            DoDragDrop(d, DragDropEffects.Copy);
            if (DragEnded != null) DragEnded();
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme t = Theme.Current;
            g.Clear(t.Bg);

            if (Items.Count == 0) PaintEmpty(g, t);
            paintFrame++;
            int lit = LitIndex;
            for (int pass = 0; pass < 2; pass++)   // the lit card goes last so its glow lies over its neighbors
                for (int i = 0; i < Items.Count; i++)
                {
                    Rectangle r = ItemRect(i);
                    PointF shift = ShiftOf(Items[i]);
                    r.Offset((int)Math.Round(shift.X), (int)Math.Round(shift.Y));
                    if (r.Top - HeaderHeight > Height)
                    {
                        if (tops[i] - scroll > Height) break;
                        continue;
                    }
                    if (r.Bottom < 0) continue;
                    if (pass == 0 && headers[i] != null)
                        TextRenderer.DrawText(g, headers[i], Fonts.UiTab, new Rectangle(S(21), r.Y - HeaderHeight, Width - S(50), HeaderHeight), t.SubText, Gfx.Line);
                    if (!e.ClipRectangle.IntersectsWith(Rectangle.Inflate(r, S(12), S(12)))) continue;
                    if ((i == lit) == (pass == 1)) DrawCard(g, t, i, r, i == lit);
                }

            if (ScrollbarVisible)
            {
                // Cards melt into the footer instead of being cut off.
                int fade = S(34);
                var fr = new Rectangle(0, Height - fade, Width, fade);
                using (var b = new LinearGradientBrush(new Rectangle(fr.X, fr.Y - 1, fr.Width, fr.Height + 2), Color.FromArgb(0, t.Bg), t.Bg, 90f)) g.FillRectangle(b, fr);

                Rectangle th = ThumbRect();
                Gfx.FillRound(g, Theme.Blend(t.Bg, t.Track, 0.5f), new Rectangle(th.X, 0, th.Width, Height), th.Width / 2);
                Gfx.FillRound(g, overScrollbar || scrollDrag ? Theme.Blend(t.Bright, Color.White, 0.3f) : t.Bright, th, th.Width / 2);
            }
            confetti.Paint(g, t);
            Toast.Paint(g, t, 0);
            // Keep a screenful or two either side of what is showing, so scrolling back stays cheap.
            if (images.Count > 90) DropImages(paintFrame);
        }

        void PaintEmpty(Graphics g, Theme t)
        {
            float cy = Height / 2f - S(44);
            int side = S(120);
            emptyShape.RenderShape(PuffyShape.Star, side, side, new PuffyPose
            {
                Radius = S(44), StretchX = 1, StretchY = 1, Spin = 0.2f * (float)Math.Sin(Motion.Time * 1.2f),
                TiltX = 0.25f * (float)Math.Sin(Motion.Time * 1.6f), TiltY = 0.4f * (float)Math.Cos(Motion.Time * 1.3f),
                Puff = 0.7f, Gloss = 0.40f, Glow = 0.5f, Tint = Theme.Blend(t.Deep, t.Bright, 0.4f), GlowTint = t.Bright
            });
            emptyShape.DrawCentered(g, Width / 2f, cy + Motion.Energy * S(5) * (float)Math.Sin(Motion.Time * 2f));
            int y = (int)cy + S(56);
            Gfx.FreeText(g, EmptyTitle, Fonts.Sticker, t.Text, Width / 2f, y + S(10));
            TextRenderer.DrawText(g, EmptyHint, Fonts.Ui, new Rectangle(S(28), y + S(28), Width - S(56), S(60)), t.SubText, Gfx.Wrap | TextFormatFlags.HorizontalCenter);
        }

        /// <summary>Each card leans a little differently, always the same way for the same item.</summary>
        float[] Nudge(ClipItem it, float heat)
        {
            int seed = it.Id.GetHashCode();
            float unit = Theme.Scale * 1.3f * (1 - heat), tilt = lean.Value * S(5) * heat;
            var n = new float[4];
            for (int i = 0; i < 4; i++) n[i] = (((seed >> (i * 5)) & 15) / 7.5f - 1f) * unit + (i == 1 || i == 2 ? tilt : -tilt) * 0.5f;
            return n;
        }

        void PaintItem(Graphics g, Theme t, int i, Rectangle r, bool lit)
        {
            ClipItem it = Items[i];
            CardMotion m;
            motions.TryGetValue(it, out m);
            float heat = m != null ? Math.Max(0f, Math.Min(1f, m.Heat.Value)) : 0f;
            if (lit && m == null)
            {
                heat = 1f;
                if (Motion.Running) MotionOf(it).Heat.Snap(1f);
            }
            int selIndex = Selection.IndexOf(it);
            bool sel = selIndex >= 0, hov = i == hover;

            Color top = Theme.Blend(sel ? t.SurfaceSel : Theme.Blend(t.Surface, t.Text, 0.04f), Theme.Blend(t.Bright, Color.White, 0.20f), heat);
            Color bottom = Theme.Blend(sel ? Theme.Blend(t.SurfaceSel, t.Bright, 0.12f) : Theme.Blend(t.Surface, t.Bg, 0.45f), Theme.Blend(t.Bright, t.Deep, 0.10f), heat);
            Color edge = Theme.Blend(sel || t.ShowCardBorders ? t.Bright : t.Border, Theme.Blend(t.Bright, Color.White, 0.55f), heat);
            Color mid = Theme.Blend(top, bottom, 0.5f);

            float squash = m != null ? m.Squash.Value : 0;
            var body = new RectangleF(r.X - heat * S(2), r.Y - heat * S(1), r.Width + heat * S(4), r.Height + heat * S(2));
            body.Inflate(-squash * S(4), -squash * S(2));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Gfx.Wonky(body, t.CardRadius, Nudge(it, heat)))
            {
                if (heat > 0.02f) Gfx.Halo(g, path, t.Bright, S(6), 0.8f * heat);
                using (var b = new LinearGradientBrush(new RectangleF(body.X, body.Y - S(4), body.Width, body.Height + S(8)), top, bottom, 90f)) g.FillPath(b, path);
                using (var pen = new Pen(edge, (sel ? 1.8f : 1.2f) * Theme.Scale)) g.DrawPath(pen, path);
            }

            Color ink = Theme.Blend(t.Text, t.Ink, heat), sub = Theme.Blend(sel ? Theme.Blend(t.SubText, t.Text, 0.5f) : t.SubText, Theme.Blend(t.Ink, t.Bright, 0.12f), heat);
            Rectangle vis = VisualRect(it, r);
            if (it == copied)
            {
                Gfx.FillRound(g, t.Cream, vis, S(10));
                Gfx.Glyph(g, Glyphs.Check, Fonts.ShapeIcon, t.Ink, vis);
            }
            else PaintVisual(g, t, it, vis, heat);

            int tx = TextLeft(it, r.Left);
            if (!HasPicture(it) || ItemWidth >= S(400))
            {
                float dx = r.Left + S(9) + TileSize + S(9);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(t.ShowTypeStripe ? Theme.Blend(t.TypeColor(it), t.Ink, heat) : Theme.Blend(mid, ink, 0.75f), (t.ShowTypeStripe ? 3f : 1.4f) * Theme.Scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, dx, r.Top + S(IsCompact ? 9 : 11), dx, r.Bottom - S(IsCompact ? 9 : 11));
            }
            g.SmoothingMode = SmoothingMode.None;

            int titleW = TitleWidth(r.Width, tx - r.Left), textH = TitleHeight(it);
            int blockH = textH + (t.ShowMetadata ? S(3) + MetaHeight : 0);
            int y = r.Top + (r.Height - blockH) / 2;
            PaintTitle(g, t, it, new Rectangle(tx, y, titleW, textH), ink, mid, heat);
            bool showsPaste = !IsCompact && heat > 0.5f;
            if (t.ShowMetadata)
            {
                int right = IsCompact ? tx + titleW : PartRect(r, showsPaste ? Part.Paste : Part.Quick).Left - S(6);
                PaintMeta(g, t, it, new Rectangle(tx, y + textH + S(3), Math.Max(0, right - tx), MetaHeight), sub, mid, heat);
            }

            if (sel)
            {
                // Selection order badge: this is the order multi-paste uses.
                var b = new Rectangle(vis.Left - S(5), vis.Top - S(5), S(19), S(19));
                Gfx.FillRound(g, t.Hot, b, b.Width / 2);
                TextRenderer.DrawText(g, (selIndex + 1).ToString(), Fonts.UiSmall, b, t.Ink, Gfx.Center);
            }
            PaintActions(g, t, it, r, ink, sub, mid, heat, hov, showsPaste);
        }

        void PaintActions(Graphics g, Theme t, ClipItem it, Rectangle r, Color ink, Color sub, Color fill, float heat, bool hov, bool showsPaste)
        {
            Color idle = Theme.Blend(sub, ink, 0.55f);
            if (hov && hoverPart != Part.Body && hoverPart != Part.Paste)
                Gfx.FillRound(g, Theme.Blend(fill, ink, 0.16f), PartRect(r, hoverPart), S(8));
            Gfx.Glyph(g, Glyphs.More, Fonts.Icon, hov && hoverPart == Part.More ? ink : idle, PartRect(r, Part.More));
            Gfx.Glyph(g, QuickOpens(it) ? Glyphs.Open : Glyphs.Copy, Fonts.Icon, hov && hoverPart == Part.Quick ? ink : idle, PartRect(r, Part.Quick));
            if (it.Pinned || heat > 0.5f)
                Gfx.Glyph(g, it.Pinned && hov ? Glyphs.Unpin : Glyphs.Pin, Fonts.Icon, it.Pinned && heat < 0.5f ? t.Hot : idle, PartRect(r, Part.Pin));
            if (hov) Gfx.Glyph(g, Glyphs.Delete, Fonts.Icon, hoverPart == Part.Delete ? Theme.Blend(t.Danger, t.Ink, 0.35f) : idle, PartRect(r, Part.Delete));

            if (!showsPaste) return;
            Rectangle p = PartRect(r, Part.Paste);
            bool over = hov && hoverPart == Part.Paste;
            float grow = (heat - 0.5f) * 2f + (over ? 0.06f : 0);
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(p.X + p.Width / 2f, p.Y + p.Height / 2f);
            g.ScaleTransform(grow, grow);
            g.RotateTransform(over ? -3f : 0f);
            using (var pill = Gfx.Round(new RectangleF(-p.Width / 2f, -p.Height / 2f, p.Width, p.Height), p.Height / 2f))
            using (var b = new SolidBrush(over ? Color.White : t.Cream)) g.FillPath(b, pill);
            Gfx.FreeText(g, Glyphs.Enter, Fonts.IconSmall, t.Ink, -p.Width / 2f + S(15), S(1));
            Gfx.FreeText(g, "Paste", Fonts.Sticker, t.Ink, S(8), 0);
            g.Restore(state);
        }

        /// <summary>"[icon] Chrome · 12 KB · 5m ago", preceded by the label or type badge when there is one.</summary>
        void PaintMeta(Graphics g, Theme t, ClipItem it, Rectangle r, Color sub, Color fill, float heat)
        {
            int x = r.X;
            bool labeled = !it.Secret && !string.IsNullOrEmpty(it.Label);
            if (labeled || t.ShowBadges)
            {
                string badge = it.Secret ? "Secret" : labeled ? it.Label : it.KindLabel;
                int bw = Math.Min(r.Width / 2, TextRenderer.MeasureText(g, badge, Fonts.UiSmall, Size.Empty, TextFormatFlags.NoPadding).Width + S(12));
                var br = new Rectangle(x, r.Y, bw, r.Height);
                Color tone = labeled ? Theme.Blend(t.Hot, t.Ink, heat) : sub;
                Gfx.FillRound(g, Theme.Blend(fill, tone, 0.18f), br, S(5));
                TextRenderer.DrawText(g, badge, Fonts.UiSmall, br, tone, Gfx.Center | TextFormatFlags.EndEllipsis);
                x += bw + S(6);
            }
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(it.Source))
            {
                Gfx.Glyph(g, Glyphs.ForSource(it.Source), Fonts.IconSmall, sub, new Rectangle(x, r.Y, S(14), r.Height));
                x += S(18);
                parts.Add(it.Source);
            }
            if (!it.Secret && !string.IsNullOrEmpty(it.Meta)) parts.Add(it.Meta);
            parts.Add(ShellInfo.TimeAgo(it.Time));
            if (it.Uses > 1) parts.Add("\u00D7" + it.Uses);
            TextRenderer.DrawText(g, string.Join("  \u00B7  ", parts.ToArray()), Fonts.UiSmall, new Rectangle(x, r.Y, Math.Max(0, r.Right - x), r.Height), sub, Gfx.Line);
        }

        /// <summary>Height of the title block, matching what HeightOf reserved for it.</summary>
        int TitleHeight(ClipItem it)
        {
            if (IsCompact) return S(19);
            if (HasPicture(it)) return Fonts.CardLine + (it.Kind == ClipKind.Image ? S(17) : 0);
            if (it.Secret || it.Kind == ClipKind.Files) return Fonts.CardLine;
            if (it.TextKind == TextKind.Color) return Fonts.CardLine;
            if (IsMono(it)) return Fonts.MonoLine * (NeedsTwoLines(it) ? 2 : 1) + S(6);
            return Fonts.CardLine * (NeedsTwoLines(it) ? 2 : 1);
        }

        Rectangle VisualRect(ClipItem it, Rectangle r)
        {
            int s = TileSize;
            if (HasPicture(it) && ItemWidth < S(400))
            {
                int h = HeightOf(it);
                return new Rectangle(r.Left + S(8), r.Top + (r.Height - h) / 2 + S(8), PictureWidth(h), h - S(16));
            }
            return new Rectangle(r.Left + S(9), r.Top + (r.Height - s) / 2, s, s);
        }

        void PaintVisual(Graphics g, Theme t, ClipItem it, Rectangle vis, float heat)
        {
            int rad = S(10);
            if (it.Kind != ClipKind.Text && !it.Secret && !it.ThumbRequested && ThumbNeeded != null) ThumbNeeded(it);
            bool picture = HasPicture(it);
            if (picture && ItemWidth < S(400)) { PaintPicture(g, t, it, vis); return; }

            if (!it.Secret && it.Kind == ClipKind.Text && it.TextKind == TextKind.Color)
            {
                if (it.Swatch.A < 255) Gfx.DrawChecker(g, vis, t.Surface);
                Gfx.FillRound(g, it.Swatch, vis, rad);
                Gfx.DrawRound(g, Color.FromArgb(120, t.Text), vis, rad, 1.2f * Theme.Scale);
                return;
            }

            Color upper = Theme.Blend(Theme.Blend(t.Bright, Color.White, 0.34f), Color.White, heat * 0.35f), lower = Theme.Blend(t.Bright, Color.White, 0.06f + heat * 0.40f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Gfx.Round(vis, rad))
            using (var b = new LinearGradientBrush(new Rectangle(vis.X, vis.Y - 1, vis.Width, vis.Height + 2), upper, lower, 70f)) g.FillPath(b, path);
            g.SmoothingMode = SmoothingMode.None;
            string mark = it.Secret ? null : TileMark(it);
            if (mark != null) Gfx.FreeText(g, mark, Fonts.TileMark, t.Ink, vis.X + vis.Width / 2f, vis.Y + vis.Height / 2f);
            else Gfx.Glyph(g, Glyphs.For(it), Fonts.ShapeIcon, t.Ink, vis);

            if (picture)
            {
                int cardH = HeightOf(it), pw = PictureWidth(cardH), ph = cardH - S(16);
                PaintPicture(g, t, it, new Rectangle(vis.Right + S(19), vis.Y + (vis.Height - ph) / 2, pw, ph));
            }
            if (!it.Secret && it.Kind == ClipKind.Files && it.Files.Length > 1)
            {
                string n = it.Files.Length > 99 ? "99+" : it.Files.Length.ToString();
                int bw = TextRenderer.MeasureText(n, Fonts.UiSmall).Width + S(6);
                var b = new Rectangle(vis.Right - bw + S(5), vis.Bottom - S(13), bw, S(17));
                Gfx.FillRound(g, t.Hot, b, S(8));
                TextRenderer.DrawText(g, n, Fonts.UiSmall, b, t.Ink, Gfx.Center);
            }
        }

        /// <summary>Kinds that read better as lettering than as an icon.</summary>
        static string TileMark(ClipItem it)
        {
            if (it.Kind != ClipKind.Text) return null;
            switch (it.TextKind)
            {
                case TextKind.Plain: return "Aa";
                case TextKind.Number: return "#";
                case TextKind.Code: return "</>";
                case TextKind.Json: return "{ }";
                default: return null;
            }
        }

        static void PaintPicture(Graphics g, Theme t, ClipItem it, Rectangle r)
        {
            int rad = S(9);
            Gfx.FillRound(g, Theme.Blend(t.Surface, t.Bg, 0.6f), r, rad);
            if (it.Thumb != null) Gfx.DrawImage(g, it.Thumb, r, rad, true, null);
            Gfx.DrawRound(g, Theme.Blend(t.Bright, Color.White, 0.2f), r, rad, 1.2f * Theme.Scale);
            if (it.Kind != ClipKind.Files || it.Group != FileGroup.Video) return;
            int ps = S(24);
            var play = new Rectangle(r.X + (r.Width - ps) / 2, r.Y + (r.Height - ps) / 2, ps, ps);
            Gfx.FillRound(g, t.Cream, play, ps / 2);
            Gfx.Glyph(g, Glyphs.Play, Fonts.IconSmall, t.Ink, new Rectangle(play.X + S(1), play.Y, play.Width, play.Height));
        }

        void PaintTitle(Graphics g, Theme t, ClipItem it, Rectangle r, Color ink, Color fill, float heat)
        {
            if (it.Secret) { TextRenderer.DrawText(g, it.Preview, Fonts.Card, r, ink, Gfx.Line); return; }
            if (it.Kind == ClipKind.Image)
            {
                TextRenderer.DrawText(g, "Image", Fonts.Card, new Rectangle(r.X, r.Y, r.Width, Fonts.CardLine), ink, Gfx.Line);
                if (!IsCompact && it.ImageW > 0)
                    TextRenderer.DrawText(g, it.ImageW + " \u00D7 " + it.ImageH, Fonts.UiSmall, new Rectangle(r.X, r.Y + Fonts.CardLine, r.Width, S(17)), ink, Gfx.Line);
                return;
            }
            if (it.Kind == ClipKind.Files)
            {
                TextRenderer.DrawText(g, it.Files.Length > 1 ? it.FileSubtitle : it.Preview, Fonts.Card, r, ink, Gfx.Line);
                return;
            }
            switch (it.TextKind)
            {
                case TextKind.Code:
                case TextKind.Json:
                    var box = IsCompact ? r : new Rectangle(r.X - S(2), r.Y, r.Width, r.Height - S(1));
                    Gfx.FillRound(g, Theme.Blend(fill, t.Ink, heat > 0.5f ? 0.12f : t.Dark ? 0.35f : 0.05f), box, S(6));
                    Gfx.DrawRound(g, Theme.Blend(fill, ink, 0.30f), box, S(6), 1f * Theme.Scale);
                    string[] lines = it.Preview.Split('\n');
                    Color code = Theme.Blend(t.Hot, t.Ink, heat);
                    int lh = IsCompact ? r.Height : Fonts.MonoLine, shown = IsCompact ? 1 : Math.Min(lines.Length, 2);
                    for (int n = 0; n < shown; n++)
                        TextRenderer.DrawText(g, lines[n], Fonts.CodeLine, new Rectangle(r.X + S(6), r.Y + (IsCompact ? 0 : S(2)) + n * lh, r.Width - S(12), lh), code, Gfx.Line);
                    break;
                case TextKind.Link:
                case TextKind.Email:
                    TextRenderer.DrawText(g, it.Preview, Fonts.CardLink, r, Theme.Blend(t.Hot, t.Ink, heat), IsCompact ? Gfx.Line : Gfx.Wrap);
                    break;
                case TextKind.Color:
                    TextRenderer.DrawText(g, it.Text.Trim(), Fonts.Card, r, ink, Gfx.Line);
                    break;
                default:
                    TextRenderer.DrawText(g, it.Preview, Fonts.Card, r, ink, IsCompact ? Gfx.Line : Gfx.Wrap);
                    break;
            }
        }
    }
}
