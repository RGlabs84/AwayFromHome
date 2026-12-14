// AFHAutoTest, two parties (AwayFromHome 1.0.19, 2026-12-13): a dedicated server and one real client (tools/afh-autotest/run-mp.ps1).
// New in 1.0.19: AFH had no two-player rig (a gap under hard rule 1). Copied from Fatty's tools/fatty-autotest/src/Multiplayer.cs
// (itself Njord's): the server role, the stop-request save, MpJoin. Away From Home's checks swapped in.
//
// Server role: once the world is up it sets the server-owned settings away from their defaults (StoreWidth 6, StoreHeight 3,
// MaxSitesPerPlayer 1); the client is NOT on the admin list. It answers nothing: every check reads what the server did.
// Client role, session 1 (AwayFromHome 1.0.19):
//   M1  joins: the ServerSync version handshake accepts 1.0.19 against 1.0.19
//   M2  the server's StoreWidth / StoreHeight / MaxSitesPerPlayer are what this client runs on, and it is not exempt from the lock
//   M3  a stone this client places opens its store at the server's 6 by 3
//   M4  the server refuses a non-admin's admin removal of a stone (the stone stays) - the server checks the real admin list
//   M5  the server accepts a leash change on the client's OWN stone (control for M6)
//   M6  the server refuses a leash change on a stone someone else raised (the leash is unchanged)
//   M7  the hammer refuses a second stone past the server's MaxSitesPerPlayer 1 (the client half of the cap, on the server's value)
// Client role, session 2 (the runner installs the 1.0.18 DLL from HexiumDist/AwayFromHome-v1.0.18.zip):
//   M8  a 1.0.18 client is refused by the 1.0.19 server's version check (status ErrorVersion; it never reaches the world)
// Session 2's methods touch nothing that 1.0.18 lacks, so the driver loads against the older assembly.
// Session 1, phase D (1.0.19, D7.1): the F7 admin window, on the SERVER's answer. On a client Configuration.IsAdmin is ServerSync's
// lockExempt, which only the server's packet sets, from the server's own admin list (libs-Tools ServerSync.cs:141, :350-351, :888),
// and which it sends again when that list changes (:265-290, every 30 s).
//   M9   a non-admin presses F7 (KeeperUIManager.Update's own key read, transpiled for one frame): the window stays shut
//   M9b  control: the server puts this client on its admin list (admin-add.txt); its answer flips; the same F7 opens the window
//   M9c  the server takes it off again (admin-remove.txt): the answer flips back and the open window closes
// Session 3 (D2.6; the runner boots the server again on the published 1.0.18, WITHOUT this driver, and the client on the staged DLL):
//   M10  a 1.0.19 client is refused by a 1.0.18 server's version check (ServerSync on the client: the server's 1.0.18 is below the
//        client's MinimumRequiredVersion 1.0.19, :1215-1216, status ErrorVersion :1254); the panel text is what the player sees
using System;
using System.Collections;
using System.IO;
using System.Linq;
using AwayFromHome;
using Splatform;
using UnityEngine;

namespace AFHAutoTest
{
    public partial class AutoTest
    {
        static AutoTest Self;
        static string MpRole => Environment.GetEnvironmentVariable("AFH_MP_ROLE") ?? "";
        static string MpTarget => Environment.GetEnvironmentVariable("AFH_MP_TARGET");
        static int MpSession => int.TryParse(Environment.GetEnvironmentVariable("AFH_MP_SESSION"), out int s) ? s : 1;

        const int ServerStoreWidth = 6, ServerStoreHeight = 3, ServerMaxSites = 1;

        // ------------------------------------------------------------------------------------------ server role

