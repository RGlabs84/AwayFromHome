using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using HarmonyLib;

namespace AwayFromHome
{
    // 1.0.16 "9L" (libs-Tools/IMPLEMENTATIONS/9L-LOCALIZATION.md): every string a player sees is an "$afh_" token, translated by
    // Valheim's own Localization. This mod is pure BepInEx (no Jotunn, no Newtonsoft), so it does what Jotunn would do itself:
    // a postfix on Localization.SetupLanguage writes the English words first (for every key not already there) and the
    // player's language on top. SetupLanguage runs at start and on every language switch (Localization.SetLanguage).
    //
    // Where a translation comes from (later wins, key by key):
    //   1. English, compiled in below: always there, so a token can never show as "[afh_...]".
    //   2. Translations/<Language>/awayfromhome.json, embedded in the DLL (English is the source file for translators).
    //   3. BepInEx/config/AwayFromHome/Translations/<Language>/*.json on the player's machine: fix a word or add a language
    //      without a rebuild. A broken file is a warning and is skipped.
    // Config names and descriptions and log lines stay English (9L trap 6). Server replies travel in English so an older
    // client still reads them, and are swapped to the reader's language on arrival (FromWire, 9L trap 2).
    public static class AFHText
    {
        // The English source. Translations/English/awayfromhome.json must say exactly the same (tools/check_translations.py).
        public static readonly Dictionary<string, string> English = new Dictionary<string, string>
        {
            // the piece
            { "afh_stone_name", "Keeper Stone" },
            { "afh_stone_desc", "Marks this ground as a kept site. The keeper visits in turn, so the animals here keep breeding and the fires keep burning while you are elsewhere." },
            // hover text
            { "afh_hover_dormant", "dormant - Away From Home is switched off on this server" },
            { "afh_hover_here", "the keeper is here now - $1" },
            { "afh_hover_waiting", "waiting its turn in the keeper's rotation" },
            { "afh_hover_raised", "raised by $1" },
            { "afh_hover_store", "store: $1" },
            { "afh_hover_items", "$1 item(s)" },
            { "afh_hover_empty", "empty" },
            { "afh_hover_leash", "leash: $1" },
            { "afh_hover_supplying_one", "supplying 1 producer" },
            { "afh_hover_supplying", "supplying $1 producers" },
            { "afh_hover_open", "open the store" },
            { "afh_hover_setleash", "set the leash" },
            { "afh_hover_herdoutside", "all $1 animals live outside this leash, so the keeper leaves them be - move the stone into their pen, or widen the leash" },
            // keeper phases
            { "afh_phase_idle", "idle" },
            { "afh_phase_loading", "loading" },
            { "afh_phase_claiming", "claiming" },
            { "afh_phase_holding", "holding" },
            // pen shapes as words
            { "afh_pen_none", "none" },
            { "afh_pen_circle", "$1 m circle" },
            { "afh_pen_square", "$1 m square" },
            { "afh_pen_rect", "$1 x $2 m pen" },
            // messages on the player's own screen
            { "afh_msg_nostore", "This Keeper Stone has no store." },
            { "afh_msg_notyours", "This Keeper Stone is not yours." },
            { "afh_msg_belongs", "This Keeper Stone belongs to $1." },
            { "afh_msg_limit", "You already have $1 of $2 Keeper Stones standing. Knock one down to move it." },
            { "afh_msg_adminpanel", "Away From Home: place a Keeper Stone to mark a site - the panel is for admins." },
            // the admin panel
            { "afh_ui_title", "Away From Home - Keeper Stones" },
            { "afh_ui_every", "Every Keeper Stone standing on this server." },
            { "afh_ui_close", "CLOSE" },
            { "afh_ui_unknown", "unknown" },
            { "afh_ui_away", "$1 m away" },
            { "afh_ui_remove", "REMOVE" },
            { "afh_ui_none", "No Keeper Stones standing anywhere on this server yet." },
            { "afh_ui_holding", "Keeper: holding $1 ($2) - $3" },
            { "afh_ui_idle", "Keeper: idle" },
            // the leash panel
            { "afh_leash_title", "Keeper Stone - leash" },
            { "afh_leash_help", "How far animals may get from this stone before the keeper walks them back. The outline on the ground is this pen - stand the stone in the MIDDLE of it." },
            { "afh_leash_radius", "radius" },
            { "afh_leash_side", "side" },
            { "afh_leash_width", "width" },
            { "afh_leash_depth", "depth" },
            { "afh_leash_rotation", "rotation" },
            { "afh_leash_off", "No leash on this stone" },
            { "afh_leash_max", "server maximum $1 m from the stone" },
            { "afh_leash_apply", "Apply" },
            { "afh_leash_cancel", "Cancel" },
            { "afh_shape_circle", "Circle" },
            { "afh_shape_square", "Square" },
            { "afh_shape_rectangle", "Rectangle" },
            // the server's replies (sent in English, swapped on arrival)
            { "afh_reply_notadmin", "You are not an admin on this server." },
            { "afh_reply_gone_already", "That Keeper Stone is already gone." },
            { "afh_reply_holds", "That Keeper Stone still holds $1 item(s) - empty it first, or knock it down in the world so the contents drop." },
            { "afh_reply_removed", "Keeper Stone removed." },
            { "afh_reply_err_remove", "Server error removing the stone." },
            { "afh_reply_gone", "That Keeper Stone is gone." },
            { "afh_reply_notyours", "That Keeper Stone is not yours." },
            { "afh_reply_leash_removed", "Leash removed from that Keeper Stone." },
            { "afh_reply_leash_set", "Leash set to a $1." },
            { "afh_reply_err_leash", "Server error setting the leash." },
            // 1.0.16 menus (Let It Grow's tooltips and reach line)
            { "afh_leash_reach", "reaches $1 m at its farthest" },
            { "afh_tip_shape", "The outline the keeper keeps animals inside, centred on the stone. It is drawn on the ground while this panel is open. Switching shape keeps the size." },
            { "afh_tip_size", "How far animals may get from the stone. Drag the slider, or use - and + for half a metre." },
            { "afh_tip_rotation", "Turns the pen around the stone in 5 degree steps, so it lines up with your fences." },
            { "afh_tip_apply", "Sends the new pen to the server. Only the stone's builder or an admin may change it." },
            { "afh_tip_cancel", "Closes this panel without changing the pen. Esc closes it too. Drag the panel by any empty part to move it; it opens there next time." },
            { "afh_tip_remove", "Removes this stone. It must be empty first, or knock it down in the world so its contents drop." },
            { "afh_ui_hint", "Esc closes · drag by any empty part to move" },
            { "afh_tip_close", "Closes this panel. Esc closes it too. Drag the panel by any empty part to move it; it opens there next time." },
        };

