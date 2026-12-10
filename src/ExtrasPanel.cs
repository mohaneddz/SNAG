using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>Scrollable owner-drawn picker for Emojis, Kaomojis, Symbols, and Fancy Text.</summary>
    internal class ExtrasPanel : FlatControl
    {
        public event Action<ExtraItem> ItemPasteRequested;
        public event Action<ExtraItem> ItemCopyRequested;

        AppMode mode = AppMode.Emoji;
        List<ExtraItem> items = new List<ExtraItem>();
        int scrollY, maxScroll, hoverIndex = -1;
        int cols = 1, cellW = 44, cellH = 44, gap = 6, padX = 8, padY = 6;
        bool draggingThumb;
        int dragStartY, dragStartScroll;

        int PreviewBarHeight { get { return S(26); } }

        public ExtrasPanel()
        {
            Cursor = Cursors.Hand;
        }

        public int ItemCount { get { return items.Count; } }

        public void SetData(AppMode newMode, List<ExtraItem> newItems)
        {
            mode = newMode;
            items = newItems ?? new List<ExtraItem>();
            scrollY = 0;
            hoverIndex = -1;
            RecalcLayout();
            Invalidate();
        }

        public ExtraItem FirstItem
        {
            get { return items.Count > 0 ? items[0] : null; }
        }

        void RecalcLayout()
        {
            int barW = S(10);
            int availW = Math.Max(S(100), Width - padX * 2 - barW);
            gap = S(6);

            if (mode == AppMode.Emoji)
            {
                int target = S(44);
                cols = Math.Max(4, (availW + gap) / (target + gap));
                cellW = (availW - gap * (cols - 1)) / cols;
                cellH = S(44);
            }
            else if (mode == AppMode.Symbols)
            {
                int target = S(42);
                cols = Math.Max(4, (availW + gap) / (target + gap));
                cellW = (availW - gap * (cols - 1)) / cols;
                cellH = S(40);
            }
            else if (mode == AppMode.Kaomoji)
            {
                cols = availW >= S(460) ? 3 : 2;
                cellW = (availW - gap * (cols - 1)) / cols;
                cellH = S(42);
            }
            else // Fancy
            {
                cols = 1;
                cellW = availW;
                cellH = S(52);
            }

            int rows = cols > 0 ? (items.Count + cols - 1) / cols : 0;
            int contentH = padY * 2 + rows * (cellH + gap);
            int viewH = Math.Max(1, Height - PreviewBarHeight);
            maxScroll = Math.Max(0, contentH - viewH);
            if (scrollY > maxScroll) scrollY = maxScroll;
            if (scrollY < 0) scrollY = 0;
        }

        Rectangle CellRect(int index)
        {
            int r = index / cols;
            int c = index % cols;
            int x = padX + c * (cellW + gap);
            int y = padY + r * (cellH + gap) - scrollY;
            return new Rectangle(x, y, cellW, cellH);
        }

        int HitTest(Point pt)
        {
            if (pt.Y >= Height - PreviewBarHeight) return -1;
            int x = pt.X - padX;
            int y = pt.Y + scrollY - padY;
            if (x < 0 || y < 0) return -1;
            int strideX = cellW + gap;
            int strideY = cellH + gap;
            int c = x / strideX;
            int r = y / strideY;
            if (c < 0 || c >= cols) return -1;
            if (x % strideX > cellW || y % strideY > cellH) return -1;
            int idx = r * cols + c;
            return (idx >= 0 && idx < items.Count) ? idx : -1;
        }

        Rectangle ThumbRect()
        {
            int viewH = Math.Max(1, Height - PreviewBarHeight);
            if (maxScroll <= 0) return Rectangle.Empty;
            int totalH = viewH + maxScroll;
            int th = Math.Max(S(26), (int)((long)viewH * viewH / totalH));
            int ty = (int)((long)scrollY * (viewH - th) / maxScroll);
            return new Rectangle(Width - S(7), ty + S(2), S(4), Math.Max(S(16), th - S(4)));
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
            if (maxScroll <= 0) return;
            int delta = -e.Delta / 120 * S(54);
            int next = Math.Max(0, Math.Min(maxScroll, scrollY + delta));
            if (next != scrollY)
            {
                scrollY = next;
                hoverIndex = HitTest(PointToClient(Cursor.Position));
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && maxScroll > 0 && e.X >= Width - S(14))
            {
                Rectangle tr = ThumbRect();
                if (tr.Contains(e.Location) || e.X >= Width - S(12))
                {
                    draggingThumb = true;
                    dragStartY = e.Y;
                    dragStartScroll = scrollY;
                    Capture = true;
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingThumb)
            {
                int viewH = Math.Max(1, Height - PreviewBarHeight);
                Rectangle tr = ThumbRect();
                int track = Math.Max(1, viewH - tr.Height);
                int dy = e.Y - dragStartY;
                scrollY = Math.Max(0, Math.Min(maxScroll, dragStartScroll + (int)((long)dy * maxScroll / track)));
                Invalidate();
                return;
            }
            int h = HitTest(e.Location);
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            if (h != hoverIndex) { hoverIndex = h; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (draggingThumb)
            {
                draggingThumb = false;
                Capture = false;
                return;
            }
            int idx = HitTest(e.Location);
            if (idx < 0 || idx >= items.Count) return;
            ExtraItem it = items[idx];
            if (e.Button == MouseButtons.Left)
            {
                if (ItemPasteRequested != null) ItemPasteRequested(it);
            }
            else if (e.Button == MouseButtons.Right)
            {
                if (ItemCopyRequested != null) ItemCopyRequested(it);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex != -1) { hoverIndex = -1; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.Bg);
            RecalcLayout();

            int viewH = Math.Max(0, Height - PreviewBarHeight);

            if (items.Count == 0)
            {
                var er = new Rectangle(S(20), S(40), Math.Max(0, Width - S(40)), S(60));
                string title = mode == AppMode.Emoji ? "No matching emojis" :
                               mode == AppMode.Kaomoji ? "No matching kaomojis" :
                               mode == AppMode.Symbols ? "No matching symbols" : "Nothing to display";
                TextRenderer.DrawText(g, title, Fonts.UiSemi, er, t.SubText, Gfx.Center);
            }
            else
            {
                var clipState = g.Save();
                g.SetClip(new Rectangle(0, 0, Width, viewH));

                int firstRow = Math.Max(0, (scrollY - padY) / (cellH + gap));
                int lastRow = Math.Min((items.Count + cols - 1) / cols - 1, (scrollY + viewH) / (cellH + gap) + 1);
                int startIdx = firstRow * cols;
                int endIdx = Math.Min(items.Count - 1, (lastRow + 1) * cols - 1);

                for (int i = startIdx; i <= endIdx; i++)
                {
                    Rectangle r = CellRect(i);
                    bool hov = i == hoverIndex;
                    ExtraItem it = items[i];

                    Color fill = hov ? t.SurfaceHover : t.Surface;
                    Gfx.FillRound(g, fill, r, t.SmallRadius);
                    if (hov) Gfx.DrawRound(g, t.Accent, r, t.SmallRadius, 1.4f);
                    else if (t.ShowCardBorders) Gfx.DrawRound(g, t.Border, r, t.SmallRadius, 1f);

                    if (mode == AppMode.Emoji)
                    {
                        TextRenderer.DrawText(g, it.Value, Fonts.EmojiFont, r, t.Text, Gfx.Center);
                    }
                    else if (mode == AppMode.Symbols)
                    {
                        TextRenderer.DrawText(g, it.Value, Fonts.SymbolFont, r, t.Text, Gfx.Center);
                    }
                    else if (mode == AppMode.Kaomoji)
                    {
                        var padR = new Rectangle(r.X + S(6), r.Y + S(2), r.Width - S(12), r.Height - S(4));
                        TextRenderer.DrawText(g, it.Value, Fonts.Ui, padR, t.Text, Gfx.Center);
                    }
                    else // Fancy
                    {
                        var labelR = new Rectangle(r.X + S(10), r.Y + S(5), r.Width - S(20), S(16));
                        var valR = new Rectangle(r.X + S(10), r.Y + S(21), r.Width - S(20), r.Height - S(25));
                        TextRenderer.DrawText(g, it.Name, Fonts.UiSmall, labelR, hov ? t.Accent : t.SubText, Gfx.Line);
                        TextRenderer.DrawText(g, it.Value, Fonts.UiSemi, valR, t.Text, Gfx.Line);
                    }
                }

                Rectangle tr = ThumbRect();
                if (!tr.IsEmpty) Gfx.FillRound(g, draggingThumb ? t.Accent : t.Track, tr, S(2));

                g.Restore(clipState);
            }

            // Bottom hover / hint strip
            var barR = new Rectangle(0, viewH, Width, PreviewBarHeight);
            using (var b = new SolidBrush(t.Bg)) g.FillRectangle(b, barR);
            using (var p = new Pen(t.Border)) g.DrawLine(p, S(8), viewH, Width - S(8), viewH);
            string hint;
            if (hoverIndex >= 0 && hoverIndex < items.Count)
            {
                ExtraItem hi = items[hoverIndex];
                hint = mode == AppMode.Fancy
                    ? hi.Name + "  ·  Click to paste  ·  Right-click to copy"
                    : hi.Value + "   " + hi.Name + "  (" + hi.Category + ")";
            }
            else
            {
                hint = mode == AppMode.Fancy
                    ? "Type in search box to stylize text  ·  Click any style to paste"
                    : "Click to paste directly  ·  Right-click to copy";
            }
            TextRenderer.DrawText(g, hint, Fonts.UiSmall, new Rectangle(S(10), viewH, Math.Max(0, Width - S(20)), PreviewBarHeight), t.SubText, Gfx.Line);
        }
    }
}