        IEnumerator MpServerMain()
        {
            phase = "server";
            Log("server role: waiting for the world");
            yield return WaitFor(() => ZNet.instance != null && ZRoutedRpc.instance != null && ZNet.instance.IsServer() && ZDOMan.instance != null, 900f);
            if (!waitOk) { Result("FAIL", "server up", "no ZNet within 900 s"); yield break; }
            ServerSet();
            Result("PASS", "server up", $"StoreWidth {Configuration.storeWidth.Value}, StoreHeight {Configuration.storeHeight.Value}, MaxSitesPerPlayer {Configuration.maxSitesPerPlayer.Value}, AwayFromHome {Plugin.PluginVersion}");

            string stopReq = Path.Combine(Out, "stop-request.txt"), stopSaved = Path.Combine(Out, "stop-saved.txt");
            string adminAdd = Path.Combine(Out, "admin-add.txt"), adminRemove = Path.Combine(Out, "admin-remove.txt");
            while (!finished)
            {
                yield return Sec(1f);
                // M9b/M9c: the client asks (a file in the run folder); the server puts every connected peer on, or takes it off, ITS
                // admin list. ServerSync's watcher sends the new answer to the client within 30 s.
                foreach (var (file, add) in new[] { (adminAdd, true), (adminRemove, false) })
                {
                    if (!File.Exists(file)) continue;
                    try { File.Delete(file); } catch { }
                    foreach (ZNetPeer peer in ZNet.instance.GetPeers())
                    {
                        string host = peer.m_rpc.GetSocket().GetHostName();
                        if (add) ZNet.instance.m_adminList.Add(host); else ZNet.instance.m_adminList.Remove(host);
                        Log($"server: {(add ? "added" : "removed")} a peer {(add ? "to" : "from")} the admin list (as the client asked)");
                    }
                }
                if (!File.Exists(stopReq)) continue;
                try { File.Delete(stopReq); } catch { }
                string how;
                try { ZNet.instance.Save(true); how = "saved (ZNet.Save sync)"; }
                catch (Exception e) { how = "save threw: " + e.Message; }
                Log("server: stop requested; " + how);
                try { File.WriteAllText(stopSaved, how + "\n"); } catch { }
                WriteDone("server stopped by the runner");
                yield return Sec(2f);
                Application.Quit();
                yield break;
            }
        }

        // Its own method: it names 1.0.19-only settings, and the JIT only resolves them when this runs (never on a 1.0.18 client).
        static void ServerSet()
        {
            Configuration.storeWidth.Value = ServerStoreWidth;
            Configuration.storeHeight.Value = ServerStoreHeight;
            Configuration.maxSitesPerPlayer.Value = ServerMaxSites;
            Configuration.enabled.Value = true;
        }

        // ------------------------------------------------------------------------------------------ client role