        /// <summary>Translates a text of $tokens into the player's language, $1.. replaced by words. Never throws; English
        /// where no Localization exists (a dedicated server never builds one, and asking for one there would create it).</summary>
        public static string L(string text, params string[] words)
        {
            try
            {
                if (Localization.m_instance != null) return Localization.instance.Localize(text, words);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug($"AwayFromHome: Localize('{text}') failed, using English: {ex.Message}");
            }
            string en = text != null && English.TryGetValue(text.TrimStart('$'), out string e) ? e : text;
            for (int i = 0; words != null && i < words.Length; i++) en = en.Replace("$" + (i + 1), words[i]);
            return en;
        }

        /// <summary>A number for a $1 slot, in the format the English always used (invariant, "0.#").</summary>
        public static string N(float v, string fmt = "0.#") => v.ToString(fmt, CultureInfo.InvariantCulture);

        /// <summary>The keeper's phase ("Holding", ...) as a word in the player's language.</summary>
        public static string Phase(string phase)
        {
            string key = "afh_phase_" + (phase ?? "").ToLowerInvariant();
            return English.ContainsKey(key) ? L("$" + key) : phase;
        }

        // ---- the server's replies: English on the wire (older clients read them as they always did), the reader's
        //      language on screen. Fixed lines by exact text, the two with a value by pattern. Anything unrecognised
        //      (a newer server's new line) is shown as sent.
        private static Dictionary<string, string> _fixed;
        private static readonly Regex Holds = new Regex(@"^That Keeper Stone still holds (\d+) item\(s\) - empty it first, or knock it down in the world so the contents drop\.$");
        private static readonly Regex LeashSet = new Regex(@"^Leash set to a (.+)\.$");
        // [\d.,]: PenArea.Describe formats in the SERVER's culture, so a German server writes "12,5m circle".
        private static readonly Regex PenCircle = new Regex(@"^([\d.,]+)m circle$");
        private static readonly Regex PenSquare = new Regex(@"^([\d.,]+)m square$");
        private static readonly Regex PenRect = new Regex(@"^([\d.,]+) x ([\d.,]+)m pen$");

