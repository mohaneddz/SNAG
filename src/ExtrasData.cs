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
            "All", "Recent", "Smileys", "Gestures", "Hearts", "Animals", "Food", "Activities", "Travel", "Objects", "Symbols"
        };

        public static readonly string[] KaomojiCategories =
        {
            "All", "Recent", "Happy", "Love", "Shrug", "Sad", "Angry", "Surprised", "Wink & Smug", "Cool", "Animals"
        };

        public static readonly string[] SymbolCategories =
        {
            "All", "Recent", "Arrows", "Math", "Currency", "Greek", "Stars & Hearts", "Checks & UI", "Punctuation", "Fractions & Super", "Keyboard"
        };

        public static readonly List<ExtraItem> Emojis = BuildEmojis();
        public static readonly List<ExtraItem> Kaomojis = BuildKaomojis();
        public static readonly List<ExtraItem> Symbols = BuildSymbols();

        static readonly Dictionary<string, List<string>> recents = new Dictionary<string, List<string>>();
        static bool recentsLoaded;
        const int MaxRecents = 36;

        static string RecentsPath { get { return Path.Combine(Program.DataDir, "recent_extras.txt"); } }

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
            if (category == "Recent")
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

            // Smileys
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
            add("😉", "Winking Face", "Smileys", "wink flirt");
            add("😊", "Smiling Face", "Smileys", "blush happy warm");
            add("😇", "Smiling with Halo", "Smileys", "angel innocent good");
            add("🥰", "Smiling with Hearts", "Smileys", "love adore crush");
            add("😍", "Heart Eyes", "Smileys", "love crush wow");
            add("🤩", "Star-Struck", "Smileys", "wow amazing star");
            add("😘", "Blowing a Kiss", "Smileys", "kiss love");
            add("😋", "Savoring Food", "Smileys", "yum delicious tasty");
            add("😛", "Tongue Out", "Smileys", "playful silly");
            add("😜", "Winking Tongue", "Smileys", "crazy playful wink");
            add("🤪", "Zany Face", "Smileys", "crazy goofy wild");
            add("🤨", "Raised Eyebrow", "Smileys", "skeptical sus doubt");
            add("🧐", "Monocle Face", "Smileys", "inspect curious smart");
            add("🤓", "Nerd Face", "Smileys", "geek glasses smart");
            add("😎", "Sunglasses", "Smileys", "cool chill shades");
            add("🥸", "Disguised Face", "Smileys", "incognito spy");
            add("🥳", "Partying Face", "Smileys", "party celebrate birthday");
            add("😏", "Smirking Face", "Smileys", "smug sly");
            add("😒", "Unamused Face", "Smileys", "meh annoyed side eye");
            add("😞", "Disappointed", "Smileys", "sad down");
            add("😔", "Pensive Face", "Smileys", "sad thoughtful");
            add("😟", "Worried Face", "Smileys", "anxious concern");
            add("😕", "Confused Face", "Smileys", "confused hmm");
            add("🙁", "Slightly Frowning", "Smileys", "sad frown");
            add("😣", "Persevering", "Smileys", "struggle ugh");
            add("😖", "Confounded", "Smileys", "frustrated cringe");
            add("😫", "Tired Face", "Smileys", "exhausted whine");
            add("😩", "Weary Face", "Smileys", "tired dramatic");
            add("🥺", "Pleading Face", "Smileys", "puppy eyes please cute");
            add("😢", "Crying Face", "Smileys", "sad tear cry");
            add("😭", "Loudly Crying", "Smileys", "sob cry sad laugh");
            add("😤", "Steam from Nose", "Smileys", "angry triumph hmph");
            add("😠", "Angry Face", "Smileys", "mad angry");
            add("😡", "Pouting Face", "Smileys", "rage mad furious");
            add("🤬", "Cursing Face", "Smileys", "swear angry");
            add("🤯", "Exploding Head", "Smileys", "mind blown shocked wow");
            add("😳", "Flushed Face", "Smileys", "embarrassed shy blush");
            add("🥵", "Hot Face", "Smileys", "heat sweat");
            add("🥶", "Cold Face", "Smileys", "freeze ice");
            add("😱", "Screaming in Fear", "Smileys", "shocked scared omg");
            add("😨", "Fearful Face", "Smileys", "scared worry");
            add("😰", "Anxious Sweat", "Smileys", "nervous stress");
            add("😥", "Sad Relieved", "Smileys", "phew sweat");
            add("🤗", "Hugging Face", "Smileys", "hug warm");
            add("🤔", "Thinking Face", "Smileys", "think hmm wonder");
            add("🫡", "Saluting Face", "Smileys", "salute respect yes sir");
            add("🤭", "Hand Over Mouth", "Smileys", "oops giggle");
            add("🤫", "Shushing Face", "Smileys", "quiet secret shh");
            add("🤥", "Lying Face", "Smileys", "pinocchio lie");
            add("😶", "No Mouth", "Smileys", "speechless silent");
            add("😐", "Neutral Face", "Smileys", "meh blank");
            add("😑", "Expressionless", "Smileys", "annoyed blank");
            add("😬", "Grimacing", "Smileys", "awkward yikes cringe");
            add("🙄", "Rolling Eyes", "Smileys", "whatever annoyed");
            add("😯", "Hushed Face", "Smileys", "surprised oh");
            add("😮", "Open Mouth", "Smileys", "wow surprised");
            add("😲", "Astonished", "Smileys", "shocked amazed");
            add("🥱", "Yawning Face", "Smileys", "sleepy bored");
            add("😴", "Sleeping Face", "Smileys", "sleep zzz tired");
            add("🤤", "Drooling Face", "Smileys", "hungry yum");
            add("😪", "Sleepy Face", "Smileys", "tired nap");
            add("😵", "Dizzy Face", "Smileys", "knocked out");
            add("🤐", "Zipper Mouth", "Smileys", "secret zip quiet");
            add("🥴", "Woozy Face", "Smileys", "drunk dizzy");
            add("🤢", "Nauseated", "Smileys", "sick gross");
            add("🤮", "Vomiting", "Smileys", "sick puke");
            add("🤧", "Sneezing", "Smileys", "sick cold");
            add("😷", "Medical Mask", "Smileys", "sick mask");
            add("🤒", "Thermometer", "Smileys", "fever sick");
            add("🤕", "Head Bandage", "Smileys", "hurt injured");
            add("🤑", "Money Mouth", "Smileys", "rich cash dollar");
            add("🤠", "Cowboy Hat", "Smileys", "yeehaw western");
            add("😈", "Smiling Devil", "Smileys", "evil mischief");
            add("👿", "Angry Devil", "Smileys", "devil mad");
            add("👹", "Ogre", "Smileys", "monster oni");
            add("🤡", "Clown Face", "Smileys", "clown joke");
            add("💩", "Pile of Poo", "Smileys", "poop crap");
            add("👻", "Ghost", "Smileys", "spooky boo");
            add("💀", "Skull", "Smileys", "dead lmao RIP");
            add("☠️", "Skull and Crossbones", "Smileys", "danger pirate");
            add("👽", "Alien", "Smileys", "ufo space");
            add("🤖", "Robot", "Smileys", "bot ai tech");
            add("🎃", "Jack-O-Lantern", "Smileys", "halloween pumpkin");
            add("🫠", "Melting Face", "Smileys", "melt awkward heat");
            add("🫣", "Peeking Eye", "Smileys", "shy peek");

            // Gestures
            add("👋", "Waving Hand", "Gestures", "hello hi bye wave");
            add("🤚", "Raised Back of Hand", "Gestures", "stop hand");
            add("✋", "Raised Hand", "Gestures", "stop high five");
            add("🖖", "Vulcan Salute", "Gestures", "spock star trek");
            add("👌", "OK Hand", "Gestures", "ok nice perfect");
            add("🤌", "Pinched Fingers", "Gestures", "italian chef kiss");
            add("🤏", "Pinching Hand", "Gestures", "small tiny little");
            add("✌️", "Victory Hand", "Gestures", "peace two");
            add("🤞", "Crossed Fingers", "Gestures", "luck hope");
            add("🤟", "Love-You Gesture", "Gestures", "rock love");
            add("🤘", "Sign of Horns", "Gestures", "rock metal");
            add("🤙", "Call Me Hand", "Gestures", "shaka chill call");
            add("👈", "Point Left", "Gestures", "left arrow");
            add("👉", "Point Right", "Gestures", "right arrow");
            add("👆", "Point Up", "Gestures", "up arrow");
            add("👇", "Point Down", "Gestures", "down arrow");
            add("☝️", "Index Pointing Up", "Gestures", "one idea wait");
            add("👍", "Thumbs Up", "Gestures", "yes ok good like approve");
            add("👎", "Thumbs Down", "Gestures", "no bad dislike");
            add("✊", "Raised Fist", "Gestures", "power solid");
            add("👊", "Fist Bump", "Gestures", "bro punch");
            add("🤛", "Left Fist", "Gestures", "bump");
            add("🤜", "Right Fist", "Gestures", "bump");
            add("👏", "Clapping Hands", "Gestures", "applause bravo clap");
            add("🙌", "Raising Hands", "Gestures", "hooray celebrate praise");
            add("🫶", "Heart Hands", "Gestures", "love heart");
            add("👐", "Open Hands", "Gestures", "hug jazz");
            add("🤲", "Palms Up Together", "Gestures", "pray please");
            add("🤝", "Handshake", "Gestures", "deal agree partner");
            add("🙏", "Folded Hands", "Gestures", "please thanks pray");
            add("✍️", "Writing Hand", "Gestures", "write note");
            add("💪", "Flexed Biceps", "Gestures", "strong gym flex");
            add("🧠", "Brain", "Gestures", "smart think mind");
            add("👀", "Eyes", "Gestures", "look see watch sus");
            add("👁️", "Eye", "Gestures", "see look");
            add("🗣️", "Speaking Head", "Gestures", "talk shout");
            add("🤦", "Facepalm", "Gestures", "duh oops fail");
            add("🤷", "Shrug", "Gestures", "idk whatever");
            add("💃", "Woman Dancing", "Gestures", "dance party");
            add("🕺", "Man Dancing", "Gestures", "dance party");

            // Hearts
            add("❤️", "Red Heart", "Hearts", "love heart");
            add("🧡", "Orange Heart", "Hearts", "love heart");
            add("💛", "Yellow Heart", "Hearts", "love heart");
            add("💚", "Green Heart", "Hearts", "love heart");
            add("💙", "Blue Heart", "Hearts", "love heart");
            add("💜", "Purple Heart", "Hearts", "love heart");
            add("🖤", "Black Heart", "Hearts", "love dark");
            add("🤍", "White Heart", "Hearts", "love pure");
            add("🤎", "Brown Heart", "Hearts", "love");
            add("🩷", "Pink Heart", "Hearts", "love cute");
            add("💔", "Broken Heart", "Hearts", "sad breakup");
            add("❤️‍🔥", "Heart on Fire", "Hearts", "passion love fire");
            add("💕", "Two Hearts", "Hearts", "love cute");
            add("💞", "Revolving Hearts", "Hearts", "love");
            add("💓", "Beating Heart", "Hearts", "love pulse");
            add("💗", "Growing Heart", "Hearts", "love");
            add("💖", "Sparkling Heart", "Hearts", "love sparkle");
            add("💘", "Heart with Arrow", "Hearts", "cupid love");
            add("💝", "Heart with Ribbon", "Hearts", "gift love");
            add("💯", "Hundred Points", "Hearts", "100 perfect facts");
            add("💢", "Anger Symbol", "Hearts", "angry mad");
            add("💥", "Collision", "Hearts", "boom bang");
            add("💫", "Dizzy Star", "Hearts", "sparkle star");
            add("💦", "Sweat Droplets", "Hearts", "water sweat");
            add("💨", "Dashing Away", "Hearts", "fast wind run");
            add("💬", "Speech Balloon", "Hearts", "chat message comment");
            add("💭", "Thought Balloon", "Hearts", "think idea");
            add("💤", "Zzz", "Hearts", "sleep tired");

            // Animals & Nature
            add("🐶", "Dog Face", "Animals", "puppy dog pet");
            add("🐱", "Cat Face", "Animals", "kitty cat pet");
            add("🐭", "Mouse Face", "Animals", "mouse");
            add("🐰", "Rabbit Face", "Animals", "bunny");
            add("🦊", "Fox", "Animals", "fox clever");
            add("🐻", "Bear", "Animals", "bear");
            add("🐼", "Panda", "Animals", "panda cute");
            add("🐨", "Koala", "Animals", "koala");
            add("🐯", "Tiger Face", "Animals", "tiger");
            add("🦁", "Lion", "Animals", "lion king");
            add("🐸", "Frog", "Animals", "frog pepe");
            add("🐵", "Monkey Face", "Animals", "monkey");
            add("🙈", "See-No-Evil", "Animals", "monkey shy oops");
            add("🙉", "Hear-No-Evil", "Animals", "monkey");
            add("🙊", "Speak-No-Evil", "Animals", "monkey");
            add("🐔", "Chicken", "Animals", "bird");
            add("🐧", "Penguin", "Animals", "linux penguin");
            add("🦅", "Eagle", "Animals", "bird");
            add("🦆", "Duck", "Animals", "duck rubber");
            add("🦉", "Owl", "Animals", "owl night wise");
            add("🦋", "Butterfly", "Animals", "nature pretty");
            add("🐛", "Bug", "Animals", "bug code insect");
            add("🐝", "Honeybee", "Animals", "bee");
            add("🐢", "Turtle", "Animals", "slow turtle");
            add("🐍", "Snake", "Animals", "python snake");
            add("🐙", "Octopus", "Animals", "octopus");
            add("🦈", "Shark", "Animals", "shark");
            add("🐳", "Whale", "Animals", "docker whale");
            add("🦄", "Unicorn", "Animals", "magic unicorn");
            add("🐉", "Dragon", "Animals", "dragon");
            add("🌸", "Cherry Blossom", "Animals", "flower spring sakura");
            add("🌹", "Rose", "Animals", "flower love");
            add("🌻", "Sunflower", "Animals", "flower sun");
            add("🌿", "Herb", "Animals", "plant leaf nature");
            add("🍀", "Four Leaf Clover", "Animals", "luck green");
            add("🌲", "Evergreen Tree", "Animals", "tree forest");
            add("🔥", "Fire", "Animals", "lit hot flame fire");
            add("⚡", "High Voltage", "Animals", "lightning fast zap bolt");
            add("✨", "Sparkles", "Animals", "magic shine stars new");
            add("🌟", "Glowing Star", "Animals", "star shine");
            add("⭐", "Star", "Animals", "star favorite");
            add("☀️", "Sun", "Animals", "sunny day bright");
            add("🌙", "Crescent Moon", "Animals", "night moon dark");
            add("🌈", "Rainbow", "Animals", "color rainbow");
            add("☁️", "Cloud", "Animals", "cloud weather");
            add("🌧️", "Cloud with Rain", "Animals", "rain weather");
            add("❄️", "Snowflake", "Animals", "cold winter snow");
            add("💧", "Droplet", "Animals", "water drop");
            add("🌊", "Water Wave", "Animals", "ocean sea wave");

            // Food
            add("🍕", "Pizza", "Food", "pizza food");
            add("🍔", "Hamburger", "Food", "burger food");
            add("🍟", "French Fries", "Food", "fries food");
            add("🌮", "Taco", "Food", "taco food");
            add("🍣", "Sushi", "Food", "sushi japanese");
            add("🍜", "Steaming Bowl", "Food", "ramen noodles");
            add("🍩", "Doughnut", "Food", "donut sweet");
            add("🍪", "Cookie", "Food", "cookie snack");
            add("🎂", "Birthday Cake", "Food", "cake birthday party");
            add("🍰", "Shortcake", "Food", "cake dessert");
            add("🍫", "Chocolate Bar", "Food", "chocolate sweet");
            add("🍿", "Popcorn", "Food", "movie popcorn drama");
            add("🍎", "Red Apple", "Food", "apple fruit");
            add("🍓", "Strawberry", "Food", "fruit berry");
            add("🥑", "Avocado", "Food", "avocado");
            add("🌶️", "Hot Pepper", "Food", "spicy chili");
            add("☕", "Hot Beverage", "Food", "coffee tea morning");
            add("🍵", "Teacup", "Food", "tea matcha");
            add("🧋", "Bubble Tea", "Food", "boba tea");
            add("🥤", "Cup with Straw", "Food", "soda drink");
            add("🍺", "Beer Mug", "Food", "beer cheers");
            add("🥂", "Clinking Glasses", "Food", "cheers toast celebrate");
            add("🍷", "Wine Glass", "Food", "wine drink");

            // Activities
            add("🎉", "Party Popper", "Activities", "tada celebrate congrats party");
            add("🎊", "Confetti Ball", "Activities", "party celebrate");
            add("🎈", "Balloon", "Activities", "birthday party");
            add("🎁", "Wrapped Gift", "Activities", "present gift");
            add("🏆", "Trophy", "Activities", "win award champion");
            add("🥇", "1st Place Medal", "Activities", "gold first win");
            add("🎯", "Direct Hit", "Activities", "target goal bullseye");
            add("🎮", "Video Game", "Activities", "gaming controller play");
            add("🎲", "Game Die", "Activities", "dice random game");
            add("🧩", "Puzzle Piece", "Activities", "puzzle");
            add("🎨", "Artist Palette", "Activities", "art design paint");
            add("🎵", "Musical Note", "Activities", "music song");
            add("🎶", "Musical Notes", "Activities", "music song");
            add("🎸", "Guitar", "Activities", "music rock");
            add("🎧", "Headphone", "Activities", "music audio listen");
            add("🎬", "Clapper Board", "Activities", "movie video film");
            add("⚽", "Soccer Ball", "Activities", "football sport");
            add("🏀", "Basketball", "Activities", "sport");
            add("🏋️", "Weight Lifting", "Activities", "gym workout");

            // Travel & Places
            add("🚀", "Rocket", "Travel", "launch ship fast space");
            add("✈️", "Airplane", "Travel", "flight travel");
            add("🚗", "Automobile", "Travel", "car drive");
            add("🏠", "House", "Travel", "home");
            add("🏢", "Office Building", "Travel", "work office");
            add("🌍", "Globe Europe-Africa", "Travel", "earth world global");
            add("🌎", "Globe Americas", "Travel", "earth world");
            add("🌏", "Globe Asia-Australia", "Travel", "earth world");
            add("🗺️", "World Map", "Travel", "map");
            add("🧭", "Compass", "Travel", "navigate direction");
            add("⏰", "Alarm Clock", "Travel", "time reminder");
            add("⏳", "Hourglass", "Travel", "wait loading time");
            add("⏱️", "Stopwatch", "Travel", "timer fast");

            // Objects
            add("💻", "Laptop", "Objects", "computer code dev pc");
            add("🖥️", "Desktop Computer", "Objects", "pc monitor");
            add("⌨️", "Keyboard", "Objects", "type keyboard");
            add("🖱️", "Computer Mouse", "Objects", "mouse click");
            add("📱", "Mobile Phone", "Objects", "phone smartphone");
            add("📷", "Camera", "Objects", "photo picture");
            add("📹", "Video Camera", "Objects", "video record");
            add("💡", "Light Bulb", "Objects", "idea tip smart");
            add("🔦", "Flashlight", "Objects", "light search");
            add("🔋", "Battery", "Objects", "power energy");
            add("🔌", "Electric Plug", "Objects", "plugin power");
            add("🔧", "Wrench", "Objects", "tool fix config");
            add("🔨", "Hammer", "Objects", "build tool");
            add("🛠️", "Hammer and Wrench", "Objects", "tools build dev");
            add("⚙️", "Gear", "Objects", "settings config");
            add("🔗", "Link", "Objects", "url chain link");
            add("📎", "Paperclip", "Objects", "attach file");
            add("📌", "Pushpin", "Objects", "pin save");
            add("📍", "Round Pushpin", "Objects", "location pin");
            add("✂️", "Scissors", "Objects", "cut trim");
            add("📋", "Clipboard", "Objects", "paste copy clipboard");
            add("📝", "Memo", "Objects", "note edit write");
            add("📄", "Page Facing Up", "Objects", "file doc document");
            add("📁", "File Folder", "Objects", "folder directory");
            add("📂", "Open Folder", "Objects", "folder open");
            add("📅", "Calendar", "Objects", "date schedule");
            add("📊", "Bar Chart", "Objects", "stats data analytics");
            add("📈", "Chart Increasing", "Objects", "growth stonks up");
            add("📉", "Chart Decreasing", "Objects", "down drop");
            add("📚", "Books", "Objects", "docs read study");
            add("🔍", "Magnifying Glass", "Objects", "search find");
            add("🔒", "Locked", "Objects", "security private lock");
            add("🔓", "Unlocked", "Objects", "open unlock");
            add("🔑", "Key", "Objects", "password auth key");
            add("🛡️", "Shield", "Objects", "security protect");
            add("📦", "Package", "Objects", "box ship npm release");
            add("📧", "E-Mail", "Objects", "email mail message");
            add("🔔", "Bell", "Objects", "notification alert");
            add("📢", "Loudspeaker", "Objects", "announce megaphone");
            add("🗑️", "Wastebasket", "Objects", "delete trash");
            add("💰", "Money Bag", "Objects", "money cash price");
            add("💳", "Credit Card", "Objects", "pay card");
            add("🏷️", "Label", "Objects", "tag price");
            add("🧪", "Test Tube", "Objects", "test experiment lab");
            add("🧬", "DNA", "Objects", "science bio");

            // Symbols
            add("✅", "Check Mark Button", "Symbols", "done yes ok pass");
            add("❌", "Cross Mark", "Symbols", "no wrong error fail");
            add("⚠️", "Warning", "Symbols", "alert caution warn");
            add("🚫", "Prohibited", "Symbols", "no ban block");
            add("⛔", "No Entry", "Symbols", "stop block");
            add("❓", "Question Mark", "Symbols", "what help ask");
            add("❗", "Exclamation Mark", "Symbols", "important alert");
            add("ℹ️", "Information", "Symbols", "info help");
            add("🔴", "Red Circle", "Symbols", "red dot live");
            add("🟠", "Orange Circle", "Symbols", "orange dot");
            add("🟡", "Yellow Circle", "Symbols", "yellow dot");
            add("🟢", "Green Circle", "Symbols", "green dot online");
            add("🔵", "Blue Circle", "Symbols", "blue dot");
            add("🟣", "Purple Circle", "Symbols", "purple dot");
            add("⚫", "Black Circle", "Symbols", "black dot");
            add("⚪", "White Circle", "Symbols", "white dot");
            add("➕", "Plus", "Symbols", "add more");
            add("➖", "Minus", "Symbols", "remove subtract");
            add("♻️", "Recycling", "Symbols", "recycle loop");
            add("🔄", "Counterclockwise Arrows", "Symbols", "refresh sync reload");
            add("▶️", "Play Button", "Symbols", "play start");
            add("⏸️", "Pause Button", "Symbols", "pause stop");
            add("⏭️", "Next Track", "Symbols", "next skip");
            add("🆕", "NEW Button", "Symbols", "new fresh");
            add("🆙", "UP! Button", "Symbols", "up level");
            add("🆗", "OK Button", "Symbols", "ok");
            add("🏁", "Chequered Flag", "Symbols", "finish race done");
            add("🚩", "Triangular Flag", "Symbols", "red flag alert");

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

            // Surprised
            add("(⊙_⊙)", "Wide Eyed", "Surprised", "shocked wow");
            add("(°o°)", "Shocked", "Surprised", "omg wow");
            add("Σ(°△°|||)", "Startled", "Surprised", "shocked scared");
            add("(ﾟДﾟ;)", "Panicked", "Surprised", "panic shock");
            add("(O_O;)", "Stunned", "Surprised", "stunned");
            add("ヽ(°〇°)ﾉ", "Whoa", "Surprised", "whoa omg");
            add("щ(゜ロ゜щ)", "What?!", "Surprised", "what shock");
            add("(⊙_◎)", "Mind Blown", "Surprised", "crazy confused");

            // Wink & Smug
            add("( ͡° ͜ʖ ͡°)", "Lenny Face", "Wink & Smug", "lenny smug meme");
            add("( ͠° ͟ʖ ͡°)", "Skeptical Lenny", "Wink & Smug", "lenny sus");
            add("( ͡~ ͜ʖ ͡°)", "Winking Lenny", "Wink & Smug", "lenny wink");
            add("(¬‿¬)", "Smirk", "Wink & Smug", "smug sly");
            add("(☞ﾟヮﾟ)☞", "Finger Guns Right", "Wink & Smug", "ayy cool point");
            add("☜(ﾟヮﾟ☜)", "Finger Guns Left", "Wink & Smug", "ayy cool point");
            add("(•̀ᴗ•́)و", "Got This", "Wink & Smug", "yes win");
            add("(☆▽☆)", "Amazed", "Wink & Smug", "wow stars");
            add("(・ω<)", "Cute Wink", "Wink & Smug", "wink cute");
            add("(ゝω・)☆", "Sparkle Wink", "Wink & Smug", "wink star");
            add("UwU", "UwU", "Wink & Smug", "uwu cute");
            add("OwO", "OwO", "Wink & Smug", "owo curious");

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

            // Stars & Hearts
            add("★", "Black Star", "Stars & Hearts", "star solid");
            add("☆", "White Star", "Stars & Hearts", "star outline");
            add("✦", "Four Pointed Star", "Stars & Hearts", "sparkle star");
            add("✧", "White Four Pointed Star", "Stars & Hearts", "sparkle");
            add("✩", "Outlined Star", "Stars & Hearts", "star");
            add("✪", "Circled Star", "Stars & Hearts", "star");
            add("♥", "Black Heart", "Stars & Hearts", "heart love");
            add("♡", "White Heart", "Stars & Hearts", "heart outline");
            add("❥", "Rotated Heart", "Stars & Hearts", "heart");
            add("♠", "Spade", "Stars & Hearts", "card");
            add("♣", "Club", "Stars & Hearts", "card");
            add("♦", "Diamond", "Stars & Hearts", "card");
            add("♪", "Eighth Note", "Stars & Hearts", "music");
            add("♫", "Beamed Notes", "Stars & Hearts", "music");
            add("☀", "Sun", "Stars & Hearts", "sun");
            add("☾", "Moon", "Stars & Hearts", "moon");
            add("☁", "Cloud", "Stars & Hearts", "cloud");
            add("☂", "Umbrella", "Stars & Hearts", "rain");
            add("❄", "Snowflake", "Stars & Hearts", "snow");
            add("✿", "Florette", "Stars & Hearts", "flower");

            // Checks & UI
            add("✓", "Check Mark", "Checks & UI", "check tick yes");
            add("✔", "Heavy Check Mark", "Checks & UI", "check bold yes");
            add("✕", "Multiplication X", "Checks & UI", "close x no");
            add("✖", "Heavy X", "Checks & UI", "close bold no");
            add("✗", "Ballot X", "Checks & UI", "cross no");
            add("☐", "Ballot Box", "Checks & UI", "checkbox empty todo");
            add("☑", "Checked Box", "Checks & UI", "checkbox done");
            add("☒", "Crossed Box", "Checks & UI", "checkbox x");
            add("•", "Bullet", "Checks & UI", "dot list");
            add("◦", "White Bullet", "Checks & UI", "dot circle");
            add("▪", "Small Square", "Checks & UI", "bullet square");
            add("▫", "White Small Square", "Checks & UI", "bullet");
            add("●", "Black Circle", "Checks & UI", "dot circle");
            add("○", "White Circle", "Checks & UI", "circle");
            add("■", "Black Square", "Checks & UI", "square");
            add("□", "White Square", "Checks & UI", "square");
            add("▲", "Up Triangle", "Checks & UI", "triangle");
            add("▼", "Down Triangle", "Checks & UI", "triangle dropdown");
            add("◆", "Black Diamond", "Checks & UI", "diamond");
            add("◇", "White Diamond", "Checks & UI", "diamond");
            add("⚠", "Warning", "Checks & UI", "warn alert");
            add("⚡", "Lightning", "Checks & UI", "bolt fast");
            add("⚙", "Gear", "Checks & UI", "settings");

            // Punctuation
            add("—", "Em Dash", "Punctuation", "dash long");
            add("–", "En Dash", "Punctuation", "dash medium");
            add("…", "Ellipsis", "Punctuation", "dots three");
            add("·", "Middle Dot", "Punctuation", "dot interpunct");
            add("«", "Left Guillemet", "Punctuation", "quote");
            add("»", "Right Guillemet", "Punctuation", "quote");
            add("“", "Left Double Quote", "Punctuation", "quote");
            add("”", "Right Double Quote", "Punctuation", "quote");
            add("‘", "Left Single Quote", "Punctuation", "quote");
            add("’", "Right Single Quote", "Punctuation", "quote");
            add("§", "Section Sign", "Punctuation", "law section");
            add("¶", "Pilcrow", "Punctuation", "paragraph");
            add("†", "Dagger", "Punctuation", "footnote");
            add("‡", "Double Dagger", "Punctuation", "footnote");
            add("©", "Copyright", "Punctuation", "copyright");
            add("®", "Registered", "Punctuation", "trademark");
            add("™", "Trademark", "Punctuation", "tm");
            add("№", "Numero", "Punctuation", "number");
            add("¿", "Inverted Question", "Punctuation", "spanish");
            add("¡", "Inverted Exclamation", "Punctuation", "spanish");

            // Fractions & Superscript
            add("½", "One Half", "Fractions & Super", "1/2 fraction");
            add("⅓", "One Third", "Fractions & Super", "1/3 fraction");
            add("⅔", "Two Thirds", "Fractions & Super", "2/3 fraction");
            add("¼", "One Quarter", "Fractions & Super", "1/4 fraction");
            add("¾", "Three Quarters", "Fractions & Super", "3/4 fraction");
            add("⅛", "One Eighth", "Fractions & Super", "1/8 fraction");
            add("⁰", "Superscript 0", "Fractions & Super", "power 0");
            add("¹", "Superscript 1", "Fractions & Super", "power 1");
            add("²", "Superscript 2", "Fractions & Super", "squared power 2");
            add("³", "Superscript 3", "Fractions & Super", "cubed power 3");
            add("⁴", "Superscript 4", "Fractions & Super", "power 4");
            add("⁵", "Superscript 5", "Fractions & Super", "power 5");
            add("ⁿ", "Superscript n", "Fractions & Super", "power n");
            add("₀", "Subscript 0", "Fractions & Super", "sub 0");
            add("₁", "Subscript 1", "Fractions & Super", "sub 1");
            add("₂", "Subscript 2", "Fractions & Super", "sub 2");
            add("₃", "Subscript 3", "Fractions & Super", "sub 3");

            // Keyboard & Tech
            add("⌘", "Command", "Keyboard", "cmd mac key");
            add("⌥", "Option", "Keyboard", "alt mac key");
            add("⇧", "Shift", "Keyboard", "shift key");
            add("⌃", "Control", "Keyboard", "ctrl key");
            add("⏎", "Return / Enter", "Keyboard", "enter key");
            add("⌫", "Backspace", "Keyboard", "delete key");
            add("⌦", "Forward Delete", "Keyboard", "del key");
            add("⎋", "Escape", "Keyboard", "esc key");
            add("⇥", "Tab", "Keyboard", "tab key");
            add("⇪", "Caps Lock", "Keyboard", "caps key");
            add("␣", "Space", "Keyboard", "space key");
            add("⊞", "Windows Key", "Keyboard", "win key");
            add("⏏", "Eject", "Keyboard", "eject");

            return l;
        }
    }
}