        IEnumerator MpJoin()
        {
            var profile = EnsureCharacter();
            Game.SetProfile(profile.GetFilename(), profile.m_fileSource);
            string target = MpTarget;
            int c = target.LastIndexOf(':');
            string pw = Environment.GetEnvironmentVariable("AFH_MP_PASSWORD") ?? "";
            typeof(FejdStartup).GetProperty("ServerPassword", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                .GetSetMethod(true).Invoke(null, new object[] { pw });
            ZNet.m_onlineBackend = OnlineBackendType.Steamworks;
            ZNet.SetServer(false, false, false, "", pw, null);
            ZNet.SetServerHost(target.Substring(0, c), int.Parse(target.Substring(c + 1), IC), OnlineBackendType.Steamworks);
            FejdStartup.instance.LoadMainScene();
            yield break;
        }

        static string InstalledAfhVersion() =>
            BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("wubarrk.AwayFromHome", out var info) ? info.Metadata.Version.ToString() : "(not loaded)";

        IEnumerator MpClientMain()
        {
            yield return RunPhase("J", $"join the dedicated server (session {MpSession}, AwayFromHome {InstalledAfhVersion()})", MpJoin);
            if (MpSession == 2) { yield return RunPhase("O", "an older client (1.0.18) is refused by the server's version check", MpOldClient); yield break; }
            if (MpSession == 3) { yield return RunPhase("V", "a newer client (1.0.19) is refused by an older server (1.0.18)", MpNewerClient); yield break; }

            float t0 = Time.realtimeSinceStartup;
            yield return WaitFor(() => Player.m_localPlayer != null && ZoneSystem.instance != null && ZoneSystem.instance.IsActiveAreaLoaded() && !Player.m_localPlayer.IsTeleporting(), 600f);
            if (!waitOk) { Result("FAIL", "M1 join: the ServerSync version handshake accepts this client", $"not in the server's world within 600 s (status {ZNet.GetConnectionStatus()})"); yield break; }
            Result("PASS", "M1 join: the ServerSync version handshake accepts this client", $"in {MpTarget}'s world after {Time.realtimeSinceStartup - t0:0} s, AwayFromHome {InstalledAfhVersion()}");
            yield return Sec(6f);
            Player.m_localPlayer.SetGodMode(true);
            inWorld = true;
            yield return RunPhase("M", "two parties (1.0.19): the server's store size and site cap, its admin and leash checks", MpSession1);
            yield return RunPhase("D", "the F7 admin window, on the server's answer", MpAdminWindow);
        }

        IEnumerator MpOldClient()
        {
            float t0 = Time.realtimeSinceStartup;
            yield return WaitFor(() => Player.m_localPlayer != null || ZNet.GetConnectionStatus() == ZNet.ConnectionStatus.ErrorVersion
                || ZNet.GetConnectionStatus() == ZNet.ConnectionStatus.ErrorDisconnected, 240f);
            var st = ZNet.GetConnectionStatus();
            bool inside = Player.m_localPlayer != null;
            Check(!inside && st == ZNet.ConnectionStatus.ErrorVersion, "M8 a 1.0.18 client is refused by the 1.0.19 server's version check",
                $"client AwayFromHome {InstalledAfhVersion()}; status {st} after {Time.realtimeSinceStartup - t0:0} s; reached the world {inside}");
        }

        // ------------------------------------------------------------------------------------------ D7.1: the F7 window
        // The key is read inside KeeperUIManager.Update; a prefix on Input.GetKeyDown could be bypassed (a two-line wrapper the
        // JIT may inline into its callers), so a transpiler swaps that one call in Update for MpKeyDown, which reports the menu key
        // down for one frame when asked. The rest of Update, the admin gate included, runs as shipped.
        static int mpF7Frames, mpSwapped;
        static bool MpKeyDown(KeyCode key)
        {
            if (mpF7Frames > 0 && key == Configuration.menuKey.Value) { mpF7Frames--; return true; }
            return Input.GetKeyDown(key);
        }
        static System.Collections.Generic.IEnumerable<HarmonyLib.CodeInstruction> MpSwapKeyDown(System.Collections.Generic.IEnumerable<HarmonyLib.CodeInstruction> code)
        {
            var real = HarmonyLib.AccessTools.Method(typeof(Input), nameof(Input.GetKeyDown), new[] { typeof(KeyCode) });
            var mine = HarmonyLib.AccessTools.Method(typeof(AutoTest), nameof(MpKeyDown));
            foreach (var c in code) { if ((c.opcode == System.Reflection.Emit.OpCodes.Call || c.opcode == System.Reflection.Emit.OpCodes.Callvirt) && Equals(c.operand, real)) { c.operand = mine; mpSwapped++; } yield return c; }
        }
        static IEnumerator MpPressF7() { mpF7Frames = 1; yield return null; yield return null; yield return Sec(0.5f); mpF7Frames = 0; }

        IEnumerator MpAdminWindow()
        {
            var h = new HarmonyLib.Harmony("afhat.mp.f7");
            h.Patch(HarmonyLib.AccessTools.Method(typeof(KeeperUIManager), "Update"), transpiler: new HarmonyLib.HarmonyMethod(typeof(AutoTest), nameof(MpSwapKeyDown)));
            string srv = Path.Combine(Path.GetDirectoryName(Out.TrimEnd('\\', '/')), "server-out");
            try
            {
                if (mpSwapped == 0) { Result("NA", "M9 F7 does not open the admin window for a non-admin", "the transpiler found no Input.GetKeyDown(KeyCode) call in KeeperUIManager.Update"); yield break; }
                bool admin0 = Configuration.IsAdmin;
                yield return MpPressF7();
                bool open0 = KeeperUIManager.IsAdminOpen;
                Check(!admin0 && !open0, "M9 F7 does not open the admin window for a non-admin: the server's answer (ServerSync lockExempt) is no",
                    $"IsAdmin, as the server sent it: {admin0}; window open after F7: {open0}");

                float t0 = Time.realtimeSinceStartup;
                File.WriteAllText(Path.Combine(srv, "admin-add.txt"), "add\n");
                yield return WaitFor(() => Configuration.IsAdmin, 75f);
                bool became = waitOk; float took = Time.realtimeSinceStartup - t0;
                yield return MpPressF7();
                bool open1 = KeeperUIManager.IsAdminOpen;
                Check(became && open1, "M9b control: once the server puts this client on its admin list, the same F7 opens the window (so M9 was the server's answer)",
                    $"the server's answer became admin after {took:0} s: {became}; window open after F7: {open1}");

                t0 = Time.realtimeSinceStartup;
                File.WriteAllText(Path.Combine(srv, "admin-remove.txt"), "remove\n");
                yield return WaitFor(() => !Configuration.IsAdmin, 75f);
                bool lost = waitOk; took = Time.realtimeSinceStartup - t0;
                yield return Sec(1f);
                bool open2 = KeeperUIManager.IsAdminOpen;
                Check(lost && !open2, "M9c taken off the server's admin list, the client's answer flips back and the open window closes",
                    $"the server's answer became non-admin after {took:0} s: {lost}; window open: {open2}");
            }
            finally
            {
                h.UnpatchSelf();
                if (KeeperUIManager.IsAdminOpen) KeeperUIManager.CloseAdminWindow();
            }
        }

        // ------------------------------------------------------------------------------------------ D2.6: the other way round
        IEnumerator MpNewerClient()
        {
            float t0 = Time.realtimeSinceStartup;
            yield return WaitFor(() => Player.m_localPlayer != null || ZNet.GetConnectionStatus() == ZNet.ConnectionStatus.ErrorVersion
                || ZNet.GetConnectionStatus() == ZNet.ConnectionStatus.ErrorDisconnected, 240f);
            var st = ZNet.GetConnectionStatus();
            bool inside = Player.m_localPlayer != null;
            yield return Sec(4f);   // the connect-error panel and ServerSync's text on it (ShowConnectError postfix)
            string seen = FejdStartup.instance != null && FejdStartup.instance.m_connectionFailedError != null ? FejdStartup.instance.m_connectionFailedError.text : "(no panel)";
            seen = (seen ?? "").Replace("\n", " ").Trim();
            Check(!inside && st == ZNet.ConnectionStatus.ErrorVersion && seen.Contains("1.0.18") && seen.Contains("1.0.19"),
                "M10 a 1.0.19 client is refused by a 1.0.18 server's version check, and the player is told why",
                $"client AwayFromHome {InstalledAfhVersion()}; status {st} after {Time.realtimeSinceStartup - t0:0} s; reached the world {inside}; the player sees: '{seen}'");
        }

        static GameObject MpPlaceStone(Vector3 at)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(KeeperStone.PrefabName);
            if (prefab == null) return null;
            GameObject s = UnityEngine.Object.Instantiate(prefab, OnGround(at), Quaternion.identity);
            return s;
        }

