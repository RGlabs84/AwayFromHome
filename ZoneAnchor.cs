using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AwayFromHome
{
    // Mechanisms 1-2 of the zone anchor (see libs-Tools/IMPLEMENTATIONS/ZoneAnchor.md): keeps a patch of
    // world loaded and its objects instantiated with no player standing in it. No camera, no horizon rig,
    // no presence spoofing - Away From Home never renders the site and deliberately never makes it look
    // "inhabited" to SpawnSystem, so wild creatures do not start spawning next to a peaceful ranch.
    //
    // Only one site is ever anchored at a time - the keeper rotates through its list rather than holding
    // several at once, so this is a single static position/flag pair, not a collection.
    [HarmonyPatch]
    public static class ZoneAnchor
    {
        public static int Ring => Configuration.ring.Value;

        private static bool _active;
        private static Vector3 _position;

        public static bool IsActive => _active;
        public static Vector3 Position => _position;

        // False, and nothing anchored, when the other mod's keeper already holds overlapping ground:
        // the caller skips this round. See THE SEAL below.
        public static bool Set(Vector3 position)
        {
            if (HeldByOtherMod(position, Ring, out string holder))
            {
                Plugin.Log.LogInfo($"AwayFromHome: {holder} is already there - skipping this site visit at {position} this round.");
                return false;
            }
            _position = position;
            _active = true;
            return true;
        }

        // ---------------------------------------------------------------- THE SEAL
        // Two keepers never hold the same ground. AwayFromHome and LetItGrow each anchor one site at a
        // time; if the other mod's anchor is active on a ring that overlaps the one we are about to
        // hold, this visit is skipped ("already there? skipping this round") and the rotation moves
        // on. Everything downstream (the de-duplicated CreateObjects feed, unowned compilers, the
        // Awake guard) is defence in depth behind this: with the seal, the two anchors are never even
        // in the same zone, so there is nothing for the rest to catch.
        //
        // Reflection, not a reference: neither mod depends on the other, either can be absent. The
        // other anchor's public statics (IsActive, Position, Ring) are the contract; if they cannot
        // be found the seal logs once and stands down - the four guards behind it still hold.
        private const string OtherAnchorType = "LetItGrow.Farming.ZoneAnchor";
        private const string OtherModName = "LetItGrow";
        private static bool _otherLookedUp;
        private static PropertyInfo _otherIsActive;
        private static PropertyInfo _otherPosition;
        private static PropertyInfo _otherRing;

        public static bool HeldByOtherMod(Vector3 pos, int ring, out string holder)
        {
            holder = null;
            try
            {
                if (!_otherLookedUp)
                {
                    _otherLookedUp = true;
                    Type other = AccessTools.TypeByName(OtherAnchorType);
                    if (other != null)
                    {
                        const BindingFlags Flags = BindingFlags.Public | BindingFlags.Static;
                        _otherIsActive = other.GetProperty("IsActive", Flags);
                        _otherPosition = other.GetProperty("Position", Flags);
                        _otherRing = other.GetProperty("Ring", Flags);
                        if (_otherIsActive == null || _otherPosition == null)
                        {
                            Plugin.Log.LogWarning($"AwayFromHome: {OtherModName} is installed but its zone anchor no longer exposes IsActive/Position - the two keepers cannot see each other's ground. The other guards still hold; update both mods together.");
                        }
                        else
                        {
                            Plugin.Log.LogInfo($"AwayFromHome: {OtherModName} is installed - the two keepers will never hold overlapping ground at the same time.");
                        }
                    }
                }
                if (_otherIsActive == null || _otherPosition == null) return false;
                if (!(bool)_otherIsActive.GetValue(null)) return false;

                Vector3 otherPos = (Vector3)_otherPosition.GetValue(null);
                int otherRing = _otherRing != null ? (int)_otherRing.GetValue(null) : 2;
                Vector2s mine = ZoneSystem.GetZone(pos);
                Vector2s theirs = ZoneSystem.GetZone(otherPos);
                int reach = ring + otherRing;
                if (Mathf.Abs(mine.x - theirs.x) <= reach && Mathf.Abs(mine.y - theirs.y) <= reach)
                {
                    holder = $"{OtherModName} (its site at {otherPos}, ring {otherRing})";
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: checking whether {OtherModName} holds this ground failed (non-fatal, treated as free). {ex}");
                return false;
            }
        }

        // Cleanup is free: dropping the flag means the very next ZNetScene tick stops appending these
        // sectors, RemoveObjects sweeps the instances through the ordinary vanilla path, and the zones
        // TTL out ~4s later through ZoneSystem.UpdateTTL. Nothing to undo.
        public static void Clear()
        {
            _active = false;
        }

        // Called every ~0.25s while a site is loading/held. At most one NEW zone is built per call -
        // SpawnZone is synchronous and a fresh zone can cost tens of ms, so the ring is spread across
        // ticks. Pokes to zones that already exist are a dictionary lookup and a TTL reset.
        public static void PokeZones()
        {
            if (!_active || ZoneSystem.instance == null) return;
            try
            {
                int ring = Ring;
                Vector2s center = ZoneSystem.GetZone(_position);
                for (int y = center.y - ring; y <= center.y + ring; y++)
                {
                    for (int x = center.x - ring; x <= center.x + ring; x++)
                    {
                        Vector2s candidate = new Vector2s(x, y);

                        // 1.0.15, ported from LetItGrow's copy of this file: never force first-time
                        // generation of a zone nobody has ever visited. PokeLocalZone takes the
                        // terrain-generating path (SpawnMode.Full) only for a zone that was NEVER
                        // generated; that path places Locations, and Location.SpawnLocation drains the
                        // GLOBAL SnapToGround.m_allSnappers list at the end - which can mis-snap an
                        // unrelated trader (Haldor/Hildir/Bog Witch) anywhere in the loaded world if it
                        // is mid-instantiation at that moment (tortalportal-30, 2026-08-26). A generated
                        // zone takes SpawnMode.Client, which never reaches PlaceLocations. A stone's
                        // ring is ground a player has stood on, so skipping costs this anchor nothing;
                        // TraderRepair stays as the safety net for the other causes.
                        if (!ZoneSystem.instance.IsZoneGenerated(candidate)) continue;

                        if (ZoneSystem.instance.PokeLocalZone(candidate)) return;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: poking zones for the active site failed (non-fatal). Reason: {ex}");
                _active = false;
            }
        }

        // Appends the anchored sectors' ZDOs into the SAME list ZNetScene is about to both instantiate
        // from and sweep everything-not-in-it away with - one append does both jobs.
        //
        // ONLY FROM ZONES THAT ARE ACTUALLY LOADED, AND THIS IS WHAT WAS CAUSING THE TERRAIN STORM.
        //
        // This used to hand over `FindSectorObjects(anchorZone, Ring, m_activeDistantArea, ...)` (the pre-1.0
        // ZoneSystem field - on Valheim 1.0 it is ZoneCompat.ActiveDistantArea, the far simulation distance), which is
        // wrong here in two compounding ways, and `TerrainCompGuard` has been suppressing the consequences
        // ever since - 3,795 null-dereferences in one run on this rig, past 10,000 in another. The guard
        // was treating the symptom of a wound this method was inflicting.
        //
        //   1. It collected ZDOs from every zone in the ring whether that zone had been BUILT yet or not.
        //      PokeZones deliberately builds at most one new zone per 0.25s tick, so for the first several
        //      seconds of every single site visit most of the ring does not exist - and handing ZNetScene
        //      objects belonging to a zone with no heightmap is precisely the ordering that loses vanilla's
        //      race: TerrainComp.Awake finds no hmap, returns early leaving its arrays null, and
        //      Update -> CheckLoad -> Load then dereferences them every frame forever.
        //   2. `m_activeDistantArea` (1 then; 2 on 1.0) added a band at ring+1 that PokeZones NEVER pokes, so those zones
        //      are not merely late, they are never going to be loaded at all. Every lap re-fed objects
        //      from permanently unbuilt zones. The old comment here warned that a 0 would mean "not one
        //      distant object is ever requested" - true, and it turns out requesting them was the harm.
        //      Note every other FindSectorObjects call in this mod (census, ownership, livestock, supply,
        //      telemetry, catch-up) already passes 0; this was the lone exception.
        //
        // So: walk the ring zone by zone, skip any whose terrain is not built (HasTerrain - NOT
        // IsZoneLoaded, see that method), and take only that zone's
        // own objects. Nothing is lost by waiting - an object in an unbuilt zone was never instantiated,
        // so gating cannot sweep away anything that exists; it only defers instantiation until there is
        // ground to stand on. SiteCensus already gates the same way, and requires every ring zone loaded
        // before a site counts as settled, so the settle path is unaffected.
        //
        // Credit where due: root-caused by the LetItGrow session (its 0.1.2 made the same change to its
        // own anchor and watched the storm go to ~zero), and confirmed against this mod's own anchor here.
        [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.CreateObjects))]
        [HarmonyPrefix]
        public static void ZNetScene_CreateObjects_Prefix(List<ZDO> currentNearObjects)
        {
            if (!_active) return;
            try
            {
                if (ZDOMan.instance == null || ZoneSystem.instance == null || ZNet.instance == null) return;

                Vector2s anchorZone = ZoneSystem.GetZone(_position);
                Vector2s refZone = ZoneSystem.GetZone(ZNet.instance.GetReferencePosition());
                // ActiveArea is the live near simulation distance (the removed m_activeArea): default 2 on
                // 1.0 and player-raisable, so this back-off grows with the setting. A square bound on
                // purpose - vanilla's own sweep may be a disc inside it, and backing off early only
                // means the dedupe below has nothing to do.
                int overlap = ZoneCompat.ActiveArea + Ring;
                if (Mathf.Abs(anchorZone.x - refZone.x) <= overlap &&
                    Mathf.Abs(anchorZone.y - refZone.y) <= overlap)
                {
                    // Already inside the reference position's own simulated area - vanilla is already
                    // carrying these sectors, appending would double-list the same ZDOs.
                    return;
                }

                // NEVER LIST A ZDO THAT IS ALREADY IN THE LIST. ZNetScene.CreateObjectsSorted copies
                // every not-yet-Created ZDO out of this list and instantiates each entry without
                // re-checking Created in between, so a ZDO listed twice becomes two GameObjects
                // around one ZDO. For the zone's TerrainComp that is fatal: duplicates sharing one
                // ZDO tie on operation count, and vanilla's tie-break keeps the later arrival, so
                // the first-registered copy is the one destroyed (at the second copy's Start, see
                // TerrainCompGuard) - and because OwnershipClaim made this server the owner, that
                // DESTROYS THE ZDO, the zone's only terrain record. On the Wonderland server on 04
                // Sep a Keeper Stone and a LetItGrow Scarecrow farm shared a zone; both mods appended
                // it from their own prefix on this method, and three zones of that base lost every
                // terrain edit in one tick. Append only what is not already present (whoever put it
                // there), and sweep once more at Priority.Last.
                Seen.Clear();
                for (int i = 0; i < currentNearObjects.Count; i++)
                {
                    if (currentNearObjects[i] != null) Seen.Add(currentNearObjects[i]);
                }
                int ring = Ring;
                for (int y = anchorZone.y - ring; y <= anchorZone.y + ring; y++)
                {
                    for (int x = anchorZone.x - ring; x <= anchorZone.x + ring; x++)
                    {
                        var zone = new Vector2s(x, y);
                        if (!HasTerrain(zone)) continue;
                        Scratch.Clear();
                        // Ring 0, distant 0: exactly this one sector's objects (the 2-arg FindObjects is gone on 1.0).
                        ZoneCompat.FindSector(zone, 0, 0, Scratch);
                        for (int i = 0; i < Scratch.Count; i++)
                        {
                            ZDO zdo = Scratch[i];
                            if (zdo != null && Seen.Add(zdo)) currentNearObjects.Add(zdo);
                        }
                    }
                }
                Scratch.Clear();
                Seen.Clear();
            }
            catch (Exception ex)
            {
                _active = false;
                Plugin.Log.LogError($"AwayFromHome: feeding anchored objects to ZNetScene failed (non-fatal). Reason: {ex}");
            }
        }

        // TERRAIN EXISTS - deliberately NOT ZoneSystem.IsZoneLoaded, and the difference took the
        // Wonderland server down three times (OOM-killed 31 Aug, 1 Sep, 5 Sep 2026).
        //
        // IsZoneLoaded(zone) is `m_zones.ContainsKey(zone) && !m_loadingObjectsInZones.ContainsKey(zone)`.
        // The second clause is vanilla's "something in this zone is still streaming its assets in":
        // DungeonGenerator.LoadRoomPrefabsAsync and LocationProxy.SpawnLocation both call
        // ZoneSystem.SetLoadingInZone(zdo) the moment they are instantiated, and clear it only when
        // their rooms/location prefab have finished loading - or in OnDestroy. Around a player this
        // is harmless: vanilla keeps listing the zone's ZDOs and merely defers the lower-priority
        // ones through IsZoneReadyForType until the dungeon is up. Gating OUR feed on it was fatal:
        //
        //   tick N   : zone has terrain, IsZoneLoaded true  -> we list its ZDOs -> CreateObjectsSorted
        //              instantiates the crypt's DungeonGenerator -> Awake -> SetLoadingInZone
        //   tick N+1 : IsZoneLoaded false                    -> we skip the zone -> RemoveObjects
        //              destroys EVERY instance in it, the generator included -> OnDestroy ->
        //              UnsetLoadingInZone
        //   tick N+2 : IsZoneLoaded true again               -> back to tick N
        //
        // So any ring containing a dungeon or a delayed-spawn location re-instantiated and re-destroyed
        // the whole zone every other tick for the entire visit. The live server logged 19,682
        // "Loading dungeon" against 315 "Spawning dungeon" in one 24-hour session (12,000-17,500 a day
        // from 2 Sep, ~600 a day before this gate existed), and its memory climbed ~1 GB/hour from
        // boot to the 30 GB OOM kill with zero players online. Full write-up:
        // libs-Tools/IMPLEMENTATIONS/ZoneAnchor.md, addendum 2026-09-05.
        //
        // What the gate was FOR still holds: it exists so no object is instantiated over ground that
        // does not exist yet (the TerrainComp-with-no-heightmap race). "The zone's root has been
        // spawned" is exactly that condition and nothing more - m_zones gains the key only after
        // SpawnZone succeeded, which requires HeightmapBuilder.IsTerrainReady. Objects whose zone is
        // mid-stream stay listed, exactly as they do around a player, and vanilla's own
        // IsZoneReadyForType ordering takes it from there.
        public static bool HasTerrain(Vector2s zone)
        {
            return ZoneSystem.instance.m_zones.ContainsKey(zone);
        }

        private static readonly List<ZDO> Scratch = new List<ZDO>();
        private static readonly HashSet<ZDO> Seen = new HashSet<ZDO>();
        private static int _dedupedTotal;
        private static float _lastDedupeReportAt = float.NegativeInfinity;

        // The last prefix to run on CreateObjects, after ours and after any other mod's: if anything
        // listed a ZDO twice, collapse it to once before vanilla instantiates. Only while a site is
        // anchored - nothing else is in the situation this guards against, and a client never is.
        [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.CreateObjects))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        public static void ZNetScene_CreateObjects_DedupePrefix(List<ZDO> currentNearObjects)
        {
            if (!_active || currentNearObjects == null) return;
            try
            {
                Seen.Clear();
                int write = 0;
                for (int read = 0; read < currentNearObjects.Count; read++)
                {
                    ZDO zdo = currentNearObjects[read];
                    if (zdo == null || !Seen.Add(zdo)) continue;
                    currentNearObjects[write++] = zdo;
                }
                int removed = currentNearObjects.Count - write;
                if (removed > 0)
                {
                    currentNearObjects.RemoveRange(write, removed);
                    _dedupedTotal += removed;
                    if (Time.realtimeSinceStartup - _lastDedupeReportAt > 300f)
                    {
                        _lastDedupeReportAt = Time.realtimeSinceStartup;
                        Plugin.Log.LogWarning(
                            $"AwayFromHome: {_dedupedTotal} duplicate ZDO listing(s) removed before ZNetScene could instantiate them twice (another mod is anchoring the same zone as this site - harmless now, would have wiped terrain before 1.0.7). Reported at most every 5 minutes.");
                    }
                }
                Seen.Clear();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: de-duplicating ZNetScene's object list failed (non-fatal). Reason: {ex}");
            }
        }
    }
}
