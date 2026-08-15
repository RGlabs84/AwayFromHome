using System;
using System.Collections.Generic;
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

        public static void Set(Vector3 position)
        {
            _position = position;
            _active = true;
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
                Vector2i center = ZoneSystem.GetZone(_position);
                for (int y = center.y - ring; y <= center.y + ring; y++)
                {
                    for (int x = center.x - ring; x <= center.x + ring; x++)
                    {
                        if (ZoneSystem.instance.PokeLocalZone(new Vector2i(x, y))) return;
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
        [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.CreateObjects))]
        [HarmonyPrefix]
        public static void ZNetScene_CreateObjects_Prefix(List<ZDO> currentNearObjects)
        {
            if (!_active) return;
            try
            {
                if (ZDOMan.instance == null || ZoneSystem.instance == null || ZNet.instance == null) return;

                Vector2i anchorZone = ZoneSystem.GetZone(_position);
                Vector2i refZone = ZoneSystem.GetZone(ZNet.instance.GetReferencePosition());
                int overlap = ZoneSystem.instance.m_activeArea + Ring;
                if (Mathf.Abs(anchorZone.x - refZone.x) <= overlap &&
                    Mathf.Abs(anchorZone.y - refZone.y) <= overlap)
                {
                    // Already inside the player's own active area - vanilla is already carrying these
                    // sectors, appending would double-list the same ZDOs.
                    return;
                }

                // Third argument is the DISTANT ring - never 0, or FindSectorObjects' `area+1..area+0`
                // loop never runs and not one distant object is ever requested.
                ZDOMan.instance.FindSectorObjects(anchorZone, Ring, ZoneSystem.instance.m_activeDistantArea, currentNearObjects);
            }
            catch (Exception ex)
            {
                _active = false;
                Plugin.Log.LogError($"AwayFromHome: feeding anchored objects to ZNetScene failed (non-fatal). Reason: {ex}");
            }
        }
    }
}
