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

        public ExtraItem(string value, string name, string category, string keywords)
        {
            Value = value;
            Name = name;
            Category = category;
            Search = (name + " " + category + " " + (keywords ?? "") + " " + value).ToLowerInvariant();
        }
    }

    /// <summary>Curated catalogs for Emojis, Kaomojis, Symbols, and Unicode Fancy Text generators.</summary>
    internal static class ExtrasData
    {
        public static readonly string[] EmojiCategories =
        {
            "All", "Favs", "Recent", "Smileys", "People", "Animals", "Food", "Travel", "Activities", "Objects", "Symbols", "Flags"
        };

        public static readonly string[] EmojiCategoryIcons =
        {
            "\uE71D", // All (grid)
            "\uE734", // Favs (star)
            "\uE81C", // Recent (clock)
            "\uE76E", // Smileys
            "\uE716", // People
            "\uE706", // Animals / Nature (sun)
            "\uEC32", // Food (cafe)
            "\uE709", // Travel (airplane)
            "\uE7FC", // Activities (game)
            "\uEA80", // Objects (lightbulb)
            "\uE73E", // Symbols (check)
            "\uE7C1"  // Flags (flag)
        };

        public static readonly string[] KaomojiCategories =
        {
            "All", "Favs", "Recent", "Happy", "Love", "Shrug", "Sad", "Angry", "Shock", "Smug", "Cool", "Animals"
        };

        public static readonly string[] SymbolCategories =
        {
            "All", "Favs", "Recent", "Arrows", "Math", "Currency", "Greek", "Stars", "Checks", "Marks", "Powers", "Keys"
        };

        public static readonly List<ExtraItem> Emojis = BuildEmojis();
        public static readonly List<ExtraItem> Kaomojis = BuildKaomojis();
        public static readonly List<ExtraItem> Symbols = BuildSymbols();

        static readonly Dictionary<string, List<string>> recents = new Dictionary<string, List<string>>();
        static readonly Dictionary<string, List<string>> favorites = new Dictionary<string, List<string>>();
        static bool recentsLoaded, favoritesLoaded;
        const int MaxRecents = 36;

        static string RecentsPath { get { return Path.Combine(Program.DataDir, "recent_extras.txt"); } }
        static string FavoritesPath { get { return Path.Combine(Program.DataDir, "favorites_extras.txt"); } }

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

        public static List<ExtraItem> Filter(List<ExtraItem> source, string kind, string category, string query)
        {
            IEnumerable<ExtraItem> q;
            if (category == "Favs")
            {
                var favs = GetFavorites(kind);
                var map = new Dictionary<string, ExtraItem>();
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
                q = source;
            }

            if (!string.IsNullOrWhiteSpace(query))
            {
                string[] terms = query.Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                q = q.Where(x => terms.All(t => x.Search.IndexOf(t, StringComparison.Ordinal) >= 0));
            }
            return q.ToList();
        }

        // ---------- Fancy Text Generators ----------

        public static List<ExtraItem> GenerateFancy(string rawInput)
        {
            string input = string.IsNullOrWhiteSpace(rawInput) ? "Smart Clipboard" : rawInput;
            var list = new List<ExtraItem>
            {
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
            };
            // Float favorited Fancy styles to the top
            var favs = GetFavorites("fancy");
            if (favs.Count > 0)
            {
                list = list.OrderByDescending(x => favs.Contains(x.Name)).ToList();
            }
            return list;
        }

        static string MapAlpha(string s, int upperBase, int lowerBase, int digitBase)
        {
            var sb = new StringBuilder(s.Length * 2);
            foreach (char c in s)
            {
                if (c >= 'A' && c <= 'Z' && upperBase != 0)
                    sb.Append(char.ConvertFromUtf32(upperBase + (c - 'A')));
                else if (c >= 'a' && c <= 'z' && lowerBase != 0)
                {
                    // Fix Unicode mathematical italic 'h' hole
                    if (lowerBase == 0x1D44E && c == 'h') sb.Append('\u210E');
                    else sb.Append(char.ConvertFromUtf32(lowerBase + (c - 'a')));
                }
                else if (c >= '0' && c <= '9' && digitBase != 0)
                    sb.Append(char.ConvertFromUtf32(digitBase + (c - '0')));
                else
                    sb.Append(c);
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
            foreach (char c in s)
            {
                if (c >= 'a' && c <= 'z') sb.Append(SmallCapsMap[c - 'a']);
                else sb.Append(c);
            }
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

        static string ToSpaced(string s)
        {
            var sb = new StringBuilder(s.Length * 2);
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(s[i]);
            }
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

        // ---------- Catalogs ----------

        static List<ExtraItem> BuildEmojis()
        {
            var l = new List<ExtraItem>();
            Action<string, string, string, string> add = (v, n, c, k) => l.Add(new ExtraItem(v, n, c, k));

            // Smileys & Emotion (incl. Unicode 14 / 15 / 16)
            add("😀", "Grinning Face", "Smileys", "happy smile grin");
            add("😃", "Grinning Big Eyes", "Smileys", "happy smile joy");
            add("😄", "Grinning Smiling Eyes", "Smileys", "happy laugh smile");
            add("😁", "Beaming Face", "Smileys", "grin smile teeth");
            add("😆", "Grinning Squinting", "Smileys", "laugh xd haha");
            add("😅", "Grinning Sweat", "Smileys", "nervous relief laugh");
            add("🤣", "Rolling on Floor Laughing", "Smileys", "rofl lmao lol laugh");
            add("😂", "Face with Tears of Joy", "Smileys", "lol laugh cry haha");
            add("🙂", "Slightly Smiling", "Smileys", "smile ok fine");
            add("🙃", "Upside-Down Face", "Smileys", "sarcasm silly");
            add("🫠", "Melting Face", "Smileys", "melt awkward heat new");
            add("😉", "Winking Face", "Smileys", "wink flirt");
            add("😊", "Smiling Face", "Smileys", "blush happy warm");
            add("😇", "Smiling with Halo", "Smileys", "angel innocent good");
            add("🥰", "Smiling with Hearts", "Smileys", "love adore crush");
            add("😍", "Heart Eyes", "Smileys", "love crush wow");
            add("🤩", "Star-Struck", "Smileys", "wow amazing star");
            add("😘", "Blowing a Kiss", "Smileys", "kiss love");
            add("😗", "Kissing Face", "Smileys", "kiss");
            add("☺️", "Smiling Face", "Smileys", "blush cute");
            add("😚", "Kissing Closed Eyes", "Smileys", "kiss");
            add("😙", "Kissing Smiling Eyes", "Smileys", "kiss");
            add("🥲", "Smiling with Tear", "Smileys", "proud touched sad happy");
            add("😋", "Savoring Food", "Smileys", "yum delicious tasty");
            add("😛", "Tongue Out", "Smileys", "playful silly");
            add("😜", "Winking Tongue", "Smileys", "crazy playful wink");
            add("🤪", "Zany Face", "Smileys", "crazy goofy wild");
            add("😝", "Squinting Tongue", "Smileys", "bleh silly");
            add("🤑", "Money Mouth", "Smileys", "rich cash dollar");
            add("🤗", "Hugging Face", "Smileys", "hug warm");
            add("🤭", "Hand Over Mouth", "Smileys", "oops giggle");
            add("🫢", "Face Open Eyes Hand Over Mouth", "Smileys", "gasp omg new");
            add("🫣", "Peeking Eye", "Smileys", "shy peek scared new");
            add("🤫", "Shushing Face", "Smileys", "quiet secret shh");
            add("🤔", "Thinking Face", "Smileys", "think hmm wonder");
            add("🫡", "Saluting Face", "Smileys", "salute respect yes sir new");
            add("🤐", "Zipper Mouth", "Smileys", "secret zip quiet");
            add("🤨", "Raised Eyebrow", "Smileys", "skeptical sus doubt");
            add("😐", "Neutral Face", "Smileys", "meh blank");
            add("😑", "Expressionless", "Smileys", "annoyed blank");
            add("😶", "No Mouth", "Smileys", "speechless silent");
            add("🫥", "Dotted Line Face", "Smileys", "invisible hide introvert new");
            add("😶‍🌫️", "Face in Clouds", "Smileys", "foggy dreamy");
            add("😏", "Smirking Face", "Smileys", "smug sly");
            add("😒", "Unamused Face", "Smileys", "meh annoyed side eye");
            add("🙄", "Rolling Eyes", "Smileys", "whatever annoyed");
            add("😬", "Grimacing", "Smileys", "awkward yikes cringe");
            add("😮‍💨", "Face Exhaling", "Smileys", "sigh relief phew");
            add("🤥", "Lying Face", "Smileys", "pinocchio lie");
            add("🫨", "Shaking Face", "Smileys", "shock vibrate omg new");
            add("🙂‍↔️", "Head Shaking Horizontally", "Smileys", "no shake head new");
            add("🙂‍↕️", "Head Shaking Vertically", "Smileys", "yes nod head new");
            add("😌", "Relieved Face", "Smileys", "calm peace");
            add("😔", "Pensive Face", "Smileys", "sad thoughtful");
            add("😪", "Sleepy Face", "Smileys", "tired nap");
            add("🤤", "Drooling Face", "Smileys", "hungry yum");
            add("😴", "Sleeping Face", "Smileys", "sleep zzz tired");
            add("🫩", "Face with Bags Under Eyes", "Smileys", "exhausted tired new");
            add("😷", "Medical Mask", "Smileys", "sick mask");
            add("🤒", "Thermometer", "Smileys", "fever sick");
            add("🤕", "Head Bandage", "Smileys", "hurt injured");
            add("🤢", "Nauseated", "Smileys", "sick gross");
            add("🤮", "Vomiting", "Smileys", "sick puke");
            add("🤧", "Sneezing", "Smileys", "sick cold");
            add("🥵", "Hot Face", "Smileys", "heat sweat");
            add("🥶", "Cold Face", "Smileys", "freeze ice");
            add("🥴", "Woozy Face", "Smileys", "drunk dizzy");
            add("😵", "Dizzy Face", "Smileys", "knocked out");
            add("😵‍💫", "Face with Spiral Eyes", "Smileys", "hypnotized dizzy");
            add("🤯", "Exploding Head", "Smileys", "mind blown shocked wow");
            add("🤠", "Cowboy Hat", "Smileys", "yeehaw western");
            add("🥳", "Partying Face", "Smileys", "party celebrate birthday");
            add("🥸", "Disguised Face", "Smileys", "incognito spy");
            add("😎", "Sunglasses", "Smileys", "cool chill shades");
            add("🤓", "Nerd Face", "Smileys", "geek glasses smart");
            add("🧐", "Monocle Face", "Smileys", "inspect curious smart");
            add("😕", "Confused Face", "Smileys", "confused hmm");
            add("🫤", "Diagonal Mouth", "Smileys", "meh skeptical unsure new");
            add("😟", "Worried Face", "Smileys", "anxious concern");
            add("🙁", "Slightly Frowning", "Smileys", "sad frown");
            add("☹️", "Frowning Face", "Smileys", "sad");
            add("😮", "Open Mouth", "Smileys", "wow surprised");
            add("😯", "Hushed Face", "Smileys", "surprised oh");
            add("😲", "Astonished", "Smileys", "shocked amazed");
            add("😳", "Flushed Face", "Smileys", "embarrassed shy blush");
            add("🥺", "Pleading Face", "Smileys", "puppy eyes please cute");
            add("🥹", "Holding Back Tears", "Smileys", "touched grateful cry new");
            add("😦", "Frowning Open Mouth", "Smileys", "shock");
            add("😧", "Anguished Face", "Smileys", "pain worry");
            add("😨", "Fearful Face", "Smileys", "scared worry");
            add("😰", "Anxious Sweat", "Smileys", "nervous stress");
            add("😥", "Sad Relieved", "Smileys", "phew sweat");
            add("😢", "Crying Face", "Smileys", "sad tear cry");
            add("😭", "Loudly Crying", "Smileys", "sob cry sad laugh");
            add("😱", "Screaming in Fear", "Smileys", "shocked scared omg");
            add("😖", "Confounded", "Smileys", "frustrated cringe");
            add("😣", "Persevering", "Smileys", "struggle ugh");
            add("😞", "Disappointed", "Smileys", "sad down");
            add("😓", "Downcast Sweat", "Smileys", "hard work sweat");
            add("😩", "Weary Face", "Smileys", "tired dramatic");
            add("😫", "Tired Face", "Smileys", "exhausted whine");
            add("🥱", "Yawning Face", "Smileys", "sleepy bored");
            add("😤", "Steam from Nose", "Smileys", "angry triumph hmph");
            add("😡", "Pouting Face", "Smileys", "rage mad furious");
            add("😠", "Angry Face", "Smileys", "mad angry");
            add("🤬", "Cursing Face", "Smileys", "swear angry");
            add("😈", "Smiling Devil", "Smileys", "evil mischief");
            add("👿", "Angry Devil", "Smileys", "devil mad");
            add("💀", "Skull", "Smileys", "dead lmao rip");
            add("☠️", "Skull and Crossbones", "Smileys", "danger pirate");
            add("💩", "Pile of Poo", "Smileys", "poop crap");
            add("🤡", "Clown Face", "Smileys", "clown joke");
            add("👹", "Ogre", "Smileys", "monster oni");
            add("👺", "Goblin", "Smileys", "tengu mask");
            add("👻", "Ghost", "Smileys", "spooky boo");
            add("👽", "Alien", "Smileys", "ufo space");
            add("👾", "Alien Monster", "Smileys", "arcade game pixel");
            add("🤖", "Robot", "Smileys", "bot ai tech");
            add("😺", "Grinning Cat", "Smileys", "cat smile");
            add("😸", "Grinning Cat Smiling Eyes", "Smileys", "cat happy");
            add("😹", "Cat Tears of Joy", "Smileys", "cat lol");
            add("😻", "Heart-Eyes Cat", "Smileys", "cat love");
            add("😼", "Wry Smile Cat", "Smileys", "cat smug");
            add("😽", "Kissing Cat", "Smileys", "cat kiss");
            add("🙀", "Weary Cat", "Smileys", "cat shock");
            add("😿", "Crying Cat", "Smileys", "cat sad");
            add("😾", "Pouting Cat", "Smileys", "cat mad");
            add("🙈", "See-No-Evil", "Smileys", "monkey shy oops");
            add("🙉", "Hear-No-Evil", "Smileys", "monkey");
            add("🙊", "Speak-No-Evil", "Smileys", "monkey");
            add("❤️", "Red Heart", "Smileys", "love heart");
            add("🧡", "Orange Heart", "Smileys", "love heart");
            add("💛", "Yellow Heart", "Smileys", "love heart");
            add("💚", "Green Heart", "Smileys", "love heart");
            add("💙", "Blue Heart", "Smileys", "love heart");
            add("💜", "Purple Heart", "Smileys", "love heart");
            add("🖤", "Black Heart", "Smileys", "love dark");
            add("🤍", "White Heart", "Smileys", "love pure");
            add("🤎", "Brown Heart", "Smileys", "love");
            add("🩷", "Pink Heart", "Smileys", "love cute new");
            add("🩵", "Light Blue Heart", "Smileys", "love cyan new");
            add("🩶", "Grey Heart", "Smileys", "love silver new");
            add("💔", "Broken Heart", "Smileys", "sad breakup");
            add("❤️‍🔥", "Heart on Fire", "Smileys", "passion love fire");
            add("❤️‍🩹", "Mending Heart", "Smileys", "heal love");
            add("💕", "Two Hearts", "Smileys", "love cute");
            add("💞", "Revolving Hearts", "Smileys", "love");
            add("💓", "Beating Heart", "Smileys", "love pulse");
            add("💗", "Growing Heart", "Smileys", "love");
            add("💖", "Sparkling Heart", "Smileys", "love sparkle");
            add("💘", "Heart with Arrow", "Smileys", "cupid love");
            add("💝", "Heart with Ribbon", "Smileys", "gift love");
            add("💋", "Kiss Mark", "Smileys", "lips kiss");
            add("💯", "Hundred Points", "Smileys", "100 perfect facts");
            add("💢", "Anger Symbol", "Smileys", "angry mad");
            add("💥", "Collision", "Smileys", "boom bang");
            add("💫", "Dizzy Star", "Smileys", "sparkle star");
            add("💦", "Sweat Droplets", "Smileys", "water sweat");
            add("💨", "Dashing Away", "Smileys", "fast wind run");
            add("🕳️", "Hole", "Smileys", "hole");
            add("💬", "Speech Balloon", "Smileys", "chat message comment");
            add("💭", "Thought Balloon", "Smileys", "think idea");
            add("💤", "Zzz", "Smileys", "sleep tired");

            // People & Body
            add("👋", "Waving Hand", "People", "hello hi bye wave");
            add("🤚", "Raised Back of Hand", "People", "stop hand");
            add("🖐️", "Hand with Fingers Splayed", "People", "five high five");
            add("✋", "Raised Hand", "People", "stop high five");
            add("🖖", "Vulcan Salute", "People", "spock star trek");
            add("🫱", "Rightwards Hand", "People", "hand reach new");
            add("🫲", "Leftwards Hand", "People", "hand reach new");
            add("🫳", "Palm Down Hand", "People", "drop dismiss new");
            add("🫴", "Palm Up Hand", "People", "offer catch new");
            add("🫷", "Leftwards Pushing Hand", "People", "push stop wait new");
            add("🫸", "Rightwards Pushing Hand", "People", "push stop high five new");
            add("👌", "OK Hand", "People", "ok nice perfect");
            add("🤌", "Pinched Fingers", "People", "italian chef kiss");
            add("🤏", "Pinching Hand", "People", "small tiny little");
            add("✌️", "Victory Hand", "People", "peace two");
            add("🤞", "Crossed Fingers", "People", "luck hope");
            add("🫰", "Hand with Index and Thumb Crossed", "People", "finger heart money snap new");
            add("🤟", "Love-You Gesture", "People", "rock love");
            add("🤘", "Sign of Horns", "People", "rock metal");
            add("🤙", "Call Me Hand", "People", "shaka chill call");
            add("👈", "Point Left", "People", "left arrow");
            add("👉", "Point Right", "People", "right arrow");
            add("👆", "Point Up", "People", "up arrow");
            add("🖕", "Middle Finger", "People", "rude");
            add("👇", "Point Down", "People", "down arrow");
            add("☝️", "Index Pointing Up", "People", "one idea wait");
            add("🫵", "Index Pointing at Viewer", "People", "you point new");
            add("👍", "Thumbs Up", "People", "yes ok good like approve");
            add("👎", "Thumbs Down", "People", "no bad dislike");
            add("✊", "Raised Fist", "People", "power solid");
            add("👊", "Fist Bump", "People", "bro punch");
            add("🤛", "Left Fist", "People", "bump");
            add("🤜", "Right Fist", "People", "bump");
            add("👏", "Clapping Hands", "People", "applause bravo clap");
            add("🙌", "Raising Hands", "People", "hooray celebrate praise");
            add("🫶", "Heart Hands", "People", "love heart new");
            add("👐", "Open Hands", "People", "hug jazz");
            add("🤲", "Palms Up Together", "People", "pray please");
            add("🤝", "Handshake", "People", "deal agree partner");
            add("🙏", "Folded Hands", "People", "please thanks pray");
            add("✍️", "Writing Hand", "People", "write note");
            add("💅", "Nail Polish", "People", "sassy nails");
            add("🤳", "Selfie", "People", "phone camera");
            add("💪", "Flexed Biceps", "People", "strong gym flex");
            add("🦾", "Mechanical Arm", "People", "cyborg robot");
            add("👂", "Ear", "People", "listen hear");
            add("👃", "Nose", "People", "smell");
            add("🧠", "Brain", "People", "smart think mind");
            add("🫀", "Anatomical Heart", "People", "heart organ");
            add("👀", "Eyes", "People", "look see watch sus");
            add("👁️", "Eye", "People", "see look");
            add("👅", "Tongue", "People", "taste");
            add("👄", "Mouth", "People", "lips");
            add("🫦", "Biting Lip", "People", "nervous flirt new");
            add("👶", "Baby", "People", "child");
            add("🧒", "Child", "People", "kid");
            add("👦", "Boy", "People", "male");
            add("👧", "Girl", "People", "female");
            add("🧑", "Person", "People", "adult");
            add("👨", "Man", "People", "male");
            add("👩", "Woman", "People", "female");
            add("🧔", "Person with Beard", "People", "beard");
            add("👴", "Old Man", "People", "elder");
            add("👵", "Old Woman", "People", "elder");
            add("👨‍💻", "Technologist Man", "People", "dev coder programmer");
            add("👩‍💻", "Technologist Woman", "People", "dev coder programmer");
            add("🧑‍🎨", "Artist", "People", "paint design");
            add("🧑‍🚀", "Astronaut", "People", "space rocket");
            add("🧑‍🔬", "Scientist", "People", "lab research");
            add("🧑‍⚕️", "Health Worker", "People", "doctor nurse");
            add("🧑‍🍳", "Cook", "People", "chef food");
            add("🧑‍🎓", "Student", "People", "graduate school");
            add("🕵️", "Detective", "People", "spy search");
            add("🥷", "Ninja", "People", "stealth");
            add("🦸", "Superhero", "People", "hero");
            add("🧙", "Mage", "People", "wizard magic");
            add("🧛", "Vampire", "People", "dracula");
            add("🧟", "Zombie", "People", "undead");
            add("👑", "Crown", "People", "king queen royal");
            add("🤦", "Facepalm", "People", "duh oops fail");
            add("🤷", "Shrug", "People", "idk whatever");
            add("🙋", "Person Raising Hand", "People", "question me");
            add("🙇", "Person Bowing", "People", "sorry respect");
            add("💃", "Woman Dancing", "People", "dance party");
            add("🕺", "Man Dancing", "People", "dance party");
            add("🏃", "Person Running", "People", "run fast");
            add("🧘", "Person in Lotus Position", "People", "yoga zen calm");
            add("🫂", "People Hugging", "People", "hug comfort");
            add("👥", "Busts in Silhouette", "People", "users team group");
            add("🗣️", "Speaking Head", "People", "talk shout");
            add("👣", "Footprints", "People", "steps walk");

            // Animals & Nature
            add("🐶", "Dog Face", "Animals", "puppy dog pet");
            add("🐱", "Cat Face", "Animals", "kitty cat pet");
            add("🐭", "Mouse Face", "Animals", "mouse");
            add("🐹", "Hamster", "Animals", "pet cute");
            add("🐰", "Rabbit Face", "Animals", "bunny");
            add("🦊", "Fox", "Animals", "fox clever");
            add("🐻", "Bear", "Animals", "bear");
            add("🐻‍❄️", "Polar Bear", "Animals", "arctic bear");
            add("🐼", "Panda", "Animals", "panda cute");
            add("🐨", "Koala", "Animals", "koala");
            add("🐯", "Tiger Face", "Animals", "tiger");
            add("🦁", "Lion", "Animals", "lion king");
            add("🐮", "Cow Face", "Animals", "cow");
            add("🐷", "Pig Face", "Animals", "pig");
            add("🐸", "Frog", "Animals", "frog pepe");
            add("🐵", "Monkey Face", "Animals", "monkey");
            add("🐔", "Chicken", "Animals", "bird");
            add("🐧", "Penguin", "Animals", "linux penguin");
            add("🐦", "Bird", "Animals", "bird tweet");
            add("🐦‍🔥", "Phoenix", "Animals", "fire bird rebirth new");
            add("🐦‍⬛", "Black Bird", "Animals", "crow raven new");
            add("🦅", "Eagle", "Animals", "bird");
            add("🦆", "Duck", "Animals", "duck rubber");
            add("🪿", "Goose", "Animals", "honk bird new");
            add("🦉", "Owl", "Animals", "owl night wise");
            add("🦇", "Bat", "Animals", "night vampire");
            add("🐺", "Wolf", "Animals", "wolf");
            add("🐴", "Horse Face", "Animals", "horse");
            add("🦄", "Unicorn", "Animals", "magic unicorn");
            add("🐝", "Honeybee", "Animals", "bee");
            add("🐛", "Bug", "Animals", "bug code insect");
            add("🦋", "Butterfly", "Animals", "nature pretty");
            add("🐌", "Snail", "Animals", "slow");
            add("🐞", "Lady Beetle", "Animals", "bug lucky");
            add("🕷️", "Spider", "Animals", "web");
            add("🦂", "Scorpion", "Animals", "scorpio");
            add("🐢", "Turtle", "Animals", "slow turtle");
            add("🐍", "Snake", "Animals", "python snake");
            add("🦎", "Lizard", "Animals", "reptile");
            add("🦖", "T-Rex", "Animals", "dinosaur");
            add("🦕", "Sauropod", "Animals", "dinosaur");
            add("🐙", "Octopus", "Animals", "octopus");
            add("🪼", "Jellyfish", "Animals", "ocean sea new");
            add("🦀", "Crab", "Animals", "rust crab");
            add("🐬", "Dolphin", "Animals", "ocean");
            add("🐳", "Whale", "Animals", "docker whale");
            add("🦈", "Shark", "Animals", "shark");
            add("🐊", "Crocodile", "Animals", "alligator");
            add("🐘", "Elephant", "Animals", "elephant");
            add("🦒", "Giraffe", "Animals", "tall");
            add("🐪", "Camel", "Animals", "desert");
            add("🦩", "Flamingo", "Animals", "pink bird");
            add("🦚", "Peacock", "Animals", "bird");
            add("🦜", "Parrot", "Animals", "party parrot");
            add("🐉", "Dragon", "Animals", "dragon");
            add("🐾", "Paw Prints", "Animals", "pet paw");
            add("💐", "Bouquet", "Animals", "flowers");
            add("🌸", "Cherry Blossom", "Animals", "flower spring sakura");
            add("🪷", "Lotus", "Animals", "flower zen new");
            add("🌹", "Rose", "Animals", "flower love");
            add("🌺", "Hibiscus", "Animals", "flower");
            add("🌻", "Sunflower", "Animals", "flower sun");
            add("🌷", "Tulip", "Animals", "flower");
            add("🪻", "Hyacinth", "Animals", "flower purple new");
            add("🌱", "Seedling", "Animals", "grow plant");
            add("🌲", "Evergreen Tree", "Animals", "tree forest");
            add("🌳", "Deciduous Tree", "Animals", "tree");
            add("🌴", "Palm Tree", "Animals", "beach tropical");
            add("🌵", "Cactus", "Animals", "desert");
            add("🌿", "Herb", "Animals", "plant leaf nature");
            add("🍀", "Four Leaf Clover", "Animals", "luck green");
            add("🍁", "Maple Leaf", "Animals", "autumn canada");
            add("🍂", "Fallen Leaf", "Animals", "autumn");
            add("🍄", "Mushroom", "Animals", "fungi");
            add("🔥", "Fire", "Animals", "lit hot flame fire");
            add("⚡", "High Voltage", "Animals", "lightning fast zap bolt");
            add("✨", "Sparkles", "Animals", "magic shine stars new");
            add("🌟", "Glowing Star", "Animals", "star shine");
            add("⭐", "Star", "Animals", "star favorite");
            add("☀️", "Sun", "Animals", "sunny day bright");
            add("🌙", "Crescent Moon", "Animals", "night moon dark");
            add("🌕", "Full Moon", "Animals", "moon night");
            add("🌈", "Rainbow", "Animals", "color rainbow");
            add("☁️", "Cloud", "Animals", "cloud weather");
            add("⛅", "Sun Behind Cloud", "Animals", "weather");
            add("⛈️", "Thunder Cloud", "Animals", "storm");
            add("🌧️", "Cloud with Rain", "Animals", "rain weather");
            add("❄️", "Snowflake", "Animals", "cold winter snow");
            add("☃️", "Snowman", "Animals", "winter");
            add("🌪️", "Tornado", "Animals", "storm wind");
            add("💧", "Droplet", "Animals", "water drop");
            add("🌊", "Water Wave", "Animals", "ocean sea wave");
            add("☄️", "Comet", "Animals", "space meteor");
            add("🪐", "Ringed Planet", "Animals", "saturn space");

            // Food & Drink
            add("🍏", "Green Apple", "Food", "apple fruit");
            add("🍎", "Red Apple", "Food", "apple fruit");
            add("🍊", "Tangerine", "Food", "orange fruit");
            add("🍋", "Lemon", "Food", "sour citrus");
            add("🍋‍🟩", "Lime", "Food", "citrus green new");
            add("🍌", "Banana", "Food", "fruit");
            add("🍉", "Watermelon", "Food", "summer fruit");
            add("🍇", "Grapes", "Food", "fruit");
            add("🍓", "Strawberry", "Food", "fruit berry");
            add("🫐", "Blueberries", "Food", "berry fruit");
            add("🍒", "Cherries", "Food", "fruit");
            add("🍑", "Peach", "Food", "fruit");
            add("🥭", "Mango", "Food", "fruit");
            add("🍍", "Pineapple", "Food", "fruit");
            add("🥥", "Coconut", "Food", "tropical");
            add("🥑", "Avocado", "Food", "avocado");
            add("🌶️", "Hot Pepper", "Food", "spicy chili");
            add("🌽", "Ear of Corn", "Food", "corn");
            add("🥕", "Carrot", "Food", "vegetable");
            add("🧄", "Garlic", "Food", "cook");
            add("🥐", "Croissant", "Food", "bread french");
            add("🍞", "Bread", "Food", "toast");
            add("🧀", "Cheese Wedge", "Food", "cheese");
            add("🍳", "Cooking Egg", "Food", "breakfast");
            add("🥞", "Pancakes", "Food", "breakfast");
            add("🧇", "Waffle", "Food", "breakfast");
            add("🥩", "Cut of Meat", "Food", "steak");
            add("🍗", "Poultry Leg", "Food", "chicken");
            add("🌭", "Hot Dog", "Food", "fast food");
            add("🍔", "Hamburger", "Food", "burger food");
            add("🍟", "French Fries", "Food", "fries food");
            add("🍕", "Pizza", "Food", "pizza food");
            add("🥪", "Sandwich", "Food", "lunch");
            add("🌮", "Taco", "Food", "taco food");
            add("🌯", "Burrito", "Food", "wrap");
            add("🥗", "Green Salad", "Food", "healthy");
            add("🍝", "Spaghetti", "Food", "pasta");
            add("🍜", "Steaming Bowl", "Food", "ramen noodles");
            add("🍛", "Curry Rice", "Food", "curry");
            add("🍣", "Sushi", "Food", "sushi japanese");
            add("🥟", "Dumpling", "Food", "gyoza");
            add("🍿", "Popcorn", "Food", "movie popcorn drama");
            add("🍦", "Soft Ice Cream", "Food", "ice cream dessert");
            add("🍩", "Doughnut", "Food", "donut sweet");
            add("🍪", "Cookie", "Food", "cookie snack");
            add("🎂", "Birthday Cake", "Food", "cake birthday party");
            add("🍰", "Shortcake", "Food", "cake dessert");
            add("🧁", "Cupcake", "Food", "dessert");
            add("🍫", "Chocolate Bar", "Food", "chocolate sweet");
            add("🍬", "Candy", "Food", "sweet");
            add("🍯", "Honey Pot", "Food", "sweet");
            add("☕", "Hot Beverage", "Food", "coffee tea morning");
            add("🍵", "Teacup", "Food", "tea matcha");
            add("🧋", "Bubble Tea", "Food", "boba tea");
            add("🥤", "Cup with Straw", "Food", "soda drink");
            add("🧃", "Beverage Box", "Food", "juice");
            add("🍺", "Beer Mug", "Food", "beer cheers");
            add("🥂", "Clinking Glasses", "Food", "cheers toast celebrate");
            add("🍷", "Wine Glass", "Food", "wine drink");
            add("🍸", "Cocktail Glass", "Food", "martini drink");
            add("🧊", "Ice", "Food", "cold cube");

            // Travel & Places
            add("🌍", "Globe Europe-Africa", "Travel", "earth world global");
            add("🌎", "Globe Americas", "Travel", "earth world");
            add("🌏", "Globe Asia-Australia", "Travel", "earth world");
            add("🗺️", "World Map", "Travel", "map");
            add("🧭", "Compass", "Travel", "navigate direction");
            add("🏔️", "Snow-Capped Mountain", "Travel", "mountain");
            add("🌋", "Volcano", "Travel", "lava");
            add("🏖️", "Beach with Umbrella", "Travel", "vacation summer");
            add("🏜️", "Desert", "Travel", "sahara sand");
            add("🏝️", "Desert Island", "Travel", "island");
            add("🏙️", "Cityscape", "Travel", "city buildings");
            add("🏠", "House", "Travel", "home");
            add("🏢", "Office Building", "Travel", "work office");
            add("🏥", "Hospital", "Travel", "medical");
            add("🏫", "School", "Travel", "education");
            add("🕌", "Mosque", "Travel", "islam");
            add("⛪", "Church", "Travel", "religion");
            add("🗼", "Tokyo Tower", "Travel", "japan");
            add("🗽", "Statue of Liberty", "Travel", "nyc");
            add("🚗", "Automobile", "Travel", "car drive");
            add("🚕", "Taxi", "Travel", "cab");
            add("🚌", "Bus", "Travel", "transit");
            add("🏎️", "Racing Car", "Travel", "fast f1");
            add("🚓", "Police Car", "Travel", "police");
            add("🚑", "Ambulance", "Travel", "emergency");
            add("🚒", "Fire Engine", "Travel", "fire");
            add("🚲", "Bicycle", "Travel", "bike");
            add("🏍️", "Motorcycle", "Travel", "moto");
            add("🚄", "High-Speed Train", "Travel", "train");
            add("✈️", "Airplane", "Travel", "flight travel");
            add("🚀", "Rocket", "Travel", "launch ship fast space");
            add("🛸", "Flying Saucer", "Travel", "ufo alien");
            add("⛵", "Sailboat", "Travel", "boat sea");
            add("⚓", "Anchor", "Travel", "ship");
            add("⛽", "Fuel Pump", "Travel", "gas");
            add("🚦", "Traffic Light", "Travel", "signal");
            add("⏰", "Alarm Clock", "Travel", "time reminder");
            add("⏱️", "Stopwatch", "Travel", "timer fast");
            add("⏳", "Hourglass", "Travel", "wait loading time");
            add("⌚", "Watch", "Travel", "time");
            add("🎆", "Fireworks", "Travel", "celebrate");
            add("🎇", "Sparkler", "Travel", "party");
            add("🌃", "Night with Stars", "Travel", "city night");
            add("🌅", "Sunrise", "Travel", "morning");
            add("🌆", "Cityscape at Dusk", "Travel", "sunset");

            // Activities
            add("🎃", "Jack-O-Lantern", "Activities", "halloween pumpkin");
            add("🎄", "Christmas Tree", "Activities", "holiday");
            add("🎉", "Party Popper", "Activities", "tada celebrate congrats party");
            add("🎊", "Confetti Ball", "Activities", "party celebrate");
            add("🎈", "Balloon", "Activities", "birthday party");
            add("🎁", "Wrapped Gift", "Activities", "present gift");
            add("🎀", "Ribbon", "Activities", "bow");
            add("🏆", "Trophy", "Activities", "win award champion");
            add("🥇", "1st Place Medal", "Activities", "gold first win");
            add("🥈", "2nd Place Medal", "Activities", "silver");
            add("🥉", "3rd Place Medal", "Activities", "bronze");
            add("🏅", "Sports Medal", "Activities", "award");
            add("⚽", "Soccer Ball", "Activities", "football sport");
            add("🏀", "Basketball", "Activities", "sport");
            add("🏈", "American Football", "Activities", "sport");
            add("⚾", "Baseball", "Activities", "sport");
            add("🎾", "Tennis", "Activities", "sport");
            add("🏐", "Volleyball", "Activities", "sport");
            add("🎱", "Pool 8 Ball", "Activities", "billiards");
            add("🏓", "Ping Pong", "Activities", "table tennis");
            add("🥊", "Boxing Glove", "Activities", "fight sport");
            add("🏋️", "Weight Lifting", "Activities", "gym workout");
            add("🎯", "Direct Hit", "Activities", "target goal bullseye");
            add("🎮", "Video Game", "Activities", "gaming controller play");
            add("🕹️", "Joystick", "Activities", "arcade game");
            add("🎲", "Game Die", "Activities", "dice random game");
            add("🧩", "Puzzle Piece", "Activities", "puzzle");
            add("♟️", "Chess Pawn", "Activities", "chess");
            add("🃏", "Joker", "Activities", "card");
            add("🎭", "Performing Arts", "Activities", "theater drama");
            add("🎨", "Artist Palette", "Activities", "art design paint");
            add("🎬", "Clapper Board", "Activities", "movie video film");
            add("🎤", "Microphone", "Activities", "sing karaoke");
            add("🎧", "Headphone", "Activities", "music audio listen");
            add("🎵", "Musical Note", "Activities", "music song");
            add("🎶", "Musical Notes", "Activities", "music song");
            add("🎸", "Guitar", "Activities", "music rock");
            add("🎹", "Musical Keyboard", "Activities", "piano");
            add("🥁", "Drum", "Activities", "music");

            // Objects
            add("👓", "Glasses", "Objects", "nerd read");
            add("🕶️", "Sunglasses", "Objects", "cool shades");
            add("👕", "T-Shirt", "Objects", "clothes");
            add("👟", "Running Shoe", "Objects", "sneaker");
            add("🎒", "Backpack", "Objects", "school bag");
            add("💎", "Gem Stone", "Objects", "diamond jewel");
            add("💍", "Ring", "Objects", "wedding");
            add("📱", "Mobile Phone", "Objects", "phone smartphone");
            add("📲", "Phone with Arrow", "Objects", "call");
            add("☎️", "Telephone", "Objects", "call");
            add("💻", "Laptop", "Objects", "computer code dev pc");
            add("🖥️", "Desktop Computer", "Objects", "pc monitor");
            add("🖨️", "Printer", "Objects", "print");
            add("⌨️", "Keyboard", "Objects", "type keyboard");
            add("🖱️", "Computer Mouse", "Objects", "mouse click");
            add("💾", "Floppy Disk", "Objects", "save");
            add("💿", "Optical Disk", "Objects", "cd");
            add("📷", "Camera", "Objects", "photo picture");
            add("📹", "Video Camera", "Objects", "video record");
            add("📺", "Television", "Objects", "tv");
            add("🔋", "Battery", "Objects", "power energy");
            add("🪫", "Low Battery", "Objects", "empty dead new");
            add("🔌", "Electric Plug", "Objects", "plugin power");
            add("💡", "Light Bulb", "Objects", "idea tip smart");
            add("🔦", "Flashlight", "Objects", "light search");
            add("🕯️", "Candle", "Objects", "light");
            add("💰", "Money Bag", "Objects", "money cash price");
            add("💵", "Dollar Banknote", "Objects", "cash usd");
            add("💳", "Credit Card", "Objects", "pay card");
            add("🧾", "Receipt", "Objects", "bill");
            add("📧", "E-Mail", "Objects", "email mail message");
            add("📨", "Incoming Envelope", "Objects", "mail");
            add("📩", "Envelope with Arrow", "Objects", "send mail");
            add("📦", "Package", "Objects", "box ship npm release");
            add("🏷️", "Label", "Objects", "tag price");
            add("📝", "Memo", "Objects", "note edit write");
            add("✏️", "Pencil", "Objects", "edit draw");
            add("🖊️", "Pen", "Objects", "write");
            add("📁", "File Folder", "Objects", "folder directory");
            add("📂", "Open Folder", "Objects", "folder open");
            add("📄", "Page Facing Up", "Objects", "file doc document");
            add("📅", "Calendar", "Objects", "date schedule");
            add("📋", "Clipboard", "Objects", "paste copy clipboard");
            add("📌", "Pushpin", "Objects", "pin save");
            add("📍", "Round Pushpin", "Objects", "location pin");
            add("📎", "Paperclip", "Objects", "attach file");
            add("🔗", "Link", "Objects", "url chain link");
            add("📏", "Straight Ruler", "Objects", "measure");
            add("✂️", "Scissors", "Objects", "cut trim");
            add("🗑️", "Wastebasket", "Objects", "delete trash");
            add("📊", "Bar Chart", "Objects", "stats data analytics");
            add("📈", "Chart Increasing", "Objects", "growth stonks up");
            add("📉", "Chart Decreasing", "Objects", "down drop");
            add("📚", "Books", "Objects", "docs read study");
            add("📖", "Open Book", "Objects", "read");
            add("🔖", "Bookmark", "Objects", "save");
            add("🔍", "Magnifying Glass", "Objects", "search find");
            add("🔒", "Locked", "Objects", "security private lock");
            add("🔓", "Unlocked", "Objects", "open unlock");
            add("🔑", "Key", "Objects", "password auth key");
            add("🗝️", "Old Key", "Objects", "secret");
            add("🔨", "Hammer", "Objects", "build tool");
            add("🪓", "Axe", "Objects", "chop");
            add("🔧", "Wrench", "Objects", "tool fix config");
            add("🪛", "Screwdriver", "Objects", "tool");
            add("🛠️", "Hammer and Wrench", "Objects", "tools build dev");
            add("⚙️", "Gear", "Objects", "settings config");
            add("🧲", "Magnet", "Objects", "attract");
            add("🪜", "Ladder", "Objects", "climb");
            add("💣", "Bomb", "Objects", "boom");
            add("🛡️", "Shield", "Objects", "security protect");
            add("⚔️", "Crossed Swords", "Objects", "battle fight");
            add("🧪", "Test Tube", "Objects", "test experiment lab");
            add("🧫", "Petri Dish", "Objects", "science");
            add("🧬", "DNA", "Objects", "science bio");
            add("🔬", "Microscope", "Objects", "science");
            add("🔭", "Telescope", "Objects", "space stars");
            add("📡", "Satellite Antenna", "Objects", "signal");
            add("💊", "Pill", "Objects", "medicine");
            add("🩺", "Stethoscope", "Objects", "doctor");
            add("🩹", "Adhesive Bandage", "Objects", "fix patch");
            add("🔔", "Bell", "Objects", "notification alert");
            add("🔕", "Bell with Slash", "Objects", "mute silent");
            add("📢", "Loudspeaker", "Objects", "announce megaphone");
            add("📣", "Megaphone", "Objects", "announce");
            add("🪩", "Mirror Ball", "Objects", "disco party new");
            add("🪪", "Identification Card", "Objects", "id badge new");
            add("🪬", "Hamsa", "Objects", "protection new");

            // Symbols
            add("✅", "Check Mark Button", "Symbols", "done yes ok pass");
            add("☑️", "Check Box with Check", "Symbols", "done");
            add("✔️", "Check Mark", "Symbols", "yes");
            add("❌", "Cross Mark", "Symbols", "no wrong error fail");
            add("❎", "Cross Mark Button", "Symbols", "no");
            add("⚠️", "Warning", "Symbols", "alert caution warn");
            add("🚫", "Prohibited", "Symbols", "no ban block");
            add("⛔", "No Entry", "Symbols", "stop block");
            add("🔞", "No One Under 18", "Symbols", "nsfw");
            add("❓", "Question Mark", "Symbols", "what help ask");
            add("❔", "White Question Mark", "Symbols", "question");
            add("❗", "Exclamation Mark", "Symbols", "important alert");
            add("‼️", "Double Exclamation", "Symbols", "urgent");
            add("⁉️", "Exclamation Question", "Symbols", "what");
            add("ℹ️", "Information", "Symbols", "info help");
            add("🔴", "Red Circle", "Symbols", "red dot live");
            add("🟠", "Orange Circle", "Symbols", "orange dot");
            add("🟡", "Yellow Circle", "Symbols", "yellow dot");
            add("🟢", "Green Circle", "Symbols", "green dot online");
            add("🔵", "Blue Circle", "Symbols", "blue dot");
            add("🟣", "Purple Circle", "Symbols", "purple dot");
            add("🟤", "Brown Circle", "Symbols", "brown dot");
            add("⚫", "Black Circle", "Symbols", "black dot");
            add("⚪", "White Circle", "Symbols", "white dot");
            add("🟥", "Red Square", "Symbols", "red");
            add("🟧", "Orange Square", "Symbols", "orange");
            add("🟨", "Yellow Square", "Symbols", "yellow");
            add("🟩", "Green Square", "Symbols", "green");
            add("🟦", "Blue Square", "Symbols", "blue");
            add("🟪", "Purple Square", "Symbols", "purple");
            add("⬛", "Black Large Square", "Symbols", "black");
            add("⬜", "White Large Square", "Symbols", "white");
            add("➕", "Plus", "Symbols", "add more");
            add("➖", "Minus", "Symbols", "remove subtract");
            add("✖️", "Multiply", "Symbols", "times");
            add("➗", "Divide", "Symbols", "divide");
            add("♾️", "Infinity", "Symbols", "forever loop");
            add("♻️", "Recycling", "Symbols", "recycle loop");
            add("🔄", "Counterclockwise Arrows", "Symbols", "refresh sync reload");
            add("🔁", "Repeat Button", "Symbols", "loop");
            add("🔀", "Shuffle Tracks", "Symbols", "random");
            add("▶️", "Play Button", "Symbols", "play start");
            add("⏸️", "Pause Button", "Symbols", "pause stop");
            add("⏹️", "Stop Button", "Symbols", "stop");
            add("⏭️", "Next Track", "Symbols", "next skip");
            add("⏮️", "Last Track", "Symbols", "prev back");
            add("⬆️", "Up Arrow", "Symbols", "up");
            add("⬇️", "Down Arrow", "Symbols", "down");
            add("⬅️", "Left Arrow", "Symbols", "left");
            add("➡️", "Right Arrow", "Symbols", "right");
            add("🆕", "NEW Button", "Symbols", "new fresh");
            add("🆙", "UP! Button", "Symbols", "up level");
            add("🆗", "OK Button", "Symbols", "ok");
            add("🆓", "FREE Button", "Symbols", "free");
            add("🆒", "COOL Button", "Symbols", "cool");
            add("🆘", "SOS Button", "Symbols", "help sos");
            add("🆔", "ID Button", "Symbols", "id");
            add("©️", "Copyright", "Symbols", "copyright");
            add("®️", "Registered", "Symbols", "registered");
            add("™️", "Trade Mark", "Symbols", "trademark");
            add("0️⃣", "Keycap 0", "Symbols", "zero 0");
            add("1️⃣", "Keycap 1", "Symbols", "one 1");
            add("2️⃣", "Keycap 2", "Symbols", "two 2");
            add("3️⃣", "Keycap 3", "Symbols", "three 3");
            add("4️⃣", "Keycap 4", "Symbols", "four 4");
            add("5️⃣", "Keycap 5", "Symbols", "five 5");
            add("6️⃣", "Keycap 6", "Symbols", "six 6");
            add("7️⃣", "Keycap 7", "Symbols", "seven 7");
            add("8️⃣", "Keycap 8", "Symbols", "eight 8");
            add("9️⃣", "Keycap 9", "Symbols", "nine 9");
            add("🔟", "Keycap 10", "Symbols", "ten 10");
            add("#️⃣", "Keycap #", "Symbols", "hash number");
            add("*️⃣", "Keycap *", "Symbols", "star asterisk");

            // Flags — Special + ALL World Country Flags (ISO 3166-1)
            add("🏁", "Chequered Flag", "Flags", "finish race done flag");
            add("🚩", "Triangular Flag", "Flags", "red flag alert");
            add("🎌", "Crossed Flags", "Flags", "japan celebrate");
            add("🏴", "Black Flag", "Flags", "black flag");
            add("🏳️", "White Flag", "Flags", "surrender peace flag");
            add("🏳️‍🌈", "Rainbow Flag", "Flags", "pride rainbow");
            add("🏳️‍⚧️", "Transgender Flag", "Flags", "pride trans");
            add("🏴‍☠️", "Pirate Flag", "Flags", "pirate skull");

            string[] countries =
            {
                "DZ:Algeria", "PS:Palestine", "MA:Morocco", "TN:Tunisia", "EG:Egypt", "SA:Saudi Arabia", "AE:United Arab Emirates",
                "QA:Qatar", "KW:Kuwait", "BH:Bahrain", "OM:Oman", "JO:Jordan", "LB:Lebanon", "SY:Syria", "IQ:Iraq", "LY:Libya",
                "SD:Sudan", "YE:Yemen", "MR:Mauritania", "SO:Somalia", "DJ:Djibouti", "KM:Comoros",
                "US:United States", "GB:United Kingdom", "CA:Canada", "AU:Australia", "NZ:New Zealand", "IE:Ireland",
                "FR:France", "DE:Germany", "IT:Italy", "ES:Spain", "PT:Portugal", "NL:Netherlands", "BE:Belgium", "LU:Luxembourg",
                "CH:Switzerland", "AT:Austria", "SE:Sweden", "NO:Norway", "DK:Denmark", "FI:Finland", "IS:Iceland",
                "PL:Poland", "CZ:Czechia", "SK:Slovakia", "HU:Hungary", "RO:Romania", "BG:Bulgaria", "GR:Greece",
                "HR:Croatia", "SI:Slovenia", "RS:Serbia", "BA:Bosnia and Herzegovina", "ME:Montenegro", "MK:North Macedonia",
                "AL:Albania", "XK:Kosovo", "UA:Ukraine", "BY:Belarus", "MD:Moldova", "LT:Lithuania", "LV:Latvia", "EE:Estonia",
                "RU:Russia", "TR:Turkey", "CY:Cyprus", "MT:Malta", "MC:Monaco", "AD:Andorra", "SM:San Marino", "VA:Vatican City", "LI:Liechtenstein",
                "JP:Japan", "KR:South Korea", "KP:North Korea", "CN:China", "TW:Taiwan", "HK:Hong Kong", "MO:Macau",
                "IN:India", "PK:Pakistan", "BD:Bangladesh", "LK:Sri Lanka", "NP:Nepal", "BT:Bhutan", "MV:Maldives", "AF:Afghanistan",
                "IR:Iran", "ID:Indonesia", "MY:Malaysia", "SG:Singapore", "TH:Thailand", "VN:Vietnam", "PH:Philippines",
                "MM:Myanmar", "KH:Cambodia", "LA:Laos", "BN:Brunei", "TL:Timor-Leste", "MN:Mongolia",
                "KZ:Kazakhstan", "UZ:Uzbekistan", "TM:Turkmenistan", "KG:Kyrgyzstan", "TJ:Tajikistan", "AZ:Azerbaijan", "AM:Armenia", "GE:Georgia",
                "BR:Brazil", "AR:Argentina", "MX:Mexico", "CO:Colombia", "CL:Chile", "PE:Peru", "VE:Venezuela", "EC:Ecuador",
                "BO:Bolivia", "PY:Paraguay", "UY:Uruguay", "GY:Guyana", "SR:Suriname", "PA:Panama", "CR:Costa Rica",
                "NI:Nicaragua", "HN:Honduras", "SV:El Salvador", "GT:Guatemala", "BZ:Belize", "CU:Cuba", "JM:Jamaica",
                "HT:Haiti", "DO:Dominican Republic", "PR:Puerto Rico", "TT:Trinidad and Tobago", "BS:Bahamas", "BB:Barbados",
                "ZA:South Africa", "NG:Nigeria", "KE:Kenya", "GH:Ghana", "ET:Ethiopia", "TZ:Tanzania", "UG:Uganda",
                "SN:Senegal", "CI:Cote d'Ivoire", "CM:Cameroon", "ML:Mali", "NE:Niger", "BF:Burkina Faso", "TD:Chad",
                "CD:DR Congo", "CG:Congo", "AO:Angola", "MZ:Mozambique", "MG:Madagascar", "ZW:Zimbabwe", "ZM:Zambia",
                "BW:Botswana", "NA:Namibia", "RW:Rwanda", "BI:Burundi", "MW:Malawi", "GA:Gabon", "GN:Guinea", "SL:Sierra Leone",
                "LR:Liberia", "TG:Togo", "BJ:Benin", "GM:Gambia", "GW:Guinea-Bissau", "CV:Cabo Verde", "MU:Mauritius", "SC:Seychelles",
                "ER:Eritrea", "SS:South Sudan", "CF:Central African Republic", "GQ:Equatorial Guinea", "LS:Lesotho", "SZ:Eswatini",
                "FJ:Fiji", "PG:Papua New Guinea", "WS:Samoa", "TO:Tonga", "VU:Vanuatu", "SB:Solomon Islands", "FM:Micronesia",
                "EU:European Union", "UN:United Nations"
            };
            foreach (string entry in countries)
            {
                int sep = entry.IndexOf(':');
                string code = entry.Substring(0, sep);
                string name = entry.Substring(sep + 1);
                string flag = char.ConvertFromUtf32(0x1F1E6 + (code[0] - 'A')) + char.ConvertFromUtf32(0x1F1E6 + (code[1] - 'A'));
                add(flag, name + " Flag", "Flags", "flag country " + code.ToLowerInvariant() + " " + name.ToLowerInvariant());
            }

            return l;
        }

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

            // Shock
            add("(⊙_⊙)", "Wide Eyed", "Shock", "shocked wow surprised");
            add("(°o°)", "Shocked", "Shock", "omg wow surprised");
            add("Σ(°△°|||)", "Startled", "Shock", "shocked scared");
            add("(ﾟДﾟ;)", "Panicked", "Shock", "panic shock");
            add("(O_O;)", "Stunned", "Shock", "stunned");
            add("ヽ(°〇°)ﾉ", "Whoa", "Shock", "whoa omg");
            add("щ(゜ロ゜щ)", "What?!", "Shock", "what shock");
            add("(⊙_◎)", "Mind Blown", "Shock", "crazy confused");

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

            // Animals
            add("ʕ•ᴥ•ʔ", "Bear", "Animals", "bear cute");
            add("ʕ •`ᴥ•´ʔ", "Fierce Bear", "Animals", "bear");
            add("(=^･ω･^=)", "Cat", "Animals", "cat kitty meow");
            add("(=^･ｪ･^=)", "Fluffy Cat", "Animals", "cat");
            add("(^・ω・^ )", "Curious Cat", "Animals", "cat");
            add("▼・ᴥ・▼", "Dog", "Animals", "dog puppy");
            add("∪･ω･∪", "Puppy", "Animals", "dog cute");
            add("／(•ㅅ•)＼", "Bunny", "Animals", "rabbit bunny");
            add("(•ө•)♡", "Bird", "Animals", "bird cute");
            add("<コ:彡", "Squid", "Animals", "squid ocean");
            add("ᄽὁȍ ̪ őὀᄿ", "Spider", "Animals", "spider");
            add("Ƹ̵̡Ӝ̵̨̄Ʒ", "Butterfly", "Animals", "butterfly");

            return l;
        }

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

            // Powers
            add("½", "One Half", "Powers", "1/2 fraction");
            add("⅓", "One Third", "Powers", "1/3 fraction");
            add("⅔", "Two Thirds", "Powers", "2/3 fraction");
            add("¼", "One Quarter", "Powers", "1/4 fraction");
            add("¾", "Three Quarters", "Powers", "3/4 fraction");
            add("⅛", "One Eighth", "Powers", "1/8 fraction");
            add("⁰", "Superscript 0", "Powers", "power 0");
            add("¹", "Superscript 1", "Powers", "power 1");
            add("²", "Superscript 2", "Powers", "squared power 2");
            add("³", "Superscript 3", "Powers", "cubed power 3");
            add("⁴", "Superscript 4", "Powers", "power 4");
            add("⁵", "Superscript 5", "Powers", "power 5");
            add("ⁿ", "Superscript n", "Powers", "power n");
            add("₀", "Subscript 0", "Powers", "sub 0");
            add("₁", "Subscript 1", "Powers", "sub 1");
            add("₂", "Subscript 2", "Powers", "sub 2");
            add("₃", "Subscript 3", "Powers", "sub 3");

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

            return l;
        }
    }
}
