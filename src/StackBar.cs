using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>Heading row: big title, item count, and the shelf (favorites, recent, custom) and sort buttons.</summary>
    internal class StackBar : FlatControl, IAnimated
    {
        const int CountPart = 0, StarPart = 1, RecentPart = 2, CustomPart = 3, SortPart = 4;

        public event Action SortClicked;
        public event Action<Shelves> ShelfClicked;
        /// <summary>Raised with the screen point to drop the history-limit menu at.</summary>
        public event Action<Point> CountClicked;

        readonly Spring drop = new Spring(1f, 210f, 13f), bump = new Spring(1f, 380f, 12f), star = new Spring(0, 160f, 9f), sort = new Spring(0, 200f, 14f);
        readonly ToolTip tips = new ToolTip { ShowAlways = true, InitialDelay = 400 };
        readonly Rectangle[] parts = new Rectangle[5];
        string title = "";
        int count = -1, hover = -1;
        Shelves shown = Shelves.Starred, active;
        bool sortShown = true, mostUsed, pins;
        string noun = "item";

        public StackBar() { Motion.Add(this); }

        public void SetTitle(string text, Shelves shelves, bool canSort, bool starMeansPinned)
        {
            pins = starMeansPinned;
            shown = shelves;
            sortShown = canSort;
            if (text != title) { title = text; drop.Value = 0; drop.Target = 1; Motion.Wake(); if (!Motion.Enabled) drop.Snap(1); }
            Invalidate();
        }

        public void SetCount(int value, string what = "item")
        {
            if (value == count && what == noun) return;
            noun = what;
            count = value;
            bump.Velocity += 6f;
            Motion.Wake();
            Invalidate();
        }

        public void SetState(Shelves activeShelves, bool isMostUsed)
        {
            Shelves changed = active ^ activeShelves;
            active = activeShelves;
            if ((changed & Shelves.Starred) != 0) star.Target += IsOn(Shelves.Starred) ? 1f : -1f;
            if (isMostUsed != mostUsed) { mostUsed = isMostUsed; sort.Target = mostUsed ? 1f : 0f; }
            Motion.Wake();
            Invalidate();
        }

        public bool Step(float dt)
        {
            bool moving = drop.Step(dt) | bump.Step(dt) | star.Step(dt) | sort.Step(dt);
            if (moving || Motion.AmbientFrame) Invalidate();
            return moving;
        }

        public void ReleaseGraphics() { hover = -1; drop.Snap(1); bump.Snap(1); star.Snap(star.Target); sort.Snap(sort.Target); }

        bool IsOn(Shelves shelf) { return (active & shelf) != 0; }

        static Shelves ShelfOf(int part)
        {
            return part == StarPart ? Shelves.Starred : part == RecentPart ? Shelves.Recent : part == CustomPart ? Shelves.Custom : Shelves.None;
        }

        string TipFor(int part)
        {
            switch (part)
            {
                case CountPart: return "Items kept in history. Click to change the limit";
                case StarPart: return pins ? "Pinned" : "Favorites";
                case RecentPart: return "Recently used";
                case CustomPart: return "Added by you";
                case SortPart: return mostUsed ? "Sorted by most used" : "Sorted by recent";
                default: return null;
            }
        }

        int HitTest(Point p)
        {
            for (int i = 0; i < parts.Length; i++) if (parts[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHover(HitTest(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHover(-1); }

        void SetHover(int part)
        {
            if (part == hover) return;
            hover = part;
            Cursor = part >= 0 ? Cursors.Hand : Cursors.Default;
            tips.SetToolTip(this, TipFor(part));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int part = HitTest(e.Location);
            if (part == CountPart && CountClicked != null) CountClicked(PointToScreen(new Point(parts[CountPart].Left, parts[CountPart].Bottom)));
            else if (part == SortPart && SortClicked != null) SortClicked();
            else if (ShelfOf(part) != Shelves.None && ShelfClicked != null) ShelfClicked(ShelfOf(part));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int button = S(Height > S(60) ? 34 : 28), y = (Height - button) / 2, x = Width - S(6);
            for (int i = 0; i < parts.Length; i++) parts[i] = Rectangle.Empty;
            if (sortShown) { x -= button; parts[SortPart] = new Rectangle(x, y, button, button); x -= S(5); }
            for (int part = CustomPart; part >= StarPart; part--)
            {
                if ((shown & ShelfOf(part)) == 0) continue;
                x -= button;
                parts[part] = new Rectangle(x, y, button, button);
                x -= S(5);
            }

            float titleW = Gfx.FreeSize(g, title, Fonts.Headline).Width, left = S(16);
            GraphicsState state = g.Save();
            g.TranslateTransform(left + titleW / 2, Height / 2f - (1 - drop.Value) * S(34));
            g.RotateTransform((1 - drop.Value) * -10f);
            Gfx.FreeText(g, title, Fonts.Headline, t.Dark ? t.Cream : t.Text, 0, 0);
            g.Restore(state);
            left += titleW + S(6);

            float slashes = S(27);
            if (left + slashes < x) { PaintSlashes(g, t, left); left += slashes + S(6); }

            if (count >= 0)
            {
                string full = count + " " + noun + (count == 1 ? "" : "s"), text = full;
                float w = Gfx.FreeSize(g, text, Fonts.Shape).Width + S(18);
                if (left + w > x) { text = count.ToString(); w = Gfx.FreeSize(g, text, Fonts.Shape).Width + S(16); }
                if (left + w <= x)
                {
                    int h = S(21);
                    if (sortShown) parts[CountPart] = new Rectangle((int)left, (Height - h) / 2, (int)w, h);
                    state = g.Save();
                    g.TranslateTransform(left + w / 2, Height / 2f);
                    g.ScaleTransform(bump.Value, bump.Value);
                    using (var pill = Gfx.Round(new RectangleF(-w / 2, -h / 2f, w, h), h / 2f))
                    {
                        using (var b = new SolidBrush(hover == CountPart ? t.SurfaceHover : t.Surface)) g.FillPath(b, pill);
                        using (var pen = new Pen(hover == CountPart ? t.Bright : t.Border, 1.3f * Theme.Scale)) g.DrawPath(pen, pill);
                    }
                    Gfx.FreeText(g, text, Fonts.Shape, t.Text, 0, 0);
                    g.Restore(state);
                }
            }

            if (!parts[StarPart].IsEmpty) PaintButton(g, t, StarPart, IsOn(Shelves.Starred) ? Glyphs.StarFilled : Glyphs.Star, IsOn(Shelves.Starred), star.Value * 144f);
            if (!parts[RecentPart].IsEmpty) PaintButton(g, t, RecentPart, Glyphs.History, IsOn(Shelves.Recent), 0);
            if (!parts[CustomPart].IsEmpty) PaintButton(g, t, CustomPart, Glyphs.Edit, IsOn(Shelves.Custom), 0);
            if (sortShown) PaintButton(g, t, SortPart, Glyphs.Sort, mostUsed, sort.Value * 180f);
        }

        void PaintSlashes(Graphics g, Theme t, float left)
        {
            float h = S(14), lean = S(6), mid = Height / 2f + S(1);
            for (int i = 0; i < 3; i++)
            {
                float wave = Motion.Energy * S(2) * (float)Math.Sin(Motion.Time * 4f - i * 0.9f), x = left + i * S(8);
                using (var b = new SolidBrush(Theme.Blend(t.Bright, t.Hot, i * 0.3f)))
                    g.FillPolygon(b, new[]
                    {
                        new PointF(x + lean, mid - h / 2 + wave), new PointF(x + lean + S(4), mid - h / 2 + wave),
                        new PointF(x + S(4), mid + h / 2 + wave), new PointF(x, mid + h / 2 + wave)
                    });
            }
        }

        void PaintButton(Graphics g, Theme t, int part, string glyph, bool on, float angle)
        {
            Rectangle r = parts[part];
            Gfx.FillRound(g, on ? t.Bright : hover == part ? t.SurfaceHover : t.Surface, r, S(10));
            Gfx.DrawRound(g, on || hover == part ? t.Bright : t.Border, r, S(10), 1.3f * Theme.Scale);
            GraphicsState state = g.Save();
            g.TranslateTransform(r.X + r.Width / 2f, r.Y + r.Height / 2f);
            g.RotateTransform(angle);
            Gfx.FreeText(g, glyph, Fonts.Icon, on ? t.Ink : t.Text, 0, 0);
            g.Restore(state);
        }
    }

    /// <summary>
    /// Liquid footer. Shows scroll dots on the clips tab and a hint on the others, and turns into the multi-paste
    /// action bar while items are selected.
    /// </summary>
    internal class FooterBar : FlatControl, IAnimated
    {
        const int MaxDots = 7;

        public event Action PasteClicked, PlainClicked, CopyPathsClicked, ClearClicked, ResumeClicked;
        /// <summary>Raised with a scroll position from 0 to 1 when a dot is clicked.</summary>
        public event Action<float> JumpRequested;

        class Btn { public Rectangle R; public string Text; public bool Primary; public Action Click; }

        readonly List<Btn> buttons = new List<Btn>();
        readonly PuffySurface leftBlob = new PuffySurface(), rightBlob = new PuffySurface();
        readonly Spring position = new Spring(0, 240f, 17f), swell = new Spring(0, 160f, 9f);
        int selectedCount, hover = -1, dots = 1;
        bool allFiles, paused, showDots = true, stale = true;
        string hint = "";

        public FooterBar() { Motion.Add(this); }

        public void SetSelection(int count, bool filesOnly)
        {
            if (count != selectedCount) { swell.Velocity += 4f; Motion.Wake(); }
            selectedCount = count;
            allFiles = filesOnly;
            Invalidate();
        }

        public bool Paused { set { paused = value; Invalidate(); } }

        /// <summary>Null shows the scroll dots instead of text.</summary>
        public void SetHint(string text)
        {
            showDots = text == null;
            if (hint == (text ?? "")) return;
            hint = text ?? "";
            Invalidate();
        }

        /// <summary>Scroll position of the list, 0 to 1, and its length in screens. One dot per screen, up to MaxDots.</summary>
        public void SetScroll(float fraction, int screens)
        {
            int wanted = Math.Max(1, Math.Min(MaxDots, screens));
            float target = (float)Math.Round(fraction * (wanted - 1));
            if (wanted != dots) { dots = wanted; hover = -1; Invalidate(); }
            if (target == position.Target) return;
            position.Target = target;
            Motion.Wake();
        }

        public void ApplyTheme() { stale = true; Invalidate(); }

        public bool Step(float dt)
        {
            bool swelling = swell.Step(dt), moving = position.Step(dt) | swelling;
            if (swelling || Motion.AmbientFrame) stale = true;
            if (moving || stale) Invalidate();
            return moving;
        }

        public void ReleaseGraphics() { leftBlob.Release(); rightBlob.Release(); hover = -1; swell.Snap(0); position.Snap(position.Target); }

        int BlobWidth { get { return Math.Min(S(112), Width / 3); } }

        void RenderBlobs(Theme t)
        {
            stale = false;
            float k = Theme.Scale, time = Motion.Time, grow = 1f + swell.Value * 0.4f;
            float a = (float)Math.Sin(time * 0.8f), b = (float)Math.Cos(time * 1.1f);
            var pose = new PuffyPose { Puff = 1f, Gloss = 0.16f, Tint = Theme.Blend(t.Deep, t.Bright, 0.12f), GlowTint = t.Bright };
            leftBlob.RenderBlob(BlobWidth, Height, new[]
            {
                k * -8, k * (32 + 2 * a), k * 21 * grow, k * (26 + 2 * b), k * (64 + a), k * 14 * grow, k * (64 + 3 * a), k * (62 + 2 * b), k * 17 * grow
            }, pose);
            rightBlob.RenderBlob(BlobWidth, Height, new[]
            {
                BlobWidth - k * 4, k * (48 + 2 * b), k * 34 * grow, BlobWidth - k * (48 + 3 * a), k * 72, k * 14 * grow
            }, pose);
        }

        void LayoutButtons(Graphics g)
        {
            buttons.Clear();
            if (selectedCount > 0)
            {
                bool narrow = Width < S(385);
                buttons.Add(new Btn { Text = "Clear", Click = () => Fire(ClearClicked) });
                if (allFiles)
                {
                    buttons.Add(new Btn { Text = narrow || selectedCount == 1 ? "Copy path" : "Copy paths", Click = () => Fire(CopyPathsClicked) });
                    buttons.Add(new Btn { Text = narrow ? "As text" : selectedCount > 1 ? "Paste paths" : "Paste path", Click = () => Fire(PlainClicked) });
                }
                else buttons.Add(new Btn { Text = narrow ? "Plain" : "Plain text", Click = () => Fire(PlainClicked) });
                buttons.Add(new Btn { Text = selectedCount > 1 ? "Paste " + selectedCount : "Paste", Primary = true, Click = () => Fire(PasteClicked) });
            }
            else if (paused) buttons.Add(new Btn { Text = "Resume capture", Primary = true, Click = () => Fire(ResumeClicked) });
            else if (showDots)
            {
                if (dots < 2) return; // everything already fits
                int spot = S(16), left = (Width - spot * dots) / 2;
                for (int i = 0; i < dots; i++)
                {
                    float fraction = i / (float)(dots - 1);
                    buttons.Add(new Btn { R = new Rectangle(left + i * spot, (Height - spot) / 2, spot, spot), Click = () => { if (JumpRequested != null) JumpRequested(fraction); } });
                }
                return;
            }

            int h = S(28), gap = S(5), total = -gap;
            foreach (Btn b in buttons)
            {
                b.R.Width = TextRenderer.MeasureText(g, b.Text, Fonts.UiTab, Size.Empty, TextFormatFlags.NoPadding).Width + S(20);
                total += b.R.Width + gap;
            }
            int x = (Width - total) / 2;
            foreach (Btn b in buttons)
            {
                b.R = new Rectangle(x, (Height - h) / 2, b.R.Width, h);
                x += b.R.Width + gap;
            }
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
            if (b != null && e.Button == MouseButtons.Left) { b.Click(); return; }
            swell.Velocity += 6f; // the blobs jiggle when poked
            Motion.Nudge();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.Bg);
            if (stale || !leftBlob.Ready) RenderBlobs(t);
            leftBlob.Draw(g, 0, 0);
            rightBlob.Draw(g, Width - BlobWidth, 0);
            LayoutButtons(g);

            if (buttons.Count == 0)
            {
                int inset = (int)(BlobWidth * 0.8f);
                TextRenderer.DrawText(g, hint, Fonts.UiSmall, new Rectangle(inset, 0, Math.Max(0, Width - inset * 2), Height), t.SubText, Gfx.Center | TextFormatFlags.EndEllipsis);
                return;
            }
            if (buttons[0].Text == null) { PaintDots(g, t); return; }
            for (int i = 0; i < buttons.Count; i++)
            {
                Btn b = buttons[i];
                bool lit = i == hover;
                Gfx.FillRound(g, b.Primary ? (lit ? Color.White : t.Cream) : lit ? t.SurfaceHover : t.Surface, b.R, b.R.Height / 2);
                if (!b.Primary) Gfx.DrawRound(g, lit ? t.Bright : t.Border, b.R, b.R.Height / 2, 1.3f * Theme.Scale);
                TextRenderer.DrawText(g, b.Text, Fonts.UiTab, b.R, b.Primary ? t.Ink : t.Text, Gfx.Center);
            }
        }

        void PaintDots(Graphics g, Theme t)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < buttons.Count; i++)
            {
                float near = Math.Max(0f, 1f - Math.Abs(position.Value - i)), size = S(6) + S(3) * near + (i == hover ? S(2) : 0);
                Rectangle r = buttons[i].R;
                using (var b = new SolidBrush(Theme.Blend(Theme.Blend(t.Deep, t.Bg, 0.35f), Theme.Blend(t.Bright, Color.White, 0.35f), near)))
                    g.FillEllipse(b, r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2, size, size);
            }
        }
    }
}
