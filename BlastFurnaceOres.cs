using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // THE BLAST FURNACE ACCEPTS EVERY ORE THE SMELTER DOES.
    //
    // Vanilla splits ore processing across two pieces for progression reasons: `smelter` takes copper, tin,
    // iron and silver, `blastfurnace` takes only black metal scrap and flametal. By the time a player has
    // built a blast furnace they are still obliged to keep a smelter standing beside it for the early ores,
    // which for this mod is a specific annoyance rather than a general one - a Keeper Stone site tends a
    // fixed ring, and every extra piece inside it is more to load, claim and settle for no gain.
    //
    // NO HARMONY PATCH. The whole change is one list on one prefab. Smelter reads m_conversion from four
    // places - IsItemAllowed (the switch and the RPC), FindCookableItem (the empty-handed use), Spawn (what
    // comes out) and DropAllItems (what falls out when it is destroyed) - and adding to the list makes all
    // four agree by construction. Patching IsItemAllowed alone would have let ore IN and produced nothing,
    // because Spawn needs the conversion's m_to to know what to make.
    //
    // COPIED FROM THE LIVE `smelter` PREFAB, never from a hard-coded ore list. Two reasons, and the second
    // is the one that matters: a game update that adds an ore is picked up for free, and any OTHER mod that
    // adds its own ore to the smelter is picked up too, so this stays "every ore" rather than "the four
    // ores that existed when this was written".
    //
    // WHAT THIS DELIBERATELY DOES NOT DO: touch m_secPerProduct, m_fuelPerProduct or m_maxOre. The blast
    // furnace is already faster than the smelter and that is its own vanilla balance; copying the ores
    // across is the requested change, and quietly re-tuning throughput on top of it is not.
    internal static class BlastFurnaceOres
    {
        private const string BlastFurnacePrefab = "blastfurnace";
        private const string SmelterPrefab = "smelter";

        // Guards against the repeat calls TryRegister makes by design (ObjectDB.Awake, CopyOtherDB and
        // ZNetScene.Awake all route here). Without it every world load would re-append the same
        // conversions to a prefab that survives the scene change, and IsItemAllowed would walk a list
        // that grows without bound.
        private static bool _applied;

        public static void Apply()
        {
            if (_applied) return;
            if (!Configuration.blastFurnaceAcceptsAllOres.Value) return;

            try
            {
                if (ZNetScene.instance == null) return;

                GameObject furnaceGo = ZNetScene.instance.GetPrefab(BlastFurnacePrefab);
                GameObject smelterGo = ZNetScene.instance.GetPrefab(SmelterPrefab);
                if (furnaceGo == null || smelterGo == null) return;

                Smelter furnace = furnaceGo.GetComponent<Smelter>();
                Smelter smelter = smelterGo.GetComponent<Smelter>();
                if (furnace == null || smelter == null || furnace.m_conversion == null || smelter.m_conversion == null) return;

                // Keyed on the FROM prefab's GameObject name because that is the exact string
                // Smelter.IsItemAllowed compares against - matching on the display name instead would
                // let two conversions for the same prefab both land, and the second would be dead code.
                var accepted = new HashSet<string>(StringComparer.Ordinal);
                foreach (Smelter.ItemConversion existing in furnace.m_conversion)
                    if (existing != null && existing.m_from != null) accepted.Add(existing.m_from.gameObject.name);

                var added = new List<string>();
                foreach (Smelter.ItemConversion conversion in smelter.m_conversion)
                {
                    if (conversion == null || conversion.m_from == null || conversion.m_to == null) continue;
                    if (!accepted.Add(conversion.m_from.gameObject.name)) continue;

                    // A fresh ItemConversion rather than the smelter's own object. The two prefabs would
                    // otherwise share one instance, so anything that later edited the blast furnace's
                    // entry would silently edit the smelter's as well.
                    furnace.m_conversion.Add(new Smelter.ItemConversion { m_from = conversion.m_from, m_to = conversion.m_to });
                    added.Add($"{conversion.m_from.gameObject.name}->{conversion.m_to.gameObject.name}");
                }

                _applied = true;
                Plugin.Log.LogInfo(added.Count == 0
                    ? "AwayFromHome: the blast furnace already accepted every ore the smelter does - nothing to add."
                    : $"AwayFromHome: the blast furnace now also accepts {added.Count} smelter ore(s): {string.Join(", ", added.ToArray())}.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: could not teach the blast furnace the smelter's ores (the mod keeps working, the furnace stays vanilla). Reason: {ex}");
            }
        }
    }
}
