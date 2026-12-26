using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SmartClipboard
{
    /// <summary>Color palette, resolved from the user's theme + accent settings.</summary>
    internal class Theme
    {
        public bool Dark;
        public Color Bg, HeaderBg, Surface, SurfaceHover, SurfaceSel, Border, Text, SubText, Accent, AccentText, Input, Danger, Success, Track;
        /// <summary>Playful set derived from the accent: a pink neighbor, a deep shade, paper white and the dark ink used on bright fills.</summary>
        public Color Hot, Deep, Cream, Ink;
        /// <summary>The accent, lightened when needed so Ink stays readable on it.</summary>
        public Color Bright;
        public int CardRadius, SmallRadius;
        public bool ShowCardBorders, ShowTypeStripe, ShowBadges, ShowMetadata;

        public static Theme Current;
        public static float Scale = 1f;

        public static int S(int v) { return (int)Math.Round(v * Scale); }

        public static readonly string[] AccentNames = { "System", "Blue", "Purple", "Green", "Orange", "Pink", "Red", "Teal", "Custom" };

        static readonly Dictionary<string, int[]> Named = new Dictionary<string, int[]>
        {
            // { dark-mode color, light-mode color }
            { "Blue",   new[] { 0x60CDFF, 0x005FB8 } },
            { "Purple", new[] { 0xC27BFF, 0x7A3FE0 } },
            { "Green",  new[] { 0x6CCB5F, 0x0F7B0F } },
            { "Orange", new[] { 0xFFB35C, 0xC75100 } },
            { "Pink",   new[] { 0xFF8AC8, 0xBF0077 } },
            { "Red",    new[] { 0xFF8A80, 0xC42B1C } },
            { "Teal",   new[] { 0x4FD8C8, 0x00777A } },
        };

        public static Theme Build(AppSettings s)
        {
            ThemeMode mode = s.Theme;
            if (mode == ThemeMode.System) mode = SystemUsesLightTheme() ? ThemeMode.Light : ThemeMode.Dark;
            bool dark = mode != ThemeMode.Light && mode != ThemeMode.WarmLight;
            var t = new Theme
            {
                Dark = dark,
                ShowCardBorders = s.ShowCardBorders,
                ShowTypeStripe = s.ShowTypeStripe,
                ShowBadges = s.ShowBadges,
                ShowMetadata = s.ShowMetadata,
                CardRadius = s.CornerStyle == CornerStyle.Sharp ? S(3) : s.CornerStyle == CornerStyle.Pill ? S(22) : S(15),
                SmallRadius = s.CornerStyle == CornerStyle.Sharp ? S(2) : s.CornerStyle == CornerStyle.Pill ? S(13) : S(9)
            };

            switch (mode)
            {
                case ThemeMode.Pop:
                    t.Bg = C(0x0C0519); t.HeaderBg = C(0x0C0519); t.Surface = C(0x241640); t.Border = C(0x4B3172);
                    t.Text = C(0xFBF7FF); t.SubText = C(0xBFAEDD); t.Input = C(0x1A0E30); t.Danger = C(0xFF6B8B);
                    t.Track = C(0x4B3172);
                    break;
                case ThemeMode.Midnight:
                    t.Bg = C(0x08090C); t.HeaderBg = C(0x08090C); t.Surface = C(0x12141B); t.Border = C(0x1F2330);
                    t.Text = C(0xF0F4FC); t.SubText = C(0x8D97AC); t.Input = C(0x12141B); t.Danger = C(0xFF6B6B);
                    t.Success = C(0x4ADE80); t.Track = C(0x3D465C);
                    break;
                case ThemeMode.Nord:
                    t.Bg = C(0x242933); t.HeaderBg = C(0x242933); t.Surface = C(0x2D333F); t.Border = C(0x3A4252);
                    t.Text = C(0xECEFF4); t.SubText = C(0xA5B1C6); t.Input = C(0x2D333F); t.Danger = C(0xBF616A);
                    t.Success = C(0xA3BE8C); t.Track = C(0x4C566A);
                    break;
                case ThemeMode.Dracula:
                    t.Bg = C(0x191A24); t.HeaderBg = C(0x191A24); t.Surface = C(0x232533); t.Border = C(0x313449);
                    t.Text = C(0xF8F8F2); t.SubText = C(0x9FA8C7); t.Input = C(0x232533); t.Danger = C(0xFF5555);
                    t.Success = C(0x50FA7B); t.Track = C(0x4D526D);
                    break;
                case ThemeMode.WarmLight:
                    t.Bg = C(0xFBF8F3); t.HeaderBg = C(0xFBF8F3); t.Surface = C(0xF2EDE4); t.Border = C(0xE6DED1);
                    t.Text = C(0x241F1A); t.SubText = C(0x6E655B); t.Input = C(0xF2EDE4); t.Danger = C(0xC42B1C);
                    t.Success = C(0x15803D); t.Track = C(0xC2B8A8);
                    break;
                case ThemeMode.Light:
                    t.Bg = C(0xFCFCFD); t.HeaderBg = C(0xFCFCFD); t.Surface = C(0xF3F3F6); t.Border = C(0xE4E4EA);
                    t.Text = C(0x1B1B1E); t.SubText = C(0x5E6068); t.Input = C(0xF3F3F6); t.Danger = C(0xC42B1C);
                    t.Success = C(0x0F7B0F); t.Track = C(0xBDBDC4);
                    break;
                default: // Dark
                    t.Bg = C(0x131316); t.HeaderBg = C(0x131316); t.Surface = C(0x1D1D21); t.Border = C(0x2A2A30);
                    t.Text = C(0xF3F4F6); t.SubText = C(0x92929D); t.Input = C(0x1D1D21); t.Danger = C(0xFF6B6B);
                    t.Success = C(0x4ADE80); t.Track = C(0x525663);
                    break;
            }

            Color customColor;
            int[] named;
            if (string.Equals(s.Accent, "Custom", StringComparison.OrdinalIgnoreCase) && ClipItem.TryParseColor(s.CustomAccentHex ?? "", out customColor))
                t.Accent = Color.FromArgb(255, customColor.R, customColor.G, customColor.B);
            else if (Named.TryGetValue(s.Accent ?? "", out named))
                t.Accent = C(dark ? named[0] : named[1]);
            else
                t.Accent = SystemAccent(dark);

            t.AccentText = Luma(t.Accent) > 0.55 ? Color.Black : Color.White;
            t.Success = t.Accent;
            float hue = t.Accent.GetHue();
            bool gray = t.Accent.GetSaturation() < 0.12f;
            t.Hot = FromHsl(hue + 42, gray ? 0.05f : 0.82f, dark ? 0.66f : 0.52f);
            t.Deep = FromHsl(hue - 6, gray ? 0.05f : 0.74f, 0.50f);
            t.Cream = C(0xFFF6EA);
            t.Bright = Luma(t.Accent) > 0.5 ? t.Accent : FromHsl(hue, gray ? 0.05f : 0.62f, 0.66f);
            t.Ink = FromHsl(hue, gray ? 0.05f : 0.55f, 0.09f);
            t.SurfaceHover = Blend(t.Surface, t.Text, 0.055f);
            t.SurfaceSel = Blend(t.Surface, t.Accent, dark ? 0.20f : 0.15f);
            return t;
        }

        public static Color AccentSwatchColor(string name, bool dark, string customHex)
        {
            if (name == "Custom")
            {
                Color c;
                if (ClipItem.TryParseColor(customHex ?? "", out c)) return Color.FromArgb(255, c.R, c.G, c.B);
                return C(0x0078D4);
            }
            int[] named;
            if (Named.TryGetValue(name ?? "", out named)) return C(dark ? named[0] : named[1]);
            return SystemAccent(dark);
        }

        public static bool SystemUsesLightTheme()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v != 0;
                }
            }
            catch { return false; }
        }

        static Color SystemAccent(bool dark)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var p = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (p != null && p.Length >= 32)
                    {
                        int i = dark ? 1 : 4; // Light2 for dark mode, Dark1 for light mode (as Windows 11 does)
                        return Color.FromArgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]);
                    }
                }
            }
            catch { }
            return dark ? C(0x60CDFF) : C(0x005FB8);
        }

        public static Color C(int rgb) { return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF); }

        public static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color FromHsl(float hue, float saturation, float lightness)
        {
            hue = ((hue % 360) + 360) % 360;
            float chroma = (1 - Math.Abs(2 * lightness - 1)) * saturation, floor = lightness - chroma / 2;
            Func<float, int> channel = offset =>
            {
                float k = (hue / 60 + offset) % 6;
                float level = Math.Max(0, Math.Min(1, Math.Abs(k - 3) - 1));
                return (int)Math.Round((floor + chroma * level) * 255);
            };
            return Color.FromArgb(channel(0), channel(4), channel(2));
        }

        public static double Luma(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0; }

        public static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        /// <summary>Tonal shade derived from the selected accent color for each content kind.</summary>
        public Color TypeColor(ClipItem it)
        {
            Color bright = Blend(Accent, Text, 0.20f);
            Color soft = Blend(Accent, Surface, 0.24f);
            Color subtle = Blend(Accent, SubText, 0.35f);

            if (it.Kind == ClipKind.Image) return bright;
            if (it.Kind == ClipKind.Files)
            {
                switch (it.Group)
                {
                    case FileGroup.Video: return Accent;
                    case FileGroup.Image: return bright;
                    case FileGroup.Audio: return soft;
                    case FileGroup.Folder: return subtle;
                    default: return soft;
                }
            }
            switch (it.TextKind)
            {
                case TextKind.Link: return bright;
                case TextKind.Email: return Accent;
                case TextKind.Code:
                case TextKind.Json: return soft;
                case TextKind.Number: return subtle;
                case TextKind.Path: return subtle;
                default: return Accent;
            }
        }
    }

    /// <summary>Segoe Fluent Icons code points.</summary>
    internal static class Glyphs
    {
        public const string Text = "\uE8D2", Link = "\uE71B", Mail = "\uE715", Color = "\uE790", Code = "\uE943",
            Number = "\uE8EF", Folder = "\uE8B7", Image = "\uEB9F", Video = "\uE714", Audio = "\uE8D6", Document = "\uE8A5",
            Search = "\uE721", Settings = "\uE713", Close = "\uE8BB", Pin = "\uE718", Unpin = "\uE77A", Delete = "\uE74D",
            Pause = "\uE769", Play = "\uE768", Paste = "\uE77F", Check = "\uE73E", Clear = "\uE711", OnTop = "\uE8A7",
            Copy = "\uE8C8", Edit = "\uE70F", Tag = "\uE8EC", Add = "\uE710", Sort = "\uE8CB", FolderOpen = "\uE838",
            Palette = "\uE790", Info = "\uE946", History = "\uE81C", Shield = "\uEA18",
            Filter = "\uE71C", ChevronDown = "\uE70D", ChevronLeft = "\uE76B", ChevronRight = "\uE76C", Emoji = "\uE76E", Star = "\uE734", Globe = "\uE774",
            StarFilled = "\uE735", More = "\uE712", Open = "\uE8A7", Send = "\uE724", Terminal = "\uE756", App = "\uECAA",
            Lock = "\uE72E", NewFolder = "\uE8F4", Maximize = "\uE922", Restore = "\uE923", Enter = "\uE751";

        /// <summary>Single-color stand-in for the app an item was copied from.</summary>
        public static string ForSource(string app)
        {
            if (HasAny(app, "telegram", "whatsapp", "discord", "slack", "signal", "messenger", "teams")) return Send;
            if (HasAny(app, "terminal", "powershell", "command", "cmd", "console")) return Terminal;
            if (HasAny(app, "chrome", "edge", "firefox", "zen", "brave", "opera", "vivaldi", "arc", "browser")) return Globe;
            if (HasAny(app, "explorer", "files", "directory")) return Folder;
            if (HasAny(app, "code", "cursor", "studio", "antigravity", "notepad", "sublime", "rider")) return Code;
            return App;
        }

        static bool HasAny(string text, params string[] words)
        {
            foreach (string w in words) if (text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static string For(ClipItem it)
        {
            if (it.Secret) return Lock;
            if (it.Kind == ClipKind.Image) return Image;
            if (it.Kind == ClipKind.Files)
            {
                switch (it.Group)
                {
                    case FileGroup.Video: return Video;
                    case FileGroup.Image: return Image;
                    case FileGroup.Audio: return Audio;
                    case FileGroup.Folder: return Folder;
                    default: return Document;
                }
            }
            switch (it.TextKind)
            {
                case TextKind.Link: return Link;
                case TextKind.Email: return Mail;
                case TextKind.Color: return Color;
                case TextKind.Code:
                case TextKind.Json: return Code;
                case TextKind.Number: return Number;
                case TextKind.Path: return Folder;
                default: return Text;
            }
        }
    }

    internal static class Fonts
    {
        public static Font Ui, UiSmall, UiTab, UiSemi, Title, Mono, Card, CardLink, CodeLine, Shape, ShapeIcon, Headline, Logo, Sticker, TileMark, Tiny, Icon, IconSmall, IconLarge, EmojiFont, SymbolFont, SymbolLarge, ScriptFont, ScriptLarge;
        /// <summary>Rendered line heights. Font.Height ignores the display scale, so these are measured.</summary>
        public static int UiLine, MonoLine, CardLine;
        static FontScale currentScale = (FontScale)(-1);
        static float currentZoom;

        public static void Init(FontScale scale = FontScale.Normal, float zoom = 1f)
        {
            if (Ui != null && scale == currentScale && zoom == currentZoom) return;
            currentScale = scale;
            currentZoom = zoom;
            float delta = scale == FontScale.Small ? -0.75f : scale == FontScale.Large ? 1.0f : 0f;
            string ui = Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
            string semi = Has("Segoe UI Variable Text Semibold") ? "Segoe UI Variable Text Semibold" : null;
            Ui = new Font(ui, zoom * (9.75f + delta));
            UiSmall = new Font(ui, zoom * (8.25f + delta * 0.7f));
            UiSemi = semi != null ? new Font(semi, zoom * (9.75f + delta)) : new Font(ui, zoom * (9.75f + delta), FontStyle.Bold);
            UiTab = semi != null ? new Font(semi, zoom * (8.75f + delta * 0.7f)) : new Font(ui, zoom * (8.75f + delta * 0.7f));
            Title = semi != null ? new Font(semi, zoom * (10.5f + delta * 0.5f)) : new Font(ui, zoom * (10.5f + delta * 0.5f), FontStyle.Bold);
            Mono = new Font(Has("Cascadia Mono") ? "Cascadia Mono" : "Consolas", zoom * (9f + delta));
            UiLine = TextRenderer.MeasureText("Ag", Ui, Size.Empty, TextFormatFlags.NoPadding).Height;
            MonoLine = TextRenderer.MeasureText("Ag", Mono, Size.Empty, TextFormatFlags.NoPadding).Height;
            Card = new Font(ui, zoom * (10.25f + delta), FontStyle.Bold);
            CardLink = new Font(ui, zoom * (10.25f + delta), FontStyle.Bold | FontStyle.Underline);
            CodeLine = new Font(Mono.FontFamily, zoom * (9.25f + delta), FontStyle.Bold);
            CardLine = TextRenderer.MeasureText("Ag", Card, Size.Empty, TextFormatFlags.NoPadding).Height;
            string heavy = Has("Segoe UI Black") ? "Segoe UI Black" : ui;
            Headline = new Font(heavy, zoom * 16f, FontStyle.Italic);
            Logo = new Font(heavy, zoom * 19f, FontStyle.Italic);
            Sticker = new Font(heavy, zoom * 9.5f, FontStyle.Italic);
            TileMark = new Font(heavy, zoom * 12f, FontStyle.Italic);
            Shape = new Font(ui, zoom * 9f, FontStyle.Bold);
            Tiny = new Font(ui, zoom * 6.5f, FontStyle.Bold);
            string ic = Has("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
            Icon = new Font(ic, zoom * 11f);
            IconSmall = new Font(ic, zoom * 8.5f);
            ShapeIcon = new Font(ic, zoom * 13f);
            IconLarge = new Font(ic, zoom * 30f);
            EmojiFont = new Font(Has("Segoe UI Emoji") ? "Segoe UI Emoji" : ui, zoom * (16f + delta));
            ScriptLarge = new Font(ui, zoom * (19f + delta));
            ScriptFont = new Font(ui, zoom * (14f + delta));
            SymbolLarge = new Font(Has("Segoe UI Symbol") ? "Segoe UI Symbol" : ui, zoom * (18f + delta));
            SymbolFont = new Font(Has("Segoe UI Symbol") ? "Segoe UI Symbol" : ui, zoom * (13.5f + delta));
        }

        static bool Has(string name)
        {
            using (var f = new Font(name, 10f)) return string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static class Gfx
    {
        public const TextFormatFlags Line = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        public const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;
        public const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            if (rad <= 0.5f) { p.AddRectangle(r); return p; }
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, Rectangle r, int rad)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
            g.SmoothingMode = old;
        }

        public static void DrawRound(Graphics g, Color c, Rectangle r, int rad, float width)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float inset = width / 2f;
            var rf = new RectangleF(r.X + inset, r.Y + inset, r.Width - width, r.Height - width);
            using (var p = Round(rf, rad)) using (var pen = new Pen(c, width)) g.DrawPath(pen, p);
            g.SmoothingMode = old;
        }

        /// <summary>Rounded card whose corners sit slightly off square; nudge holds the vertical offset of each corner, clockwise from top left.</summary>
        public static GraphicsPath Wonky(RectangleF r, float rad, float[] nudge)
        {
            var corners = new[]
            {
                new PointF(r.Left, r.Top + nudge[0]), new PointF(r.Right, r.Top + nudge[1]),
                new PointF(r.Right, r.Bottom + nudge[2]), new PointF(r.Left, r.Bottom + nudge[3])
            };
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2f);
            var p = new GraphicsPath();
            for (int i = 0; i < 4; i++)
            {
                PointF c = corners[i], from = Towards(c, corners[(i + 3) % 4], rad), to = Towards(c, corners[(i + 1) % 4], rad);
                p.AddBezier(from, Towards(from, c, rad * 0.56f), Towards(to, c, rad * 0.56f), to);
            }
            p.CloseFigure();
            return p;
        }

        static PointF Towards(PointF from, PointF to, float distance)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y, len = (float)Math.Sqrt(dx * dx + dy * dy);
            return len < 0.001f ? from : new PointF(from.X + dx / len * distance, from.Y + dy / len * distance);
        }

        /// <summary>Soft halo built from stacked translucent strokes.</summary>
        public static void Halo(Graphics g, GraphicsPath path, Color c, float reach, float strength)
        {
            const int Rings = 5;
            for (int i = Rings; i > 0; i--)
                using (var pen = new Pen(Color.FromArgb((int)(strength * 34), c), reach * 2 * i / Rings) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, path);
        }

        static readonly StringFormat centered = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip
        };

        /// <summary>GDI+ text centered on a point. Unlike TextRenderer it follows rotation and scale.</summary>
        public static void FreeText(Graphics g, string text, Font f, Color c, float x, float y)
        {
            using (var b = new SolidBrush(c))
            {
                if (IsTilted(g))
                {
                    // GDI+ keeps a glyph cache for every angle and scale it ever draws, so moving text is filled as a path.
                    var smoothing = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var path = new GraphicsPath())
                    {
                        path.AddString(text, f.FontFamily, (int)f.Style, EmSize(g, f), new PointF(x, y), centered);
                        g.FillPath(b, path);
                    }
                    g.SmoothingMode = smoothing;
                    return;
                }
                var old = g.TextRenderingHint;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.DrawString(text, f, b, x, y, centered);
                g.TextRenderingHint = old;
            }
        }

        /// <summary>Font size in the units GraphicsPath.AddString expects.</summary>
        public static float EmSize(Graphics g, Font f) { return f.SizeInPoints * g.DpiY / 72f; }

        static bool IsTilted(Graphics g)
        {
            using (Matrix m = g.Transform)
            {
                float[] e = m.Elements;
                return e[0] != 1f || e[1] != 0f || e[2] != 0f || e[3] != 1f;
            }
        }

        public static SizeF FreeSize(Graphics g, string text, Font f)
        {
            return g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic);
        }

        public static void Glyph(Graphics g, string glyph, Font f, Color c, Rectangle r)
        {
            TextRenderer.DrawText(g, glyph, f, r, c, Center);
        }

        /// <summary>High-quality downscale that fits inside maxW×maxH.</summary>
        public static Bitmap Thumb(Image src, int maxW, int maxH)
        {
            double k = Math.Min(1.0, Math.Min(maxW / (double)src.Width, maxH / (double)src.Height));
            int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
            var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, w, h);
            }
            return b;
        }

        public static Bitmap LoadBitmap(string path)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(path)))
            using (var img = Image.FromStream(ms))
                return new Bitmap(img);
        }

        /// <summary>Draws an image into r (cover = fill and crop, otherwise fit), clipped to rounded corners.</summary>
        public static void DrawImage(Graphics g, Image img, Rectangle r, int radius, bool cover, Color? checkerBg)
        {
            double k = cover ? Math.Max(r.Width / (double)img.Width, r.Height / (double)img.Height)
                             : Math.Min(r.Width / (double)img.Width, r.Height / (double)img.Height);
            int w = (int)Math.Round(img.Width * k), h = (int)Math.Round(img.Height * k);
            var dst = new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
            var state = g.Save();
            using (var p = Round(r, radius))
            {
                g.SetClip(p, CombineMode.Intersect);
                if (checkerBg.HasValue) DrawChecker(g, cover ? r : dst, checkerBg.Value);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, dst);
            }
            g.Restore(state);
        }

        public static void DrawChecker(Graphics g, Rectangle r, Color baseColor)
        {
            int cell = Theme.S(6);
            using (var b1 = new SolidBrush(baseColor))
            using (var b2 = new SolidBrush(Theme.Blend(baseColor, Theme.Luma(baseColor) > 0.5 ? Color.Black : Color.White, 0.08f)))
            {
                g.FillRectangle(b1, r);
                for (int y = r.Top; y < r.Bottom; y += cell)
                    for (int x = r.Left + (((y - r.Top) / cell) % 2) * cell; x < r.Right; x += cell * 2)
                        g.FillRectangle(b2, x, y, Math.Min(cell, r.Right - x), Math.Min(cell, r.Bottom - y));
            }
        }
    }

    /// <summary>Themed renderer for all context menus.</summary>
    internal class MenuRenderer : ToolStripProfessionalRenderer
    {
        readonly Theme t;

        static readonly bool RoundsMenus = Environment.OSVersion.Version.Build >= 22000;

        public MenuRenderer(Theme t) : base(new MenuColors(t)) { this.t = t; RoundedEdges = false; }

        protected override void InitializeItem(ToolStripItem item)
        {
            base.InitializeItem(item);
            if (item is ToolStripMenuItem) item.Padding = new Padding(0, Theme.S(4), 0, Theme.S(4));
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (!RoundsMenus || !(e.ToolStrip is ToolStripDropDown)) { base.OnRenderToolStripBorder(e); return; }
            // Windows 11 draws the rounded outline itself.
            Native.SetDwm(e.ToolStrip.Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, 2);
            Native.SetDwm(e.ToolStrip.Handle, Native.DWMWA_BORDER_COLOR, Theme.ColorRef(t.Border));
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? t.Text : t.SubText;
            if (e.Item is ToolStripMenuItem && !string.IsNullOrEmpty(((ToolStripMenuItem)e.Item).ShortcutKeyDisplayString)
                && e.Text == ((ToolStripMenuItem)e.Item).ShortcutKeyDisplayString) e.TextColor = t.SubText;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = t.SubText;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = new Rectangle(e.ImageRectangle.X - 2, e.ImageRectangle.Y - 2, e.ImageRectangle.Width + 4, e.ImageRectangle.Height + 4);
            Gfx.FillRound(e.Graphics, t.Accent, r, Theme.S(4));
            Gfx.Glyph(e.Graphics, Glyphs.Check, Fonts.IconSmall, t.AccentText, r);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var r = new Rectangle(Theme.S(4), 1, e.Item.Width - Theme.S(8), e.Item.Height - 2);
            Gfx.FillRound(e.Graphics, t.SurfaceHover, r, Theme.S(4));
        }

        class MenuColors : ProfessionalColorTable
        {
            readonly Theme t;
            public MenuColors(Theme t) { this.t = t; UseSystemColors = false; }
            public override Color ToolStripDropDownBackground { get { return t.Surface; } }
            public override Color ImageMarginGradientBegin { get { return t.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return t.Surface; } }
            public override Color ImageMarginGradientEnd { get { return t.Surface; } }
            public override Color MenuBorder { get { return t.Border; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return t.SurfaceHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return t.SurfaceHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return t.SurfaceHover; } }
            public override Color MenuItemPressedGradientBegin { get { return t.SurfaceHover; } }
            public override Color MenuItemPressedGradientEnd { get { return t.SurfaceHover; } }
            public override Color SeparatorDark { get { return t.Border; } }
            public override Color SeparatorLight { get { return t.Border; } }
        }
    }
}
