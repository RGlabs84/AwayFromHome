using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AwayFromHome
{
    // Mechanism 3 of the zone anchor: the server-side half that lets a client of a DEDICATED server reach
    // a site it is not the host of. ZoneAnchor's two hooks alone only work for whoever holds every ZDO
    // already (singleplayer, or the hosting player) - a pure client of a dedicated server is only ever
    // sent the ZDOs around its own reported position, so a distant ranch or smelting yard is simply
    // absent from its local ZDOMan no matter how long it waits. This closes that gap: the client asks the
    // server "send me the sectors around this point for a moment" over a routed RPC, and a postfix on the
    // server's per-peer sync-list builder honours it for as long as the client keeps renewing.
    //
    // Subscriptions are renewal-driven rather than open/close: a client that crashes, disconnects, or
    // simply stops keeping a site alive costs the server nothing within seconds, with no cleanup path to
    // get wrong.
    [HarmonyPatch]
    public static class SectorSubscription
    {
        public const string RpcName = "AwayFromHome_AnchorSectors";

        private const float SubscriptionSeconds = 15f;
        public const float RenewSeconds = 5f;

        private sealed class Sub
        {
            public Vector3 Pos;
            public float Expires;
        }

        private static readonly Dictionary<long, Sub> Subs = new Dictionary<long, Sub>();
        private static readonly List<ZDO> TempSectorZdos = new List<ZDO>();

        public static void OnZNetStart()
        {
            Subs.Clear();
            if (ZRoutedRpc.instance == null) return;
            ZRoutedRpc.instance.Register<Vector3>(RpcName, RPC_AnchorSectors);
        }

        // ---- client side ----

        public static void Renew(Vector3 pos)
        {
            try { ZRoutedRpc.instance?.InvokeRoutedRPC(RpcName, pos); }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: renewing the sector subscription failed (non-fatal). Reason: {ex}");
            }
        }

        // Vector3.zero is the release - a real site position can never be exactly the world origin (open
        // ocean at the map centre).
        public static void Release() => Renew(Vector3.zero);

        // ---- server side ----

        private static void RPC_AnchorSectors(long sender, Vector3 pos)
        {
            try
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer()) return;

                if (pos == Vector3.zero)
                {
                    Subs.Remove(sender);
                    return;
                }

                if (!Configuration.allowRemoteSites.Value) { Subs.Remove(sender); return; }
                if (float.IsNaN(pos.x) || float.IsNaN(pos.y) || float.IsNaN(pos.z) ||
                    float.IsInfinity(pos.x) || float.IsInfinity(pos.y) || float.IsInfinity(pos.z))
                {
                    return;
                }

                Subs[sender] = new Sub { Pos = pos, Expires = Time.realtimeSinceStartup + SubscriptionSeconds };
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: {nameof(RPC_AnchorSectors)} failed (non-fatal). Reason: {ex}");
            }
        }

        [HarmonyPatch(typeof(ZDOMan), "CreateSyncList")]
        [HarmonyPostfix]
        private static void ZDOMan_CreateSyncList_Postfix(ZDOMan __instance, ZDOMan.ZDOPeer peer, List<ZDO> toSync)
        {
            if (Subs.Count == 0) return;
            try
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
                if (!Configuration.allowRemoteSites.Value) { Subs.Clear(); return; }
                if (!Subs.TryGetValue(peer.m_peer.m_uid, out Sub sub)) return;

                if (Time.realtimeSinceStartup > sub.Expires)
                {
                    Subs.Remove(peer.m_peer.m_uid);
                    return;
                }

                Vector2s subZone = ZoneSystem.GetZone(sub.Pos);
                Vector2s peerZone = ZoneSystem.GetZone(peer.m_peer.GetRefPos());
                // The peer's own sync sweep (vanilla CreateSyncList, just run) already covers a site this
                // close to it. ActiveArea is the live near simulation distance (the removed m_activeArea):
                // default 2 on 1.0 and player-raisable, so this back-off grows with the setting.
                int overlap = ZoneCompat.ActiveArea + ZoneAnchor.Ring;
                if (Mathf.Abs(subZone.x - peerZone.x) <= overlap &&
                    Mathf.Abs(subZone.y - peerZone.y) <= overlap)
                {
                    return;
                }

                // A site that has never been visited/generated has no vegetation/location ZDOs at all -
                // ghost-generate it, exactly what the server already does around every connected peer.
                for (int y = subZone.y - ZoneAnchor.Ring; y <= subZone.y + ZoneAnchor.Ring; y++)
                {
                    bool spawnedOne = false;
                    for (int x = subZone.x - ZoneAnchor.Ring; x <= subZone.x + ZoneAnchor.Ring; x++)
                    {
                        Vector2s z = new Vector2s(x, y);
                        if (!ZoneSystem.instance.IsZoneGenerated(z) &&
                            ZoneSystem.instance.SpawnZone(z, ZoneSystem.SpawnMode.Ghost, out _))
                        {
                            spawnedOne = true;
                            break;
                        }
                    }
                    if (spawnedOne) break;
                }

                TempSectorZdos.Clear();
                // Square ring (classic) plus the live far band, the same shape vanilla's own per-peer sweep had pre-1.0.
                ZoneCompat.FindSector(subZone, ZoneAnchor.Ring, ZoneCompat.ActiveDistantArea, TempSectorZdos);
                foreach (ZDO zdo in TempSectorZdos)
                {
                    if (peer.ShouldSend(zdo)) toSync.Add(zdo);
                }
            }
            catch (Exception ex)
            {
                Subs.Clear();
                Plugin.Log.LogError($"AwayFromHome: feeding subscribed sectors into a sync list failed (non-fatal, subscriptions dropped). Reason: {ex}");
            }
        }
    }
}
