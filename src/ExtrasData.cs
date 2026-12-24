using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SmartClipboard
{
    internal class ExtraItem
    {
        public string Value;
        public string Name;
        public string Category;
        public string Search;
        public bool IsCustom;

        /// <summary>Raised and lowered letters look full size in Segoe UI Symbol, so they are drawn in the text font.</summary>
        public bool IsScript { get { return Category == "Superscript" || Category == "Subscript"; } }

        public ExtraItem(string value, string name, string category, string keywords, bool isCustom = false)
        {
            Value = value;
            Name = name;
            Category = category;
            IsCustom = isCustom;
            Search = (name + " " + category + " " + (keywords ?? "") + " " + value).ToLowerInvariant();
        }
    }

    /// <summary>
    /// Full official Unicode 16.0 Emoji catalog (embedded TSV: 1,923 emojis + all 270 flags),
    /// expanded Kaomoji & Symbols catalogs, Unicode Fancy Text generators,
    /// plus persistent Favorites, Recents, and user-created Custom items.
    /// </summary>
    internal static class ExtrasData
    {
        public static readonly string[] EmojiCategories =
        {
            "All", "Favs", "Recent", "Custom", "Smileys", "People", "Animals", "Food", "Travel", "Activities", "Objects", "Symbols", "Flags"
        };

        public static readonly string[] EmojiCategoryIcons =
        {
            "\uE71D", // All
            "\uE734", // Favs (star)
            "\uE81C", // Recent (clock)
            "\uE70F", // Custom (edit/pen)
            "\uE76E", // Smileys
            "\uE716", // People
            "\uE706", // Animals / Nature
            "\uEC32", // Food
            "\uE709", // Travel
            "\uE7FC", // Activities
            "\uEA80", // Objects
            "\uE73E", // Symbols
            "\uE7C1"  // Flags
        };

        public static readonly string[] KaomojiCategories =
        {
            "All", "Favs", "Recent", "Custom", "Happy", "Love", "Greet", "Shrug", "Sad", "Angry", "Shock", "Smug", "Cool", "Dance", "Sleepy", "Food", "Magic", "Animals", "Decor"
        };

        public static readonly string[] SymbolCategories =
        {
            "All", "Favs", "Recent", "Custom", "Arrows", "Math", "Currency", "Greek", "Stars", "Checks", "Marks", "Superscript", "Subscript", "Fractions", "Numbers", "Keys", "Box"
        };

        // Unicode only has some letters raised or lowered. Raised capitals without a form of their own borrow the small one.
        static readonly Dictionary<char, string> SuperscriptMap = BuildScript(
            "0123456789+-=()abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZβγδθφχ",
            "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖᑫʳˢᵗᵘᵛʷˣʸᶻᴬᴮᶜᴰᴱᶠᴳᴴᴵᴶᴷᴸᴹᴺᴼᴾᑫᴿˢᵀᵁⱽᵂˣʸᶻᵝᵞᵟᶿᵠᵡ");
        static readonly Dictionary<char, string> SubscriptMap = BuildScript(
            "0123456789+-=()aehijklmnoprstuvxβγρφχ",
            "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎ₐₑₕᵢⱼₖₗₘₙₒₚᵣₛₜᵤᵥₓᵦᵧᵨᵩᵪ");

        static List<ExtraItem> emojis, kaomojis, symbols;
        public static List<ExtraItem> Emojis { get { return emojis ?? (emojis = LoadEmbeddedEmojis()); } }
        public static List<ExtraItem> Kaomojis { get { return kaomojis ?? (kaomojis = BuildKaomojis()); } }
        public static List<ExtraItem> Symbols { get { return symbols ?? (symbols = BuildSymbols()); } }

        /// <summary>Drops the catalogs; each is rebuilt when its tab is next opened.</summary>
        public static void Release() { emojis = kaomojis = symbols = null; }

        static readonly Dictionary<string, List<string>> recents = new Dictionary<string, List<string>>();
        static readonly Dictionary<string, List<string>> favorites = new Dictionary<string, List<string>>();
        static readonly Dictionary<string, List<ExtraItem>> customs = new Dictionary<string, List<ExtraItem>>();
        static bool recentsLoaded, favoritesLoaded, customsLoaded;
        const int MaxRecents = 36;

        static string RecentsPath { get { return Path.Combine(Program.DataDir, "recent_extras.txt"); } }
        static string FavoritesPath { get { return Path.Combine(Program.DataDir, "favorites_extras.txt"); } }
        static string CustomsPath { get { return Path.Combine(Program.DataDir, "custom_extras.txt"); } }

        // ---------- Custom User Items ----------

        static void EnsureCustoms()
        {
            if (customsLoaded) return;
            customsLoaded = true;
            try
            {
                if (!File.Exists(CustomsPath)) return;
                foreach (string line in File.ReadAllLines(CustomsPath, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 2) continue;
                    string kind = p[0];
                    string val = Unescape(p[1]);
                    string name = p.Length >= 3 && !string.IsNullOrWhiteSpace(p[2]) ? Unescape(p[2]) : val;
                    if (string.IsNullOrEmpty(val)) continue;
                    List<ExtraItem> list;
                    if (!customs.TryGetValue(kind, out list)) { list = new List<ExtraItem>(); customs[kind] = list; }
                    if (!list.Any(x => x.Value == val))
                        list.Add(new ExtraItem(val, name, "Custom", "custom saved mine", true));
                }
            }
            catch { }
        }

        static void SaveCustoms()
        {
            try
            {
                Directory.CreateDirectory(Program.DataDir);
                var lines = new List<string>();
                foreach (var kv in customs)
                    foreach (var it in kv.Value)
                        lines.Add(kv.Key + "\t" + Escape(it.Value) + "\t" + Escape(it.Name));
                File.WriteAllLines(CustomsPath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        static string Escape(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "").Replace("\n", "\\n"); }
        static string Unescape(string s) { return (s ?? "").Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\\", "\\"); }

        public static List<ExtraItem> GetCustoms(string kind)
        {
            EnsureCustoms();
            List<ExtraItem> list;
            return customs.TryGetValue(kind, out list) ? list : new List<ExtraItem>();
        }

        public static bool AddCustom(string kind, string value, string name, bool favorite)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            value = value.Trim();
            name = string.IsNullOrWhiteSpace(name) ? value : name.Trim();
            EnsureCustoms();
            List<ExtraItem> list;
            if (!customs.TryGetValue(kind, out list)) { list = new List<ExtraItem>(); customs[kind] = list; }
            list.RemoveAll(x => x.Value == value);
            list.Insert(0, new ExtraItem(value, name, "Custom", "custom saved mine", true));
            SaveCustoms();
            if (favorite && !IsFavorite(kind, value)) ToggleFavorite(kind, value);
            return true;
        }

        public static bool DeleteCustom(string kind, string value)
        {
            EnsureCustoms();
            List<ExtraItem> list;
            if (!customs.TryGetValue(kind, out list)) return false;
            int removed = list.RemoveAll(x => x.Value == value);
            if (removed > 0) SaveCustoms();
            return removed > 0;
        }

        // ---------- Favorites ----------

        static void EnsureFavorites()
        {
            if (favoritesLoaded) return;
            favoritesLoaded = true;
            try
            {
                if (!File.Exists(FavoritesPath)) return;
                foreach (string line in File.ReadAllLines(FavoritesPath, Encoding.UTF8))
                {
                    int sep = line.IndexOf('\t');
                    if (sep <= 0) continue;
                    string kind = line.Substring(0, sep);
                    string val = line.Substring(sep + 1);
                    if (string.IsNullOrEmpty(val)) continue;
                    List<string> list;
                    if (!favorites.TryGetValue(kind, out list)) { list = new List<string>(); favorites[kind] = list; }
                    if (!list.Contains(val)) list.Add(val);
                }
            }
            catch { }
        }

        public static List<string> GetFavorites(string kind)
        {
            EnsureFavorites();
            List<string> list;
            return favorites.TryGetValue(kind, out list) ? list : new List<string>();
        }

        public static bool IsFavorite(string kind, string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            EnsureFavorites();
            List<string> list;
            return favorites.TryGetValue(kind, out list) && list.Contains(value);
        }

        public static bool ToggleFavorite(string kind, string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            EnsureFavorites();
            List<string> list;
            if (!favorites.TryGetValue(kind, out list)) { list = new List<string>(); favorites[kind] = list; }
            bool added;
            if (list.Contains(value)) { list.Remove(value); added = false; }
            else { list.Insert(0, value); added = true; }
            try
            {
                Directory.CreateDirectory(Program.DataDir);
                var lines = new List<string>();
                foreach (var kv in favorites)
                    foreach (string v in kv.Value)
                        lines.Add(kv.Key + "\t" + v);
                File.WriteAllLines(FavoritesPath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
            return added;
        }

        // ---------- Recents ----------

        static void EnsureRecents()
        {
            if (recentsLoaded) return;
            recentsLoaded = true;
            try
            {
                if (!File.Exists(RecentsPath)) return;
                foreach (string line in File.ReadAllLines(RecentsPath, Encoding.UTF8))
                {
                    int sep = line.IndexOf('\t');
                    if (sep <= 0) continue;
                    string kind = line.Substring(0, sep);
                    string val = line.Substring(sep + 1);
                    if (string.IsNullOrEmpty(val)) continue;
                    List<string> list;
                    if (!recents.TryGetValue(kind, out list)) { list = new List<string>(); recents[kind] = list; }
                    if (!list.Contains(val)) list.Add(val);
                }
            }
            catch { }
        }

        public static List<string> GetRecents(string kind)
        {
            EnsureRecents();
            List<string> list;
            return recents.TryGetValue(kind, out list) ? list : new List<string>();
        }

        public static void RecordRecent(string kind, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            EnsureRecents();
            List<string> list;
            if (!recents.TryGetValue(kind, out list)) { list = new List<string>(); recents[kind] = list; }
            list.Remove(value);
            list.Insert(0, value);
            if (list.Count > MaxRecents) list.RemoveRange(MaxRecents, list.Count - MaxRecents);
            try
            {
                Directory.CreateDirectory(Program.DataDir);
                var lines = new List<string>();
                foreach (var kv in recents)
                    foreach (string v in kv.Value)
                        lines.Add(kv.Key + "\t" + v);
                File.WriteAllLines(RecentsPath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        // ---------- Filtering ----------

        public static List<ExtraItem> Filter(List<ExtraItem> source, string kind, string category, string query)
        {
            var customList = GetCustoms(kind);
            IEnumerable<ExtraItem> q;
            if (category == "Custom")
            {
                q = customList;
            }
            else if (category == "Favs")
            {
                var favs = GetFavorites(kind);
                var map = new Dictionary<string, ExtraItem>();
                foreach (var it in customList) if (!map.ContainsKey(it.Value)) map[it.Value] = it;
                foreach (var it in source) if (!map.ContainsKey(it.Value)) map[it.Value] = it;
                var list = new List<ExtraItem>();
                foreach (string v in favs)
                {
                    ExtraItem found;
                    if (map.TryGetValue(v, out found)) list.Add(found);
                    else list.Add(new ExtraItem(v, v, "Favs", ""));
                }
                q = list;
            }
            else if (category == "Recent")
            {
                var r = GetRecents(kind);
                var map = new Dictionary<string, ExtraItem>();
                foreach (var it in customList) if (!map.ContainsKey(it.Value)) map[it.Value] = it;
                foreach (var it in source) if (!map.ContainsKey(it.Value)) map[it.Value] = it;
                var list = new List<ExtraItem>();
                foreach (string v in r)
                {
                    ExtraItem found;
                    if (map.TryGetValue(v, out found)) list.Add(found);
                    else list.Add(new ExtraItem(v, v, "Recent", ""));
                }
                q = list;
            }
            else if (!string.IsNullOrEmpty(category) && category != "All")
            {
                q = source.Where(x => x.Category == category);
            }
            else
            {
                q = customList.Count > 0 ? customList.Concat(source) : (IEnumerable<ExtraItem>)source;
            }

            if (!string.IsNullOrWhiteSpace(query))
            {
                string[] terms = query.Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                q = q.Where(x => terms.All(t => x.Search.IndexOf(t, StringComparison.Ordinal) >= 0));
            }
            return q.ToList();
        }

        // ---------- Embedded Official Unicode 16.0 Emoji Loader ----------

        static List<ExtraItem> LoadEmbeddedEmojis()
        {
            var list = new List<ExtraItem>(2000);
            try
            {
                using (Stream s = typeof(ExtrasData).Assembly.GetManifestResourceStream("SmartClipboard.emojis.tsv"))
                {
                    if (s != null)
                    {
                        using (var r = new StreamReader(s, Encoding.UTF8))
                        {
                            string line;
                            while ((line = r.ReadLine()) != null)
                            {
                                string[] p = line.Split('\t');
                                if (p.Length < 3) continue;
                                string cat = p[0];
                                string val = p[1];
                                string name = p[2];
                                string kw = p.Length >= 4 ? p[3] : "";
                                list.Add(new ExtraItem(val, name, cat, kw));
                            }
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        // ---------- Fancy Text Generators ----------

        public static List<ExtraItem> GenerateFancy(string rawInput)
        {
            string input = string.IsNullOrWhiteSpace(rawInput) ? "SNAG" : rawInput;
            var list = new List<ExtraItem>
            {
                new ExtraItem(ToScript(input, SuperscriptMap), "Superscript", "Fancy", "power exponent raised"),
                new ExtraItem(ToScript(input, SubscriptMap), SubscriptName, "Fancy", "index lowered"),
                new ExtraItem(ToFormula(input), "Formula: x^2, H_2O, e^{-x}", "Fancy", "math chemistry"),
                new ExtraItem(MapAlpha(input, 0x1D400, 0x1D41A, 0x1D7CE), "Bold Serif", "Fancy", "bold serif"),
                new ExtraItem(MapAlpha(input, 0x1D434, 0x1D44E, 0), "Italic Serif", "Fancy", "italic serif"),
                new ExtraItem(MapAlpha(input, 0x1D468, 0x1D482, 0), "Bold Italic", "Fancy", "bold italic"),
                new ExtraItem(MapAlpha(input, 0x1D5D4, 0x1D5EE, 0x1D7EC), "Sans Bold", "Fancy", "sans bold"),
                new ExtraItem(MapAlpha(input, 0x1D608, 0x1D622, 0), "Sans Italic", "Fancy", "sans italic"),
                new ExtraItem(MapAlpha(input, 0x1D670, 0x1D68A, 0x1D7F6), "Monospace", "Fancy", "mono code typewriter"),
                new ExtraItem(MapAlpha(input, 0x1D538, 0x1D552, 0x1D7D8), "Double-Struck", "Fancy", "double struck blackboard"),
                new ExtraItem(MapAlpha(input, 0x1D4D0, 0x1D4EA, 0), "Bold Script", "Fancy", "script cursive calligraphy"),
                new ExtraItem(MapAlpha(input, 0x1D504, 0x1D51E, 0), "Fraktur", "Fancy", "fraktur gothic medieval"),
                new ExtraItem(MapAlpha(input, 0x1D56C, 0x1D586, 0), "Bold Fraktur", "Fancy", "bold gothic"),
                new ExtraItem(ToCircled(input), "Circled", "Fancy", "circle bubble"),
                new ExtraItem(ToFullwidth(input), "Fullwidth", "Fancy", "vaporwave wide aesthetic"),
                new ExtraItem(ToSmallCaps(input), "Small Caps", "Fancy", "small caps tiny"),
                new ExtraItem(ToUpsideDown(input), "Upside Down", "Fancy", "flip reverse"),
                new ExtraItem(CombineChar(input, '\u0336'), "Strikethrough", "Fancy", "strike cross"),
                new ExtraItem(CombineChar(input, '\u0332'), "Underline", "Fancy", "underline"),
                new ExtraItem(ToSpaced(input), "Spaced Out", "Fancy", "wide aesthetic"),
                new ExtraItem(ToMocking(input), "Mocking Case", "Fancy", "spongebob alternating"),
                new ExtraItem("✨ " + input + " ✨", "Sparkles", "Fancy", "sparkles stars"),
                new ExtraItem("『 " + input + " 』", "Brackets", "Fancy", "japanese brackets"),
                new ExtraItem("【 " + input + " 】", "Bold Brackets", "Fancy", "lenticular brackets"),
                new ExtraItem("★·.·´¯`·.·★ " + input + " ★·.·´¯`·.·★", "Retro Stars", "Fancy", "retro aesthetic"),
            };
            var favs = GetFavorites("fancy");
            if (favs.Count > 0) list = list.OrderByDescending(x => favs.Contains(x.Name)).ToList();
            return list;
        }

        static string MapAlpha(string s, int upperBase, int lowerBase, int digitBase)
        {
            var sb = new StringBuilder(s.Length * 2);
            foreach (char c in s)
            {
                if (c >= 'A' && c <= 'Z' && upperBase != 0) sb.Append(char.ConvertFromUtf32(upperBase + (c - 'A')));
                else if (c >= 'a' && c <= 'z' && lowerBase != 0)
                {
                    if (lowerBase == 0x1D44E && c == 'h') sb.Append('\u210E');
                    else sb.Append(char.ConvertFromUtf32(lowerBase + (c - 'a')));
                }
                else if (c >= '0' && c <= '9' && digitBase != 0) sb.Append(char.ConvertFromUtf32(digitBase + (c - '0')));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static string ToCircled(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c >= 'A' && c <= 'Z') sb.Append((char)(0x24B6 + (c - 'A')));
                else if (c >= 'a' && c <= 'z') sb.Append((char)(0x24D0 + (c - 'a')));
                else if (c >= '1' && c <= '9') sb.Append((char)(0x2460 + (c - '1')));
                else if (c == '0') sb.Append('\u24EA');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static string ToFullwidth(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c >= '!' && c <= '~') sb.Append((char)(0xFF01 + (c - '!')));
                else if (c == ' ') sb.Append('\u3000');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static readonly string SmallCapsMap = "ᴀʙᴄᴅᴇꜰɢʜɪᴊᴋʟᴍɴᴏᴘǫʀsᴛᴜᴠᴡxʏᴢ";
        static string ToSmallCaps(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(c >= 'a' && c <= 'z' ? SmallCapsMap[c - 'a'] : c);
            return sb.ToString();
        }

        static readonly Dictionary<char, char> FlipMap = BuildFlipMap();
        static Dictionary<char, char> BuildFlipMap()
        {
            string normal = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,?!'\"()[]{}<>_";
            string flipped = "ɐqɔpǝɟƃɥıɾʞlɯuodbɹsʇnʌʍxʎz∀qƆpƎℲפHIſʞ˥WNOԀQɹS┴∩ΛMX⅄Z0ƖᄅƐㄣϛ9ㄥ86˙'¿¡,„)(][}{><‾";
            var d = new Dictionary<char, char>();
            int n = Math.Min(normal.Length, flipped.Length);
            for (int i = 0; i < n; i++) d[normal[i]] = flipped[i];
            return d;
        }

        static string ToUpsideDown(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = s.Length - 1; i >= 0; i--)
            {
                char rep;
                sb.Append(FlipMap.TryGetValue(s[i], out rep) ? rep : s[i]);
            }
            return sb.ToString();
        }

        static string CombineChar(string s, char comb)
        {
            var sb = new StringBuilder(s.Length * 2);
            foreach (char c in s) { sb.Append(c); if (!char.IsWhiteSpace(c)) sb.Append(comb); }
            return sb.ToString();
        }

        // ---------- superscript and subscript ----------

        public const string SubscriptName = "Subscript";

        static Dictionary<char, string> BuildScript(string plain, string script)
        {
            var map = new Dictionary<char, string>();
            for (int i = 0; i < plain.Length; i++) map[plain[i]] = script[i].ToString();
            return map;
        }

        static void AddScript(Action<string, string, string, string> add, Dictionary<char, string> map, string category, string keywords)
        {
            var seen = new HashSet<string>();
            foreach (var pair in map)
                if (seen.Add(pair.Value)) add(pair.Value, category + " " + pair.Key, category, keywords);
        }

        static string ToScript(string s, Dictionary<char, string> map)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                string mapped;
                if (map.TryGetValue(c, out mapped) || (map == SubscriptMap && map.TryGetValue(char.ToLowerInvariant(c), out mapped))) sb.Append(mapped);
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static bool CanScript(string s, int from, int to, Dictionary<char, string> map)
        {
            for (int i = from; i < to; i++) if (s[i] != ' ' && !map.ContainsKey(s[i])) return false;
            return true;
        }

        /// <summary>x^2, a_i and e^{-x+1} become real super and subscripts. Without any markers, digits after a letter are lowered (H2O).</summary>
        public static string ToFormula(string s)
        {
            bool marked = s.IndexOf('^') >= 0 || s.IndexOf('_') >= 0;
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!marked)
                {
                    bool follows = i > 0 && (char.IsLetter(s[i - 1]) || s[i - 1] == ')');
                    int from = i;
                    while (follows && i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
                    if (i == from) { sb.Append(c); continue; }
                    sb.Append(ToScript(s.Substring(from, i - from), SubscriptMap));
                    i--;
                    continue;
                }
                if ((c != '^' && c != '_') || i + 1 >= s.Length) { sb.Append(c); continue; }
                Dictionary<char, string> map = c == '^' ? SuperscriptMap : SubscriptMap;
                int start = i + 1, end = start, close = s[start] == '{' ? s.IndexOf('}', start) : -1;
                if (close > 0 && CanScript(s, start + 1, close, map))
                {
                    sb.Append(ToScript(s.Substring(start + 1, close - start - 1), map));
                    i = close;
                    continue;
                }
                if (s[end] == '-' || s[end] == '+') end++;
                int digits = end;
                while (end < s.Length && char.IsDigit(s[end])) end++;
                if (end == digits && end < s.Length && char.IsLetter(s[end])) end++;
                if (end == start || !CanScript(s, start, end, map)) { sb.Append(c); continue; }
                sb.Append(ToScript(s.Substring(start, end - start), map));
                i = end - 1;
            }
            return sb.ToString();
        }

        static List<ExtraItem> InTabOrder(List<ExtraItem> list, string[] categories)
        {
            return list.OrderBy(x => Array.IndexOf(categories, x.Category)).ToList();
        }

        static string ToSpaced(string s)
        {
            var sb = new StringBuilder(s.Length * 2);
            for (int i = 0; i < s.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(s[i]); }
            return sb.ToString();
        }

        static string ToMocking(string s)
        {
            var sb = new StringBuilder(s.Length);
            bool up = false;
            foreach (char c in s)
            {
                if (char.IsLetter(c)) { sb.Append(up ? char.ToUpper(c) : char.ToLower(c)); up = !up; }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        // ---------- Expanded Kaomojis (200+) ----------

        static List<ExtraItem> BuildKaomojis()
        {
            var l = new List<ExtraItem>();
            Action<string, string, string, string> add = (v, n, c, k) => l.Add(new ExtraItem(v, n, c, k));

            // Happy
            add("(◕‿◕)", "Cute Smile", "Happy", "cute happy smile");
            add("(｡◕‿◕｡)", "Sweet Smile", "Happy", "cute happy blush");
            add("(ﾉ◕ヮ◕)ﾉ*:･ﾟ✧", "Magic Sparkle", "Happy", "sparkle magic excited");
            add("(⌒‿⌒)", "Warm Smile", "Happy", "happy warm");
            add("(*^▽^*)", "Starry Happy", "Happy", "joy excited");
            add("(≧▽≦)", "Super Happy", "Happy", "joy laugh excited");
            add("(^‿^)", "Simple Smile", "Happy", "smile happy");
            add("(✿◠‿◠)", "Flower Smile", "Happy", "cute flower");
            add("ヽ(´▽`)/", "Yay Cheer", "Happy", "yay happy arms");
            add("＼(＾O＾)／", "Hooray", "Happy", "celebrate cheer");
            add("(*≧ω≦*)", "Kawaii Joy", "Happy", "cute happy");
            add("(o^▽^o)", "Cheerful", "Happy", "cheerful");
            add("٩(◕‿◕｡)۶", "Excited Dance", "Happy", "yay excited");
            add("(„• ᴗ •„)", "Blushing Smile", "Happy", "shy cute");
            add("(＾▽＾)", "Big Grin", "Happy", "grin smile");
            add("(☆^ー^☆)", "Starry Grin", "Happy", "stars happy");
            add("(*°▽°*)", "Delighted", "Happy", "joy");
            add("(b ᵔ▽ᵔ)b", "Thumbs Up Happy", "Happy", "good nice");
            add("╰(*°▽°*)╯", "Arms Up Joy", "Happy", "yay celebrate");
            add("ヽ(・∀・)ﾉ", "Hello Wave", "Happy", "hi wave");
            add("(*^‿^*)", "Gentle Smile", "Happy", "warm");
            add("(´｡• ᵕ •｡`)", "Soft Smile", "Happy", "cute soft");
            add("ヾ(＾∇＾)", "Friendly Wave", "Happy", "hi hello");
            add("( ﾟヮﾟ)", "Excited", "Happy", "yay");

            // Love
            add("(づ｡◕‿‿◕｡)づ", "Big Hug", "Love", "hug cuddle love");
            add("(っ˘̩╭╮˘̩)っ", "Comfort Hug", "Love", "hug comfort");
            add("(♡°▽°♡)", "Heart Eyes", "Love", "love hearts");
            add("(♥ω♥*)", "In Love", "Love", "love crush");
            add("(｡♥‿♥｡)", "Heart Smile", "Love", "love cute");
            add("( ˘ ³˘)♥", "Blowing Kiss", "Love", "kiss love");
            add("(づ￣ ³￣)づ", "Kiss Hug", "Love", "hug kiss");
            add("♡( ◡‿◡ )", "Soft Love", "Love", "love gentle");
            add("(´,,•ω•,,)♡", "Shy Love", "Love", "shy cute love");
            add("(*˘︶˘*).｡.:*♡", "Dreamy Love", "Love", "dreamy love");
            add("⊂((・▽・))⊃", "Open Hug", "Love", "hug");
            add("(ɔ◔‿◔)ɔ ♥", "Giving Heart", "Love", "heart offer");
            add("♥(ˆ⌣ˆԅ)", "Affection", "Love", "love");
            add("( ˘ ³˘)♥︎", "Sweet Kiss", "Love", "kiss");
            add("(´∀｀)♡", "Happy Love", "Love", "love");
            add("ヽ(♡‿♡)ノ", "Adoring", "Love", "adore");
            add("♡〜٩( ˃́▿˂̀ )۶〜♡", "Heart Party", "Love", "love yay");
            add("(っ´▽`)っ", "Come Here Hug", "Love", "hug");

            // Shrug
            add("¯\\_(ツ)_/¯", "Classic Shrug", "Shrug", "idk whatever shrug");
            add("¯\\_( ͡° ͜ʖ ͡°)_/¯", "Lenny Shrug", "Shrug", "lenny idk");
            add("┐(￣ヘ￣)┌", "Annoyed Shrug", "Shrug", "whatever meh");
            add("乁( •_• )ㄏ", "Blank Shrug", "Shrug", "idk");
            add("¯\\(°_o)/¯", "Confused Shrug", "Shrug", "confused idk");
            add("╮(. ❛ ᴗ ❛.)╭", "Cute Shrug", "Shrug", "cute idk");
            add("(・_・;)", "Awkward", "Shrug", "awkward sweat");
            add("(・・ ) ?", "Confused", "Shrug", "question what");
            add("(◎_◎;)", "Confused Sweat", "Shrug", "nervous what");
            add("┐(‘～`；)┌", "Dunno", "Shrug", "idk");
            add("ヽ(ー_ー )ノ", "Tired Shrug", "Shrug", "meh");
            add("¯\\_(⊙_ʖ⊙)_/¯", "Weird Shrug", "Shrug", "idk");
            add("(´･_･`)", "Unsure", "Shrug", "hmm unsure");
            add("(-_-;)", "Sweatdrop", "Shrug", "awkward");
            add("(￣▽￣*)ゞ", "Sheepish", "Shrug", "oops sorry");

            // Sad
            add("(ಥ﹏ಥ)", "Crying", "Sad", "cry sob sad");
            add("(╥﹏╥)", "Tears Streaming", "Sad", "cry sob");
            add("(；′⌒`)", "About to Cry", "Sad", "sad tear");
            add("(╯︵╰,)", "Heartbroken", "Sad", "sad down");
            add("(っ- ‸ – ς)", "Defeated", "Sad", "tired sad");
            add("(｡•́︿•̀｡)", "Pouting Sad", "Sad", "sad cute");
            add("(T_T)", "Classic Cry", "Sad", "cry sad");
            add("(;_;)", "Teary", "Sad", "cry");
            add("ಥ_ಥ", "Staring Tears", "Sad", "sad shocked");
            add("(´;ω;`)", "Whimper", "Sad", "sad");
            add("(ノ_<。)", "Wiping Tears", "Sad", "cry");
            add("(μ_μ)", "Downcast", "Sad", "sad");
            add("(｡╯︵╰｡)", "Lonely", "Sad", "sad");
            add("o(TヘTo)", "Sobbing", "Sad", "cry");
            add("(っ´ω`c)", "Curled Up", "Sad", "comfort");
            add("(；へ：)", "Holding Tears", "Sad", "sad");
            add("｡ﾟ(ﾟ´Д｀ﾟ)ﾟ｡", "Bawling", "Sad", "cry loud");
            add("( ._.)", "Looking Down", "Sad", "sad shy");

            // Angry
            add("(╯°□°）╯︵ ┻━┻", "Flip Table", "Angry", "table flip rage mad");
            add("┻━┻ ︵ヽ(`Д´)ﾉ︵ ┻━┻", "Double Table Flip", "Angry", "rage double table");
            add("┬─┬ノ( º _ ºノ)", "Put Table Back", "Angry", "calm respect table");
            add("(ಠ_ಠ)", "Disapproval", "Angry", "stare judge disapprove");
            add("(ಠ益ಠ)", "Furious", "Angry", "rage angry");
            add("(ง •̀_•́)ง", "Ready to Fight", "Angry", "fight determined");
            add("(ง'̀-'́)ง", "Put Em Up", "Angry", "fight angry");
            add("(╬ Ò﹏Ó)", "Vein Popping", "Angry", "mad angry");
            add("(¬_¬)", "Side Eye", "Angry", "annoyed unimpressed");
            add("(；一_一)", "Unimpressed", "Angry", "meh annoyed");
            add("(ノಠ益ಠ)ノ彡┻━┻", "Rage Flip", "Angry", "table flip mad");
            add("凸(￣ヘ￣)", "Rude", "Angry", "mad");
            add("(ﾒ` ﾛ ´)", "Yelling", "Angry", "shout mad");
            add("ψ( ` ∇ ´ )ψ", "Evil Laugh", "Angry", "evil");
            add("(ノ°益°)ノ", "Outraged", "Angry", "mad");
            add("(◣_◢)", "Glare", "Angry", "angry glare");
            add("(눈_눈)", "Deadpan Stare", "Angry", "unimpressed");
            add("┌∩┐(◣_◢)┌∩┐", "Double Flip Off", "Angry", "rude mad");

            // Shock
            add("(⊙_⊙)", "Wide Eyed", "Shock", "shocked wow surprised");
            add("(°o°)", "Shocked", "Shock", "omg wow surprised");
            add("Σ(°△°|||)", "Startled", "Shock", "shocked scared");
            add("(ﾟДﾟ;)", "Panicked", "Shock", "panic shock");
            add("(O_O;)", "Stunned", "Shock", "stunned");
            add("ヽ(°〇°)ﾉ", "Whoa", "Shock", "whoa omg");
            add("щ(゜ロ゜щ)", "What?!", "Shock", "what shock");
            add("(⊙_◎)", "Mind Blown", "Shock", "crazy confused");
            add("(°ロ°)!", "Gasp", "Shock", "gasp");
            add("Σ(O_O)", "Shocked Stiff", "Shock", "shock");
            add("(；ﾟДﾟ)", "OMG", "Shock", "omg");
            add("w(°ｏ°)w", "Amazed", "Shock", "wow");
            add("(ﾉﾟ0ﾟ)ﾉ", "Surprised Hands", "Shock", "wow");

            // Smug
            add("( ͡° ͜ʖ ͡°)", "Lenny Face", "Smug", "lenny smug meme wink");
            add("( ͠° ͟ʖ ͡°)", "Skeptical Lenny", "Smug", "lenny sus");
            add("( ͡~ ͜ʖ ͡°)", "Winking Lenny", "Smug", "lenny wink");
            add("(¬‿¬)", "Smirk", "Smug", "smug sly");
            add("(☞ﾟヮﾟ)☞", "Finger Guns Right", "Smug", "ayy cool point");
            add("☜(ﾟヮﾟ☜)", "Finger Guns Left", "Smug", "ayy cool point");
            add("(•̀ᴗ•́)و", "Got This", "Smug", "yes win");
            add("(☆▽☆)", "Amazed", "Smug", "wow stars");
            add("(・ω<)", "Cute Wink", "Smug", "wink cute");
            add("(ゝω・)☆", "Sparkle Wink", "Smug", "wink star");
            add("UwU", "UwU", "Smug", "uwu cute");
            add("OwO", "OwO", "Smug", "owo curious");
            add("( ‾́ ◡ ‾́ )", "Satisfied", "Smug", "proud smug");
            add("(￣ω￣)", "Smug Cat", "Smug", "smug");
            add("(｡•̀ᴗ-)✧", "Confident Wink", "Smug", "wink");
            add("ಠ‿ಠ", "Mischievous", "Smug", "evil smug");
            add("(☞⌐■_■)☞", "Cool Point", "Smug", "cool ayy");

            // Cool
            add("(⌐■_■)", "Deal With It", "Cool", "sunglasses cool");
            add("(•_•) ( •_•)>⌐■-■ (⌐■_■)", "CSI Sunglasses", "Cool", "deal with it meme");
            add("ヾ(⌐■_■)ノ♪", "Cool Groove", "Cool", "music dance cool");
            add("♪┏(・o･)┛♪", "Dancing", "Cool", "dance music");
            add("( ˘▽˘)っ♨", "Coffee Time", "Cool", "tea coffee chill");
            add("(-.-)Zzz...", "Sleeping", "Cool", "sleep tired zzz");
            add("(￣o￣) zzZ", "Deep Sleep", "Cool", "sleep nap");
            add("(*￣ii￣)", "Boss", "Cool", "cool");
            add("ᕦ(ò_óˇ)ᕤ", "Flexing", "Cool", "strong gym flex");
            add("┌( ಠ_ಠ)┘", "Walking Away", "Cool", "walk nope");
            add("ʕ•̀ω•́ʔ✧", "Ready Bear", "Cool", "cool");
            add("ヽ(⌐■_■)ノ♪♬", "Party DJ", "Cool", "music party");
            add("(っ▀¯▀)つ", "Cool Hug", "Cool", "cool");
            add("┌(・。・)┘♪", "Vibing", "Cool", "dance vibe");
            add("(=_=) zzZ", "Sleepy", "Cool", "tired");
            add("m(_ _)m", "Deep Bow", "Cool", "sorry thanks japan");

            // Animals
            add("ʕ•ᴥ•ʔ", "Bear", "Animals", "bear cute");
            add("ʕ •`ᴥ•´ʔ", "Fierce Bear", "Animals", "bear");
            add("(=^･ω･^=)", "Cat", "Animals", "cat kitty meow");
            add("(=^･ｪ･^=)", "Fluffy Cat", "Animals", "cat");
            add("(^・ω・^ )", "Curious Cat", "Animals", "cat");
            add("(=｀ω´=)", "Grumpy Cat", "Animals", "cat");
            add("(^._.^)ﾉ", "Waving Cat", "Animals", "cat");
            add("▼・ᴥ・▼", "Dog", "Animals", "dog puppy");
            add("∪･ω･∪", "Puppy", "Animals", "dog cute");
            add("／(•ㅅ•)＼", "Bunny", "Animals", "rabbit bunny");
            add("(•ө•)♡", "Bird", "Animals", "bird cute");
            add("<コ:彡", "Squid", "Animals", "squid ocean");
            add("ᄽὁȍ ̪ őὀᄿ", "Spider", "Animals", "spider");
            add("Ƹ̵̡Ӝ̵̨̄Ʒ", "Butterfly", "Animals", "butterfly");
            add("><(((º>", "Fish", "Animals", "fish");
            add("ʕ·͡ᴥ·ʔ", "Polar Bear", "Animals", "bear");
            add("(ㅇㅅㅇ❀)", "Cute Bunny", "Animals", "bunny");

            // Decor / Aesthetic Text Dividers
            add("✧･ﾟ: *✧･ﾟ:*", "Sparkle Trail", "Decor", "sparkle aesthetic divider");
            add("*:･ﾟ✧*:･ﾟ✧", "Sparkle End", "Decor", "sparkle aesthetic");
            add("⋆｡°✩", "Star Dust", "Decor", "stars aesthetic");
            add("｡･:*:･ﾟ★,｡･:*:･ﾟ☆", "Star Ribbon", "Decor", "stars divider");
            add("━━━━━━━━━━━━", "Heavy Divider", "Decor", "line separator");
            add("────────────", "Thin Divider", "Decor", "line separator");
            add("•·················•", "Dotted Divider", "Decor", "dots separator");
            add("≪ ◦ ❖ ◦ ≫", "Diamond Ornament", "Decor", "ornament divider");
            add("╰── ⋅ ⋅ ── ✩ ── ⋅ ⋅ ──╯", "Star Banner", "Decor", "banner divider");
            add("┌─── ･ ｡ﾟ☆: *.☽ .* :☆ﾟ. ───┐", "Moon Frame Top", "Decor", "moon aesthetic");
            add("└─── ･ ｡ﾟ☆: *.☽ .* :☆ﾟ. ───┘", "Moon Frame Bottom", "Decor", "moon aesthetic");
            add("Loading… ██████▒▒▒▒ 60%", "Loading Bar", "Decor", "progress bar fun");
            add("▄︻デ══━一", "Pew Pew", "Decor", "meme text art");
            add("(っ◔◡◔)っ ♥", "Sweet Offer", "Decor", "cute heart");

            // Second helping, sorted into the categories above by InTabOrder
            add("(๑˃ᴗ˂)ﻭ", "Yes!", "Happy", "yay win fist");
            add("(๑>◡<๑)", "Giggle", "Happy", "laugh cute");
            add("(⁀ᗢ⁀)", "Content", "Happy", "smile calm");
            add("(˶ᵔ ᵕ ᵔ˶)", "Rosy Smile", "Happy", "blush soft cute");
            add("( ˶ˆᗜˆ˵ )", "Beaming", "Happy", "laugh open smile");
            add("(≧◡≦)", "Squee", "Happy", "joy cute");
            add("(￣▽￣)ノ", "Easy Going", "Happy", "chill hey");
            add("ヽ(>∀<☆)ノ", "Woohoo", "Happy", "yay celebrate star");
            add("(ﾉ´ヮ`)ﾉ*: ･ﾟ", "Tossing Glitter", "Happy", "sparkle celebrate");
            add("(๑•̀ㅂ•́)و✧", "Nailed It", "Happy", "win yes determined");
            add("(⸝⸝⸝• ω •⸝⸝⸝)", "Bashful", "Happy", "blush shy");
            add("☆*:.｡.o(≧▽≦)o.｡.:*☆", "Big Celebration", "Happy", "party stars");
            add("(｡>﹏<｡)", "Flustered", "Love", "shy blush crush");
            add("(⁄ ⁄•⁄ω⁄•⁄ ⁄)", "Heavy Blush", "Love", "shy embarrassed");
            add("(´ε｀ )♡", "Smooch", "Love", "kiss");
            add("(づ ◕‿◕ )づ", "Hug Me", "Love", "hug cuddle");
            add("(つ≧▽≦)つ", "Running Hug", "Love", "hug excited");
            add("(˘⌣˘ʃƪ)", "Lovestruck", "Love", "dreamy crush");
            add("♡´･ᴗ･`♡", "Two Hearts", "Love", "cute love");
            add("(◍•ᴗ•◍)❤", "Red Heart", "Love", "love cute");
            add("(*´▽`*)❤", "Fond", "Love", "love adore");
            add("૮₍ ˶ᵔ ᵕ ᵔ˶ ₎ა", "Cuddly", "Love", "cute soft love");
            add("( ˘͈ ᵕ ˘͈♡)", "Tender", "Love", "soft love");
            add("(っ◔◡◔)っ", "Hug Offer", "Love", "hug");
            add("┐(´ー｀)┌", "Oh Well", "Shrug", "whatever");
            add("╮(╯▽╰)╭", "What Can You Do", "Shrug", "sigh whatever");
            add("╮(￣_￣)╭", "Not My Problem", "Shrug", "whatever meh");
            add("ʅ(°_°)ʃ", "No Clue", "Shrug", "idk confused");
            add("(＠_＠)", "Dizzy", "Shrug", "confused lost");
            add("(・・;)ゞ", "Scratching Head", "Shrug", "awkward confused");
            add("(¯ . ¯;)", "Um", "Shrug", "awkward pause");
            add("(•ิ_•ิ)?", "Huh", "Shrug", "question confused");
            add("( •̯́ ₃ •̯̀)", "Sulky Hmm", "Shrug", "unsure pout");
            add("(个_个)", "Two Tears", "Sad", "cry");
            add("(´-ω-`)", "Glum", "Sad", "down tired");
            add("(ᗒᗣᗕ)՞", "Wailing", "Sad", "cry loud");
            add("(｡•́ - •̀｡)", "Hurt", "Sad", "sad small");
            add("( ⚈̥̥̥̥̥́⌢⚈̥̥̥̥̥̀)", "Big Wet Eyes", "Sad", "cry tears");
            add("(ノД`)・゜・。", "Running Off Crying", "Sad", "cry sob");
            add("( •̥́ ˍ •̀ू )", "Holding It In", "Sad", "tear");
            add(".·´¯`(>▂<)´¯`·.", "Tear Fountain", "Sad", "cry sob");
            add("(๑•́ ₃ •̀๑)", "Pout", "Sad", "sulk");
            add("( ˃̣̣̥⌓˂̣̣̥ )", "Weepy", "Sad", "cry");
            add("(•̀o•́)ง", "Fired Up", "Angry", "fight");
            add("(｀皿´＃)", "Teeth Gritted", "Angry", "mad rage");
            add("(╬ಠ益ಠ)", "Boiling", "Angry", "rage mad");
            add("(っ•̀ω•́)っ", "Fists Out", "Angry", "fight cute");
            add("(⋋▂⋌)", "Scowl", "Angry", "mad glare");
            add("٩(╬ʘ益ʘ╬)۶", "Losing It", "Angry", "rage scream");
            add("ヽ(`⌒´メ)ノ", "Shaking Fists", "Angry", "mad");
            add("(҂⌣̀_⌣́)", "Tough", "Angry", "serious");
            add("(｡•ˇ‸ˇ•｡)", "Grumpy", "Angry", "pout mad");
            add("ಠ╭╮ಠ", "Not Happy", "Angry", "disapprove");
            add("┻━┻ ミ＼(≧ロ≦＼)", "Table Throw", "Angry", "flip rage");
            add("(-_- )ノ⌒┴┴", "Lazy Table Flip", "Angry", "bored flip");
            add("(ʘᗩʘ')", "Aghast", "Shock", "horror");
            add("Σ(っ °Д °;)っ", "Oh No", "Shock", "panic");
            add("(ﾉ)ﾟДﾟ(ヽ)", "Scream", "Shock", "panic yell");
            add("(;;;*_*)", "Sweating", "Shock", "nervous");
            add("〣( ºΔº )〣", "Horrified", "Shock", "scared");
            add("(°ロ°) !", "Alert", "Shock", "surprise");
            add("＼(º □ º l|l)/", "Terrified", "Shock", "scared fear");
            add("(⊙ˍ⊙)", "Caught", "Shock", "stare");
            add("∑(ΦдΦlll", "Freaked Out", "Shock", "scared");
            add("(」°ロ°)」", "Calling Out", "Shock", "shout");
            add("(͠≖ ͜ʖ͠≖)", "Plotting Lenny", "Smug", "lenny scheme");
            add("( ͡ᵔ ͜ʖ ͡ᵔ )", "Happy Lenny", "Smug", "lenny");
            add("(ಠ‿↼)", "Sly Wink", "Smug", "wink");
            add("(￢‿￢ )", "Knowing Look", "Smug", "smirk");
            add("(◔‿◔)", "Sure, Jan", "Smug", "eye roll");
            add("(◔_◔)", "Eye Roll", "Smug", "annoyed whatever");
            add("( ˙꒳˙ )", "Blank Cute", "Smug", "neutral");
            add("(≖ᴗ≖๑)", "Up To Something", "Smug", "scheme");
            add("(¬ᴗ¬)", "Told You", "Smug", "smirk");
            add("(  ⚆ _ ⚆ )", "Suspicious", "Smug", "sus stare");
            add("(▀̿Ĺ̯▀̿ ̿)", "Shades", "Cool", "sunglasses");
            add("ᕙ(⇀‸↼‶)ᕗ", "Strong", "Cool", "flex gym");
            add("ᕙ(`▿´)ᕗ", "Pumped", "Cool", "flex gym");
            add("(•̀ᴗ•́ )ゞ", "Salute", "Cool", "yes sir");
            add("(￣^￣)ゞ", "Serious Salute", "Cool", "yes sir");
            add("_(:3」∠)_", "Lying Flat", "Cool", "lazy tired meme");
            add("( •_•)>⌐■-■", "Putting On Shades", "Cool", "sunglasses meme");
            add("c(⌒(_'ω')_", "Flopped", "Cool", "lazy");
            add("(・ω・)ノ", "Hi There", "Greet", "hello wave");
            add("( ´ ▽ ` )ﾉ", "Hello", "Greet", "hi wave");
            add("(｡･∀･)ﾉﾞ", "Hey Hey", "Greet", "hi wave");
            add("(*・ω・)ﾉ", "Morning", "Greet", "hello hi");
            add("ヾ(・ω・*)", "Hiya", "Greet", "hello wave");
            add("(^-^*)/", "Friendly Hi", "Greet", "hello wave");
            add("(≧∇≦)/", "Excited Hi", "Greet", "hello");
            add("(￣▽￣)/", "Yo", "Greet", "hey hi");
            add("ヾ(☆▽☆)", "Starry Hello", "Greet", "hi excited");
            add("( ´ ω ` )ノﾞ", "Bye Bye", "Greet", "goodbye wave");
            add("(ToT)/~~~", "Tearful Goodbye", "Greet", "bye miss you");
            add("(´• ω •`)ﾉ", "Soft Hello", "Greet", "hi gentle");
            add("(シ_ _)シ", "Bowing Down", "Greet", "respect thanks");
            add("(人´∀`*)", "Thank You", "Greet", "thanks please");
            add("(人 •͈ᴗ•͈)", "Pretty Please", "Greet", "please thanks");
            add("(シ. .)シ", "Humble Bow", "Greet", "sorry thanks");
            add("(－ω－) zzZ", "Dozing", "Sleepy", "sleep nap");
            add("(∪｡∪)｡｡｡zzZ", "Fast Asleep", "Sleepy", "sleep night");
            add("(´〜｀*) zzz", "Drooling Sleep", "Sleepy", "sleep");
            add("( ´￣ω￣`)Zzz", "Nodding Off", "Sleepy", "sleep tired");
            add("(－.－)...zzz", "Out Cold", "Sleepy", "sleep");
            add("( ¯ ¨̯ ¯̥̥ )", "Exhausted", "Sleepy", "tired");
            add("(´ぅω・`)", "Rubbing Eyes", "Sleepy", "tired wake morning");
            add("(－_－) zzZ", "Bored to Sleep", "Sleepy", "sleep boring");
            add("~(˘▾˘~)", "Drifting", "Sleepy", "dreamy sleepy");
            add("( ˘ω˘ )", "Peaceful", "Sleepy", "calm sleep");
            add("( ꈍᴗꈍ)", "Cozy", "Sleepy", "warm sleepy");
            add("ヾ(´〇｀)ﾉ♪♪♪", "Singing", "Dance", "music sing");
            add("♪(´▽｀)", "Humming", "Dance", "music happy");
            add("♪♬((d⌒ω⌒b))♬♪", "Headphones", "Dance", "music listen");
            add("(～￣▽￣)～", "Smooth Moves", "Dance", "dance");
            add("~(˘▽˘~)", "Sway Left", "Dance", "dance");
            add("(~˘▽˘)~", "Sway Right", "Dance", "dance");
            add("ƪ(˘⌣˘)ʃ", "Belly Dance", "Dance", "dance");
            add("〜(￣▽￣〜)", "Groove", "Dance", "dance");
            add("(ﾉ≧∀≦)ﾉ♪", "Party Time", "Dance", "dance music");
            add("└(＾＾)┐", "Boogie", "Dance", "dance");
            add("┌(★ｏ☆)┘", "Disco", "Dance", "dance party");
            add("(つ≧∀≦)つ♬", "Rave", "Dance", "music party");
            add("ヘ( ̄ω ̄ヘ)", "Shimmy", "Dance", "dance");
            add("( ˘▽˘)っ旦", "Tea For You", "Food", "tea drink");
            add("(っ˘ڡ˘ς)", "Yummy", "Food", "delicious eat");
            add("( ˘ڡ˘)", "Tasty", "Food", "delicious eat");
            add("(*´ڡ`●)", "That Was Good", "Food", "delicious eat");
            add("(っ˘ω˘)っ旦~", "Warm Drink", "Food", "tea coffee");
            add("(＾▽＾)っ🍜", "Noodles", "Food", "ramen eat");
            add("(　＾＾)＿旦~~", "Serving Tea", "Food", "tea");
            add("ヽ(°◇° )ノ🍕", "Pizza Time", "Food", "pizza eat");
            add("( ＾＾)っ🍰", "Cake", "Food", "dessert birthday");
            add("( ^_^)o自自o(^_^ )", "Cheers", "Food", "beer drink toast");
            add("(＾◡＾)っ🍪", "Cookie", "Food", "snack sweet");
            add("(ᵔᴥᵔ)っ☕", "Coffee Break", "Food", "coffee drink");
            add("(∩｀-´)⊃━☆ﾟ.*･｡ﾟ", "Casting a Spell", "Magic", "wizard magic wand");
            add("(ﾉ>ω<)ﾉ :｡･:*:･ﾟ’★", "Magic Dust", "Magic", "sparkle wizard");
            add("(⊃｡•́‿•̀｡)⊃━✿✿✿✿✿✿", "Flower Spell", "Magic", "magic wand");
            add("(੭ˊ꒳ˋ)੭✧", "Good Vibes", "Magic", "sparkle magic");
            add("(つ◕౪◕)つ━☆ﾟ.*･｡ﾟ", "Wizard", "Magic", "magic wand");
            add("(∩^o^)⊃━☆", "Abracadabra", "Magic", "magic wand");
            add("⊂(･ω･*⊂)", "Reaching Out", "Magic", "gentle");
            add("✧*｡٩(ˊᗜˋ*)و✧*｡", "Shining", "Magic", "sparkle happy");
            add("ฅ^•ﻌ•^ฅ", "Cat Paws", "Animals", "cat kitty");
            add("ฅ(＾・ω・＾ฅ)", "Playful Cat", "Animals", "cat paw");
            add("/ᐠ｡ꞈ｡ᐟ\\", "Sitting Cat", "Animals", "cat");
            add("(=①ω①=)", "Night Cat", "Animals", "cat eyes");
            add("(^=◕ᴥ◕=^)", "Happy Cat", "Animals", "cat");
            add("(＾• ω •＾)", "Kitten", "Animals", "cat cute");
            add("૮₍ ˃ ⤙ ˂ ₎ა", "Tiny Puppy", "Animals", "dog cute");
            add("(U・x・U)", "Puppy Face", "Animals", "dog");
            add("U^ｪ^U", "Happy Dog", "Animals", "dog");
            add("(ᵔᴥᵔ)", "Friendly Dog", "Animals", "dog");
            add("(・(ｪ)・)", "Round Bear", "Animals", "bear");
            add("ʕ￫ᴥ￩ʔ", "Squinting Bear", "Animals", "bear");
            add("ʕっ•ᴥ•ʔっ", "Bear Hug", "Animals", "bear hug");
            add("(\\_/)  ( •_•)", "Standing Bunny", "Animals", "rabbit");
            add("( ⓛ ω ⓛ *)", "Big Eyed Cat", "Animals", "cat");
            add("（・⊝・）", "Penguin", "Animals", "bird");
            add("(´・(oo)・｀)", "Pig", "Animals", "pig oink");
            add("~>`)~~~", "Snake", "Animals", "snake");
            add("くコ:彡", "Swimming Squid", "Animals", "squid ocean");
            add(">°))))彡", "Big Fish", "Animals", "fish ocean");
            add("三( ε:)", "Snail", "Animals", "slow");
            add("@( * O * )@", "Koala", "Animals", "koala");
            add("˚₊‧꒰ა ♡ ໒꒱ ‧₊˚", "Winged Heart", "Decor", "heart wings aesthetic");
            add("⊹ ࣪ ˖", "Tiny Sparkles", "Decor", "sparkle aesthetic");
            add("·̩͙꒰ঌ ໒꒱·̩͙", "Wings", "Decor", "aesthetic");
            add("˗ˏˋ ★ ˎˊ˗", "Star Accent", "Decor", "star aesthetic");
            add(".・゜゜・　　・゜゜・．", "Wave of Dots", "Decor", "divider");
            add("✦ ─── ✦ ─── ✦", "Star Line", "Decor", "divider");
            add("•·.·´¯`·.·•", "Little Waves", "Decor", "divider retro");
            add("▁ ▂ ▃ ▄ ▅ ▆ ▇ █", "Rising Bars", "Decor", "volume blocks");
            add("⋅•⋅⊰∙∘☽༓☾∘∙⊱⋅•⋅", "Moon Divider", "Decor", "moon divider");
            add("【☆】★【☆】", "Star Badges", "Decor", "stars");

            return InTabOrder(l, KaomojiCategories);
        }

        // ---------- Symbols ----------

        static List<ExtraItem> BuildSymbols()
        {
            var l = new List<ExtraItem>();
            Action<string, string, string, string> add = (v, n, c, k) => l.Add(new ExtraItem(v, n, c, k));

            // Arrows
            add("→", "Right Arrow", "Arrows", "right arrow");
            add("←", "Left Arrow", "Arrows", "left arrow");
            add("↑", "Up Arrow", "Arrows", "up arrow");
            add("↓", "Down Arrow", "Arrows", "down arrow");
            add("↔", "Left Right Arrow", "Arrows", "both arrow");
            add("↕", "Up Down Arrow", "Arrows", "vertical arrow");
            add("↗", "Up-Right Arrow", "Arrows", "diagonal external");
            add("↘", "Down-Right Arrow", "Arrows", "diagonal");
            add("↙", "Down-Left Arrow", "Arrows", "diagonal");
            add("↖", "Up-Left Arrow", "Arrows", "diagonal");
            add("⇒", "Double Right Arrow", "Arrows", "implies arrow");
            add("⇐", "Double Left Arrow", "Arrows", "arrow");
            add("⇔", "Double Both Arrow", "Arrows", "iff equivalent");
            add("↩", "Return Left", "Arrows", "undo back");
            add("↪", "Return Right", "Arrows", "redo forward");
            add("↻", "Clockwise", "Arrows", "refresh reload");
            add("↺", "Counterclockwise", "Arrows", "undo refresh");
            add("➜", "Heavy Right Arrow", "Arrows", "right");
            add("➤", "Black Right Arrow", "Arrows", "right pointer");
            add("➔", "Wide Right Arrow", "Arrows", "right");
            add("⟶", "Long Right Arrow", "Arrows", "long right");
            add("⟵", "Long Left Arrow", "Arrows", "long left");

            // Math
            add("±", "Plus-Minus", "Math", "plus minus");
            add("×", "Multiplication", "Math", "times multiply");
            add("÷", "Division", "Math", "divide");
            add("≠", "Not Equal", "Math", "not equal");
            add("≈", "Almost Equal", "Math", "approx about");
            add("≡", "Identical To", "Math", "equivalent");
            add("≤", "Less or Equal", "Math", "lte");
            add("≥", "Greater or Equal", "Math", "gte");
            add("∞", "Infinity", "Math", "infinite loop");
            add("√", "Square Root", "Math", "sqrt radical");
            add("∑", "Summation", "Math", "sum sigma");
            add("∏", "Product", "Math", "prod");
            add("∫", "Integral", "Math", "calculus");
            add("∂", "Partial Derivative", "Math", "calculus");
            add("∆", "Delta Increment", "Math", "change diff");
            add("∇", "Nabla Gradient", "Math", "gradient");
            add("∈", "Element Of", "Math", "in set");
            add("∉", "Not Element Of", "Math", "not in set");
            add("∩", "Intersection", "Math", "set and");
            add("∪", "Union", "Math", "set or");
            add("⊂", "Subset Of", "Math", "subset");
            add("∀", "For All", "Math", "universal logic");
            add("∃", "There Exists", "Math", "exists logic");
            add("¬", "Logical Not", "Math", "not");
            add("∧", "Logical And", "Math", "and");
            add("∨", "Logical Or", "Math", "or");
            add("⊕", "XOR", "Math", "xor direct sum");
            add("∅", "Empty Set", "Math", "null empty");
            add("°", "Degree", "Math", "temperature angle");
            add("‰", "Per Mille", "Math", "percent");

            // Currency
            add("$", "Dollar", "Currency", "usd money");
            add("€", "Euro", "Currency", "eur money");
            add("£", "Pound", "Currency", "gbp money");
            add("¥", "Yen / Yuan", "Currency", "jpy cny money");
            add("¢", "Cent", "Currency", "cent money");
            add("₹", "Indian Rupee", "Currency", "inr money");
            add("₽", "Ruble", "Currency", "rub money");
            add("₩", "Won", "Currency", "krw money");
            add("₿", "Bitcoin", "Currency", "btc crypto");
            add("₺", "Turkish Lira", "Currency", "try money");
            add("CHF", "Swiss Franc", "Currency", "chf money");
            add("د.ج", "Algerian Dinar", "Currency", "dzd money");

            // Greek
            add("α", "Alpha", "Greek", "alpha");
            add("β", "Beta", "Greek", "beta");
            add("γ", "Gamma", "Greek", "gamma");
            add("δ", "Delta", "Greek", "delta");
            add("ε", "Epsilon", "Greek", "epsilon");
            add("ζ", "Zeta", "Greek", "zeta");
            add("η", "Eta", "Greek", "eta");
            add("θ", "Theta", "Greek", "theta");
            add("λ", "Lambda", "Greek", "lambda");
            add("μ", "Mu / Micro", "Greek", "mu micro");
            add("π", "Pi", "Greek", "pi 3.14");
            add("ρ", "Rho", "Greek", "rho");
            add("σ", "Sigma", "Greek", "sigma");
            add("τ", "Tau", "Greek", "tau");
            add("φ", "Phi", "Greek", "phi golden");
            add("ψ", "Psi", "Greek", "psi");
            add("ω", "Omega", "Greek", "omega");
            add("Ω", "Capital Omega", "Greek", "ohm omega");
            add("Δ", "Capital Delta", "Greek", "delta");
            add("Σ", "Capital Sigma", "Greek", "sigma");
            add("Π", "Capital Pi", "Greek", "pi");
            add("Φ", "Capital Phi", "Greek", "phi");
            add("Ψ", "Capital Psi", "Greek", "psi");
            add("Θ", "Capital Theta", "Greek", "theta");

            // Stars
            add("★", "Black Star", "Stars", "star solid");
            add("☆", "White Star", "Stars", "star outline");
            add("✦", "Four Pointed Star", "Stars", "sparkle star");
            add("✧", "White Four Pointed Star", "Stars", "sparkle");
            add("✩", "Outlined Star", "Stars", "star");
            add("✪", "Circled Star", "Stars", "star");
            add("♥", "Black Heart", "Stars", "heart love");
            add("♡", "White Heart", "Stars", "heart outline");
            add("❥", "Rotated Heart", "Stars", "heart");
            add("♠", "Spade", "Stars", "card");
            add("♣", "Club", "Stars", "card");
            add("♦", "Diamond", "Stars", "card");
            add("♪", "Eighth Note", "Stars", "music");
            add("♫", "Beamed Notes", "Stars", "music");
            add("☀", "Sun", "Stars", "sun");
            add("☾", "Moon", "Stars", "moon");
            add("☁", "Cloud", "Stars", "cloud");
            add("☂", "Umbrella", "Stars", "rain");
            add("❄", "Snowflake", "Stars", "snow");
            add("✿", "Florette", "Stars", "flower");

            // Checks
            add("✓", "Check Mark", "Checks", "check tick yes");
            add("✔", "Heavy Check Mark", "Checks", "check bold yes");
            add("✕", "Multiplication X", "Checks", "close x no");
            add("✖", "Heavy X", "Checks", "close bold no");
            add("✗", "Ballot X", "Checks", "cross no");
            add("☐", "Ballot Box", "Checks", "checkbox empty todo");
            add("☑", "Checked Box", "Checks", "checkbox done");
            add("☒", "Crossed Box", "Checks", "checkbox x");
            add("•", "Bullet", "Checks", "dot list");
            add("◦", "White Bullet", "Checks", "dot circle");
            add("▪", "Small Square", "Checks", "bullet square");
            add("▫", "White Small Square", "Checks", "bullet");
            add("●", "Black Circle", "Checks", "dot circle");
            add("○", "White Circle", "Checks", "circle");
            add("■", "Black Square", "Checks", "square");
            add("□", "White Square", "Checks", "square");
            add("▲", "Up Triangle", "Checks", "triangle");
            add("▼", "Down Triangle", "Checks", "triangle dropdown");
            add("◆", "Black Diamond", "Checks", "diamond");
            add("◇", "White Diamond", "Checks", "diamond");
            add("⚠", "Warning", "Checks", "warn alert");
            add("⚡", "Lightning", "Checks", "bolt fast");
            add("⚙", "Gear", "Checks", "settings");

            // Marks
            add("—", "Em Dash", "Marks", "dash long punctuation");
            add("–", "En Dash", "Marks", "dash medium punctuation");
            add("…", "Ellipsis", "Marks", "dots three");
            add("·", "Middle Dot", "Marks", "dot interpunct");
            add("«", "Left Guillemet", "Marks", "quote");
            add("»", "Right Guillemet", "Marks", "quote");
            add("“", "Left Double Quote", "Marks", "quote");
            add("”", "Right Double Quote", "Marks", "quote");
            add("‘", "Left Single Quote", "Marks", "quote");
            add("’", "Right Single Quote", "Marks", "quote");
            add("§", "Section Sign", "Marks", "law section");
            add("¶", "Pilcrow", "Marks", "paragraph");
            add("†", "Dagger", "Marks", "footnote");
            add("‡", "Double Dagger", "Marks", "footnote");
            add("©", "Copyright", "Marks", "copyright");
            add("®", "Registered", "Marks", "trademark");
            add("™", "Trademark", "Marks", "tm");
            add("№", "Numero", "Marks", "number");
            add("¿", "Inverted Question", "Marks", "spanish");
            add("¡", "Inverted Exclamation", "Marks", "spanish");

            AddScript(add, SuperscriptMap, "Superscript", "power exponent raised small");
            AddScript(add, SubscriptMap, "Subscript", "sub index lowered small");

            string[] fractions = { "½ 1/2", "⅓ 1/3", "⅔ 2/3", "¼ 1/4", "¾ 3/4", "⅕ 1/5", "⅖ 2/5", "⅗ 3/5", "⅘ 4/5", "⅙ 1/6", "⅚ 5/6", "⅐ 1/7", "⅛ 1/8", "⅜ 3/8", "⅝ 5/8", "⅞ 7/8", "⅑ 1/9", "⅒ 1/10" };
            foreach (string f in fractions) add(f.Substring(0, 1), f.Substring(2), "Fractions", "fraction");
            add("⁄", "Fraction Slash", "Fractions", "fraction slash build your own");
            for (int n = 1; n <= 20; n++) add(((char)(0x245F + n)).ToString(), "Circled " + n, "Numbers", "circle number");
            for (int n = 1; n <= 12; n++) add(((char)(0x215F + n)).ToString(), "Roman " + n, "Numbers", "roman numeral");

            // Keys
            add("⌘", "Command", "Keys", "cmd mac key keyboard");
            add("⌥", "Option", "Keys", "alt mac key keyboard");
            add("⇧", "Shift", "Keys", "shift key keyboard");
            add("⌃", "Control", "Keys", "ctrl key keyboard");
            add("⏎", "Return / Enter", "Keys", "enter key keyboard");
            add("⌫", "Backspace", "Keys", "delete key keyboard");
            add("⌦", "Forward Delete", "Keys", "del key keyboard");
            add("⎋", "Escape", "Keys", "esc key keyboard");
            add("⇥", "Tab", "Keys", "tab key keyboard");
            add("⇪", "Caps Lock", "Keys", "caps key keyboard");
            add("␣", "Space", "Keys", "space key keyboard");
            add("⊞", "Windows Key", "Keys", "win key keyboard");
            add("⏏", "Eject", "Keys", "eject keyboard");

            // Box Drawing & Blocks
            add("─", "Horizontal", "Box", "line box");
            add("│", "Vertical", "Box", "line box");
            add("┌", "Top Left", "Box", "corner box");
            add("┐", "Top Right", "Box", "corner box");
            add("└", "Bottom Left", "Box", "corner box");
            add("┘", "Bottom Right", "Box", "corner box");
            add("├", "Tee Right", "Box", "tree box");
            add("┤", "Tee Left", "Box", "tree box");
            add("┬", "Tee Down", "Box", "tree box");
            add("┴", "Tee Up", "Box", "tree box");
            add("┼", "Cross", "Box", "grid box");
            add("═", "Double Horiz", "Box", "line box");
            add("║", "Double Vert", "Box", "line box");
            add("█", "Full Block", "Box", "progress block");
            add("▓", "Dark Shade", "Box", "block shade");
            add("▒", "Medium Shade", "Box", "block shade");
            add("░", "Light Shade", "Box", "block shade");

            return InTabOrder(l, SymbolCategories);
        }
    }
}
