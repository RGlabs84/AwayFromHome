// Phase U (menus schema v2, 1.0.16): AwayFromHome's two windows behave like Let It Grow's Scarecrow panel
// (libs-Tools/IMPLEMENTATIONS/MENUS-SCHEMA-V2.md, checklist step 7). Copied from Njord's tools/njord-autotest/src/PhasesU.cs
// and pointed at the admin window (F7) and the leash window (Shift+E on a stone).
//
// The admin window opens centred at -1, on the screen; while it is open the player takes no input, the cursor is free and
// a pause-menu attempt is refused (rule 8b); a moved window writes its spot once and reopens there; a spot far off the screen
// comes back on; the inventory opening closes it; a queued Close click closes it in the next pass (rules 10b, 11); opening
// the leash window closes it (one window at a time); the leash window for a rectangle (its tallest form) fits a 720 px
// screen, a shape change goes through the queue; after closing, the player takes input again. Screenshots of both.
using System.Collections;
using AwayFromHome;
using UnityEngine;

namespace AFHAutoTest
{
    public partial class AutoTest
    {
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
                KeeperUIManager.HideLeashPanel();
                yield return Sec(0.3f);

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
