using System;
using HarmonyLib;

namespace AwayFromHome
{
    // Wires the keeper to the world's own lifecycle: starts once a world (singleplayer, host, or client
    // session) is actually up, stops the instant it tears down. ZNet.Shutdown is the other end of this -
    // leaving a world has to stop the keeper explicitly, the same idempotent-teardown reasoning as every
    // other anchor consumer in this stable (ZoneAnchor.md, Lifecycle rule 1).
    [HarmonyPatch]
    public static class LifecyclePatch
    {
        [HarmonyPatch(typeof(ZNet), nameof(ZNet.Start))]
        [HarmonyPostfix]
        public static void ZNet_Start_Postfix()
        {
            try
            {
                // Soft-dependency probes go HERE rather than in Plugin.Awake: Chainloader fills
                // PluginInfos one plugin at a time, so during our own Awake anything that sorts after us
                // has not been added yet and probes as absent. By ZNet.Start every plugin is loaded.
                Compat.PetPantryConflict.EnsureProbed();

                // 1.0.17: once more, now that every mod has put its items in ObjectDB - a KeeperStoneCost that names
                // another mod's item may not have resolved when the stone was registered.
                KeeperStone.ApplyCost();

                SectorSubscription.OnZNetStart();
                SiteRegistry.OnZNetStart();
                Commands.OnZNetStart();
                KeeperManager.Start();

                // Only the server holds the whole ZDO table, so only the server can enumerate every
                // standing stone; clients read the snapshot it publishes.
                if (ZNet.instance != null && ZNet.instance.IsServer() && Plugin.Instance != null)
                {
                    Plugin.Instance.StartCoroutine(SiteRegistry.ScanLoop());
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: {nameof(ZNet_Start_Postfix)} failed. Reason: {ex}");
            }
        }

        [HarmonyPatch(typeof(ZNet), "Shutdown")]
        [HarmonyPostfix]
        public static void ZNet_Shutdown_Postfix()
        {
            try
            {
                KeeperManager.Stop();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: {nameof(ZNet_Shutdown_Postfix)} failed (non-fatal). Reason: {ex}");
            }
        }
    }
}
