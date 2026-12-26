using System.Drawing;

namespace SmartClipboard
{
    /// <summary>What goes on a folder's cover: one of the icon font glyphs, a letter or two, or any emoji.</summary>
    internal static class FolderIcon
    {
        public static readonly string[] Choices =
        {
            "\uE72E", "\uE8D7", "\uEA18", "\uE735", "\uEB52", "\uE80F", "\uE821", "\uE7BE", "\uE77B",
            "\uE8BD", "\uE715", "\uE717", "\uE774", "\uE71B", "\uE943", "\uE756", "\uE8A5", "\uE91B",
            "\uE8D6", "\uE714", "\uE7FC", "\uE719", "\uE8C7", "\uE787", "\uEA80", "\uE7C1", "\uE701"
        };

        public static string Of(SavedFolder folder)
        {
            if (folder.Icon.Length > 0) return folder.Icon;
            if (folder.Secret) return Glyphs.Lock;
            string name = folder.Name.Trim();
            if (name.Length == 0) return "?";
            return name.Substring(0, char.IsSurrogatePair(name, 0) ? 2 : 1).ToUpperInvariant();
        }

        /// <summary>Draws the mark centred on the origin, about size pixels tall, following the graphics transform.</summary>
        public static void Draw(Graphics g, string mark, float size, Color ink)
        {
            bool glyph = mark[0] >= '\uE000' && mark[0] <= '\uF8FF';
            if (!glyph && !char.IsLetterOrDigit(mark, 0))
            {
                var box = new Rectangle((int)(-size * 0.7f), (int)(-size * 0.7f), (int)(size * 1.4f), (int)(size * 1.4f));
                if (ColorEmoji.Draw(g, mark, box, (int)size, ink)) return;
            }
            Font font = glyph ? Fonts.Icon : Fonts.TileMark;
            var state = g.Save();
            float fit = size / font.GetHeight(g) * (glyph ? 1f : 1.15f);
            g.ScaleTransform(fit, fit);
            Gfx.FreeText(g, mark, font, ink, 0, 0);
            g.Restore(state);
        }
    }
}
