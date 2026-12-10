using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;

namespace SmartClipboard
{
    /// <summary>
    /// Renders Segoe UI Emoji in full Windows 10/11 color using Direct2D + DirectWrite
    /// (D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT), caching transparent 32bpp bitmaps per emoji+size.
    /// Falls back gracefully to null if Direct2D/DirectWrite is unavailable.
    /// </summary>
    internal static class ColorEmoji
    {
        static bool initialized, available;
        static ID2D1Factory d2dFactory;
        static ID2D1DCRenderTarget dcTarget;
        static IDWriteFactory dwriteFactory;
        static readonly Dictionary<int, IDWriteTextFormat> formats = new Dictionary<int, IDWriteTextFormat>();
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        static readonly Dictionary<string, Bitmap> flagCache = new Dictionary<string, Bitmap>();
        static readonly HashSet<string> flagPending = new HashSet<string>();
        static readonly object flagLock = new object();
        const int MaxCache = 600;

        public static event Action FlagLoaded;

        static string FlagsDir { get { return Path.Combine(Program.DataDir, "flags"); } }

        static void EnsureInit()
        {
            if (initialized) return;
            initialized = true;
            try
            {
                Guid gD2D = new Guid("06152247-6f50-465a-9245-118bfd3b6007");
                object fObj;
                if (D2D1CreateFactory(0, ref gD2D, IntPtr.Zero, out fObj) != 0 || fObj == null) return;
                d2dFactory = (ID2D1Factory)fObj;

                var props = new D2D1_RENDER_TARGET_PROPERTIES
                {
                    type = 0, // DEFAULT
                    pixelFormat = new D2D1_PIXEL_FORMAT { format = 87, alphaMode = 1 }, // B8G8R8A8_UNORM, PREMULTIPLIED
                    dpiX = 96f,
                    dpiY = 96f,
                    usage = 0,
                    minLevel = 0
                };
                if (d2dFactory.CreateDCRenderTarget(ref props, out dcTarget) != 0 || dcTarget == null) return;

                Guid gDW = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
                object dwObj;
                if (DWriteCreateFactory(0, ref gDW, out dwObj) != 0 || dwObj == null) return;
                dwriteFactory = (IDWriteFactory)dwObj;

                available = true;
            }
            catch
            {
                available = false;
            }
        }

        static IDWriteTextFormat GetFormat(int fontSizePx)
        {
            IDWriteTextFormat fmt;
            if (formats.TryGetValue(fontSizePx, out fmt)) return fmt;
            if (dwriteFactory.CreateTextFormat("Segoe UI Emoji", IntPtr.Zero, 400, 0, 5, (float)fontSizePx, "en-US", out fmt) != 0 || fmt == null)
                return null;
            fmt.SetTextAlignment(2);       // DWRITE_TEXT_ALIGNMENT_CENTER
            fmt.SetParagraphAlignment(2);  // DWRITE_PARAGRAPH_ALIGNMENT_CENTER
            fmt.SetWordWrapping(1);        // DWRITE_WORD_WRAPPING_NO_WRAP
            formats[fontSizePx] = fmt;
            return fmt;
        }

        public static void ClearCache()
        {
            foreach (var kv in cache) { try { kv.Value.Dispose(); } catch { } }
            cache.Clear();
        }

        /// <summary>Draws a full-color emoji centered in rect, using cached DirectWrite bitmaps (and real flag PNGs for country flags).</summary>
        public static bool Draw(Graphics g, string emoji, Rectangle rect, int fontSizePx, Color fallbackColor)
        {
            if (string.IsNullOrEmpty(emoji) || rect.Width <= 0 || rect.Height <= 0) return false;

            string countryCode;
            if (TryGetCountryCode(emoji, out countryCode))
            {
                if (DrawCountryFlag(g, countryCode, rect)) return true;
            }

            EnsureInit();
            if (!available) return false;

            int side = Math.Max(16, Math.Min(rect.Width, rect.Height));
            string key = emoji + "|" + side + "|" + fontSizePx + "|" + (fallbackColor.ToArgb() & 0xFFFFFF);
            Bitmap bmp;
            if (!cache.TryGetValue(key, out bmp))
            {
                if (cache.Count >= MaxCache) ClearCache();
                bmp = RenderBitmap(emoji, side, fontSizePx, fallbackColor);
                if (bmp == null) return false;
                cache[key] = bmp;
            }

            int x = rect.X + (rect.Width - bmp.Width) / 2;
            int y = rect.Y + (rect.Height - bmp.Height) / 2;
            g.DrawImageUnscaled(bmp, x, y);
            return true;
        }

