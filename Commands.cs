using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace AwayFromHome
{
    // Console surface over the live Keeper Stone registry.
    //
    // There is no afh_add / afh_remove / afh_clear any more: a site IS a placed Keeper Stone, so it is
    // created with a hammer and removed by knocking it down. Commands that pretended to register a site
    // without one would just be a second, divergent way to do the same thing. What remains is reading
    // (which a headless dedicated server console genuinely needs, having no menu to open) and the admin
    // removal that lets someone clear a stone they cannot walk to.
    [HarmonyPatch]
    public static class Commands
    {
        public static void OnZNetStart()
        {
            try
            {
                new Terminal.ConsoleCommand("afh_list",
                    "lists the Keeper Stones you have placed.",
                    delegate (Terminal.ConsoleEventArgs args) { RunList(args); },
                    isCheat: false, isNetwork: false, onlyServer: false);

                new Terminal.ConsoleCommand("afh_status",
                    "shows what the keeper is doing right now.",
                    delegate (Terminal.ConsoleEventArgs args) { RunStatus(args); },
                    isCheat: false, isNetwork: false, onlyServer: false);

                new Terminal.ConsoleCommand("afh_admin_list",
                    "admin only - lists every Keeper Stone placed by every player on this server.",
                    delegate (Terminal.ConsoleEventArgs args) { RunAdminList(args); },
                    isCheat: false, isNetwork: false, onlyServer: false);

                new Terminal.ConsoleCommand("afh_admin_remove",
                    "<index> - admin only. Removes ANY player's Keeper Stone by its number in afh_admin_list, including one you cannot reach.",
                    delegate (Terminal.ConsoleEventArgs args) { RunAdminRemove(args); },
                    isCheat: false, isNetwork: false, onlyServer: false);

                new Terminal.ConsoleCommand("afh_diag",
                    "dumps why the Keeper Stone is or is not showing in the hammer's build menu.",
                    delegate (Terminal.ConsoleEventArgs args) { RunDiag(args); },
                    isCheat: false, isNetwork: false, onlyServer: false);

                Plugin.Log.LogInfo("AwayFromHome: console commands afh_list / afh_status / afh_diag / afh_admin_list / afh_admin_remove registered.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: could not register console commands. Reason: {ex}");
            }
        }

        private static void Say(Terminal.ConsoleEventArgs args, string msg)
        {
            try { args.Context?.AddString(msg); } catch { /* headless console has nothing to print to */ }
            Plugin.Log.LogInfo("AwayFromHome: " + msg);
        }

        private static void RunList(Terminal.ConsoleEventArgs args)
        {
            var mine = SiteRegistry.GetMySites();
            if (mine.Count == 0)
            {
                Say(args, "You have no Keeper Stones standing. Build one with the hammer at the ranch or workshop you want kept running.");
                return;
            }
            Say(args, $"{mine.Count} Keeper Stone(s):");
            foreach (var s in mine)
            {
                string active = KeeperManager.ActiveSiteId == s.Id ? $" <- currently {KeeperManager.ActivePhase}" : "";
                Say(args, $"  {s.Label}{active}");
            }
        }

        private static void RunStatus(Terminal.ConsoleEventArgs args)
        {
            if (!Configuration.enabled.Value) { Say(args, "Away From Home is disabled (server setting)."); return; }

            Say(args, KeeperManager.ActiveSiteId == ZDOID.None
                ? "Idle - no site currently held (nothing standing, or between rotation passes)."
                : $"Holding {KeeperManager.ActiveSiteLabel} (owner: {KeeperManager.ActiveSiteOwner}): {KeeperManager.ActivePhase}.");

            if (!string.IsNullOrEmpty(SiteRegistry.LastReply))
            {
                Say(args, $"Last server reply: {(SiteRegistry.LastReplyOk ? "OK" : "FAILED")} - {SiteRegistry.LastReply}");
            }
        }

        // Walks the exact chain PieceTable.UpdateAvailable walks, reporting each link. Written because
        // "the piece registered successfully but is not in the menu" has too many candidate causes to
        // guess at from a log: the table could be a different instance, the Piece component could be
        // missing, the category could be out of range, or the name could simply not be in the player's
        // known-recipe set. This answers which one it actually is.
        private static void RunDiag(Terminal.ConsoleEventArgs args)
        {
            try
            {
                Say(args, "--- AwayFromHome diagnostics ---");

                GameObject clone = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(KeeperStone.PrefabName) : null;
                Say(args, $"ZNetScene knows '{KeeperStone.PrefabName}': {(clone != null ? "YES" : "NO")} (hash {KeeperStone.PrefabHash})");
                if (clone == null) { Say(args, "-> registration never happened. Check the BepInEx log for an AwayFromHome error at startup."); return; }

                Piece p = clone.GetComponent<Piece>();
                if (p == null) { Say(args, "-> the prefab has NO Piece component. That alone would hide it."); return; }
                Say(args, $"Piece: name='{p.m_name}' enabled={p.m_enabled} category={p.m_category} ({(int)p.m_category}) icon={(p.m_icon != null ? "set" : "NULL")} station={(p.m_craftingStation != null ? p.m_craftingStation.name : "none")}");
                Say(args, $"Requirements: {(p.m_resources == null ? 0 : p.m_resources.Length)}");
                if (p.m_resources != null)
                {
                    foreach (var r in p.m_resources)
                    {
                        string item = r?.m_resItem != null ? r.m_resItem.name : "NULL";
                        Say(args, $"   {item} x{r?.m_amount}");
                    }
                }

                // Scale/bounds, because "flattened" and "too small" are transform problems, not
                // registration problems, and the log alone cannot tell them apart.
                var mf = clone.GetComponentInChildren<MeshFilter>(true);
                if (mf != null)
                {
                    Say(args, $"Renderer xform: pos={mf.transform.localPosition} rot={mf.transform.localEulerAngles} scale={mf.transform.localScale}");
                    Say(args, $"Root scale: {clone.transform.localScale}");
                    if (mf.sharedMesh != null)
                        Say(args, $"Mesh '{mf.sharedMesh.name}': {mf.sharedMesh.vertexCount} verts, bounds size={mf.sharedMesh.bounds.size}");
                    else
                        Say(args, "Mesh: NULL - the bundle mesh never got assigned.");
                }
                var bc = clone.GetComponentInChildren<BoxCollider>(true);
                if (bc != null) Say(args, $"Collider: center={bc.center} size={bc.size} xformScale={bc.transform.localScale}");

                GameObject hammer = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("Hammer") : null;
                PieceTable table = hammer != null ? hammer.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_buildPieces : null;
                Say(args, $"Hammer PieceTable: {(table != null ? "found" : "NOT FOUND")}");
                if (table != null)
                {
                    Say(args, $"   m_pieces count={table.m_pieces.Count}, contains our prefab: {(table.m_pieces.Contains(clone) ? "YES" : "NO")}");
                    Say(args, $"   m_categories: {string.Join(", ", table.m_categories.Select(c => c.ToString()).ToArray())}");
                    // Valheim 1.0: m_availablePieces is a flat HashSet<Piece>; the per-category buckets
                    // moved to m_availablePiecesByCategory (private, reached through the publicizer).
                    Say(args, $"   m_availablePieces count={table.m_availablePieces.Count}, contains our piece: {(table.m_availablePieces.Contains(p) ? "YES" : "NO")}");
                    var buckets = table.m_availablePiecesByCategory;
                    Say(args, $"   m_availablePiecesByCategory buckets={(buckets != null ? buckets.Count : 0)}");
                    for (int i = 0; buckets != null && i < buckets.Count; i++)
                    {
                        bool has = buckets[i] != null && buckets[i].Any(x => x == p);
                        Say(args, $"      [{i}] {(Piece.PieceCategory)i}: {(buckets[i] != null ? buckets[i].Count : 0)} piece(s){(has ? "   <-- OURS IS HERE" : "")}");
                    }
                }

                // The player-side gate. With `nocost` on this is bypassed, so a NO here plus an invisible
                // piece under nocost would mean the problem is further downstream than the filter.
                if (Player.m_localPlayer != null)
                {
                    var known = Player.m_localPlayer.m_knownRecipes;
                    Say(args, $"Player knows recipe '{p.m_name}': {(known != null && known.Contains(p.m_name) ? "YES" : "NO")}");
                    Say(args, $"HaveRequirements(IsKnown): {Player.m_localPlayer.HaveRequirements(p, Player.RequirementMode.IsKnown)}");
                    Say(args, $"HaveRequirements(CanBuild): {Player.m_localPlayer.HaveRequirements(p, Player.RequirementMode.CanBuild)}");

                    var mats = Player.m_localPlayer.m_knownMaterial;
                    if (p.m_resources != null)
                    {
                        foreach (var r in p.m_resources)
                        {
                            if (r?.m_resItem == null) continue;
                            string n = r.m_resItem.m_itemData.m_shared.m_name;
                            Say(args, $"   material known '{n}': {(mats != null && mats.Contains(n) ? "YES" : "NO")}");
                        }
                    }
                }
                else
                {
                    Say(args, "No local player - run this from inside a game for the recipe checks.");
                }
            }
            catch (Exception ex)
            {
                Say(args, $"diagnostics threw: {ex.Message}");
                Plugin.Log.LogError($"AwayFromHome: afh_diag failed. Reason: {ex}");
            }
        }

        private static void RunAdminList(Terminal.ConsoleEventArgs args)
        {
            if (!Configuration.IsAdmin) { Say(args, "Admins only."); return; }
            var all = SiteRegistry.GetAllKnownSites();
            if (all.Count == 0) { Say(args, "No Keeper Stones standing anywhere on this server."); return; }

            Say(args, $"{all.Count} Keeper Stone(s) server-wide:");
            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                string owner = string.IsNullOrEmpty(s.OwnerName) ? "unknown" : s.OwnerName;
                Say(args, $"  [{i}] {owner}: {s.Label}");
            }
            Say(args, "Remove one with afh_admin_remove <index>.");
        }

        private static void RunAdminRemove(Terminal.ConsoleEventArgs args)
        {
            if (!Configuration.IsAdmin) { Say(args, "Admins only."); return; }
            if (args.Length < 2) { Say(args, "Usage: afh_admin_remove <index>. See afh_admin_list."); return; }

            // Indexed off the list the admin was just shown, rather than by owner-name + site-name.
            // Stones have no user-set names now, and two players may share a display name, so a numbered
            // pick off the printed list is the only unambiguous handle.
            if (!int.TryParse(args[1], out int idx)) { Say(args, $"'{args[1]}' is not a number. See afh_admin_list."); return; }

            var all = SiteRegistry.GetAllKnownSites();
            if (idx < 0 || idx >= all.Count) { Say(args, $"No stone at index {idx} - there are {all.Count}. Re-run afh_admin_list."); return; }

            var target = all[idx];
            SiteRegistry.RequestAdminRemove(target.Id);
            Say(args, $"Requested removal of the stone at {target.Label}.");
        }
    }
}
