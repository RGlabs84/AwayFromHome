// L: 9L (libs-Tools/IMPLEMENTATIONS/9L-LOCALIZATION.md), AwayFromHome 1.0.16 in every shipped language, in the live game.
// Adapted from DvergrAllies' tools/dvergrallies-autotest/src/PhaseLang.cs (itself BlightedHeart's PhaseL.cs). The expected text
// is read from the repo's Translations/<Language>/awayfromhome.json (AFH_AUTOTEST_TRANSLATIONS), so a wrong word in a file is the
// file's fault and a wrong word on screen is the code's. The language is switched the way the game's settings do it
// (Localization.SetLanguage) and put back at the end; the runner restores HKCU\Software\IronGate after the run.
//   L1 all ten languages loaded with every key; L2 a player's override folder adds a language; L3 a broken file is a warning
//   L4.<lang> every token, a real Keeper Stone's name / description / hover text, a pen description, the server's replies
//      translated on arrival, no "[token]" anywhere; the admin panel, the leash panel and the hover text drawn in German /
//      French / Russian / Chinese / Japanese / Korean (screenshots for the owner)
//   L5 the known-piece migration: knowing "Keeper Stone" (1.0.15) means no second "New piece" popup; never known = exactly one
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AwayFromHome;
using UnityEngine;

namespace AFHAutoTest
{
    public partial class AutoTest
    {
        static readonly string[] Langs9L = { "English", "German", "French", "Spanish", "Portuguese_Brazilian", "Russian", "Polish", "Chinese", "Korean", "Japanese" };
        static readonly HashSet<string> ShotLangs = new HashSet<string> { "German", "French", "Russian", "Chinese", "Japanese", "Korean" };
        static bool MissingToken(string s) => System.Text.RegularExpressions.Regex.IsMatch(s ?? "", @"\[[A-Za-z0-9_]+\]");

