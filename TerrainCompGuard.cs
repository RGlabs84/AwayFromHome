using System;
using HarmonyLib;
using UnityEngine;

namespace AwayFromHome
{
    // A guard over a VANILLA bug that this mod is unusually good at provoking.
    //
    // TerrainComp is the component holding a zone's terrain edits (levelled ground, raised paths, paint).
    // Its Awake does:
    //
    //     m_hmap = Heightmap.FindHeightmap(pos);
    //     if (m_hmap == null) { ZLog.LogWarning("Terrain compiler could not find hmap"); return; }
    //     ... allocate m_modifiedHeight / m_levelDelta / m_smoothDelta / m_modifiedPaint / m_paintMask
    //
    // - it returns EARLY, leaving every one of those arrays null. Nothing ever re-runs Awake, but Update
    // keeps calling CheckLoad -> Load every frame, and Load dereferences m_modifiedHeight.Length. So one
    // TerrainComp that woke up a frame ahead of its Heightmap throws a NullReferenceException on EVERY
    // FRAME, for the rest of the session. That is the "sea of red" behind
    //     NullReferenceException at TerrainComp.Load / CheckLoad / Update
    // always preceded by "Terrain compiler could not find hmap" - 92 of them on the server and 30 on the
    // client in a single 20-minute v1.0.0 session.
    //
    // WHY US. Ordinarily zones load around a player, heightmap first, and the race is rare. The keeper
    // forces distant zones into existence with nobody standing there (ZoneAnchor), which is exactly the
    // ordering that loses this race - and it does it on a schedule, at three sites, forever. Note it
    // happens on the SERVER as well as the client, so it is not a client-only artefact of sector
    // subscription: it is the zone-forcing itself, wherever that runs.
    //
    // WHAT THIS DOES, AND WHAT IT DOES NOT. The prefix runs vanilla untouched whenever the component is
    // healthy. When the arrays are null it returns false - the same value Load itself returns when it has
    // no data to read - and skips the body. It does not repair the component: a TerrainComp that lost the
    // race is already inert in vanilla, unable to apply its edits either way. The only thing that changes
    // is that it stops throwing every frame. Trading a permanent exception storm for the same outcome,
    // silently, is the whole of it.
    //
    // Deliberately NOT patching Awake to find the heightmap harder. That would change when terrain edits
    // apply on every zone in the game, for every player, to fix log noise - far more blast radius than
    // this earns.
    [HarmonyPatch]
    public static class TerrainCompGuard
    {
        // Both private in assembly_valheim, hence the ref-accessors rather than plain field reads. Built
        // once, statically: FieldRefAccess does reflection work that has no business running per frame on
        // a component whose whole problem is that it ticks constantly.
        private static readonly AccessTools.FieldRef<TerrainComp, Heightmap> HmapRef =
            AccessTools.FieldRefAccess<TerrainComp, Heightmap>("m_hmap");
        private static readonly AccessTools.FieldRef<TerrainComp, bool[]> ModifiedHeightRef =
            AccessTools.FieldRefAccess<TerrainComp, bool[]>("m_modifiedHeight");

        private static readonly AccessTools.FieldRef<TerrainComp, ZNetView> NviewRef =
            AccessTools.FieldRefAccess<TerrainComp, ZNetView>("m_nview");
        private static readonly AccessTools.FieldRef<ZNetView, ZDO> ZdoRef =
            AccessTools.FieldRefAccess<ZNetView, ZDO>("m_zdo");

        private static int _suppressed;
        private static float _lastReportAt = float.NegativeInfinity;

        // How many terrain operations a compiler ZDO holds - the header TerrainComp.Load reads into m_operations.
        private static int TerrainOps(ZDO zdo)
        {
            byte[] data = zdo != null ? zdo.GetByteArray(ZDOVars.s_TCData) : null;
            if (data == null) return 0;
            ZPackage pkg = new ZPackage(Utils.Decompress(data));
            pkg.ReadInt();          // format version
            return pkg.ReadInt();   // operations
        }