        static bool TryGetCountryCode(string emoji, out string code)
        {
            code = null;
            if (emoji == null || emoji.Length != 4) return false;
            if (!char.IsHighSurrogate(emoji[0]) || !char.IsLowSurrogate(emoji[1]) ||
                !char.IsHighSurrogate(emoji[2]) || !char.IsLowSurrogate(emoji[3]))
                return false;
            int c1 = char.ConvertToUtf32(emoji[0], emoji[1]);
            int c2 = char.ConvertToUtf32(emoji[2], emoji[3]);
            if (c1 < 0x1F1E6 || c1 > 0x1F1FF || c2 < 0x1F1E6 || c2 > 0x1F1FF) return false;
            code = new string(new[] { (char)('a' + (c1 - 0x1F1E6)), (char)('a' + (c2 - 0x1F1E6)) });
            return true;
        }

        static bool DrawCountryFlag(Graphics g, string code, Rectangle rect)
        {
            Bitmap bmp = null;
            bool needLoad = false;
            lock (flagLock)
            {
                if (!flagCache.TryGetValue(code, out bmp))
                {
                    if (!flagPending.Contains(code))
                    {
                        flagPending.Add(code);
                        needLoad = true;
                    }
                }
            }
            if (needLoad)
            {
                string c = code;
                ThreadPool.QueueUserWorkItem(_ => LoadFlagAsync(c));
            }
            if (bmp == null) return false;

            int pad = Math.Max(3, Math.Min(rect.Width, rect.Height) / 5);
            int maxW = Math.Max(14, rect.Width - pad * 2);
            int maxH = Math.Max(10, rect.Height - pad * 2);
            double k = Math.Min(maxW / (double)bmp.Width, maxH / (double)bmp.Height);
            int w = Math.Max(1, (int)Math.Round(bmp.Width * k));
            int h = Math.Max(1, (int)Math.Round(bmp.Height * k));
            var dst = new Rectangle(rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h);
            Gfx.DrawImage(g, bmp, dst, Theme.S(2), false, null);
            return true;
        }

        static void LoadFlagAsync(string code)
        {
            Bitmap bmp = null;
            try
            {
                Directory.CreateDirectory(FlagsDir);
                string file = Path.Combine(FlagsDir, code + ".png");
                if (!File.Exists(file) || new FileInfo(file).Length == 0)
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                    using (var wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "SmartClipboard/1.0";
                        byte[] bytes = wc.DownloadData("https://flagcdn.com/w80/" + code + ".png");
                        if (bytes != null && bytes.Length > 0) File.WriteAllBytes(file, bytes);
                    }
                }
                if (File.Exists(file)) bmp = Gfx.LoadBitmap(file);
            }
            catch { bmp = null; }

            lock (flagLock)
            {
                flagPending.Remove(code);
                if (bmp != null) flagCache[code] = bmp;
            }
            if (bmp != null)
            {
                Action cb = FlagLoaded;
                if (cb != null) cb();
            }
        }

