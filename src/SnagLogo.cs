using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SmartClipboard
{
    /// <summary>
    /// Vector renderer for the SNAG logo that dynamically adapts to the active theme
    /// (primary = Theme.Text, accent = Theme.Accent, or dimmed grayscale when paused).
    /// </summary>
    internal static class SnagLogo
    {
        public static void Draw(Graphics g, Rectangle bounds, Color primary, Color accent, bool withDarkTile = false)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (withDarkTile)
            {
                int rad = Math.Max(2, bounds.Width / 5);
                Gfx.FillRound(g, Color.FromArgb(20, 20, 24), bounds, rad);
            }

            float side = Math.Min(bounds.Width, bounds.Height);
            float pad = withDarkTile ? side * 0.12f : 0f;
            float drawSide = side - pad * 2f;
            float scale = drawSide / 320f;
            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;

            // Map SVG coordinates (96..416 -> centered at 256,256) into bounds
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(scale, scale);

            DrawHalf(g, primary);
            g.RotateTransform(180f);
            DrawHalf(g, accent);

            g.Restore(state);
        }

        static void DrawHalf(Graphics g, Color color)
        {
            // All coordinates relative to center (256, 256)
            using (var b = new SolidBrush(color))
            {
                // 1. Top curved S-hook
                using (var hook = new GraphicsPath())
                {
                    hook.AddLine(122f, -122f, -10f, -122f);
                    hook.AddBezier(-10f, -122f, -90f, -122f, -128f, -80f, -128f, -30f);
                    hook.AddBezier(-128f, -30f, -128f, 12f, -98f, 38f, -50f, 40f);
                    hook.AddBezier(-50f, 40f, -62f, 20f, -64f, -4f, -56f, -24f);
                    hook.AddBezier(-56f, -24f, -47f, -46f, -26f, -58f, 4f, -58f);
                    hook.AddLine(4f, -58f, 92f, -58f);
                    hook.CloseFigure();
                    g.FillPath(b, hook);
                }

                // 2. Upper-left interlocking clasp
                using (var clasp = new GraphicsPath())
                {
                    clasp.AddBezier(-12f, -42f, -4f, -50f, 10f, -50f, 18f, -42f);
                    clasp.AddLine(18f, -42f, 28f, -32f);
                    clasp.AddLine(28f, -32f, -2f, -2f);
                    clasp.AddBezier(-2f, -2f, -8f, 4f, -8f, 14f, -2f, 20f);
                    clasp.AddLine(-2f, 20f, -12f, 30f);
                    clasp.AddLine(-12f, 30f, -34f, 8f);
                    clasp.AddBezier(-34f, 8f, -42f, 0f, -42f, -12f, -34f, -20f);
                    clasp.CloseFigure();
                    g.FillPath(b, clasp);
                }

                // 3. Bottom-left spark droplets
                using (var d1 = new GraphicsPath())
                {
                    d1.AddLine(-48f, 42f, -80f, 52f);
                    d1.AddBezier(-80f, 52f, -88f, 54f, -90f, 64f, -82f, 67f);
                    d1.AddBezier(-82f, 67f, -77f, 69f, -72f, 67f, -66f, 62f);
                    d1.AddLine(-66f, 62f, -42f, 46f);
                    d1.CloseFigure();
                    g.FillPath(b, d1);
                }

                using (var d2 = new GraphicsPath())
                {
                    d2.AddLine(-34f, 56f, -52f, 78f);
                    d2.AddBezier(-52f, 78f, -57f, 84f, -50f, 93f, -42f, 89f);
                    d2.AddBezier(-42f, 89f, -37f, 86f, -34f, 80f, -30f, 72f);
                    d2.AddLine(-30f, 72f, -28f, 59f);
                    d2.CloseFigure();
                    g.FillPath(b, d2);
                }
            }
        }

        public static Bitmap RenderBitmap(int size, Color primary, Color accent, bool withDarkTile = false)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                Draw(g, new Rectangle(0, 0, size, size), primary, accent, withDarkTile);
            }
            return bmp;
        }

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);

        public static Icon RenderIcon(int size, Color primary, Color accent, bool withDarkTile = true)
        {
            using (Bitmap bmp = RenderBitmap(size, primary, accent, withDarkTile))
            {
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(hIcon))
                        return (Icon)tmp.Clone();
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }
    }
}
