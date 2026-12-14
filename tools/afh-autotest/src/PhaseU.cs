// Phase U (menus schema v2, 1.0.16): AwayFromHome's two windows behave like Let It Grow's Scarecrow panel
// (libs-Tools/IMPLEMENTATIONS/MENUS-SCHEMA-V2.md, checklist step 7). Copied from Njord's tools/njord-autotest/src/PhasesU.cs
// and pointed at the admin window (F7) and the leash window (Shift+E on a stone).
//
// The admin window opens centred at -1, on the screen; while it is open the player takes no input, the cursor is free and
// a pause-menu attempt is refused (rule 8b); a moved window writes its spot once and reopens there; a spot far off the screen
// comes back on; the inventory opening closes it; a queued Close click closes it in the next pass (rules 10b, 11); opening
// the leash window closes it (one window at a time); the leash window for a rectangle (its tallest form) fits a 720 px
// screen, a shape change goes through the queue; after closing, the player takes input again. Screenshots of both.
// 1.0.19, U13-U14: a control's tip is drawn while the pointer rests on it; a closed window's tip is NOT drawn by the next
// window while the pointer stays put (IMGUI's GUI.tooltip is one global string, UI/KeeperUIManager.cs BeginWindowTip).
// U14 makes no pointer move of its own: the pointer is left exactly where U13 found the tip.
// 1.0.19, U15-U17 (DESIGN-CHECK D6.1, D2.2): Shift+E on a stone opens its leash window (vanilla's Use with AltPlace held,
// Player.cs:902, calls Player.Interact(go, hold, alt: true), Player.cs:4311); the outline follows a slider while the window is
// open (KeeperStoneRing.cs:161 shows KeeperUIManager.LeashPanelPen); the readout carries every field the design names.
using System.Collections;
using System.Linq;
using AwayFromHome;
using UnityEngine;

