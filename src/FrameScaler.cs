using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace SmartClipboard
{
    /// <summary>
    /// Scales one image size to one target size, with rounded corners and a backdrop behind transparent pixels.
    /// Written by hand because GDI+ runs one DrawImage at a time per process: scaling with it on worker threads
    /// makes every bit of painting on the UI thread wait in the same queue.
    /// </summary>
    internal sealed class FrameScaler
    {
        /// <summary>For every output position, which source positions it mixes. Each set of weights adds up to 256, or 0 outside the image.</summary>
        sealed class Axis
        {
            public readonly int Taps;
            public readonly int[] First;
            public readonly uint[] Weights;

            public Axis(int sourceLength, double scale, int offset, int imageLength, int outputLength)
            {
                double reach = Math.Max(1, 1 / scale);
                Taps = Math.Min(sourceLength, (int)Math.Ceiling(reach * 2) + 1);
                First = new int[outputLength];
                Weights = new uint[outputLength * Taps];
                var raw = new double[Taps];
                for (int i = Math.Max(0, offset); i < Math.Min(outputLength, offset + imageLength); i++)
                {
                    double center = (i - offset + 0.5) / scale - 0.5, sum = 0;
                    int first = Math.Max(0, Math.Min(sourceLength - Taps, (int)Math.Ceiling(center - reach)));
                    for (int k = 0; k < Taps; k++) sum += raw[k] = Math.Max(0, 1 - Math.Abs(first + k - center) / reach);
                    int left = 256, heaviest = 0;
                    for (int k = 0; k < Taps; k++)
                    {
                        int w = (int)(raw[k] / sum * 256);
                        Weights[i * Taps + k] = (uint)w;
                        left -= w;
                        if (raw[k] > raw[heaviest]) heaviest = k;
                    }
                    Weights[i * Taps + heaviest] += (uint)left;
                    First[i] = first;
                }
            }
        }

        const uint Pair = 0x00FF00FF, Half = 0x00800080;

        public readonly Size Target;
        readonly Size source;
        readonly Axis across, down;
        readonly byte[] mask;
        readonly uint backdrop;
        readonly uint[] line;

        public FrameScaler(Size source, Size target, bool cover, int radius, Color backdrop)
        {
            this.source = source;
            Target = target;
            this.backdrop = (uint)backdrop.ToArgb() | 0xFF000000;
            double kx = target.Width / (double)source.Width, ky = target.Height / (double)source.Height, k = cover ? Math.Max(kx, ky) : Math.Min(kx, ky);
            int w = (int)Math.Round(source.Width * k), h = (int)Math.Round(source.Height * k);
            across = new Axis(source.Width, k, (target.Width - w) / 2, w, target.Width);
            down = new Axis(source.Height, k, (target.Height - h) / 2, h, target.Height);
            line = new uint[source.Width];
            mask = RoundMask(target, radius);
        }

        static byte[] RoundMask(Size size, int radius)
        {
            var result = new byte[size.Width * size.Height];
            using (var b = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(b)) Gfx.FillRound(g, Color.White, new Rectangle(Point.Empty, size), radius);
                BitmapData bits = b.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                unsafe
                {
                    for (int y = 0; y < size.Height; y++)
                    {
                        byte* row = (byte*)bits.Scan0 + y * bits.Stride;
                        for (int x = 0; x < size.Width; x++) result[y * size.Width + x] = row[x * 4 + 3];
                    }
                }
                b.UnlockBits(bits);
            }
            return result;
        }

        /// <summary>Both bitmaps are 32-bit premultiplied; output has the size of Target.</summary>
        public void Scale(Bitmap input, Bitmap output)
        {
            BitmapData from = input.LockBits(new Rectangle(Point.Empty, source), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                BitmapData to = output.LockBits(new Rectangle(Point.Empty, Target), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try { Scale(from, to); }
                finally { output.UnlockBits(to); }
            }
            finally { input.UnlockBits(from); }
        }

        /// <summary>Mixes red with blue and alpha with green two at a time: with weights that add up to 256 neither pair can overflow into the other.</summary>
        unsafe void Scale(BitmapData from, BitmapData to)
        {
            int sourceWidth = source.Width, width = Target.Width;
            fixed (uint* mixed = line, acrossWeights = across.Weights, downWeights = down.Weights)
            fixed (int* acrossFirst = across.First)
            fixed (byte* cover = mask)
            {
                for (int y = 0; y < Target.Height; y++)
                {
                    uint* w = downWeights + y * down.Taps;
                    byte* top = (byte*)from.Scan0 + down.First[y] * from.Stride;
                    for (int x = 0; x < sourceWidth; x++)
                    {
                        uint rb = Half, ag = Half;
                        byte* p = top + x * 4;
                        for (int k = 0; k < down.Taps; k++, p += from.Stride)
                        {
                            uint c = *(uint*)p;
                            rb += (c & Pair) * w[k];
                            ag += ((c >> 8) & Pair) * w[k];
                        }
                        mixed[x] = ((rb >> 8) & Pair) | (ag & ~Pair);
                    }

                    uint* o = (uint*)((byte*)to.Scan0 + y * to.Stride);
                    byte* m = cover + y * width;
                    for (int x = 0; x < width; x++)
                    {
                        uint rb = Half, ag = Half;
                        uint* p = mixed + acrossFirst[x], v = acrossWeights + x * across.Taps;
                        for (int k = 0; k < across.Taps; k++)
                        {
                            rb += (p[k] & Pair) * v[k];
                            ag += ((p[k] >> 8) & Pair) * v[k];
                        }
                        uint c = ((rb >> 8) & Pair) | (ag & ~Pair), a = c >> 24;
                        if (a < 255) c += Fade(backdrop, 255 - a);
                        o[x] = m[x] == 255 ? c : Fade(c, m[x]);
                    }
                }
            }
        }

        static uint Fade(uint c, uint amount)
        {
            amount += amount >> 7; // 0..255 to 0..256
            return ((((c & Pair) * amount) >> 8) & Pair) | ((((c >> 8) & Pair) * amount) & ~Pair);
        }
    }
}
