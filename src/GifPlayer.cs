using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;

namespace SmartClipboard
{
    /// <summary>
    /// Plays one GIF at its own speed. Each frame is decoded and scaled on a worker thread ahead of time, so the UI
    /// thread only swaps two finished bitmaps and copies pixels. Everything except Render runs on the UI thread, and
    /// Render has the source and the spare bitmap to itself while busy is set.
    /// </summary>
    internal sealed class GifPlayer : IDisposable
    {
        const int DelayTag = 0x5100;
        static readonly Stopwatch clock = Stopwatch.StartNew();

        readonly Bitmap source;
        readonly int[] delays;
        readonly bool cover;
        readonly int radius;
        readonly Color backdrop;
        readonly object gate = new object();
        FrameScaler scaler;
        Bitmap front, spare;
        int shown = -1, prepared;
        double due;
        bool busy, ready, disposed;

        /// <summary>Size of the GIF itself.</summary>
        public readonly Size NaturalSize;

        /// <param name="cover">True fills the target and crops the overflow; false fits the whole GIF inside it.</param>
        /// <param name="backdrop">Shows through transparent GIFs.</param>
        public GifPlayer(byte[] data, int radius, bool cover, Color backdrop)
        {
            source = (Bitmap)Image.FromStream(new MemoryStream(data), false, false); // the image keeps reading from this stream
            NaturalSize = source.Size;
            this.radius = radius;
            this.cover = cover;
            this.backdrop = backdrop;
            delays = ReadDelays(source);
        }

        /// <summary>The frame to draw now, or null until the first one is ready.</summary>
        public Bitmap Frame { get { return front; } }

        static int[] ReadDelays(Image img)
        {
            if (Array.IndexOf(img.FrameDimensionsList, FrameDimension.Time.Guid) < 0) return new int[1];
            var result = new int[Math.Max(1, img.GetFrameCount(FrameDimension.Time))];
            if (result.Length == 1) return result;
            byte[] raw = Array.IndexOf(img.PropertyIdList, DelayTag) >= 0 ? img.GetPropertyItem(DelayTag).Value : new byte[0];
            for (int i = 0; i < result.Length; i++)
            {
                int ms = raw.Length >= (i + 1) * 4 ? BitConverter.ToInt32(raw, i * 4) * 10 : 0;
                result[i] = ms <= 10 ? 100 : ms; // browsers slow "as fast as possible" GIFs down to this too
            }
            return result;
        }

        /// <summary>Shows the next frame once it is due and starts preparing the one after. True when there is something new to draw.</summary>
        public bool Advance(Size size)
        {
            lock (gate) { if (busy || disposed) return false; }
            double now = clock.Elapsed.TotalMilliseconds;
            bool changed = false, resized = front != null && front.Size != size;
            if (ready && spare.Size == size)
            {
                if (front != null && !resized && now < due) return false;
                Bitmap old = front;
                front = spare;
                spare = old;
                shown = prepared;
                ready = false;
                // Keep to the GIF's rhythm, unless it fell so far behind that catching up would look like fast-forward.
                due = (now - due > 250 ? now : due) + delays[shown];
                changed = true;
                resized = false;
            }
            else if (ready) ready = false;
            if (front != null && delays.Length == 1 && !resized) return changed;
            prepared = resized ? shown : (shown + 1) % delays.Length;
            busy = true;
            ThreadPool.QueueUserWorkItem(delegate { Render(size); });
            return changed;
        }

        void Render(Size size)
        {
            bool ok = false;
            try
            {
                if (delays.Length > 1) source.SelectActiveFrame(FrameDimension.Time, prepared);
                if (spare == null || spare.Size != size)
                {
                    if (spare != null) spare.Dispose();
                    spare = null;
                    spare = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
                }
                if (scaler == null || scaler.Target != size) scaler = new FrameScaler(NaturalSize, size, cover, radius, backdrop);
                scaler.Scale(source, spare);
                ok = true;
            }
            catch (Exception ex) { Program.Log(ex); }
            lock (gate)
            {
                ready = ok;
                busy = !ok; // a GIF that can't be decoded keeps its last good frame instead of retrying forever
                if (disposed) Free();
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                if (front != null) { front.Dispose(); front = null; }
                if (!busy) Free();
            }
        }

        void Free()
        {
            source.Dispose();
            if (spare != null) { spare.Dispose(); spare = null; }
        }
    }
}