namespace AFHAutoTest
{
    public partial class AutoTest
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] static extern System.IntPtr UForegroundWindow();

        IEnumerator PhaseU()
        {
            Player p = Player.m_localPlayer;
            float wasX = Configuration.adminWindowX.Value, wasY = Configuration.adminWindowY.Value;
            float wasLX = Configuration.leashWindowX.Value, wasLY = Configuration.leashWindowY.Value;
            bool inputBefore = p.TakeInput();
            GameObject stone = null;
            try
            {
                if (!Configuration.IsAdmin) { Result("SKIP", "U: the admin window", "this player is not an admin here: the window would not open"); yield break; }

                // Centred at -1.
                Configuration.adminWindowX.Value = -1f;
                Configuration.adminWindowY.Value = -1f;
                KeeperUIManager.OpenAdmin();
                yield return Sec(0.5f);
                Rect r = KeeperUIManager.AdminRect;
                float cx = r.x + r.width / 2f, cy = r.y + r.height / 2f;
                Check(Mathf.Abs(cx - Screen.width / 2f) <= 2f && Mathf.Abs(cy - Screen.height / 2f) <= 2f, "U1 the admin window opens centred when no spot is saved",
                    $"{R(r)} on a {Screen.width}x{Screen.height} screen");
                Check(OnScreen(r), "U2 the admin window is on the screen and no taller than it", R(r));
                yield return Shot("U-admin-window");

                // Modal: no player input, a free cursor, the wheel gate shut (Chat.HasFocus), the pause menu refused.
                bool takes = p.TakeInput();
                bool chat = Chat.instance != null && Chat.instance.HasFocus();
                Menu.instance.Show();
                yield return null;
                bool pause = Menu.IsVisible();
                if (pause) Menu.instance.Hide();
                Check(!takes && chat && Cursor.visible && !pause, "U3 while open the player takes no input, the cursor is free and the pause menu is refused (rule 8b)",
                    $"Player.TakeInput {takes} (before opening: {inputBefore}), Chat.HasFocus {chat}, cursor {Cursor.lockState} visible {Cursor.visible}, pause menu shown {pause}");

                // A moved window saves its spot once, when the button is up.
                KeeperUIManager._instance._adminRect.x = 123f;
                KeeperUIManager._instance._adminRect.y = 45f;
                KeeperUIManager._instance._adminDirty = true;
                yield return Sec(0.3f);
                Check(Configuration.adminWindowX.Value == 123f && Configuration.adminWindowY.Value == 45f, "U4 a moved window remembers its spot",
                    $"config X {Configuration.adminWindowX.Value}, Y {Configuration.adminWindowY.Value} (want 123, 45)");
                KeeperUIManager.CloseAdminWindow();
                yield return null;

                // Reopens there; a spot far off the screen comes back on.
                KeeperUIManager.OpenAdmin();
                yield return Sec(0.3f);
                Rect back = KeeperUIManager.AdminRect;
                Check(back.x == 123f && back.y == 45f, "U5 it opens where it was left", R(back));
                KeeperUIManager.CloseAdminWindow();
                Configuration.adminWindowX.Value = 99999f;
                Configuration.adminWindowY.Value = 99999f;
                KeeperUIManager.OpenAdmin();
                yield return Sec(0.3f);
                Rect clamped = KeeperUIManager.AdminRect;
                Check(OnScreen(clamped), "U6 a spot saved off the screen is pulled back on", $"saved 99999, 99999 -> {R(clamped)}");

                // A vanilla menu opening closes it.
                InventoryGui.instance.Show(null);
                yield return Sec(0.5f);
                bool closedByInventory = !KeeperUIManager.IsAdminOpen;
                InventoryGui.instance.Hide();
                yield return Sec(0.5f);
                Check(closedByInventory, "U7 the inventory opening closes it", closedByInventory ? "closed" : "still open with the inventory up");

                // The Close button's click is queued in the window callback and run at the top of the next OnGUI (10b, 11).
                KeeperUIManager.OpenAdmin();
                yield return Sec(0.3f);
                KeeperUIManager._instance.Queue(KeeperUIManager.CloseAdminWindow);   // what the button's click does
                yield return Sec(0.3f);
                Check(!KeeperUIManager.IsAdminOpen, "U8 a Close click closes the window", KeeperUIManager.IsAdminOpen ? "still open after the click" : "closed");
                if (KeeperUIManager.IsAdminOpen) KeeperUIManager.CloseAdminWindow();

                // One window at a time: the leash window closes the admin window. A rectangle is its tallest form.
                Vector3 fwd = p.transform.forward; fwd.y = 0f; fwd.Normalize();
                GameObject prefab = ZNetScene.instance.GetPrefab(KeeperStone.PrefabName);
                stone = prefab != null ? Object.Instantiate(prefab, OnGround(p.transform.position + fwd * 3f), Quaternion.identity) : null;
                if (stone == null) { Result("FAIL", "U: a Keeper Stone for the leash window", "prefab missing"); yield break; }
                ZDO sz = stone.GetComponent<ZNetView>().GetZDO();
                sz.Set(LivestockPin.ShapeKey, (int)PenShape.Rectangle);
                sz.Set(LivestockPin.LeashKey, 9f);
                sz.Set(LivestockPin.DepthKey, 6f);
                KeeperUIManager.OpenAdmin();
                yield return Sec(0.3f);
                Configuration.leashWindowX.Value = -1f;
                Configuration.leashWindowY.Value = -1f;
                KeeperUIManager.ShowLeashPanel(sz.m_uid, LivestockPin.PenFor(sz));
                yield return Sec(0.5f);
                Check(KeeperUIManager.IsLeashOpen && !KeeperUIManager.IsAdminOpen, "U9 opening the leash window closes the admin window (one window at a time)",
                    $"leash {KeeperUIManager.IsLeashOpen}, admin {KeeperUIManager.IsAdminOpen}");
                Rect lr = KeeperUIManager.LeashRect;
                Check(OnScreen(lr), "U10 the leash window (rectangle, its tallest) is on the screen and no taller than it", R(lr));
                yield return Shot("U-leash-window");

                // A shape change is queued too (it changes how many rows the window draws).
                KeeperUIManager._instance.Queue(() => KeeperUIManager._instance.SetShape(PenShape.Circle, Configuration.maxLeashMeters.Value));
                yield return Sec(0.4f);
                Check(KeeperUIManager._instance._penShape == PenShape.Circle && KeeperUIManager.IsLeashOpen, "U11 a queued shape change applies and the window stays open",
                    $"shape {KeeperUIManager._instance._penShape}, open {KeeperUIManager.IsLeashOpen}");

                // U13 (the coordinator's ruling, 2026-12-13): a control's tip is drawn while the REAL pointer rests on it. RealCursor is
                // Fatty's, as it is (RealCursor.cs): Front() brings the game window forward as Fatty's U13 does; if it is not the
                // foreground window U13 is NOT ASSESSED by name and is tried again in the next client run. Beside it either way: the
                // PASS on 2b51605c (run 20261213-144803), whose window code is byte-identical (UI/KeeperUIManager.cs, no diff since 26e5444).
                const string u13 = "U13 a control's tip is drawn while the real pointer rests on it";
                const string u13Before = "PASS on 2b51605c in run 20261213-144803, with byte-identical window code";
                // RealCursor taps ALT and moves the desktop's cursor: it runs only when the run is started with AFH_AUTOTEST_REALCURSOR=1,
                // which waits for the coordinator's confirmation. Without it U13 is NOT ASSESSED by name and nothing on the desktop is touched.
                bool realCursorAllowed = System.Environment.GetEnvironmentVariable("AFH_AUTOTEST_REALCURSOR") == "1";
                // The coordinator's limits: first ask whether the game is already the foreground window; only if it is not, call
                // RealCursor.Front() (Fatty's, as it is), once in this run; then hover at once. Never from U14.
                bool front = false;
                if (realCursorAllowed)
                {
                    System.IntPtr game = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                    bool already = game != System.IntPtr.Zero && UForegroundWindow() == game;
                    if (already) { front = true; Log("INFO U13: the game was already the foreground window; RealCursor.Front() not called"); }
                    else
                    {
                        front = RealCursor.Front();
                        Log($"INFO U13: the game was not the foreground window; RealCursor.Front() called once: {(front ? "now in front" : "still not in front")}");
                        yield return Sec(0.5f);
                    }
                }
                if (!realCursorAllowed) Result("NA", u13, $"the real cursor is not enabled for this run (AFH_AUTOTEST_REALCURSOR, held for the coordinator's confirmation); {u13Before}");
                else if (!front) Result("NA", u13, $"the game window was not the foreground window, so no real hover could be made (tried again in the next client run); {u13Before}");
                else
                {
                    string leashTip = null;
                    Rect lw = KeeperUIManager.LeashRect;
                    Vector2 at = Vector2.zero;
                    foreach (float fx in new[] { 0.71f, 0.29f })
                        for (float fy = 0.97f; fy >= 0.55f && leashTip == null; fy -= 0.015f)
                        {
                            at = new Vector2(lw.x + lw.width * fx, lw.y + lw.height * fy);
                            RealCursor.MoveToGui(at);
                            int f0 = Time.frameCount;
                            for (int k = 0; k < 4; k++) yield return null;
                            if (KeeperUIManager.LastTipFrame > f0 && !string.IsNullOrEmpty(KeeperUIManager.LastTipDrawn)) leashTip = KeeperUIManager.LastTipDrawn;
                        }
                    Check(leashTip != null, u13, leashTip != null ? $"'{leashTip}' at {at} (Unity reads the cursor at {RealCursor.UnityGui()}); {u13Before}" : $"no tip found over the leash window's buttons with the window in front; {u13Before}");
                    RealCursor.MoveToGui(new Vector2(Screen.width / 2f, Screen.height - 6f));   // off every control, for U14
                    for (int k = 0; k < 4; k++) yield return null;
                }

                // U14: a closed window's tip is not drawn by the next window. The leftover is a sentinel the driver puts in GUI.tooltip
                // just before the windows draw (TipChecks.cs), with nothing hovered; no pointer is used.
                KeeperUIManager.HideLeashPanel();
                yield return null;
                InstallTipSeams();
                sTipSentinel = TipSentinel;
                int open0 = Time.frameCount;
                KeeperUIManager.OpenAdmin();
                yield return Sec(1.5f);
                bool drawn = KeeperUIManager.LastTipFrame > open0 && KeeperUIManager.LastTipDrawn == TipSentinel;
                Check(KeeperUIManager.IsAdminOpen && !drawn, "U14 a closed window's tip is not drawn by the next window (a leftover tip, the sentinel, is never drawn)",
                    $"sentinel '{TipSentinel}' left in GUI.tooltip before the admin window drew; drawn: {(drawn ? "YES" : "never")}; admin open {KeeperUIManager.IsAdminOpen}");

                // U14b: the same with BeginWindowTip skipped (the pre-fix path, as 1.0.18 drew): the sentinel IS drawn, so U14 can fail.
                sSkipBeginWindowTip = true;
                int open1 = Time.frameCount;
                yield return Sec(1.0f);
                bool drawnPreFix = KeeperUIManager.LastTipFrame > open1 && KeeperUIManager.LastTipDrawn == TipSentinel;
                sSkipBeginWindowTip = false;
                sTipSentinel = null;
                Check(drawnPreFix, "U14b control: with BeginWindowTip skipped (the pre-fix path) the same sentinel IS drawn, so U14 can fail",
                    $"sentinel drawn on the pre-fix path: {(drawnPreFix ? "yes" : "NO")}");
                KeeperUIManager.CloseAdminWindow();
                yield return Sec(0.3f);

                // U15: Shift+E. The stone is this player's (as a placed one is).
                sz.Set(ZDOVars.s_creator, p.GetPlayerID());
                sz.Set(ZDOVars.s_creatorName, p.GetPlayerName());
                p.Interact(stone, false, true);
                yield return Sec(0.5f);
                Check(KeeperUIManager.IsLeashOpen && KeeperUIManager.LeashPanelSite == sz.m_uid, "U15 Shift+E on a stone opens that stone's leash window",
                    $"open {KeeperUIManager.IsLeashOpen}, for this stone {KeeperUIManager.LeashPanelSite == sz.m_uid}");

                // U16: a slider moved; the outline on the ground follows it while the window is open, before anything is applied.
                KeeperStoneRing ring = stone.GetComponent<KeeperStoneRing>();
                float before = ring != null && ring._projector != null ? ring._projector.Pen.HalfX : -1f;
                KeeperUIManager._instance.Queue(() => KeeperUIManager._instance._penHalfX = 4.25f);   // what a slider drag writes
                float after = before;
                for (float w = 0f; w < 2f && Mathf.Abs(after - 4.25f) >= 0.01f; w += Time.unscaledDeltaTime)
                {
                    yield return null;
                    after = ring != null && ring._projector != null ? ring._projector.Pen.HalfX : -1f;
                }
                Log($"U16 facts: slider field {KeeperUIManager._instance._penHalfX:0.00}, panel pen {KeeperUIManager.LeashPanelPen(stone.transform.position).HalfX:0.00} ({KeeperUIManager._instance._penShape}), " +
                    $"panel for this stone {KeeperUIManager.LeashPanelSite == sz.m_uid}, ring enabled {(ring != null && ring.enabled)}, shown {(ring != null && ring._shown)}, projector {(ring != null && ring._projector != null)}");
                Check(Mathf.Abs(after - 4.25f) < 0.01f && Mathf.Abs(before - 4.25f) > 0.01f && LivestockPin.PenFor(sz).HalfX != 4.25f, "U16 the outline follows a slider live, before Apply",
                    $"outline half-width {before:0.00} -> {after:0.00} m (slider 4.25); the stone's saved pen still {LivestockPin.PenFor(sz).HalfX:0.00} m");
                // U16b: Cancel (what the button queues), the pen never applied: the outline goes outlineNow to the SAVED pen while the
                // crosshair stays on the stone (the readout draws it again), or fades with the panel; never the abandoned preview.
                float saved = LivestockPin.PenFor(sz).HalfX;
                KeeperUIManager._instance.Queue(KeeperUIManager.HideLeashPanel);
                float outlineNow = -1f; bool shownAfter = true;
                for (float w = 0f; w < 2f; w += Time.unscaledDeltaTime)
                {
                    yield return null;
                    outlineNow = ring != null && ring._projector != null ? ring._projector.Pen.HalfX : -1f;
                    shownAfter = ring != null && ring._shown;
                    if (!KeeperUIManager.IsLeashOpen && (!shownAfter || Mathf.Abs(outlineNow - saved) < 0.01f)) break;
                }
                Check(!KeeperUIManager.IsLeashOpen && (!shownAfter || Mathf.Abs(outlineNow - saved) < 0.01f),
                    "U16b Cancel: the outline goes outlineNow to the saved pen (or fades), never stays on the abandoned preview",
                    $"panel open {KeeperUIManager.IsLeashOpen}; outline {(shownAfter ? $"shown at {outlineNow:0.00} m" : "faded")} (saved {saved:0.00} m, preview 4.25 m)");
                yield return Sec(0.3f);

                // U17: the readout's fields: where it stands, the keeper's status, who raised it, its store, its leash, what it supplies.
                Container store = stone.transform.Find(KeeperStore.ChildName)?.GetComponent<Container>();
                store?.GetInventory().AddItem("Wood", 5, 1, 0, 0L, "", false);
                store?.GetInventory().AddItem("Stone", 3, 1, 0, 0L, "", false);
                GameObject smelt = ZNetScene.instance.GetPrefab("smelter") is GameObject sp ? Object.Instantiate(sp, OnGround(stone.transform.position + Vector3.right * 5f), Quaternion.identity) : null;
                KeeperSupply supply = stone.GetComponent<KeeperSupply>();
                for (float w = 0f; w < 18f && (supply == null || supply.ProducerCount == 0); w += 0.5f) yield return Sec(0.5f);   // its rescan runs every 15 s (KeeperSupply.cs:57)
                string hover = stone.GetComponent<KeeperStoneHover>()?.GetHoverText() ?? "";
                Vector3 sp2 = stone.transform.position;
                KeeperStore ks = stone.GetComponent<KeeperStore>();
                var fields = new (string what, bool ok)[]
                {
                    ("where", hover.Contains($"({sp2.x:0}, {sp2.z:0})")),
                    ("keeper", hover.Contains(AFHText.L("$afh_hover_waiting")) || hover.Contains(AFHText.L("$afh_hover_dormant")) || hover.Contains("7ec8ff")),
                    ("raised by", hover.Contains(AFHText.L("$afh_hover_raised", p.GetPlayerName()))),
                    ("store", ks != null && hover.Contains(AFHText.L("$afh_hover_items", ks.ItemCount().ToString()))),
                    ("leash", hover.Contains(LivestockPin.PenFor(sz).DescribeLocal())),
                    ("supplies", hover.Contains(AFHText.L("$afh_hover_supplying_one"))),
                };
                Check(fields.All(f => f.ok), "U17 the readout shows where the stone stands, the keeper's status, who raised it, its store, its leash and what it supplies",
                    string.Join(", ", fields.Select(f => $"{f.what} {(f.ok ? "yes" : "MISSING")}").ToArray()));
                if (smelt != null) ZNetScene.instance.Destroy(smelt);

                Check(p.TakeInput() == inputBefore && !(Chat.instance != null && Chat.instance.HasFocus()), "U12 after closing, the player takes input again",
                    $"Player.TakeInput {p.TakeInput()} (before: {inputBefore}), Chat.HasFocus {Chat.instance != null && Chat.instance.HasFocus()}");
            }
            finally
            {
                KeeperUIManager.CloseAdminWindow();
                KeeperUIManager.HideLeashPanel();
                Configuration.adminWindowX.Value = wasX;
                Configuration.adminWindowY.Value = wasY;
                Configuration.leashWindowX.Value = wasLX;
                Configuration.leashWindowY.Value = wasLY;
                if (stone != null && ZNetScene.instance != null) ZNetScene.instance.Destroy(stone);
            }
        }

        static bool OnScreen(Rect r) =>
            r.x >= 0f && r.y >= 0f && r.xMax <= Screen.width + 0.5f && r.yMax <= Screen.height + 0.5f && r.height <= Screen.height;

        static string R(Rect r) => $"({r.x:0},{r.y:0} {r.width:0}x{r.height:0})";
    }
}
