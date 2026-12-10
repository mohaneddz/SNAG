using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace SmartClipboard
{
    /// <summary>
    /// Renders the exact SNAG logo from embedded dual-layer alpha masks (primary + accent),
    /// dynamically tinted in real time to match the active theme and accent color.
    /// </summary>
    internal static class SnagLogo
    {
        static Bitmap primaryMask, accentMask;
        static bool loaded;

        static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            primaryMask = LoadResourceBitmap("SmartClipboard.snag-primary.png");
            accentMask = LoadResourceBitmap("SmartClipboard.snag-accent.png");
        }

        static Bitmap LoadResourceBitmap(string resName)
        {
            try
            {
                using (Stream s = typeof(SnagLogo).Assembly.GetManifestResourceStream(resName))
                {
                    if (s == null) return null;
                    using (var img = Image.FromStream(s))
                        return new Bitmap(img);
                }
            }
            catch { return null; }
        }

        public static void Draw(Graphics g, Rectangle bounds, Color primary, Color accent, bool withDarkTile = false)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            EnsureLoaded();
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (withDarkTile)
            {
                int rad = Math.Max(2, bounds.Width / 5);
                Gfx.FillRound(g, Color.FromArgb(18, 18, 22), bounds, rad);
            }

            int pad = withDarkTile ? Math.Max(2, (int)Math.Round(bounds.Width * 0.10)) : 0;
            var dst = new Rectangle(bounds.X + pad, bounds.Y + pad, Math.Max(1, bounds.Width - pad * 2), Math.Max(1, bounds.Height - pad * 2));

            if (primaryMask != null) DrawTinted(g, primaryMask, dst, primary);
            if (accentMask != null) DrawTinted(g, accentMask, dst, accent);

            g.Restore(state);
        }

        static void DrawTinted(Graphics g, Bitmap mask, Rectangle dst, Color color)
        {
            using (var ia = new ImageAttributes())
            {
                var cm = new ColorMatrix(new[]
                {
                    new[] { color.R / 255f, 0f, 0f, 0f, 0f },
                    new[] { 0f, color.G / 255f, 0f, 0f, 0f },
                    new[] { 0f, 0f, color.B / 255f, 0f, 0f },
                    new[] { 0f, 0f, 0f, color.A / 255f, 0f },
                    new[] { 0f, 0f, 0f, 0f, 1f }
                });
                ia.SetColorMatrix(cm);
                g.DrawImage(mask, dst, 0, 0, mask.Width, mask.Height, GraphicsUnit.Pixel, ia);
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
