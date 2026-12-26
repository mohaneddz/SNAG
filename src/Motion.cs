using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>Something drawn frame by frame. Step returns true while it still needs more frames.</summary>
    internal interface IAnimated
    {
        bool Step(float dt);
        /// <summary>Frees every cached bitmap. Called when the window hides; the next paint rebuilds them.</summary>
        void ReleaseGraphics();
    }

    /// <summary>
    /// The one clock behind every animation. It only ticks while the window is visible and something is moving:
    /// ambient motion winds down a few seconds after the pointer leaves, and hiding the window stops it outright.
    /// </summary>
    internal static class Motion
    {
        const float LingerSeconds = 10f;

        static readonly List<IAnimated> actors = new List<IAnimated>();
        // Windows rounds timers up to its 15.6 ms tick; asking for 15 often lands on the tick after, so ask for less.
        static readonly Timer timer = new Timer { Interval = 10 };
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static double lastTick, lastNudge;
        static bool running, wanted = true, systemAllows = true;
        static int frame;

        /// <summary>Clock for looping motion. Slows to a stop together with Energy, so loops never freeze mid-jump.</summary>
        public static float Time { get; private set; }
        public static float Energy { get; private set; }
        public static bool Running { get { return running; } }
        public static bool Enabled { get { return wanted && systemAllows; } }

        /// <summary>Looping motion runs at half rate; springs run at full rate.</summary>
        public static bool AmbientFrame { get { return (frame & 1) == 0 && Energy > 0; } }

        static Motion() { timer.Tick += (s, e) => Tick(); }

        public static void Add(IAnimated actor) { actors.Add(actor); }

        public static void Configure(bool enabled)
        {
            wanted = enabled;
            int allowed = 1;
            if (SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, ref allowed, 0)) systemAllows = allowed != 0;
            Nudge();
        }

        /// <summary>Keeps ambient motion alive for a while longer; called on any input.</summary>
        public static void Nudge()
        {
            lastNudge = clock.Elapsed.TotalSeconds;
            Wake();
        }

        public static void Wake()
        {
            if (!running || timer.Enabled) return;
            lastTick = clock.Elapsed.TotalSeconds;
            timer.Start();
        }

        public static void Resume()
        {
            running = true;
            Energy = Enabled ? 1f : 0f;
            Nudge();
        }

        public static void Suspend()
        {
            running = false;
            timer.Stop();
            foreach (IAnimated a in actors) a.ReleaseGraphics();
        }

        static void Tick()
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.05, now - lastTick);
            lastTick = now;
            bool lively = Enabled && now - lastNudge < LingerSeconds;
            Energy = Math.Max(0f, Math.Min(1f, Energy + (lively ? dt * 3f : -dt * 0.8f)));
            Time += dt * Energy;
            frame++;
            bool busy = Energy > 0;
            for (int i = 0; i < actors.Count; i++) busy |= actors[i].Step(dt);
            if (!busy) timer.Stop();
        }

        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int param, ref int value, int update);
    }

    /// <summary>Damped spring. Low damping overshoots, which is where the bounce comes from.</summary>
    internal class Spring
    {
        public float Value, Target, Velocity;
        readonly float stiffness, damping;

        public Spring(float value, float stiffness = 260f, float damping = 16f)
        {
            Value = Target = value;
            this.stiffness = stiffness;
            this.damping = damping;
        }

        /// <summary>Advances the spring; false once it has settled on its target.</summary>
        public bool Step(float dt)
        {
            if (Value == Target && Velocity == 0) return false;
            if (!Motion.Enabled) { Value = Target; Velocity = 0; return true; }
            const int Substeps = 4;
            float h = dt / Substeps;
            for (int i = 0; i < Substeps; i++)
            {
                Velocity += ((Target - Value) * stiffness - Velocity * damping) * h;
                Value += Velocity * h;
            }
            float tolerance = 0.002f * Math.Max(1f, Math.Abs(Target));
            if (Math.Abs(Target - Value) < tolerance && Math.Abs(Velocity) < tolerance * 20f) { Value = Target; Velocity = 0; }
            return true;
        }

        public void Snap(float value) { Value = Target = value; Velocity = 0; }
    }

    /// <summary>Confetti thrown from a point when something is copied or poked.</summary>
    internal class Confetti
    {
        struct Piece { public float X, Y, Vx, Vy, Angle, Spin, Size, Life; public int Tint; public bool Bar; }

        static readonly Random random = new Random();
        readonly List<Piece> pieces = new List<Piece>();

        public void Throw(float x, float y, int count)
        {
            if (!Motion.Enabled) return;
            for (int i = 0; i < count; i++)
            {
                double a = random.NextDouble() * Math.PI * 2;
                float speed = Theme.Scale * (90 + 210 * (float)random.NextDouble());
                pieces.Add(new Piece
                {
                    X = x, Y = y,
                    Vx = (float)Math.Cos(a) * speed, Vy = (float)Math.Sin(a) * speed - Theme.Scale * 110,
                    Angle = random.Next(360), Spin = random.Next(-600, 600),
                    Size = Theme.Scale * (4 + 5 * (float)random.NextDouble()),
                    Life = 1f, Tint = i % 4, Bar = i % 3 != 0
                });
            }
            Motion.Wake();
        }

        public bool Step(float dt)
        {
            if (pieces.Count == 0) return false;
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                Piece p = pieces[i];
                p.Life -= dt * 1.5f;
                if (p.Life <= 0) { pieces.RemoveAt(i); continue; }
                p.Vy += Theme.Scale * 620 * dt;
                p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Angle += p.Spin * dt;
                pieces[i] = p;
            }
            return true;
        }

        public void Clear() { pieces.Clear(); }

        public void Paint(Graphics g, Theme t)
        {
            if (pieces.Count == 0) return;
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color[] tints = { t.Bright, t.Hot, t.Cream, t.Deep };
            foreach (Piece p in pieces)
            {
                float size = p.Size * Math.Min(1f, p.Life * 2.5f);
                Matrix before = g.Transform;
                g.TranslateTransform(p.X, p.Y);
                g.RotateTransform(p.Angle);
                using (var b = new SolidBrush(tints[p.Tint]))
                {
                    if (p.Bar) g.FillRectangle(b, -size, -size * 0.32f, size * 2, size * 0.64f);
                    else g.FillEllipse(b, -size * 0.6f, -size * 0.6f, size * 1.2f, size * 1.2f);
                }
                g.Transform = before;
                before.Dispose();
            }
            g.Restore(state);
        }
    }
}