        public static string FromWire(string message)
        {
            try
            {
                if (string.IsNullOrEmpty(message)) return message;
                if (_fixed == null)
                {
                    var f = new Dictionary<string, string>();
                    foreach (string k in new[] { "afh_reply_notadmin", "afh_reply_gone_already", "afh_reply_removed", "afh_reply_err_remove",
                                                 "afh_reply_gone", "afh_reply_notyours", "afh_reply_leash_removed", "afh_reply_err_leash" })
                        f[English[k]] = k;
                    _fixed = f;
                }
                if (_fixed.TryGetValue(message, out string token)) return L("$" + token);
                Match m = Holds.Match(message);
                if (m.Success) return L("$afh_reply_holds", m.Groups[1].Value);
                m = LeashSet.Match(message);
                if (m.Success) return L("$afh_reply_leash_set", PenFromWire(m.Groups[1].Value));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug($"AwayFromHome: reply not translated (shown as sent): {ex.Message}");
            }
            return message;
        }

        private static string PenFromWire(string english)
        {
            Match m = PenCircle.Match(english);
            if (m.Success) return L("$afh_pen_circle", m.Groups[1].Value);
            m = PenSquare.Match(english);
            if (m.Success) return L("$afh_pen_square", m.Groups[1].Value);
            m = PenRect.Match(english);
            if (m.Success) return L("$afh_pen_rect", m.Groups[1].Value, m.Groups[2].Value);
            return english;
        }
    }

    public static class AFHLocalization
    {
        public const string ResourcePrefix = "AwayFromHome.Translations.";
        public static string OverrideDir => Path.Combine(Paths.ConfigPath, "AwayFromHome", "Translations");
        public const string TemplateFile = "TEMPLATE-English.json";

        /// <summary>Every language's words, English included, after the built-in files and the overrides were merged.</summary>
        public static readonly Dictionary<string, Dictionary<string, string>> Words = new Dictionary<string, Dictionary<string, string>>();

        /// <summary>Languages and token counts loaded, for the log and the test driver.</summary>
        public static readonly Dictionary<string, int> Loaded = new Dictionary<string, int>();

        // m_name is a save key: Player.m_knownRecipes holds a piece's m_name, so a stone renamed to a token would pop
        // "New piece" again for every player who had it (9L trap 1). The 1.0.15 English name counts as known.
        public const string LegacyStoneName = "Keeper Stone";

        // Called from the plugin's Awake, before the patch below can run.
        public static void Setup()
        {
            Words.Clear();
            Loaded.Clear();
            Words["English"] = new Dictionary<string, string>(AFHText.English);

            try { LoadEmbedded(); }
            catch (Exception ex) { Plugin.Log.LogWarning($"AwayFromHome: built-in translations not loaded (English stays): {ex.Message}"); }

            try { LoadOverrides(); }
            catch (Exception ex) { Plugin.Log.LogWarning($"AwayFromHome: translation overrides not loaded: {ex.Message}"); }

            foreach (var kv in Words) Loaded[kv.Key] = kv.Value.Count;
            var parts = new List<string>();
            foreach (var kv in Loaded) parts.Add($"{kv.Key} {kv.Value}");
            Plugin.Log.LogInfo($"AwayFromHome: Localization: {Loaded.Count} languages ({string.Join(", ", parts)}) of {AFHText.English.Count} tokens.");

            WriteTemplate();

            // If something built the Localization before this mod loaded, give it the words now as well.
            try { if (Localization.m_instance != null) Apply(Localization.m_instance, Localization.m_instance.GetSelectedLanguage()); }
            catch (Exception ex) { Plugin.Log.LogDebug($"AwayFromHome: late localization pass skipped: {ex.Message}"); }
        }

