using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    internal enum AppMode { Clipboard, Emoji, Kaomoji, Symbols, Gifs, Fancy }

    /// <summary>The six modes as puffy 3D shapes that lean towards the pointer, squash when pressed and hop when picked.</summary>
    internal class ModeBar : FlatControl, IAnimated
    {
        class Tab
        {
            public string Label, Icon;
            public bool IconIsText;
            public PuffyShape Shape;
            public float StretchX = 1f, StretchY = 1f, LabelDrop;
            public readonly PuffySurface Surface = new PuffySurface();
            public readonly Spring Scale = new Spring(1f, 300f, 13f), LeanX = new Spring(0, 140f, 13f), LeanY = new Spring(0, 140f, 13f),
                Spin = new Spring(0, 150f, 11f), Hop = new Spring(0, 260f, 12f), Lit = new Spring(0, 200f, 20f);
            public bool Stale = true;
        }

        readonly Tab[] tabs =
        {
            new Tab { Label = "Clips", Icon = Glyphs.Paste, Shape = PuffyShape.Pebble, StretchX = 1.16f, StretchY = 0.90f },
            new Tab { Label = "Emoji", Icon = Glyphs.Emoji, Shape = PuffyShape.Star, StretchX = 1.05f, StretchY = 1.05f, LabelDrop = 0.04f },
            new Tab { Label = "Kaomoji", Icon = "(\u30C4)", IconIsText = true, Shape = PuffyShape.Flower, StretchX = 1.04f, StretchY = 1.02f },
            new Tab { Label = "Symbols", Icon = "\u03A9", IconIsText = true, Shape = PuffyShape.Squircle, StretchX = 1.02f, StretchY = 0.98f },
            new Tab { Label = "GIFs", Icon = Glyphs.Play, Shape = PuffyShape.Triangle, StretchX = 0.98f, StretchY = 0.96f },
            new Tab { Label = "Fancy", Icon = "Aa", IconIsText = true, Shape = PuffyShape.Circle }
        };

        public AppMode Selected = AppMode.Clipboard;
        public event Action Changed;
        readonly Confetti confetti = new Confetti();
        int hover = -1, pressed = -1;

        public ModeBar()
        {
            tabs[0].Lit.Snap(1);
            tabs[0].Scale.Snap(ScaleOf(0));
            Motion.Add(this);
        }

        public void Select(AppMode mode)
        {
            if (Selected == mode) return;
            Selected = mode;
            Tab t = tabs[(int)mode];
            t.Hop.Velocity = -9f;
            t.Spin.Velocity = mode == AppMode.Clipboard || mode == AppMode.Symbols ? 5f : 12f;
            Retarget();
            if (Changed != null) Changed();
        }

        public void Cycle(int dir)
        {
            Select((AppMode)(((int)Selected + dir + tabs.Length) % tabs.Length));
        }

        /// <summary>Tabs tumble in one after another when the window opens.</summary>
        public void PlayEntrance()
        {
            if (!Motion.Enabled) return;
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].Scale.Value = 0.25f - i * 0.12f;
                tabs[i].Spin.Value = -1.2f - i * 0.25f;
            }
            Retarget();
        }

        float ScaleOf(int i)
        {
            return (i == (int)Selected ? 1.07f : 0.97f) + (i == hover ? 0.07f : 0) - (i == pressed ? 0.20f : 0);
        }

        void Retarget()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].Scale.Target = ScaleOf(i);
                tabs[i].Lit.Target = i == (int)Selected ? 1f : i == hover ? 0.45f : 0f;
            }
            Motion.Wake();
            Invalidate();
        }

        // ---------- geometry ----------

        float SlotWidth { get { return Math.Min(S(104), (Width - S(32)) / (float)tabs.Length); } }
        float SlotLeft { get { return (Width - SlotWidth * tabs.Length) / 2f + S(4); } }
        float Radius { get { return Math.Min(SlotWidth * 0.475f, Height * 0.385f); } }
        PointF Center(int i) { return new PointF(SlotLeft + SlotWidth * (i + 0.5f), Height / 2f); }

        int HitTest(Point p)
        {
            int i = (int)Math.Floor((p.X - SlotLeft) / SlotWidth);
            return i >= 0 && i < tabs.Length && p.Y >= 0 && p.Y < Height ? i : -1;
        }

        // ---------- motion ----------

        public bool Step(float dt)
        {
            bool moving = confetti.Step(dt), ambient = Motion.AmbientFrame;
            Point p = PointToClient(Cursor.Position);
            bool near = Motion.Enabled && p.Y > -S(60) && p.Y < Height + S(60) && p.X > -S(40) && p.X < Width + S(40);
            for (int i = 0; i < tabs.Length; i++)
            {
                Tab t = tabs[i];
                PointF c = Center(i);
                float reach = near ? Math.Max(0f, 1f - Math.Abs(p.X - c.X) / S(150)) : 0f;
                t.LeanY.Target = reach * Clamp((p.X - c.X) / S(55));
                t.LeanX.Target = reach * -Clamp((p.Y - c.Y) / S(55));
                bool posed = t.Scale.Step(dt) | t.LeanX.Step(dt) | t.LeanY.Step(dt) | t.Spin.Step(dt) | t.Lit.Step(dt);
                if (posed || (ambient && i == (int)Selected)) t.Stale = true;
                moving |= posed | t.Hop.Step(dt);
            }
            if (moving || ambient) Invalidate();
            return moving;
        }

        static float Clamp(float v) { return Math.Max(-0.6f, Math.Min(0.6f, v)); }

        public void ReleaseGraphics()
        {
            hover = pressed = -1;
            confetti.Clear();
            for (int i = 0; i < tabs.Length; i++)
            {
                Tab t = tabs[i];
                t.Surface.Release();
                t.LeanX.Snap(0); t.LeanY.Snap(0); t.Spin.Snap(0); t.Hop.Snap(0);
                t.Scale.Snap(ScaleOf(i));
                t.Lit.Snap(i == (int)Selected ? 1f : 0f);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ApplyTheme(); }

        public void ApplyTheme()
        {
            foreach (Tab t in tabs) t.Stale = true;
            Invalidate();
        }

        // ---------- mouse ----------

        void SetHover(int i)
        {
            if (i == hover) return;
            hover = i;
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            if (i >= 0) tabs[i].Spin.Velocity += i % 2 == 0 ? 2.6f : -2.6f;
            Retarget();
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); SetHover(HitTest(e.Location)); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHover(-1); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = HitTest(e.Location);
            Retarget();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int i = HitTest(e.Location), down = pressed;
            pressed = -1;
            Retarget();
            if (e.Button != MouseButtons.Left || i < 0 || i != down) return;
            PointF c = Center(i);
            confetti.Throw(c.X, c.Y, 14);
            if (i == (int)Selected) tabs[i].Spin.Velocity = 16f; // poking the current one just makes it dance
            else Select((AppMode)i);
        }

        // ---------- painting ----------

        Color TintOf(int i, Theme t)
        {
            switch ((AppMode)i)
            {
                case AppMode.Clipboard: return Theme.Blend(t.Deep, t.Bright, 0.22f);
                case AppMode.Emoji: return Theme.Blend(t.Bright, Color.White, 0.72f);
                case AppMode.Symbols: return Theme.Blend(t.Hot, t.Deep, 0.18f);
                case AppMode.Kaomoji: return Theme.Blend(t.Deep, t.Ink, 0.24f);
                default: return Theme.Blend(t.Deep, t.Ink, 0.10f);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.Bg);
            float radius = Radius, lettering = Math.Max(1f, radius / S(29)); // tall bars get bigger labels too
            int side = (int)Math.Ceiling(radius * 1.2f + S(9)) * 2;
            for (int i = 0; i < tabs.Length; i++)
            {
                Tab tab = tabs[i];
                bool selected = i == (int)Selected;
                PointF c = Center(i);
                float bob = Motion.Energy * (float)Math.Sin(Motion.Time * 1.9f + i * 1.1f);
                float y = c.Y + tab.Hop.Value * S(14) + bob * S(2);
                float sway = selected ? Motion.Energy * 0.10f * (float)Math.Sin(Motion.Time * 2.3f) : 0;
                float scale = Math.Max(0.05f, tab.Scale.Value);
                Color tint = TintOf(i, t);
                if (tab.Stale || !tab.Surface.Ready)
                {
                    tab.Stale = false;
                    tab.Surface.RenderShape(tab.Shape, side, side, new PuffyPose
                    {
                        Radius = radius * scale, StretchX = tab.StretchX, StretchY = tab.StretchY,
                        Spin = tab.Spin.Value * 0.22f + sway * 0.5f,
                        TiltX = tab.LeanX.Value + sway, TiltY = tab.LeanY.Value + sway * 1.6f,
                        Puff = 0.55f, Gloss = 0.40f, Glow = 0.75f * tab.Lit.Value, Tint = tint, GlowTint = Theme.Blend(t.Bright, tint, 0.25f)
                    });
                }
                if (selected) PaintSparks(g, t, c.X, y, radius * scale, tab);
                tab.Surface.DrawCentered(g, c.X, y);

                Color ink = Theme.Luma(tint) > 0.62 ? t.Ink : Color.White;
                GraphicsState state = g.Save();
                g.TranslateTransform(c.X + tab.LeanY.Value * S(5), y - tab.LeanX.Value * S(5) + tab.LabelDrop * radius);
                g.ScaleTransform(scale * lettering, scale * lettering);
                g.RotateTransform(tab.Spin.Value * 6f);
                Gfx.FreeText(g, tab.Icon, tab.IconIsText ? Fonts.Card : Fonts.ShapeIcon, ink, 0, -radius * 0.27f / lettering);
                Gfx.FreeText(g, tab.Label, Fonts.Shape, ink, 0, radius * 0.27f / lettering);
                g.Restore(state);
            }
            confetti.Paint(g, t);
        }

        /// <summary>Three little strokes off the top left corner of the current tab.</summary>
        static void PaintSparks(Graphics g, Theme t, float x, float y, float radius, Tab tab)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int k = 0; k < 3; k++)
            {
                double a = Math.PI * (1.10 + k * 0.105);
                float pulse = 1f + 0.35f * Motion.Energy * (float)Math.Sin(Motion.Time * 6f + k * 1.3f);
                float from = radius * (tab.StretchX > 1.1f ? 1.17f : 1.10f), to = from + S(k == 1 ? 9 : 6) * pulse * Math.Max(0, tab.Lit.Value);
                float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
                using (var pen = new Pen(Theme.Blend(t.Bright, Color.White, 0.45f), S(3)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, x + cos * from, y + sin * from, x + cos * to, y + sin * to);
            }
            g.SmoothingMode = SmoothingMode.None;
        }
    }
}
