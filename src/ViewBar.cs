using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>The Latest / Folders switch on the clips tab, with a puffy 3D thumb that stretches as it slides.</summary>
    internal class ViewBar : FlatControl, IAnimated
    {
        /// <summary>A button at the right end. Without text it is a round icon.</summary>
        public class Chip
        {
            public string Glyph, Text = "", Tip;
            public Action Click;
        }

        public event Action<bool> ViewPicked;      // true for Folders

        readonly PuffySurface thumb = new PuffySurface();
        readonly Spring position = new Spring(0, 230f, 18f), squash = new Spring(0, 380f, 11f), nudge = new Spring(0, 260f, 14f);
        readonly ToolTip tips = new ToolTip { ShowAlways = true, InitialDelay = 400 };
        Chip[] chips = new Chip[0];
        bool folders, stale = true;
        int hover = -1;   // 0 Latest, 1 Folders, then the chips

        public ViewBar() { Motion.Add(this); }

        public void SetState(bool foldersView, params Chip[] actions)
        {
            if (foldersView != folders)
            {
                folders = foldersView;
                position.Target = folders ? 1 : 0;
                if (!Motion.Running) position.Snap(position.Target);
            }
            if (actions.Length != chips.Length) nudge.Velocity += 6f;
            chips = actions;
            stale = true;
            Motion.Wake();
            Invalidate();
        }

        public void ApplyTheme() { stale = true; Invalidate(); }

        int SegmentWidth { get { return Math.Min(S(98), (Width - S(32)) / 3); } }
        Rectangle Track { get { return new Rectangle(S(12), (Height - S(32)) / 2, SegmentWidth * 2 + S(6), S(32)); } }
        Rectangle Segment(int i) { Rectangle t = Track; return new Rectangle(t.X + S(3) + SegmentWidth * i, t.Y + S(3), SegmentWidth, t.Height - S(6)); }

        /// <summary>Right to left from the window edge. Labels are dropped when there is no room for them.</summary>
        Rectangle[] ChipRects()
        {
            var rects = new Rectangle[chips.Length];
            var widths = new int[chips.Length];
            int total = 0;
            for (int i = 0; i < chips.Length; i++)
            {
                widths[i] = chips[i].Text.Length == 0 ? S(32) : TextRenderer.MeasureText(chips[i].Text, Fonts.UiTab, Size.Empty, TextFormatFlags.NoPadding).Width + S(40);
                total += widths[i] + S(6);
            }
            bool tight = total > Width - Track.Right - S(16);
            int x = Width - S(12);
            for (int i = chips.Length - 1; i >= 0; i--)
            {
                int w = tight ? S(32) : widths[i];
                x -= w;
                rects[i] = new Rectangle(x, (Height - S(30)) / 2, w, S(30));
                x -= S(6);
            }
            return rects;
        }

        int HitTest(Point p)
        {
            for (int i = 0; i < 2; i++) if (Segment(i).Contains(p)) return i;
            Rectangle[] rects = ChipRects();
            for (int i = 0; i < rects.Length; i++) if (rects[i].Contains(p)) return i + 2;
            return -1;
        }

        public bool Step(float dt)
        {
            bool sliding = position.Step(dt) | squash.Step(dt), moving = nudge.Step(dt) | sliding;
            if (sliding) stale = true;
            if (moving && Visible) Invalidate();
            return moving;
        }

        public void ReleaseGraphics() { thumb.Release(); hover = -1; position.Snap(folders ? 1 : 0); squash.Snap(0); nudge.Snap(0); stale = true; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h == hover) return;
            hover = h;
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            if (h >= 0) { squash.Velocity += 2.2f; Motion.Wake(); }
            tips.SetToolTip(this, h >= 2 ? chips[h - 2].Tip : null);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int h = HitTest(e.Location);
            if (h < 0) return;
            squash.Velocity += 6f;
            Motion.Wake();
            if (h >= 2) { hover = -1; chips[h - 2].Click(); }
            else if (ViewPicked != null) ViewPicked(h == 1);
        }

        void PaintChip(Graphics g, Theme t, Chip chip, Rectangle r, bool lit)
        {
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float grow = 1f + nudge.Value * 0.02f + (lit ? 0.05f : 0);
            g.TranslateTransform(r.X + r.Width / 2f, r.Y + r.Height / 2f);
            g.ScaleTransform(grow, grow);
            var body = new RectangleF(-r.Width / 2f, -r.Height / 2f, r.Width, r.Height);
            using (var path = Gfx.Round(body, r.Height / 2f))
            {
                using (var b = new SolidBrush(lit ? t.SurfaceHover : t.Surface)) g.FillPath(b, path);
                using (var pen = new Pen(lit ? t.Bright : t.Border, 1.3f * Theme.Scale)) g.DrawPath(pen, path);
            }
            bool labelled = chip.Text.Length > 0 && r.Width > S(34);
            Gfx.FreeText(g, chip.Glyph, Fonts.IconSmall, t.Text, labelled ? body.X + S(16) : 0, 0);
            if (labelled) Gfx.FreeText(g, chip.Text, Fonts.Shape, t.Text, S(9), 0);
            g.Restore(state);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.Bg);
            Rectangle track = Track;
            Gfx.FillRound(g, t.Surface, track, track.Height / 2);
            Gfx.DrawRound(g, t.Border, track, track.Height / 2, 1.3f * Theme.Scale);

            if (stale || !thumb.Ready)
            {
                stale = false;
                float stretch = Math.Min(S(18), Math.Abs(position.Velocity) * S(5)), radius = Segment(0).Height / 2f;
                float centre = Segment(0).X + SegmentWidth / 2f + SegmentWidth * position.Value - track.X;
                float half = SegmentWidth / 2f - radius + stretch / 2;
                thumb.RenderBars(track.Width, track.Height, new[] { centre - half, track.Height / 2f, centre + half, track.Height / 2f, radius * (1f - squash.Value * 0.03f) },
                    new PuffyPose { Puff = 0.75f, Gloss = 0.35f, Tint = Theme.Blend(t.Deep, t.Bright, 0.45f), GlowTint = t.Bright });
            }
            thumb.Draw(g, track.X, track.Y);

            for (int i = 0; i < 2; i++)
            {
                Rectangle r = Segment(i);
                bool on = (i == 1) == folders;
                Color ink = on ? Color.White : hover == i ? t.Text : t.SubText;
                TextRenderer.DrawText(g, i == 0 ? "Latest" : "Folders", Fonts.UiTab, new Rectangle(r.X + S(14), r.Y, r.Width - S(14), r.Height), ink, Gfx.Center);
                int textW = TextRenderer.MeasureText(g, i == 0 ? "Latest" : "Folders", Fonts.UiTab, Size.Empty, TextFormatFlags.NoPadding).Width;
                Gfx.Glyph(g, i == 0 ? Glyphs.History : Glyphs.Folder, Fonts.IconSmall, ink, new Rectangle(r.X + S(14) + (r.Width - S(14) - textW) / 2 - S(19), r.Y, S(16), r.Height));
            }

            Rectangle[] rects = ChipRects();
            for (int i = 0; i < rects.Length; i++) PaintChip(g, t, chips[i], rects[i], hover == i + 2);
        }
    }
}
