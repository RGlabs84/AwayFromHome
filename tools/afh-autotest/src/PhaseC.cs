// C: the Keeper Stone's cost (AwayFromHome 1.0.17: the server's KeeperStoneCost setting, no longer fixed in code).
// Single-player, so this game is the source of truth for the setting, as a dedicated server is.
//   C0 the run starts on the shipped default           C1 the hammer's prefab charges that default, all of it returned
//   C2 a changed setting reaches the prefab AND a stone already standing, at once
//   C3 the hammer really asks for it: cannot build without the materials, can with them, and they are taken (and a control)
//   C4 a stone taken down gives back the cost set at that moment (drops counted on the ground)
//   C5 a value with nothing usable falls back to the default, never to a free stone
//   C6 the limits: a repeated item, an amount over 999, a fifth item
//   C7 putting the setting back restores the default cost
// The expected default is written out HERE on purpose, not read from Configuration.DefaultKeeperStoneCost: a wrong constant
// in the mod must fail this, not agree with itself.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AwayFromHome;
using UnityEngine;

namespace AFHAutoTest
{
    public partial class AutoTest
    {
        const string ShippedCost = "Mushroom:10,Stone:10,SurtlingCore:5";

        static string CostOf(Piece p) => p == null || p.m_resources == null ? "(none)" :
            string.Join(",", p.m_resources.Select(r => $"{(r.m_resItem != null ? r.m_resItem.gameObject.name : "null")}:{r.m_amount}{(r.m_recover ? "" : "(kept)")}"));

        static int Have(Player me, string prefabName)
        {
            GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            return prefab == null ? -1 : me.GetInventory().CountItems(prefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_name);
        }

        static Dictionary<string, int> LooseNear(Vector3 at, float radius, HashSet<int> ignore)
        {
            var found = new Dictionary<string, int>();
            foreach (ItemDrop drop in UnityEngine.Object.FindObjectsOfType<ItemDrop>())
            {
                if (drop == null || ignore.Contains(drop.GetInstanceID())) continue;
                if ((drop.transform.position - at).magnitude > radius) continue;
                string name = Utils.GetPrefabName(drop.gameObject);
                found[name] = (found.TryGetValue(name, out int n) ? n : 0) + drop.m_itemData.m_stack;
            }
            return found;
        }