        IEnumerator PhaseL()
        {
            Player me = Player.m_localPlayer;
            Localization loc = Localization.instance;
            string original = loc.GetSelectedLanguage();

            string dir = Environment.GetEnvironmentVariable("AFH_AUTOTEST_TRANSLATIONS");
            var expect = new Dictionary<string, Dictionary<string, string>>();
            foreach (string lang in Langs9L)
            {
                string f = dir != null ? Path.Combine(Path.Combine(dir, lang), "awayfromhome.json") : null;
                if (f != null && File.Exists(f)) expect[lang] = FlatJson.Parse(File.ReadAllText(f));
            }
            Check(expect.Count == Langs9L.Length, "L0 expected words read", $"{expect.Count} of {Langs9L.Length} language files from {dir ?? "(AFH_AUTOTEST_TRANSLATIONS not set)"}");
            if (expect.Count == 0) yield break;

            var loaded = AFHLocalization.Loaded;
            int all = AFHText.English.Count;
            Check(Langs9L.All(l => loaded.TryGetValue(l, out int n) && n == all), "L1 all ten languages loaded, every key",
                string.Join(", ", loaded.Select(kv => $"{kv.Key} {kv.Value}")) + $" (of {all})");
            Check(loaded.TryGetValue("Swedish", out int sw) && sw == 1, "L2 a player's override folder adds a language",
                $"Swedish: {(loaded.ContainsKey("Swedish") ? sw.ToString() : "not loaded")} key(s), want 1 (the unknown key in the same file is ignored)");
            string bep = "";
            try
            {
                using (var fs = new FileStream(Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new StreamReader(fs)) bep = r.ReadToEnd();
            }
            catch (Exception e) { Log("LogOutput.log not read: " + e.Message); }
            Check(bep.Contains("broken.json skipped") && !bep.Split('\n').Any(l => l.Contains("broken.json") && (l.Contains("[Error") || l.Contains("[Fatal"))),
                "L3 a broken translation file is skipped with a warning, never an error", bep.Contains("broken.json skipped") ? "warning logged" : "no 'broken.json skipped' line in LogOutput.log");

            // a real stone, raised by this player, 3 m in front, with a rectangular pen so every leash control is drawn
            Vector3 fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 at = OnGround(me.transform.position + fwd * 3f);
            GameObject stone = null;
            try
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(KeeperStone.PrefabName);
                stone = prefab != null ? UnityEngine.Object.Instantiate(prefab, at, Quaternion.LookRotation(-fwd)) : null;
                if (stone == null) { Result("FAIL", "L scene", $"{KeeperStone.PrefabName} not found"); yield break; }
                Piece piece = stone.GetComponent<Piece>();
                ZDO sz = stone.GetComponent<ZNetView>().GetZDO();
                sz.Set(ZDOVars.s_creator, me.GetPlayerID());
                sz.Set(ZDOVars.s_creatorName, me.GetPlayerName());
                sz.Set(LivestockPin.ShapeKey, (int)PenShape.Rectangle);
                sz.Set(LivestockPin.LeashKey, 9f);
                sz.Set(LivestockPin.DepthKey, 6f);
                SiteRegistry.RequestImmediateRescan();
                yield return Sec(3f);
                Face(at - me.transform.position);
                me.m_lookPitch = 18f;
                Hoverable hov = stone.GetComponent<KeeperStoneHover>();   // the store's child Container is Hoverable too

                foreach (string lang in Langs9L)
                {
                    loc.SetLanguage(lang);
                    yield return null;
                    yield return Sec(0.3f);
                    Dictionary<string, string> want = expect.TryGetValue(lang, out var w) ? w : new Dictionary<string, string>();
                    string W(string key, params string[] words)
                    {
                        string v = want.TryGetValue(key, out string t) && !string.IsNullOrEmpty(t) ? t : AFHText.English[key];
                        for (int i = 0; i < words.Length; i++) v = v.Replace("$" + (i + 1), words[i]);
                        return v;
                    }
                    var bad = new List<string>();
                    int n = 0;
                    foreach (string key in AFHText.English.Keys)
                    {
                        n++;
                        string got = loc.Localize("$" + key);
                        if (got != W(key)) bad.Add($"{key}='{got}' want '{W(key)}'");
                    }
                    n++; string pname = loc.Localize(piece.m_name);
                    if (pname != W("afh_stone_name")) bad.Add($"piece name '{pname}'");
                    n++; string pdesc = loc.Localize(piece.m_description);
                    if (pdesc != W("afh_stone_desc")) bad.Add($"piece description '{pdesc}'");
                    n++; string hname = hov != null ? hov.GetHoverName() : "";
                    if (hname != W("afh_stone_name")) bad.Add($"hover name '{hname}'");
                    n++; string htext = hov != null ? loc.Localize(hov.GetHoverText()) : "";
                    if (MissingToken(htext) || htext.Contains("$afh") || !htext.Contains(W("afh_hover_open")) || !htext.Contains(W("afh_pen_rect", "18", "12")))
                        bad.Add($"hover text '{htext.Replace("\n", " | ")}'");
                    n++; string pen = LivestockPin.PenFor(sz).DescribeLocal();
                    if (pen != W("afh_pen_rect", "18", "12")) bad.Add($"pen '{pen}'");
                    n++; string r1 = AFHText.FromWire("Keeper Stone removed.");
                    if (r1 != W("afh_reply_removed")) bad.Add($"reply removed '{r1}'");
                    n++; string r2 = AFHText.FromWire("That Keeper Stone still holds 3 item(s) - empty it first, or knock it down in the world so the contents drop.");
                    if (r2 != W("afh_reply_holds", "3")) bad.Add($"reply holds '{r2}'");
                    n++; string r3 = AFHText.FromWire("Leash set to a 12,5m circle.");
                    if (r3 != W("afh_reply_leash_set", W("afh_pen_circle", "12,5"))) bad.Add($"reply leash '{r3}'");
                    n++; string r4 = AFHText.FromWire("A line a newer server sends.");
                    if (r4 != "A line a newer server sends.") bad.Add($"unknown reply changed: '{r4}'");
                    Check(bad.Count == 0, $"L4.{lang} every word as its file says, on a real Keeper Stone, its pen and the server's replies",
                        bad.Count == 0 ? $"{n} of {n}" : $"{bad.Count} of {n} wrong: " + string.Join("; ", bad.Take(5)));

                    if (ShotLangs.Contains(lang))
                    {
                        if (Configuration.IsAdmin)
                        {
                            KeeperUIManager._instance._isVisible = true;
                            yield return Sec(0.6f);
                            yield return Shot($"L-admin-{lang}");
                            KeeperUIManager._instance._isVisible = false;
                        }
                        else Result("WARN", $"L6.{lang} admin panel screenshot", "this player is not an admin here: the panel would not draw");
                        KeeperUIManager.ShowLeashPanel(sz.m_uid, LivestockPin.PenFor(sz));
                        yield return Sec(0.6f);
                        yield return Shot($"L-leash-hover-{lang}");
                        KeeperUIManager.HideLeashPanel();
                        yield return Sec(0.3f);
                    }
                }

                // L5: the known-piece migration (9L trap 1), with a negative control
                loc.SetLanguage("English");
                yield return null;
                if (MessageHud.instance != null)
                {
                    var known = me.m_knownRecipes;
                    known.Remove(piece.m_name);
                    known.Add(AFHLocalization.LegacyStoneName);              // what a 1.0.15 player knew it as
                    int q0 = MessageHud.instance.m_unlockMsgQueue.Count;
                    me.AddKnownPiece(piece);
                    int q1 = MessageHud.instance.m_unlockMsgQueue.Count;
                    Check(q1 == q0 && known.Contains(piece.m_name), "L5a a player who knew 'Keeper Stone' gets no second New piece popup",
                        $"popups +{q1 - q0}, knows the token {known.Contains(piece.m_name)}");
                    known.Remove(piece.m_name);
                    known.Remove(AFHLocalization.LegacyStoneName);
                    me.AddKnownPiece(piece);
                    int q2 = MessageHud.instance.m_unlockMsgQueue.Count;
                    Check(q2 == q1 + 1, "L5b control: a player who never knew it gets exactly one popup", $"popups +{q2 - q1}");
                }
                else Result("SKIP", "L5 known-piece migration", "no MessageHud");
            }
            finally
            {
                loc.SetLanguage(original);
                KeeperUIManager.HideLeashPanel();
                if (KeeperUIManager._instance != null) KeeperUIManager._instance._isVisible = false;
                if (stone != null && ZNetScene.instance != null) ZNetScene.instance.Destroy(stone);
            }
        }
    }
}