        static Bitmap RenderBitmap(string emoji, int side, int fontSizePx, Color fallbackColor)
        {
            IntPtr hdc = IntPtr.Zero, hBmp = IntPtr.Zero, oldBmp = IntPtr.Zero, bits = IntPtr.Zero;
            ID2D1SolidColorBrush brush = null;
            try
            {
                IDWriteTextFormat fmt = GetFormat(fontSizePx);
                if (fmt == null) return null;

                hdc = CreateCompatibleDC(IntPtr.Zero);
                if (hdc == IntPtr.Zero) return null;

                var bmi = new BITMAPINFO();
                bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = side;
                bmi.bmiHeader.biHeight = -side; // top-down DIB
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0; // BI_RGB

                hBmp = CreateDIBSection(hdc, ref bmi, 0, out bits, IntPtr.Zero, 0);
                if (hBmp == IntPtr.Zero || bits == IntPtr.Zero) return null;
                oldBmp = SelectObject(hdc, hBmp);

                var sub = new RECT { Left = 0, Top = 0, Right = side, Bottom = side };
                if (dcTarget.BindDC(hdc, ref sub) != 0) return null;

                var col = new D2D1_COLOR_F { r = fallbackColor.R / 255f, g = fallbackColor.G / 255f, b = fallbackColor.B / 255f, a = 1f };
                if (dcTarget.CreateSolidColorBrush(ref col, IntPtr.Zero, out brush) != 0 || brush == null) return null;

                var clear = new D2D1_COLOR_F { r = 0f, g = 0f, b = 0f, a = 0f };
                var layout = new D2D1_RECT_F { left = 0f, top = 0f, right = side, bottom = side };

                dcTarget.BeginDraw();
                dcTarget.Clear(ref clear);
                // 0x00000004 = D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT
                dcTarget.DrawText(emoji, (uint)emoji.Length, fmt, ref layout, brush, 0x00000004u, 0);
                ulong t1, t2;
                int hr = dcTarget.EndDraw(out t1, out t2);
                if (hr != 0) return null;

                var bmp = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
                var bd = bmp.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    int bytes = side * side * 4;
                    var buf = new byte[bytes];
                    Marshal.Copy(bits, buf, 0, bytes);
                    Marshal.Copy(buf, 0, bd.Scan0, bytes);
                }
                finally
                {
                    bmp.UnlockBits(bd);
                }
                return bmp;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (brush != null) Marshal.ReleaseComObject(brush);
                if (hdc != IntPtr.Zero)
                {
                    if (oldBmp != IntPtr.Zero) SelectObject(hdc, oldBmp);
                    if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                    DeleteDC(hdc);
                }
            }
        }

        // ---------- P/Invoke & COM Interop ----------

        [DllImport("d2d1.dll")]
        static extern int D2D1CreateFactory(int factoryType, ref Guid riid, IntPtr pFactoryOptions, [MarshalAs(UnmanagedType.IUnknown)] out object ppIFactory);

        [DllImport("dwrite.dll")]
        static extern int DWriteCreateFactory(int factoryType, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct D2D1_PIXEL_FORMAT { public int format, alphaMode; }
        [StructLayout(LayoutKind.Sequential)] struct D2D1_RENDER_TARGET_PROPERTIES { public int type; public D2D1_PIXEL_FORMAT pixelFormat; public float dpiX, dpiY; public int usage, minLevel; }
        [StructLayout(LayoutKind.Sequential)] struct D2D1_COLOR_F { public float r, g, b, a; }
        [StructLayout(LayoutKind.Sequential)] struct D2D1_RECT_F { public float left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public uint bmiColors; }

        [ComImport, Guid("06152247-6f50-465a-9245-118bfd3b6007"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ID2D1Factory
        {
            void _ReloadSystemMetrics();
            void _GetDesktopDpi();
            void _CreateRectangleGeometry();
            void _CreateRoundedRectangleGeometry();
            void _CreateEllipseGeometry();
            void _CreateGeometryGroup();
            void _CreateTransformedGeometry();
            void _CreatePathGeometry();
            void _CreateStrokeStyle();
            void _CreateDrawingStateBlock();
            void _CreateWicBitmapRenderTarget();
            void _CreateHwndRenderTarget();
            void _CreateDxgiSurfaceRenderTarget();
            [PreserveSig]
            int CreateDCRenderTarget(ref D2D1_RENDER_TARGET_PROPERTIES renderTargetProperties, out ID2D1DCRenderTarget dcRenderTarget);
        }

        [ComImport, Guid("2cd906a9-12e2-11dc-9fed-001143a055f9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ID2D1SolidColorBrush { }

        [ComImport, Guid("1c51bc64-de61-46fd-9899-63a5d8f03950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ID2D1DCRenderTarget
        {
            // ID2D1Resource
            void _GetFactory();
            // ID2D1RenderTarget
            void _CreateBitmap();
            void _CreateBitmapFromWicBitmap();
            void _CreateSharedBitmap();
            void _CreateBitmapBrush();
            [PreserveSig]
            int CreateSolidColorBrush(ref D2D1_COLOR_F color, IntPtr brushProperties, out ID2D1SolidColorBrush solidColorBrush);
            void _CreateGradientStopCollection();
            void _CreateLinearGradientBrush();
            void _CreateRadialGradientBrush();
            void _CreateCompatibleRenderTarget();
            void _CreateLayer();
            void _CreateMesh();
            void _DrawLine();
            void _DrawRectangle();
            void _FillRectangle();
            void _DrawRoundedRectangle();
            void _FillRoundedRectangle();
            void _DrawEllipse();
            void _FillEllipse();
            void _DrawGeometry();
            void _FillGeometry();
            void _DrawMesh();
            void _FillOpacityMask();
            void _DrawBitmap();
            [PreserveSig]
            void DrawText([MarshalAs(UnmanagedType.LPWStr)] string text, uint stringLength, IDWriteTextFormat textFormat, ref D2D1_RECT_F layoutRect, ID2D1SolidColorBrush defaultFillBrush, uint options, int measuringMode);
            void _DrawTextLayout();
            void _DrawGlyphRun();
            void _SetTransform();
            void _GetTransform();
            void _SetAntialiasMode();
            void _GetAntialiasMode();
            void _SetTextAntialiasMode();
            void _GetTextAntialiasMode();
            void _SetTextRenderingParams();
            void _GetTextRenderingParams();
            void _SetTags();
            void _GetTags();
            void _PushLayer();
            void _PopLayer();
            void _Flush();
            void _SaveDrawingState();
            void _RestoreDrawingState();
            void _PushAxisAlignedClip();
            void _PopAxisAlignedClip();
            [PreserveSig]
            void Clear(ref D2D1_COLOR_F clearColor);
            [PreserveSig]
            void BeginDraw();
            [PreserveSig]
            int EndDraw(out ulong tag1, out ulong tag2);
            void _GetPixelFormat();
            void _SetDpi();
            void _GetDpi();
            void _GetSize();
            void _GetPixelSize();
            void _GetMaximumBitmapSize();
            void _IsSupported();
            // ID2D1DCRenderTarget
            [PreserveSig]
            int BindDC(IntPtr hDC, ref RECT pSubRect);
        }

        [ComImport, Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDWriteFactory
        {
            void _GetSystemFontCollection();
            void _CreateCustomFontCollection();
            void _RegisterFontCollectionLoader();
            void _UnregisterFontCollectionLoader();
            void _CreateFontFileReference();
            void _CreateCustomFontFileReference();
            void _CreateFontFace();
            void _CreateRenderingParams();
            void _CreateMonitorRenderingParams();
            void _CreateCustomRenderingParams();
            void _RegisterFontFileLoader();
            void _UnregisterFontFileLoader();
            [PreserveSig]
            int CreateTextFormat(
                [MarshalAs(UnmanagedType.LPWStr)] string fontFamilyName,
                IntPtr fontCollection,
                int fontWeight,
                int fontStyle,
                int fontStretch,
                float fontSize,
                [MarshalAs(UnmanagedType.LPWStr)] string localeName,
                out IDWriteTextFormat textFormat);
        }

        [ComImport, Guid("9c906818-31d7-4fd3-a151-7c5e225db55a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDWriteTextFormat
        {
            [PreserveSig] int SetTextAlignment(int textAlignment);
            [PreserveSig] int SetParagraphAlignment(int paragraphAlignment);
            [PreserveSig] int SetWordWrapping(int wordWrapping);
        }
    }
}