        IEnumerator PhaseC()
        {
            Player me = Player.m_localPlayer;
            var entry = Configuration.keeperStoneCost;
            string original = entry.Value;
            GameObject prefab = ZNetScene.instance.GetPrefab(KeeperStone.PrefabName);
            Piece pp = prefab != null ? prefab.GetComponent<Piece>() : null;
            if (pp == null) { Result("FAIL", "C scene", $"{KeeperStone.PrefabName} not found"); yield break; }

            bool autoPickup = Player.m_enableAutoPickup;
            GameObject stone = null;
            var spawned = new List<GameObject>();
            try
            {
                Check(original == ShippedCost, "C0 the run starts on the shipped default setting", $"KeeperStoneCost = '{original}' (want '{ShippedCost}')");
                Check(CostOf(pp) == ShippedCost, "C1 the hammer's Keeper Stone charges the default, all of it returned", $"{CostOf(pp)} (want {ShippedCost})");

                Vector3 fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();
                Vector3 at = OnGround(me.transform.position + fwd * 6f);
                stone = UnityEngine.Object.Instantiate(prefab, at, Quaternion.LookRotation(-fwd));
                Piece sp = stone.GetComponent<Piece>();
                sp.m_creator = me.GetPlayerID();      // a player's stone: a piece nobody placed gives back a third
                yield return Sec(1.5f);
                Check(CostOf(sp) == ShippedCost, "C1b a stone that is placed charges the same", CostOf(sp));

                entry.Value = "Wood:3, Stone:2";
                yield return null;
                Check(CostOf(pp) == "Wood:3,Stone:2" && CostOf(sp) == "Wood:3,Stone:2", "C2 a changed setting reaches the hammer and a standing stone at once",
                    $"hammer {CostOf(pp)}, standing stone {CostOf(sp)} (want Wood:3,Stone:2)");

                // C3: the game's own questions, asked the way the hammer asks them
                bool free = ZoneSystem.instance.GetGlobalKey(pp.FreeBuildKey()) || me.PlacementCostDisabled;
                if (free) Result("SKIP", "C3 the hammer asks for the cost", "this world or player builds for free (no-cost key or cheat)");
                else
                {
                    me.GetInventory().RemoveAll();
                    bool without = me.HaveRequirements(pp, Player.RequirementMode.CanBuild);
                    me.GetInventory().AddItem("Wood", 3, 1, 0, 0L, "", false);
                    me.GetInventory().AddItem("Stone", 1, 1, 0, 0L, "", false);
                    bool oneShort = me.HaveRequirements(pp, Player.RequirementMode.CanBuild);
                    me.GetInventory().AddItem("Stone", 4, 1, 0, 0L, "", false);
                    bool with = me.HaveRequirements(pp, Player.RequirementMode.CanBuild);
                    me.ConsumeResources(pp.m_resources, 0);
                    int wood = Have(me, "Wood"), stoneLeft = Have(me, "Stone");
                    Check(!without && !oneShort && with && wood == 0 && stoneLeft == 3, "C3 the hammer asks for the cost and takes exactly it",
                        $"can build with nothing {without}, one Stone short {oneShort}, with 3 Wood + 5 Stone {with}; left after paying: Wood {wood} (want 0), Stone {stoneLeft} (want 3)");
                    me.GetInventory().RemoveAll();
                }

                // C4: taken down now, the stone gives back the cost that is set NOW (it was "built" at the default)
                Player.m_enableAutoPickup = false;
                var before = new HashSet<int>(UnityEngine.Object.FindObjectsOfType<ItemDrop>().Select(d => d.GetInstanceID()));
                sp.DropResources();
                yield return null;
                Dictionary<string, int> got = LooseNear(at, 8f, before);
                foreach (ItemDrop d in UnityEngine.Object.FindObjectsOfType<ItemDrop>()) if (d != null && !before.Contains(d.GetInstanceID()) && (d.transform.position - at).magnitude <= 8f) spawned.Add(d.gameObject);
                string gotText = got.Count == 0 ? "nothing" : string.Join(", ", got.OrderBy(kv => kv.Key).Select(kv => $"{kv.Value} {kv.Key}"));
                if (ZoneSystem.instance.GetGlobalKey(sp.FreeBuildKey())) Result("SKIP", "C4 a stone taken down gives back the current cost", "this world builds for free, so nothing is given back");
                else if (sp.m_destroyedLootPrefab != null) Result("SKIP", "C4 a stone taken down gives back the current cost", "this piece returns its materials in a crate, which this check does not count");
                else Check(got.Count == 2 && got.TryGetValue("Wood", out int w) && w == 3 && got.TryGetValue("Stone", out int s) && s == 2,
                    "C4 a stone taken down gives back the cost set at that moment", $"{gotText} on the ground (want 2 Stone, 3 Wood)");

                entry.Value = "Nonsense:5, Wood:0, :3, Stone";
                yield return null;
                Check(CostOf(pp) == ShippedCost && CostOf(sp) == ShippedCost, "C5 a setting with nothing usable charges the default, never nothing",
                    $"hammer {CostOf(pp)}, standing stone {CostOf(sp)} (want {ShippedCost})");

                entry.Value = "Wood:1,Wood:5,Stone:5000,Resin:1,Flint:1,Coal:1";
                yield return null;
                Check(CostOf(pp) == "Wood:1,Stone:999,Resin:1,Flint:1", "C6 limits: a repeat is ignored, an amount stops at 999, a fifth item is left out",
                    $"{CostOf(pp)} (want Wood:1,Stone:999,Resin:1,Flint:1)");

                var problems = new List<string>();
                var parsed = KeeperStone.ParseCost(" MushroomYellow : 4 ,, SurtlingCore:2 ", problems);
                Check(parsed.Count == 2 && parsed[0].Key == "MushroomYellow" && parsed[0].Value == 4 && parsed[1].Key == "SurtlingCore" && parsed[1].Value == 2 && problems.Count == 0,
                    "C6b spaces and an empty entry are tolerated", string.Join(",", parsed.Select(p => $"{p.Key}:{p.Value}")) + $"; {problems.Count} problem(s)");

                entry.Value = original;
                yield return null;
                Check(CostOf(pp) == ShippedCost, "C7 the setting put back restores the default cost", CostOf(pp));
            }
            finally
            {
                try { entry.Value = original; } catch { }
                Player.m_enableAutoPickup = autoPickup;
                foreach (GameObject go in spawned) if (go != null && ZNetScene.instance != null) ZNetScene.instance.Destroy(go);
                if (stone != null && ZNetScene.instance != null) ZNetScene.instance.Destroy(stone);
            }
        }
    }
}
