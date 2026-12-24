using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SmartClipboard
{
    internal enum PuffyShape { Pebble, Star, Flower, Squircle, Triangle, Circle, Jack }

    /// <summary>How a puffy solid is posed and lit for one frame.</summary>
    internal struct PuffyPose
    {
        public float Radius;          // pixels
        public float StretchX, StretchY;
        public float Spin;            // radians, in the screen plane
        public float TiltX, TiltY;    // radians, leaning towards the pointer
        public float Puff;            // 0.5 = flat top with soft edges, 1 = balloon
        public float Glow;            // halo strength around the outline
        public float Gloss;           // strength of the specular highlight
        public Color Tint, GlowTint;
    }

    /// <summary>
    /// Software renderer for the inflated 3D shapes. Every pixel gets a height on the solid, a surface normal from it,
    /// and diffuse, rim and specular light. Buffers exist only while the window is visible.
    /// </summary>
    internal class PuffySurface
    {
        const int Steps = 512;
        static readonly float[][] outlines = new float[7][];

        // Scratch space shared by every surface; painting is single threaded and only the finished bitmaps are kept.
        static int[] pixels;
        static float[] rho;      // 0 at the middle of the solid, 1 on its outline

        Bitmap bitmap;
        int width, height;

        public bool Ready { get { return bitmap != null; } }

        public void Release()
        {
            pixels = null;
            rho = null;
            if (bitmap == null) return;
            bitmap.Dispose();
            bitmap = null;
            width = height = 0;
        }

        void Ensure(int w, int h)
        {
            if (pixels == null || pixels.Length < w * h)
            {
                pixels = new int[w * h];
                rho = new float[w * h];
            }
            if (bitmap != null && w == width && h == height) return;
            if (bitmap != null) bitmap.Dispose();
            width = w; height = h;
            bitmap = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        }

        void Upload()
        {
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(pixels, 0, data.Scan0, width * height);
            bitmap.UnlockBits(data);
        }

        public void Draw(Graphics g, float x, float y)
        {
            if (bitmap == null) return;
            g.DrawImage(bitmap, (int)Math.Round(x), (int)Math.Round(y), width, height);
        }

        public void DrawCentered(Graphics g, float x, float y) { Draw(g, x - width / 2f, y - height / 2f); }

        public void RenderShape(PuffyShape shape, int w, int h, PuffyPose pose)
        {
            Ensure(w, h);
            float[] outline = Outline(shape);
            float cx = w / 2f, cy = h / 2f;
            float invX = 1f / (pose.Radius * pose.StretchX * (float)Math.Cos(pose.TiltY));
            float invY = 1f / (pose.Radius * pose.StretchY * (float)Math.Cos(pose.TiltX));
            float cos = (float)Math.Cos(-pose.Spin), sin = (float)Math.Sin(-pose.Spin);
            const float ToStep = (float)(Steps / (Math.PI * 2));
            int i = 0;
            for (int y = 0; y < h; y++)
            {
                float py = (y + 0.5f - cy) * invY;
                for (int x = 0; x < w; x++)
                {
                    float px = (x + 0.5f - cx) * invX;
                    float rx = px * cos - py * sin, ry = px * sin + py * cos;
                    float at = ((float)Math.Atan2(ry, rx) + (float)Math.PI) * ToStep;
                    int a = (int)at;
                    float edge = outline[a % Steps] + (outline[(a + 1) % Steps] - outline[a % Steps]) * (at - a);
                    rho[i++] = (float)Math.Sqrt(rx * rx + ry * ry) / edge;
                }
            }
            Shade(pose);
            Upload();
        }

        /// <summary>Merges circles (x, y, radius triples, in pixels) into one liquid blob.</summary>
        public void RenderBlob(int w, int h, float[] circles, PuffyPose pose)
        {
            Ensure(w, h);
            int i = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float sum = 0.0001f;
                    for (int c = 0; c < circles.Length; c += 3)
                    {
                        float dx = x - circles[c], dy = y - circles[c + 1], d2 = dx * dx + dy * dy + 0.01f;
                        sum += circles[c + 2] * circles[c + 2] / d2;
                    }
                    rho[i++] = 1f / (float)Math.Sqrt(sum);
                }
            Shade(pose);
            Upload();
        }

        /// <summary>Round-ended bars (start, end and radius in pixels, five numbers each) on one surface.</summary>
        public void RenderBars(int w, int h, float[] bars, PuffyPose pose)
        {
            Ensure(w, h);
            int i = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float nearest = float.MaxValue;
                    for (int b = 0; b < bars.Length; b += 5)
                    {
                        float ax = x + 0.5f - bars[b], ay = y + 0.5f - bars[b + 1], bx = bars[b + 2] - bars[b], by = bars[b + 3] - bars[b + 1];
                        float along = Math.Max(0f, Math.Min(1f, (ax * bx + ay * by) / (bx * bx + by * by + 0.001f)));
                        float dx = ax - bx * along, dy = ay - by * along;
                        nearest = Math.Min(nearest, (float)Math.Sqrt(dx * dx + dy * dy) / Math.Max(0.1f, bars[b + 4]));
                    }
                    rho[i++] = nearest;
                }
            Shade(pose);
            Upload();
        }

        void Shade(PuffyPose pose)
        {
            int w = width, h = height;
            float br = pose.Tint.R, bg = pose.Tint.G, bb = pose.Tint.B;
            float leanX = (float)Math.Sin(pose.TiltY), leanY = -(float)Math.Sin(pose.TiltX);
            float glowReach = 9f * Theme.Scale;
            Color halo = pose.GlowTint;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float d = rho[i];
                    if (d > 2.2f) { pixels[i] = 0; continue; }
                    float gx = (rho[x < w - 1 ? i + 1 : i] - rho[x > 0 ? i - 1 : i]) * (x > 0 && x < w - 1 ? 0.5f : 1f);
                    float gy = (rho[y < h - 1 ? i + w : i] - rho[y > 0 ? i - w : i]) * (y > 0 && y < h - 1 ? 0.5f : 1f);
                    float slope = (float)Math.Sqrt(gx * gx + gy * gy) + 1e-6f;
                    float outside = (d - 1f) / slope;   // signed distance to the outline in pixels
                    float cover = 0.5f - outside;
                    if (cover <= 0)
                    {
                        float fall = pose.Glow <= 0 ? 0 : 1f - outside / glowReach;
                        pixels[i] = fall <= 0 ? 0 : Premultiply(halo.R, halo.G, halo.B, fall * fall * pose.Glow);
                        continue;
                    }
                    if (cover > 1) cover = 1;

                    float r = d < 1 ? d : 1f;
                    float bulge = pose.Puff >= 1f ? r : r * r * (pose.Puff * r + (1f - pose.Puff) * r * r);
                    float lift = bulge / (float)Math.Sqrt(1.06f - r * r);
                    float nx = gx / slope * lift + leanX, ny = gy / slope * lift + leanY;
                    float inv = 1f / (float)Math.Sqrt(nx * nx + ny * ny + 1f);
                    nx *= inv; ny *= inv;
                    float nz = inv;

                    float key = nx * -0.42f + ny * -0.62f + nz * 0.66f;
                    if (key < 0) key = 0;
                    float half = nx * -0.24f + ny * -0.36f + nz * 0.90f;
                    float s = half * half; s *= s; s *= s; s *= s; s *= s;
                    float spec = half > 0 ? s * pose.Gloss : 0;
                    float rim = (1f - nz) * (1f - nz) * (0.35f + 0.9f * Math.Max(0f, ny * 0.8f + nx * 0.3f));

                    float cr, cg, cb;
                    if (key < 0.66f)
                    {
                        float k = 0.38f + 0.62f * (key / 0.66f);
                        cr = br * k; cg = bg * k; cb = bb * (0.12f + 0.88f * k);
                    }
                    else
                    {
                        float k = (key - 0.66f) * 1.25f;
                        cr = br + (255 - br) * k; cg = bg + (255 - bg) * k; cb = bb + (255 - bb) * k;
                    }
                    cr += (halo.R - cr) * Math.Min(1f, rim) + 255 * spec;
                    cg += (halo.G - cg) * Math.Min(1f, rim) + 255 * spec;
                    cb += (halo.B - cb) * Math.Min(1f, rim) + 255 * spec;
                    if (cover < 1 && pose.Glow > 0)
                    {
                        // Blend the antialiased edge into the halo instead of into nothing.
                        float under = pose.Glow * (1 - cover);
                        pixels[i] = Premultiply((cr * cover + halo.R * under) / (cover + under), (cg * cover + halo.G * under) / (cover + under),
                            (cb * cover + halo.B * under) / (cover + under), Math.Min(1f, cover + under));
                    }
                    else pixels[i] = Premultiply(cr, cg, cb, cover);
                }
        }

        static int Premultiply(float r, float g, float b, float a)
        {
            if (r > 255) r = 255; if (g > 255) g = 255; if (b > 255) b = 255;
            return (int)(a * 255) << 24 | (int)(r * a) << 16 | (int)(g * a) << 8 | (int)(b * a);
        }

        // ---------- outlines ----------

        /// <summary>Distance from the center to the outline for each angle, starting at -180 degrees.</summary>
        static float[] Outline(PuffyShape shape)
        {
            float[] o = outlines[(int)shape];
            if (o != null) return o;
            o = new float[Steps];
            for (int i = 0; i < Steps; i++)
            {
                double a = i * Math.PI * 2 / Steps - Math.PI;
                o[i] = OutlineAt(shape, a);
            }
            outlines[(int)shape] = o;
            return o;
        }

        static float OutlineAt(PuffyShape shape, double a)
        {
            switch (shape)
            {
                case PuffyShape.Pebble: return Superellipse(a, 2.7) * (1f + 0.025f * (float)Math.Cos(a * 3 + 0.6));
                case PuffyShape.Squircle: return Superellipse(a, 4.2) * 0.93f;
                case PuffyShape.Flower: return 0.90f + 0.12f * (float)Math.Pow(Math.Abs(Math.Cos(a * 4)), 0.7);
                case PuffyShape.Jack: return 0.78f + 0.27f * (float)Math.Cos(a * 4 + Math.PI);
                case PuffyShape.Star: return RoundedPolygon(a, 5, 1.0, 0.66, 0.17, -Math.PI / 2);
                case PuffyShape.Triangle: return RoundedPolygon(a, 3, 0.95, 0, 0.30, 0);
                default: return 1f;
            }
        }

        static float Superellipse(double a, double power)
        {
            return (float)Math.Pow(Math.Pow(Math.Abs(Math.Cos(a)), power) + Math.Pow(Math.Abs(Math.Sin(a)), power), -1 / power);
        }

        /// <summary>Casts a ray inwards until it is within "rounding" of the polygon; inner radius 0 gives a plain polygon.</summary>
        static float RoundedPolygon(double a, int corners, double outer, double inner, double rounding, double start)
        {
            int n = inner > 0 ? corners * 2 : corners;
            var points = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                double pa = start + i * Math.PI * 2 / n;
                double r = inner > 0 && i % 2 == 1 ? inner : outer;
                points[i] = new PointF((float)(Math.Cos(pa) * r), (float)(Math.Sin(pa) * r));
            }
            double dx = Math.Cos(a), dy = Math.Sin(a);
            for (double t = 1.6; t > 0; t -= 0.004)
            {
                double x = dx * t, y = dy * t;
                bool inside = false;
                double nearest = double.MaxValue;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    PointF p = points[i], q = points[j];
                    if ((p.Y > y) != (q.Y > y) && x < (q.X - p.X) * (y - p.Y) / (q.Y - p.Y) + p.X) inside = !inside;
                    double ex = q.X - p.X, ey = q.Y - p.Y;
                    double k = Math.Max(0, Math.Min(1, ((x - p.X) * ex + (y - p.Y) * ey) / (ex * ex + ey * ey)));
                    double ox = p.X + ex * k - x, oy = p.Y + ey * k - y;
                    nearest = Math.Min(nearest, Math.Sqrt(ox * ox + oy * oy));
                }
                if (inside || nearest < rounding) return (float)t;
            }
            return 0.1f;
        }
    }
}
