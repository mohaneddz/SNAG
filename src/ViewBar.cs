using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>The Latest / Folders switch on the clips tab, with a puffy 3D thumb that stretches as it slides.</summary>
    internal class ViewBar : FlatControl, IAnimated
    {
        public event Action<bool> ViewPicked;      // true for Folders
        public event Action ActionClicked;

        readonly PuffySurface thumb = new PuffySurface();
        readonly Spring position = new Spring(0, 230f, 18f), squash = new Spring(0, 380f, 11f), nudge = new Spring(0, 260f, 14f);
        string action = "", actionGlyph = "";
        bool folders, stale = true;
        int hover = -1;   // 0 Latest, 1 Folders, 2 the action chip

        public ViewBar() { Motion.Add(this); }

        public void SetState(bool foldersView, string actionText, string glyph)
        {
            if (foldersView != folders)
            {
                folders = foldersView;
                position.Target = folders ? 1 : 0;
                if (!Motion.Running) position.Snap(position.Target);
            }
            if (actionText != action) nudge.Velocity += 6f;
            action = actionText ?? "";
            actionGlyph = glyph ?? "";
            stale = true;
            Motion.Wake();
            Invalidate();
        }

        public void ApplyTheme() { stale = true; Invalidate(); }

        int SegmentWidth { get { return Math.Min(S(98), (Width - S(32)) / 3); } }
        Rectangle Track { get { return new Rectangle(S(12), (Height - S(32)) / 2, SegmentWidth * 2 + S(6), S(32)); } }
        Rectangle Segment(int i) { Rectangle t = Track; return new Rectangle(t.X + S(3) + SegmentWidth * i, t.Y + S(3), SegmentWidth, t.Height - S(6)); }

        Rectangle Chip
        {
            get
            {
                if (action.Length == 0) return Rectangle.Empty;
                int w = TextRenderer.MeasureText(action, Fonts.UiTab, Size.Empty, TextFormatFlags.NoPadding).Width + S(40);
                w = Math.Min(w, Width - Track.Right - S(20));
                return new Rectangle(Width - w - S(12), (Height - S(30)) / 2, w, S(30));
            }
        }

        int HitTest(Point p)
        {
            for (int i = 0; i < 2; i++) if (Segment(i).Contains(p)) return i;
            return Chip.Contains(p) ? 2 : -1;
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
            if (h == 2) { if (ActionClicked != null) ActionClicked(); }
            else if (ViewPicked != null) ViewPicked(h == 1);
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

            Rectangle chip = Chip;
            if (chip.IsEmpty) return;
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float grow = 1f + nudge.Value * 0.02f + (hover == 2 ? 0.04f : 0);
            g.TranslateTransform(chip.X + chip.Width / 2f, chip.Y + chip.Height / 2f);
            g.ScaleTransform(grow, grow);
            var body = new RectangleF(-chip.Width / 2f, -chip.Height / 2f, chip.Width, chip.Height);
            using (var path = Gfx.Round(body, chip.Height / 2f))
            {
                using (var b = new SolidBrush(hover == 2 ? t.SurfaceHover : t.Surface)) g.FillPath(b, path);
                using (var pen = new Pen(hover == 2 ? t.Bright : t.Border, 1.3f * Theme.Scale)) g.DrawPath(pen, path);
            }
            Gfx.FreeText(g, actionGlyph, Fonts.IconSmall, t.Text, body.X + S(16), 0);
            Gfx.FreeText(g, action, Fonts.Shape, t.Text, S(9), 0);
            g.Restore(state);
        }
    }
}