        /// <summary>English for every key the table lacks, then the language's own words on top.</summary>
        public static void Apply(Localization loc, string language)
        {
            Dictionary<string, string> map = loc.m_translations;
            if (map == null) return;
            foreach (var kv in AFHText.English)
                if (!map.ContainsKey(kv.Key)) map[kv.Key] = kv.Value;
            if (!string.IsNullOrEmpty(language) && language != "English" && Words.TryGetValue(language, out var words))
                foreach (var kv in words) map[kv.Key] = kv.Value;
        }

        private static void LoadEmbedded()
        {
            Assembly asm = typeof(AFHLocalization).Assembly;
            foreach (string name in asm.GetManifestResourceNames())
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)) continue;
                string lang = name.Substring(ResourcePrefix.Length, name.Length - ResourcePrefix.Length - ".json".Length);
                try
                {
                    using (Stream s = asm.GetManifestResourceStream(name))
                    using (var r = new StreamReader(s, Encoding.UTF8))
                        Merge(lang, r.ReadToEnd(), "built-in " + lang);
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"AwayFromHome: built-in {lang} translation skipped: {ex.Message}");
                }
            }
        }

        private static void LoadOverrides()
        {
            string root = OverrideDir;
            if (!Directory.Exists(root)) return;
            foreach (string dir in Directory.GetDirectories(root))
            {
                string lang = Path.GetFileName(dir);
                foreach (string file in Directory.GetFiles(dir, "*.json"))
                {
                    try
                    {
                        Merge(lang, File.ReadAllText(file, Encoding.UTF8), file);
                        Plugin.Log.LogInfo($"AwayFromHome: translation override loaded: {lang}/{Path.GetFileName(file)}");
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogWarning($"AwayFromHome: translation override {Path.GetFileName(dir)}/{Path.GetFileName(file)} skipped: {ex.Message}");
                    }
                }
            }
        }

        private static void Merge(string lang, string json, string source)
        {
            if (string.IsNullOrEmpty(lang) || !char.IsUpper(lang[0]))
            {
                Plugin.Log.LogWarning($"AwayFromHome: {source}: '{lang}' is not a Valheim language name (e.g. German, Portuguese_Brazilian); skipped.");
                return;
            }
            Dictionary<string, string> parsed = FlatJson.Parse(json);   // throws on a broken file: the caller skips it
            if (!Words.TryGetValue(lang, out var words)) Words[lang] = words = new Dictionary<string, string>();
            int unknown = 0;
            foreach (var kv in parsed)
            {
                string key = kv.Key.TrimStart('$');
                if (kv.Value == null || kv.Value.Length == 0) continue;      // empty = "not translated yet": English shows
                if (!AFHText.English.ContainsKey(key)) { unknown++; continue; }
                words[key] = kv.Value;
            }
            if (unknown > 0) Plugin.Log.LogWarning($"AwayFromHome: {source}: {unknown} unknown key(s) ignored.");
        }

        // The current English source next to the overrides, for anyone writing a translation. It sits at the folder's top
        // level, where nothing is loaded from, and is rewritten only when the English changed.
        private static void WriteTemplate()
        {
            try
            {
                var sb = new StringBuilder("{\n");
                int i = 0;
                foreach (var kv in AFHText.English)
                    sb.Append("  \"").Append(kv.Key).Append("\": \"").Append(FlatJson.Escape(kv.Value))
                      .Append(++i < AFHText.English.Count ? "\",\n" : "\"\n");
                sb.Append("}\n");
                string path = Path.Combine(OverrideDir, TemplateFile);
                if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == sb.ToString()) return;
                Directory.CreateDirectory(OverrideDir);
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug($"AwayFromHome: translation template not written (non-fatal): {ex.Message}");
            }
        }
    }

    [HarmonyPatch]
    public static class AFHLocalizationPatches
    {
        [HarmonyPatch(typeof(Localization), nameof(Localization.SetupLanguage))]
        [HarmonyPostfix]
        public static void SetupLanguage_Postfix(Localization __instance, string language)
        {
            try { AFHLocalization.Apply(__instance, language); }
            catch (Exception ex) { Plugin.Log.LogWarning($"AwayFromHome: words not added for '{language}' (English tokens may show): {ex.Message}"); }
        }

        /// <summary>Known as "Keeper Stone" (1.0.15) = known: no second "New piece" popup (9L trap 1).</summary>
        [HarmonyPatch(typeof(Player), nameof(Player.AddKnownPiece))]
        [HarmonyPrefix]
        public static void AddKnownPiece_Prefix(Player __instance, Piece piece)
        {
            try
            {
                if (piece == null || piece.m_name != "$afh_stone_name") return;
                if (__instance.m_knownRecipes.Contains(AFHLocalization.LegacyStoneName) && !__instance.m_knownRecipes.Contains(piece.m_name))
                    __instance.m_knownRecipes.Add(piece.m_name);
            }
            catch (Exception ex) { Plugin.Log.LogDebug($"AwayFromHome: known-piece migration skipped: {ex.Message}"); }
        }
    }

    /// <summary>A flat JSON object of strings ({"key": "text", ...}), which is all a translation file is. Values that are not
    /// strings are read and ignored. Throws FormatException on anything broken, so the caller can skip the file.</summary>
    public static class FlatJson
    {
        public static Dictionary<string, string> Parse(string s)
        {
            var result = new Dictionary<string, string>();
            int i = 0;
            Ws(s, ref i);
            if (i < s.Length && s[i] == '\uFEFF') { i++; Ws(s, ref i); }
            Expect(s, ref i, '{');
            Ws(s, ref i);
            if (Peek(s, i) == '}') { i++; Tail(s, i); return result; }
            while (true)
            {
                Ws(s, ref i);
                string key = Str(s, ref i);
                Ws(s, ref i);
                Expect(s, ref i, ':');
                Ws(s, ref i);
                if (Peek(s, i) == '"') result[key] = Str(s, ref i);
                else Skip(s, ref i);
                Ws(s, ref i);
                char c = Peek(s, i);
                if (c == ',') { i++; continue; }
                if (c == '}') { i++; break; }
                throw new FormatException($"expected ',' or '}}' at {i}");
            }
            Tail(s, i);
            return result;
        }

        public static string Escape(string v) => v.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\t", "\\t");

        private static void Tail(string s, int i) { Ws(s, ref i); if (i != s.Length) throw new FormatException($"text after the object at {i}"); }
        private static char Peek(string s, int i) => i < s.Length ? s[i] : '\0';
        private static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        private static void Expect(string s, ref int i, char c)
        {
            if (Peek(s, i) != c) throw new FormatException($"expected '{c}' at {i}");
            i++;
        }

        private static string Str(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("unterminated string");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("unterminated escape");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("short \\u escape");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException($"bad escape \\{e} at {i}");
                }
            }
        }

        // A value that is not a string: number, true/false/null, object or array. Read past it.
        private static void Skip(string s, ref int i)
        {
            char c = Peek(s, i);
            if (c == '"') { Str(s, ref i); return; }
            if (c == '{' || c == '[')
            {
                char close = c == '{' ? '}' : ']';
                i++;
                Ws(s, ref i);
                if (Peek(s, i) == close) { i++; return; }
                while (true)
                {
                    Ws(s, ref i);
                    if (c == '{') { Str(s, ref i); Ws(s, ref i); Expect(s, ref i, ':'); Ws(s, ref i); }
                    Skip(s, ref i);
                    Ws(s, ref i);
                    char n = Peek(s, i);
                    if (n == ',') { i++; continue; }
                    if (n == close) { i++; return; }
                    throw new FormatException($"expected ',' or '{close}' at {i}");
                }
            }
            int start = i;
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.')) i++;
            string word = s.Substring(start, i - start);
            if (word.Length == 0) throw new FormatException($"unexpected '{c}' at {start}");
            if (word != "true" && word != "false" && word != "null" && !double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                throw new FormatException($"bad value '{word}' at {start}");
        }
    }
}