        static IEnumerator WaitReply(float timeout)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!mpGotReply && Time.realtimeSinceStartup - t0 < timeout) yield return null;
        }
        static bool mpGotReply;
        static void OnMpReply() => mpGotReply = true;

        IEnumerator MpSession1()
        {
            Player me = Player.m_localPlayer;
            SiteRegistry.OnReply += OnMpReply;
            GameObject mine = null, theirs = null;
            try
            {
                // M2: the server's values, not this client's local cfg (4 x 2, 3 sites), are what it runs on.
                yield return WaitFor(() => Configuration.storeWidth.Value == ServerStoreWidth && Configuration.storeHeight.Value == ServerStoreHeight
                    && Configuration.maxSitesPerPlayer.Value == ServerMaxSites, 30f);
                Check(waitOk && !Configuration.IsAdmin, "M2 the server's StoreWidth, StoreHeight and MaxSitesPerPlayer reach this client, and it is not exempt from the lock",
                    $"client sees {Configuration.storeWidth.Value} x {Configuration.storeHeight.Value}, MaxSitesPerPlayer {Configuration.maxSitesPerPlayer.Value}; IsAdmin {Configuration.IsAdmin}");

                // M3: a stone this client raises, at the server's size.
                Vector3 fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, fwd);
                mine = MpPlaceStone(me.transform.position + fwd * 3f);
                if (mine == null) { Result("FAIL", "M3 place a stone", "prefab missing"); yield break; }
                mine.GetComponent<Piece>().SetCreator(me.GetPlayerID(), PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);   // as Player.PlacePiece does (Player.cs:3113)
                yield return WaitFor(() => SMounted(mine) != null, 10f);
                Container c = SMounted(mine);
                if (c != null) c.GetInventory().AddItem("Wood", 10, 1, 0, 0L, "", false);
                InventoryGui.instance.Show(c);
                yield return Sec(1f);
                Inventory shown = InventoryGui.instance.m_currentContainer != null ? InventoryGui.instance.m_currentContainer.GetInventory() : null;
                Check(c != null && shown != null && shown.GetWidth() == ServerStoreWidth && shown.GetHeight() == ServerStoreHeight,
                    "M3 a stone this client raises opens its store at the server's 6 by 3", shown != null ? $"{shown.GetWidth()} x {shown.GetHeight()}" : "store not open");
                InventoryGui.instance.Hide();
                yield return Sec(1f);
                ZDOID mineId = mine.GetComponent<ZNetView>().GetZDO().m_uid;

                // M4: the admin removal, from a player who is not an admin. The store is emptied first, so the only gate left to
                // refuse it is the admin check (SiteRegistry.RPC_AdminRemove checks admin, then the store).
                if (c != null) { c.GetInventory().RemoveAll(); yield return Sec(1.5f); }
                mpGotReply = false;
                SiteRegistry.RequestAdminRemove(mineId);
                yield return WaitReply(15f);
                yield return Sec(1f);
                ZDO still = ZDOMan.instance.GetZDO(mineId);
                Check(mpGotReply && !SiteRegistry.LastReplyOk && still != null && still.IsValid(), "M4 the server refuses a non-admin's admin removal (the stone stays)",
                    $"reply {(mpGotReply ? (SiteRegistry.LastReplyOk ? "ok" : "refused") : "none in 15 s")}: '{SiteRegistry.LastReply}'; stone {(still != null && still.IsValid() ? "still there" : "GONE")}");

                // M5: a leash change on its own stone (control).
                mpGotReply = false;
                SiteRegistry.RequestSetLeash(mineId, (int)PenShape.Circle, 9f, 9f, 0f);
                yield return WaitReply(15f);
                yield return WaitFor(() => Mathf.Abs(ZDOMan.instance.GetZDO(mineId).GetFloat(LivestockPin.LeashKey, -1f) - 9f) < 0.01f, 10f);
                Check(mpGotReply && SiteRegistry.LastReplyOk && waitOk, "M5 the server accepts a leash change on the client's own stone",
                    $"reply '{SiteRegistry.LastReply}' ok {SiteRegistry.LastReplyOk}; leash on the ZDO {ZDOMan.instance.GetZDO(mineId).GetFloat(LivestockPin.LeashKey, -1f)}");

                // M6: someone else's stone.
                theirs = MpPlaceStone(me.transform.position + side * 6f);
                ZDO tz = theirs.GetComponent<ZNetView>().GetZDO();
                tz.Set(ZDOVars.s_creator, 777000777L);
                tz.Set(LivestockPin.LeashKey, 5f);
                yield return Sec(2f);
                mpGotReply = false;
                SiteRegistry.RequestSetLeash(tz.m_uid, (int)PenShape.Circle, 20f, 20f, 0f);
                yield return WaitReply(15f);
                yield return Sec(2f);
                float leash = ZDOMan.instance.GetZDO(tz.m_uid).GetFloat(LivestockPin.LeashKey, -1f);
                Check(mpGotReply && !SiteRegistry.LastReplyOk && Mathf.Abs(leash - 5f) < 0.01f, "M6 the server refuses a leash change on a stone someone else raised",
                    $"reply '{SiteRegistry.LastReply}' ok {SiteRegistry.LastReplyOk}; leash still {leash} (was 5, asked 20)");

                // M7: the hammer's half of the site cap, on the server's MaxSitesPerPlayer 1.
                yield return WaitFor(() => SiteRegistry.GetMySites().Count >= 1, 30f);
                int have = SiteRegistry.GetMySites().Count;
                bool allowed = KeeperStoneLifecyclePatch.Player_PlacePiece_Prefix(me, ZNetScene.instance.GetPrefab(KeeperStone.PrefabName).GetComponent<Piece>());
                Check(have >= 1 && !allowed, "M7 with one stone standing, the hammer refuses a second past the server's MaxSitesPerPlayer 1",
                    $"sites this character has (from the server's index) {have}; placement allowed {allowed}");
            }
            finally
            {
                SiteRegistry.OnReply -= OnMpReply;
                if (InventoryGui.instance != null && InventoryGui.IsVisible()) InventoryGui.instance.Hide();
                if (ZNetScene.instance != null) { if (mine != null) ZNetScene.instance.Destroy(mine); if (theirs != null) ZNetScene.instance.Destroy(theirs); }
            }
        }
    }
}
