// AwayFromHome 1.0.19: a forged routed-RPC sender, on a real connection object, run on the dedicated server (2026-12-13).
//
// The server's routed-RPC handlers used to trust the sender id written INSIDE the packet (libs-Tools
// ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md section 1); since bdbf5c4 AwayFromHome takes it from the connection the packet
// arrived on (SiteRegistry.RoutedRpcArrival, ForgedSender). One test client cannot forge against another connected player
// (run-mp has one client at a time), so this driver stands in two player connections: two ZNetPeers on in-memory sockets in
// ZNet's own peer list, each with a character ZDO, and hands vanilla's patched ZRoutedRpc.RPC_RoutedRPC(ZRpc, ZPackage)
// (decompile ZRoutedRpc.cs:175) a packet as if it arrived on one peer's ZRpc. Peer A's host is on the admin list and A owns a
// stone; peer B is a plain player.
//   X1  B claims the SERVER's own id (IsAuthorizedAdmin's IsSelf: admin on the old code) to remove an empty stone: dropped,
//       the stone stays, the ForgedSender warning is logged          (on 1.0.18's code the stone was removed: this can fail)
//   X2  control: A, a real admin on its own connection, removes an empty stone: removed
//   X3  B claims owner A's id to change A's leash: dropped, the leash unchanged, the warning logged   (can fail the same way)
//   X4  control: A, the owner on its own connection, changes the leash: changed
//   X5  the noted connection is cleared after every packet (null each time), so no later packet is judged against it
// Mode joint1 (Wonderland loaded) adds JP: the patches on ZRoutedRpc.RPC_RoutedRPC with owner and priority (Harmony's own
// patch info), a forged and an honest rescan request through both mods' prefixes, and X5 again.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AwayFromHome;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace AFHStoreTest
{
    public partial class StoreTest
    {
        sealed class StandInSocket : ISocket
        {
            readonly string host;
            public StandInSocket(string host) { this.host = host; }
            public bool IsConnected() => true;
            public void Send(ZPackage pkg) { }
            public ZPackage Recv() => null;
            public int GetSendQueueSize() => 0;
            public int GetCurrentSendRate() => 0;
            public bool IsHost() => false;
            public void Dispose() { }
            public bool GotNewData() => false;
            public void Close() { }
            public string GetEndPointString() => host;
            public void GetAndResetStats(out int totalSent, out int totalRecv) { totalSent = 0; totalRecv = 0; }
            public void GetConnectionQuality(out float localQuality, out float remoteQuality, out int ping, out float outByteSec, out float inByteSec)
            { localQuality = 1f; remoteQuality = 1f; ping = 0; outByteSec = 0f; inByteSec = 0f; }
            public ISocket Accept() => null;
            public int GetHostPort() => 0;
            public bool Flush() => true;
            public string GetHostName() => host;
            public void VersionMatch() { }
        }

        sealed class WarnCatcher : ILogListener
        {
            public int Forged;
            public void LogEvent(object sender, LogEventArgs e)
            {
                if (e?.Data != null && e.Data.ToString().Contains("dropped a request that claimed sender")) Forged++;
            }
            public void Dispose() { }
        }

        static long _msgSeq = 9000;
        static ZNetPeer StandInPeer(long uid, string host, long playerId)
        {
            var peer = new ZNetPeer(new StandInSocket(host), false) { m_uid = uid };
            // The character ZDO the owner check reads (s_playerID), far from anything loaded so nothing instantiates it.
            ZDO ch = ZDOMan.instance.CreateNewZDO(new Vector3(9000f + uid % 97, 0f, 9000f), "AFHST_character".GetStableHashCode());
            ch.Set(ZDOVars.s_playerID, playerId);
            peer.m_characterID = ch.m_uid;
            ZNet.instance.m_peers.Add(peer);
            return peer;
        }
        static void DropStandIn(ZNetPeer p)
        {
            if (p == null) return;
            ZNet.instance.m_peers.Remove(p);
            ZDO ch = ZDOMan.instance.GetZDO(p.m_characterID);
            if (ch != null) ZDOMan.instance.DestroyZDO(ch);
        }

        // A routed packet as the wire carries it (RoutedRPCData, ZRoutedRpc.cs), handed to vanilla's patched handler as if it
        // came in on `via`'s connection. Returns whether the noted connection was clear again afterwards.
        static bool Deliver(ZNetPeer via, long claimedSender, string method, params object[] args)
        {
            var d = new ZRoutedRpc.RoutedRPCData
            {
                m_msgID = claimedSender + (++_msgSeq), m_senderPeerID = claimedSender, m_targetPeerID = ZRoutedRpc.instance.m_id,
                m_targetZDO = ZDOID.None, m_methodHash = method.GetStableHashCode()
            };
            ZRpc.Serialize(args, ref d.m_parameters);
            var wire = new ZPackage();
            d.Serialize(wire);
            try { ZRoutedRpc.instance.RPC_RoutedRPC(via.m_rpc, new ZPackage(wire.GetArray())); }
            catch (Exception ex) { Log($"delivering {method} threw: {ex.Message}"); }
            return SiteRegistry._arrivedOn == null;
        }

        const string AdminRemoveRpc = "AwayFromHome_AdminRemoveSite", SetLeashRpc = "AwayFromHome_SetLeash", RescanRpc = "AwayFromHome_RequestRescan";
        const string AdminHost = "afhst-admin-host.invalid";

        IEnumerator ForgedSenderChecks()
        {
            Vector3 side = Vector3.Cross(Vector3.up, _dir).normalized;
            var catcher = new WarnCatcher();
            BepInEx.Logging.Logger.Listeners.Add(catcher);
            ZNetPeer a = null, b = null;
            bool adminAdded = false;
            try
            {
                a = StandInPeer(77001L, AdminHost, 880001L);
                b = StandInPeer(77002L, "afhst-player-host.invalid", 880002L);
                if (!ZNet.instance.IsAdmin(AdminHost)) { ZNet.instance.m_adminList.Add(AdminHost); adminAdded = true; }
                bool clear = true;

                // X1: B claims the server's own id to remove an empty stone.
                GameObject s1 = PlaceStone(_site - side * 45f + _dir * 20f);
                yield return WaitMounted(s1);
                ZDOID s1id = ZdoOf(s1).m_uid;
                int w0 = catcher.Forged;
                clear &= Deliver(b, ZDOMan.GetSessionID(), AdminRemoveRpc, s1id);
                yield return new WaitForSeconds(1f);
                ZDO still1 = ZDOMan.instance.GetZDO(s1id);
                Check(still1 != null && still1.IsValid() && catcher.Forged == w0 + 1, "X1",
                    "a player's connection claiming the SERVER's id to remove a stone is dropped: the stone stays, the forgery is logged",
                    $"stone {(still1 != null && still1.IsValid() ? "still there" : "REMOVED")}; ForgedSender warnings +{catcher.Forged - w0}");

                // X2: the real admin, on its own connection, removes an empty stone.
                GameObject s2 = PlaceStone(_site - side * 45f + _dir * 32f);
                yield return WaitMounted(s2);
                ZDOID s2id = ZdoOf(s2).m_uid;
                clear &= Deliver(a, a.m_uid, AdminRemoveRpc, s2id);
                yield return new WaitForSeconds(1f);
                ZDO gone2 = ZDOMan.instance.GetZDO(s2id);
                Check(gone2 == null || !gone2.IsValid(), "X2", "control: a real admin on its own connection removes an empty stone",
                    $"stone {(gone2 == null || !gone2.IsValid() ? "removed" : "STILL THERE")} (admin host on the admin list {ZNet.instance.IsAdmin(AdminHost)})");

                // X3: B claims owner A's id to change A's leash.
                GameObject s3 = PlaceStone(_site - side * 45f + _dir * 44f);
                yield return WaitMounted(s3);
                ZDO z3 = ZdoOf(s3);
                z3.Set(ZDOVars.s_creator, 880001L);                 // A's character owns it
                z3.Set(LivestockPin.ShapeKey, (int)PenShape.Circle);
                z3.Set(LivestockPin.LeashKey, 6f);
                int w1 = catcher.Forged;
                clear &= Deliver(b, a.m_uid, SetLeashRpc, z3.m_uid, (int)PenShape.Circle, 15f, 15f, 0f);
                yield return new WaitForSeconds(1f);
                float leash3 = z3.GetFloat(LivestockPin.LeashKey, -1f);
                Check(Mathf.Abs(leash3 - 6f) < 0.01f && catcher.Forged == w1 + 1, "X3",
                    "a player's connection claiming the owner's id to change their leash is dropped: the leash is unchanged, the forgery is logged",
                    $"leash {leash3:0.##} m (was 6, asked 15); ForgedSender warnings +{catcher.Forged - w1}");

                // X4: the owner, on its own connection, changes it.
                clear &= Deliver(a, a.m_uid, SetLeashRpc, z3.m_uid, (int)PenShape.Circle, 9f, 9f, 0f);
                yield return new WaitForSeconds(1f);
                float leash4 = z3.GetFloat(LivestockPin.LeashKey, -1f);
                Check(Mathf.Abs(leash4 - 9f) < 0.01f, "X4", "control: the owner on its own connection changes the leash", $"leash {leash4:0.##} m (asked 9)");

                Check(clear && SiteRegistry._arrivedOn == null, "X5", "the noted connection is cleared after every packet (no later packet is judged against it)",
                    $"cleared after each of 4 packets {clear}; now {(SiteRegistry._arrivedOn == null ? "null" : "SET")}");

                // X6 (D6.2, 1.0.19): MaxLeashMeters caps every pen shape on the SERVER. B, a non-admin, owns a stone and asks for
                // a circle, a square and a rectangle beyond the cap on its own connection; the server stores each clamped
                // (SiteRegistry.RPC_SetLeash) and reads each back clamped (LivestockPin.PenFor).
                float cap = Configuration.maxLeashMeters.Value;
                GameObject s6 = PlaceStone(_site - side * 45f + _dir * 56f);
                yield return WaitMounted(s6);
                ZDO z6 = ZdoOf(s6);
                z6.Set(ZDOVars.s_creator, 880002L);                 // B's character owns it
                var asked = new (PenShape shape, float x, float z)[] { (PenShape.Circle, cap + 30f, cap + 30f), (PenShape.Square, cap + 30f, cap + 30f), (PenShape.Rectangle, cap + 30f, cap + 50f) };
                var got = new List<string>(); bool allCapped = true;
                foreach (var a6 in asked)
                {
                    Deliver(b, b.m_uid, SetLeashRpc, z6.m_uid, (int)a6.shape, a6.x, a6.z, 30f);
                    yield return new WaitForSeconds(1f);
                    PenArea pen = LivestockPin.PenFor(z6);
                    float sx = z6.GetFloat(LivestockPin.LeashKey, -1f), sz = z6.GetFloat(LivestockPin.DepthKey, -1f);
                    bool ok = pen.Shape == a6.shape && Mathf.Abs(pen.HalfX - cap) < 0.01f && Mathf.Abs(pen.HalfZ - cap) < 0.01f && sx <= cap + 0.01f && (a6.shape != PenShape.Rectangle || sz <= cap + 0.01f);
                    allCapped &= ok;
                    got.Add($"{a6.shape} asked {a6.x:0}x{a6.z:0}: stored {sx:0.#}x{(a6.shape == PenShape.Rectangle ? sz : sx):0.#}, read {pen.Shape} {pen.HalfX:0.#}x{pen.HalfZ:0.#}");
                }
                Check(allCapped, "X6", $"MaxLeashMeters ({cap:0} m) caps every pen shape on the server: a circle, a square and a rectangle asked beyond it are stored and read at the cap (D6.2)",
                    string.Join("; ", got.ToArray()));

                // X6b: on READ too, and the control. A rectangle written straight into a stone beyond the cap (as one set under a
                // higher cap) reads at the cap; with the cap raised past it, the same stone reads what it holds, and a request
                // within the raised cap is stored as asked. So X6 was the cap, not a fixed size.
                z6.Set(LivestockPin.ShapeKey, (int)PenShape.Rectangle); z6.Set(LivestockPin.LeashKey, cap + 20f); z6.Set(LivestockPin.DepthKey, cap + 25f);
                PenArea underCap = LivestockPin.PenFor(z6);
                SetCfg(Configuration.maxLeashMeters, cap + 60f);
                PenArea raised = LivestockPin.PenFor(z6);
                Deliver(b, b.m_uid, SetLeashRpc, z6.m_uid, (int)PenShape.Circle, cap + 30f, cap + 30f, 0f);
                yield return new WaitForSeconds(1f);
                float storedRaised = z6.GetFloat(LivestockPin.LeashKey, -1f);
                SetCfg(Configuration.maxLeashMeters, cap);
                Check(Mathf.Abs(underCap.HalfX - cap) < 0.01f && Mathf.Abs(underCap.HalfZ - cap) < 0.01f
                      && Mathf.Abs(raised.HalfX - (cap + 20f)) < 0.01f && Mathf.Abs(raised.HalfZ - (cap + 25f)) < 0.01f && Mathf.Abs(storedRaised - (cap + 30f)) < 0.01f, "X6b",
                    "the cap holds on read as well (a stone written beyond it reads at the cap), and control: with the cap raised the same stone and request are not cut",
                    $"stored {cap + 20f:0}x{cap + 25f:0} reads {underCap.HalfX:0.#}x{underCap.HalfZ:0.#} under the {cap:0} m cap; with the cap at {cap + 60f:0}: reads {raised.HalfX:0.#}x{raised.HalfZ:0.#}, a {cap + 30f:0} m circle request stored {storedRaised:0.#}");
            }
            finally
            {
                BepInEx.Logging.Logger.Listeners.Remove(catcher);
                if (adminAdded) ZNet.instance.m_adminList.Remove(AdminHost);
                DropStandIn(a); DropStandIn(b);
            }
        }

        // Mode joint1, Wonderland loaded: both mods' patches on the routed-RPC entry, and a forged then an honest rescan request
        // through them. A false-returning prefix (Wonderland's gate) must not leave AFH's noted connection behind.
        IEnumerator RoutedPatchesWithWonderland()
        {
            var m = AccessTools.Method(typeof(ZRoutedRpc), "RPC_RoutedRPC");
            Patches info = Harmony.GetPatchInfo(m);
            string Fmt(IEnumerable<Patch> ps) => ps == null ? "none" : string.Join("; ", ps.Select(p => $"{p.owner} {p.PatchMethod.DeclaringType?.Name}.{p.PatchMethod.Name} priority {p.priority} index {p.index}").ToArray());
            string pre = Fmt(info?.Prefixes), fin = Fmt(info?.Finalizers), post = Fmt(info?.Postfixes);
            Log($"patches on ZRoutedRpc.RPC_RoutedRPC: prefixes [{pre}]; finalizers [{fin}]; postfixes [{post}]");
            bool afhPre = info?.Prefixes?.Any(p => p.owner == "wubarrk.AwayFromHome") == true;
            bool afhFin = info?.Finalizers?.Any(p => p.owner == "wubarrk.AwayFromHome") == true;
            int others = info?.Prefixes?.Count(p => p.owner != "wubarrk.AwayFromHome") ?? 0;
            Check(afhPre && afhFin, "JP", "the patches on ZRoutedRpc.RPC_RoutedRPC, from Harmony's own patch info (AwayFromHome's prefix and finalizer present)",
                $"prefixes [{pre}]; finalizers [{fin}]; {others} other mod prefix(es)");

            ZNetPeer a = null, b = null;
            try
            {
                a = StandInPeer(77101L, "afhst-a.invalid", 880101L);
                b = StandInPeer(77102L, "afhst-b.invalid", 880102L);
                while (SiteRegistry._rescanPending || SiteRegistry._scanning) yield return null;
                int s0 = SiteRegistry.ForcedScans;
                bool c1 = Deliver(b, a.m_uid, RescanRpc);                      // forged: B claims A
                yield return new WaitForSeconds(3f);
                bool noScan = !SiteRegistry._rescanPending && SiteRegistry.ForcedScans == s0;
                bool c2 = Deliver(a, a.m_uid, RescanRpc);                      // honest, the very next packet
                float t = Time.time;
                while (Time.time - t < 20f && SiteRegistry.ForcedScans == s0) yield return null;
                bool scanned = SiteRegistry.ForcedScans > s0;
                Check(noScan && scanned && c1 && c2, "JR2",
                    "with both mods' prefixes on the routed-RPC entry: a forged rescan request is dropped, the next honest one is taken, and the noted connection is clear after each",
                    $"forged: scan queued {!noScan}, connection cleared {c1}; honest next: scan ran {scanned}, connection cleared {c2}");
            }
            finally { DropStandIn(a); DropStandIn(b); }
        }
    }
}
