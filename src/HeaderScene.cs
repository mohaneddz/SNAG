using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>
    /// Everything painted straight onto the window above the search field: liquid blobs, logo, slogan stickers and
    /// the spinning jack. The strip doubles as the title bar, so hovering is read from the cursor, not mouse events.
    /// </summary>
    internal class HeaderScene : IAnimated
    {
        class Sticker
        {
            public string Text;
            public float X, Y, Width, Angle;
            public readonly Spring Wobble = new Spring(0, 220f, 8f), Lift = new Spring(0, 300f, 14f);
            public bool Hovered;
        }

        readonly Form owner;
        readonly Sticker[] stickers =
        {
            new Sticker { Text = "COPY.", X = 0, Y = 0, Width = 50, Angle = -11 },
            new Sticker { Text = "KEEP.", X = 27, Y = 11, Width = 50, Angle = -13 },
            new Sticker { Text = "REPEAT.", X = 58, Y = 22, Width = 63, Angle = -12 }
        };
        readonly PuffySurface corner = new PuffySurface(), dome = new PuffySurface(), jack = new PuffySurface();
        readonly Spring jackScale = new Spring(1f, 280f, 11f), jackSpin = new Spring(0, 40f, 7f), leanX = new Spring(0, 120f, 12f), leanY = new Spring(0, 120f, 12f);
        readonly Confetti confetti = new Confetti();
        Bitmap logo;          // tinting the logo masks is slow, so the finished logo is kept while the window is visible
        bool logoPaused, logoLit;
        bool stale = true, jackHovered;
        /// <summary>Wide windows keep the search field in this strip, with the stickers beside the window buttons.</summary>
        public bool Wide;

        public HeaderScene(Form owner)
        {
            this.owner = owner;
            Motion.Add(this);
        }

        static int S(int v) { return Theme.S(v); }
        static float F(float v) { return v * Theme.Scale; }

        public static int Height { get { return S(78); } }
        Rectangle Area { get { return new Rectangle(0, 0, owner.ClientSize.Width, Height); } }
        public Rectangle LogoRect { get { return new Rectangle(S(38), S(29), S(130), S(40)); } }
        PointF JackCenter { get { return new PointF(Right - F(32), F(Wide ? 48 : 52)); } }
        public Rectangle JackRect { get { PointF c = JackCenter; int r = S(19); return new Rectangle((int)c.X - r, (int)c.Y - r, r * 2, r * 2); } }
        float Right { get { return owner.ClientSize.Width - (Wide ? F(200) : 0); } }
        float StickersLeft { get { return Math.Max(LogoRect.Right + F(4), Right - F(180)); } }
        public int StickersStart { get { return (int)StickersLeft; } }

        PointF StickerCenter(Sticker s) { return new PointF(StickersLeft + F(s.X + s.Width / 2), F((Wide ? 37 : 42) + s.Y) - s.Lift.Value * F(4)); }

        public void PokeJack()
        {
            jackSpin.Target += (float)Math.PI * 2;
            jackScale.Velocity = 9f;
            PointF c = JackCenter;
            confetti.Throw(c.X, c.Y, 22);
            foreach (Sticker s in stickers) s.Wobble.Velocity += 160f;
            Motion.Nudge();
        }

        public void PlayEntrance()
        {
            if (!Motion.Enabled) return;
            for (int i = 0; i < stickers.Length; i++) { stickers[i].Wobble.Value = 45f + i * 25f; stickers[i].Lift.Value = 5f + i * 2f; }
            jackScale.Value = 0.1f;
            jackSpin.Value = jackSpin.Target - 4f;
        }

        public void ApplyTheme() { stale = true; DropLogo(); }

        void DropLogo()
        {
            if (logo == null) return;
            logo.Dispose();
            logo = null;
        }

        public bool Step(float dt)
        {
            Point p = owner.PointToClient(Cursor.Position);
            bool inside = Area.Contains(p) && Motion.Enabled;
            foreach (Sticker s in stickers)
            {
                PointF c = StickerCenter(s);
                bool over = inside && Math.Abs(p.X - c.X) < F(s.Width / 2) && Math.Abs(p.Y - c.Y) < F(12);
                if (over && !s.Hovered) s.Wobble.Velocity += p.X > c.X ? 190f : -190f;
                s.Hovered = over;
                s.Lift.Target = over ? 1f : 0f;
            }
            bool onJack = inside && JackRect.Contains(p);
            if (onJack && !jackHovered) jackSpin.Velocity += 9f;
            jackHovered = onJack;
            jackScale.Target = onJack ? 1.16f : 1f;
            PointF j = JackCenter;
            leanY.Target = inside ? Math.Max(-0.7f, Math.Min(0.7f, (p.X - j.X) / F(120))) : 0f;
            leanX.Target = inside ? Math.Max(-0.7f, Math.Min(0.7f, (j.Y - p.Y) / F(60))) : 0f;

            bool moving = confetti.Step(dt) | jackScale.Step(dt) | jackSpin.Step(dt) | leanX.Step(dt) | leanY.Step(dt);
            foreach (Sticker s in stickers) moving |= s.Wobble.Step(dt) | s.Lift.Step(dt);
            if (moving || Motion.AmbientFrame)
            {
                stale = true;
                owner.Invalidate(Area);
            }
            return moving;
        }

        public void ReleaseGraphics()
        {
            corner.Release(); dome.Release(); jack.Release();
            DropLogo();
            confetti.Clear();
            jackScale.Snap(1); jackSpin.Snap(0); leanX.Snap(0); leanY.Snap(0);
            foreach (Sticker s in stickers) { s.Wobble.Snap(0); s.Lift.Snap(0); }
        }

        void RenderSolids(Theme t)
        {
            stale = false;
            float time = Motion.Time;
            float a = (float)Math.Sin(time * 0.9f), b = (float)Math.Sin(time * 1.3f + 1f), c = (float)Math.Cos(time * 0.7f);
            var liquid = new PuffyPose { Puff = 1f, Gloss = 0.16f, Tint = Theme.Blend(t.Deep, t.Ink, 0.12f), GlowTint = t.Bright };
            corner.RenderBlob(S(116), S(72), new[]
            {
                F(-8), F(48 + 3 * a), F(17), F(2 + 2 * b), F(18 + 2 * a), F(19), F(36 + 3 * c), F(0 + 2 * b), F(17), F(72 + 4 * a), F(-6 + 2 * c), F(15)
            }, liquid);
            dome.RenderBlob(S(104), S(48), new[]
            {
                F(42 + 2 * a), F(40 - 2 * b), F(24), F(74 + 4 * c), F(60 + 3 * a), F(14)
            }, liquid);

            int side = S(64);
            jack.RenderShape(PuffyShape.Jack, side, side, new PuffyPose
            {
                Radius = F(18.5f) * Math.Max(0.1f, jackScale.Value), StretchX = 1, StretchY = 1,
                Spin = jackSpin.Value + 0.28f + 0.16f * a, TiltX = leanX.Value + 0.22f * b, TiltY = leanY.Value + 0.3f * c,
                Puff = 1f, Gloss = 0.40f, Glow = jackHovered ? 0.6f : 0, Tint = Theme.Blend(t.Bright, t.Deep, 0.35f), GlowTint = t.Bright
            });
        }

        public void Paint(Graphics g, bool paused, bool logoHovered)
        {
            Theme t = Theme.Current;
            if (stale || !jack.Ready) RenderSolids(t);
            corner.Draw(g, 0, 0);
            float w = owner.ClientSize.Width;
            if (!Wide) dome.Draw(g, Math.Min(w * 0.42f, StickersLeft - F(24)), Height - S(46));
            if (logo == null || logoPaused != paused || logoLit != logoHovered)
            {
                DropLogo();
                logoPaused = paused; logoLit = logoHovered;
                logo = new Bitmap(LogoRect.Width, LogoRect.Bottom, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics lg = Graphics.FromImage(logo))
                {
                    lg.TranslateTransform(-LogoRect.X, 0);
                    PaintLogo(lg, t, paused, logoHovered);
                }
            }
            g.DrawImage(logo, LogoRect.X, 0, logo.Width, logo.Height);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color[] fills = { t.Cream, Theme.Blend(t.Bright, Color.White, 0.12f), Theme.Blend(t.Hot, Color.White, t.Dark ? 0.08f : 0.35f) };
            for (int i = 0; i < stickers.Length; i++) PaintSticker(g, t, stickers[i], fills[i], i);
            PointF j = JackCenter;
            jack.DrawCentered(g, j.X, j.Y + Motion.Energy * F(1.5f) * (float)Math.Sin(Motion.Time * 1.7f));
            confetti.Paint(g, t);
        }

        void PaintSticker(Graphics g, Theme t, Sticker s, Color fill, int index)
        {
            PointF c = StickerCenter(s);
            GraphicsState state = g.Save();
            g.TranslateTransform(c.X, c.Y);
            g.RotateTransform(s.Angle + s.Wobble.Value + Motion.Energy * 1.6f * (float)Math.Sin(Motion.Time * 1.5f + index));
            float scale = 1f + 0.10f * s.Lift.Value;
            g.ScaleTransform(scale, scale);
            var r = new RectangleF(-F(s.Width / 2), -F(9.5f), F(s.Width), F(19));
            using (var shadow = Gfx.Round(new RectangleF(r.X + F(1), r.Y + F(2.5f), r.Width, r.Height), F(4)))
            using (var b = new SolidBrush(Color.FromArgb(110, t.Ink))) g.FillPath(b, shadow);
            using (var body = Gfx.Round(r, F(4)))
            using (var b = new SolidBrush(fill)) g.FillPath(b, body);
            Gfx.FreeText(g, s.Text, Fonts.Sticker, t.Ink, 0, F(0.5f));
            g.Restore(state);
        }

        void PaintLogo(Graphics g, Theme t, bool paused, bool hovered)
        {
            Rectangle r = LogoRect;
            Color main = paused ? t.SubText : t.Dark ? t.Cream : t.Text;
            Color accent = paused ? t.Track : t.Accent;
            if (hovered) main = Theme.Blend(main, t.Bright, 0.35f);
            int mark = S(30);
            SnagLogo.Draw(g, new Rectangle(r.X, r.Y - S(3), mark, mark), main, accent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            SizeF name = Gfx.FreeSize(g, "SNAG", Fonts.Logo);
            float x = r.X + mark + F(4);
            Gfx.FreeText(g, "SNAG", Fonts.Logo, main, x + name.Width / 2, r.Y + F(12));
            Gfx.FreeText(g, "TM", Fonts.Tiny, main, x + name.Width + F(5), r.Y + F(4));
            string caption = paused ? "CAPTURE PAUSED" : "CLIPBOARD MANAGER";
            float left = r.X + F(3), step = (x + name.Width - left) / caption.Length;
            for (int i = 0; i < caption.Length; i++)
                Gfx.FreeText(g, caption.Substring(i, 1), Fonts.Tiny, paused ? t.Danger : Theme.Blend(t.Accent, t.Text, 0.3f), left + step * (i + 0.5f), r.Y + F(33));
        }
    }
}