        // Under vanilla's duplicate reconciliation. Awake no longer destroys the compiler already
        // registered in the zone; since Valheim 1.0 it only adds both to a pending-duplicates
        // set there. The actual clean-up happens a frame later, in the ARRIVING compiler's own
        // Start, which sorts every pending duplicate (globally, not just this zone) by its
        // operation count and destroys all but the one with the most - a tie goes to the later
        // arrival. That destroy still goes through ZNetScene.Destroy(), which also destroys the
        // loser's ZDO when this machine owns it (claiming it first if nobody does) - correct for
        // the case vanilla wrote it for (a client's placeholder superseded by the real one from the
        // server); catastrophic when ZNetScene has instantiated ONE ZDO TWICE, because the "other"
        // compiler is then a second GameObject around the SAME ZDO and losing that tie destroys the
        // zone's only terrain data. ZoneAnchor now prevents the double listing that caused that on
        // 04 Sep; this makes a double instantiation from any source cost one stray GameObject
        // instead.
        //
        // Same-ZDO case: detach the stale first instance immediately, in Awake (write m_zdo
        // directly - ResetZDO() would also flip zdo.Created to false and ZNetScene would
        // instantiate it a third time next frame), rather than waiting for vanilla's own Start-time
        // clean-up. The detached instance is inert for the frame it spends waiting for that
        // clean-up to run: Update only calls CheckLoad while m_nview.IsValid(), which is false once
        // m_zdo is null. Both instances read the same ZDO, so their operation counts tie and
        // vanilla's sort keeps the later arrival - the one this guard did NOT detach - so the
        // outcome is unchanged: vanilla's Destroy sees no ZDO on the loser and only removes a
        // GameObject.
        // Different-ZDO case: vanilla's choice stands, but which of the two it keeps now depends on
        // their operation counts, not simply which was registered first - so the warning reads both
        // ZDOs' operation counts and reports which one is about to lose and whether that loser's
        // ZDO goes with it.
        [HarmonyPatch(typeof(TerrainComp), "Awake")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        public static void TerrainComp_Awake_Prefix(TerrainComp __instance)
        {
            try
            {
                if (__instance == null) return;
                ZNetView view = __instance.GetComponent<ZNetView>();
                ZDO zdo = view != null ? view.GetZDO() : null;
                if (zdo == null) return;

                TerrainComp existing = TerrainComp.FindTerrainCompiler(__instance.transform.position);
                if (existing == null || existing == __instance) return;

                ZNetView existingView = NviewRef(existing) ?? existing.GetComponent<ZNetView>();
                ZDO existingZdo = existingView != null ? existingView.GetZDO() : null;

                if (existingZdo == zdo)
                {
                    ZdoRef(existingView) = null;
                    Plugin.Log.LogWarning(
                        $"AwayFromHome: terrain compiler ZDO {zdo.m_uid} at {__instance.transform.position} was instantiated twice; detached the stale first instance so vanilla's clean-up destroys only a GameObject, not the zone's terrain data.");
                    return;
                }

                bool existingHasData = existingZdo != null && existingZdo.GetByteArray(ZDOVars.s_TCData) != null;
                bool incomingHasData = zdo.GetByteArray(ZDOVars.s_TCData) != null;
                int existingOps = TerrainOps(existingZdo);
                int incomingOps = TerrainOps(zdo);
                bool existingLoses = existingOps <= incomingOps;
                ZDO loserZdo = existingLoses ? existingZdo : zdo;
                bool loserHasOwner = loserZdo != null && loserZdo.HasOwner();
                bool loserOwnedHere = loserZdo != null && loserZdo.IsOwner();
                bool loserZdoDies = !loserHasOwner || loserOwnedHere;
                Plugin.Log.LogWarning(
                    $"AwayFromHome: two different terrain compiler ZDOs in the zone at {__instance.transform.position}. " +
                    $"Registered: {(existingZdo != null ? existingZdo.m_uid.ToString() : "?")} (has terrain data: {existingHasData}, {existingOps} operations). " +
                    $"Arriving: {zdo.m_uid} (has terrain data: {incomingHasData}, {incomingOps} operations). " +
                    $"Valheim 1.0 keeps whichever holds more operations (a tie favours the arriving one), so vanilla will destroy {(existingLoses ? "the registered one" : "the arriving one")}" +
                    $"{(loserZdoDies ? " - ITS ZDO WILL BE DESTROYED" : " - ZDO survives (owned by another peer; only this machine's GameObject is removed)")}.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: the terrain compiler double-instantiation guard failed, letting vanilla run. Reason: {ex}");
            }
        }

        [HarmonyPatch(typeof(TerrainComp), "Load")]
        [HarmonyPrefix]
        public static bool TerrainComp_Load_Prefix(TerrainComp __instance, ref bool __result)
        {
            try
            {
                if (__instance == null) return true;
                if (HmapRef(__instance) != null && ModifiedHeightRef(__instance) != null) return true;

                // Same "nothing to load" answer vanilla gives when the ZDO carries no terrain data.
                __result = false;

                // Counted and reported at most once every 5 minutes. Silence would hide a real regression
                // (a keeper anchoring somewhere it never finishes loading); a line per occurrence would
                // just be the same flood at Info level.
                _suppressed++;
                if (Time.realtimeSinceStartup - _lastReportAt > 300f)
                {
                    _lastReportAt = Time.realtimeSinceStartup;
                    Plugin.Log.LogInfo($"AwayFromHome: suppressed {_suppressed} vanilla TerrainComp.Load null-dereference(s) so far (zones whose heightmap had not arrived when they woke). Harmless - the terrain edits were already unreachable; this only stops the exception spam.");
                }
                return false;
            }
            catch (Exception ex)
            {
                // A guard that throws would be strictly worse than the bug it guards. Fall through.
                Plugin.Log.LogError($"AwayFromHome: the TerrainComp guard failed, letting vanilla run. Reason: {ex}");
                return true;
            }
        }
    }
}
