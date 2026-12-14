using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ServerSync;
using UnityEngine;

namespace AwayFromHome
{
    public sealed class SiteRecord
    {
        // The Keeper Stone's own ZDO. This IS the site - there is no separate record to fall out of sync
        // with the world, and destroying the stone unregisters the site with no bookkeeping at all.
        public ZDOID Id;

        // Piece.m_creator, written from Player.GetPlayerID() at placement. DURABLE: PlayerProfile's
        // m_playerID is minted once at character creation and round-trips through the .fch on every
        // save/load, so unlike the routed-RPC sender id (a per-session Utils.GenerateUID) it survives
        // reconnects. Note it is per-CHARACTER, not per-account: two characters on one Steam account are
        // two owners.
        public long OwnerId;

        public string OwnerName;
        public Vector3 Pos;

        // No user-set names any more. The stone is the registration, so a site is identified by where it
        // stands - which is also the only thing an admin looking at a list actually needs.
        public string Label => $"({Pos.x:0}, {Pos.z:0})";
    }

    // The site list, derived live from every placed Keeper Stone rather than stored.
    //
    // The server owns the whole ZDO table even for zones nobody has loaded, so it can enumerate every
    // stone in the world at any time via ZDOMan.GetAllZDOsWithPrefabIterative. Clients cannot - they only
    // hold ZDOs near themselves - so the server publishes a snapshot on a ServerSync CustomSyncedValue,
    // exactly as the old registry did. What changed is where the truth comes from: the world, not a file.
    public static class SiteRegistry
    {
        private const byte FormatVersion = 3;   // 3: sites derive from placed pieces
        private const string AdminRemoveRpc = "AwayFromHome_AdminRemoveSite";
        private const string SetLeashRpc = "AwayFromHome_SetLeash";
        private const string ReplyRpc = "AwayFromHome_SiteReply";

        public static readonly CustomSyncedValue<string> SyncedSites =
            new CustomSyncedValue<string>(Configuration.configSync, "afh_sites", "");

        // Server-side live scan result.
        private static readonly List<SiteRecord> ServerSites = new List<SiteRecord>();

        // Client-side decoded cache of the synced blob.
        private static readonly List<SiteRecord> _decoded = new List<SiteRecord>();
        private static string _decodedFrom;

        public static string LastReply { get; private set; } = "";
        public static bool LastReplyOk { get; private set; }
        public static event Action OnReply;

        public static void Init()
        {
            Plugin.Log.LogDebug($"AwayFromHome: site index registered ({SyncedSites.Identifier}).");
        }

        public static void OnZNetStart()
        {
            _decodedFrom = null;
            if (ZRoutedRpc.instance == null) return;

            ZRoutedRpc.instance.Register<ZDOID>(AdminRemoveRpc, RPC_AdminRemove);
            // Five arguments, which is within ZRoutedRpc's own Register<T,U,V,B,K> arity - checked rather
            // than assumed, because the overload set stops at six and a mod that outgrows it has to pack a
            // ZPackage by hand. Sent as separate primitives rather than a packed blob so that the wire
            // format is readable in a log and so a future field is an added parameter rather than a
            // versioned parser.
            ZRoutedRpc.instance.Register<ZDOID, int, float, float, float>(SetLeashRpc, RPC_SetLeash);
            ZRoutedRpc.instance.Register<bool, string>(ReplyRpc, RPC_Reply);
            ZRoutedRpc.instance.Register(RescanRpc, RPC_RequestRescan);
        }

        // ---- reading ----

        public static IReadOnlyList<SiteRecord> GetAllKnownSites()
        {
            // The server has the real thing and never needs to round-trip through its own blob.
            if (ZNet.instance != null && ZNet.instance.IsServer()) return ServerSites;

            string blob = SyncedSites.Value ?? "";
            if (blob != _decodedFrom)
            {
                try { Decode(blob, _decoded); }
                catch (Exception ex)
                {
                    _decoded.Clear();
                    Plugin.Log.LogError($"AwayFromHome: site index could not be read, list will be empty until the next server publish. Reason: {ex}");
                }
                _decodedFrom = blob;
            }
            return _decoded;
        }

        // Durable and computed locally - the client knows its own character id, so unlike the old
        // session-id scheme this needs no help from the server and cannot go stale on reconnect.
        public static long LocalOwnerId =>
            Player.m_localPlayer != null ? Player.m_localPlayer.GetPlayerID() : 0L;

        public static IReadOnlyList<SiteRecord> GetMySites()
        {
            long me = LocalOwnerId;
            if (me == 0L) return new List<SiteRecord>();
            return GetAllKnownSites().Where(s => s.OwnerId == me).ToList();
        }

        // ---- server-side scan ----

        private static bool _scanning;

        public static IEnumerator ScanLoop()
        {
            while (true)
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null)
                {
                    yield return new WaitForSeconds(5f);
                    continue;
                }

                yield return Rescan();
                yield return new WaitForSeconds(Mathf.Max(5f, Configuration.scanIntervalSeconds.Value));
            }
        }

        // GetAllZDOsWithPrefabIterative returns TRUE when it has finished and budgets only ~400 sectors
        // per call, so it must be pumped. Vanilla's console `find` spins it in a tight while-loop; on a
        // server tick that would stall the frame on a large world, so this yields between pumps instead.
        private static IEnumerator Rescan()
        {
            if (_scanning) yield break;
            _scanning = true;

            var found = new List<ZDO>();
            int index = 0;
            bool done = false;
            int guard = 0;

            while (!done)
            {
                try
                {
                    done = ZDOMan.instance.GetAllZDOsWithPrefabIterative(KeeperStone.PrefabName, found, ref index);
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError($"AwayFromHome: scanning for Keeper Stones failed (non-fatal, keeping the previous list). Reason: {ex}");
                    _scanning = false;
                    yield break;
                }

                // A cursor that somehow never advances would otherwise hang the coroutine forever.
                if (++guard > 10000)
                {
                    Plugin.Log.LogError("AwayFromHome: Keeper Stone scan did not terminate - abandoning this pass.");
                    _scanning = false;
                    yield break;
                }
                if (!done) yield return null;
            }

            var sites = new List<SiteRecord>(found.Count);
            foreach (ZDO z in found)
            {
                if (z == null) continue;
                sites.Add(new SiteRecord
                {
                    Id = z.m_uid,
                    OwnerId = z.GetLong(ZDOVars.s_creator, 0L),
                    OwnerName = z.GetString(ZDOVars.s_creatorName, ""),
                    Pos = z.GetPosition()
                });
            }

            bool changed = sites.Count != ServerSites.Count ||
                           !sites.Select(s => s.Id).SequenceEqual(ServerSites.Select(s => s.Id));

            ServerSites.Clear();
            ServerSites.AddRange(sites);

            if (changed)
            {
                Publish();
                if (Configuration.verboseLogging.Value)
                    Plugin.Log.LogInfo($"AwayFromHome: {ServerSites.Count} Keeper Stone(s) standing.");
            }

            _scanning = false;
        }

        private static void Publish()
        {
            try { SyncedSites.Value = Encode(ServerSites); }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: publishing the site index failed (non-fatal, clients keep the previous list). Reason: {ex}");
            }
        }

        /// <summary>Forces an immediate republish - used the moment a stone is placed or destroyed so a
        /// player does not wait out the scan interval to see it appear.</summary>
        public static void RequestImmediateRescan()
        {
            if (ZNet.instance == null || Plugin.Instance == null) return;
            if (ZNet.instance.IsServer()) { QueueRescan(); return; }

            // 1.0.19: a CLIENT asks the server. Placement (Piece.SetCreator) and a knock-down run on the client that owns the
            // stone, and this used to return here doing nothing, so on a dedicated server a new stone reached the site index
            // only at the next StoneScanIntervalSeconds (300 s): until then the hammer's MaxSitesPerPlayer check could not count
            // it, and the F7 list lagged. The client asserts nothing; the server runs its own scan (RPC_RequestRescan).
            try { ZRoutedRpc.instance?.InvokeRoutedRPC(RescanRpc); }
            catch (Exception ex) { Plugin.Log.LogError($"AwayFromHome: asking the server for a site rescan failed (non-fatal). Reason: {ex}"); }
        }

        private const string RescanRpc = "AwayFromHome_RequestRescan";
        private static bool _rescanPending;   // a RescanSoon is scheduled or running
        private static bool _rescanAgain;     // a request came while one was pending: one more scan after it
        private static float _lastForcedScanAt = -1000f;
        internal static int ForcedScans;      // how many forced scans have run (the smoke's K0b counts them)

        // THE FLOOR. One scan is one pass over EVERY ZDO in the world: ZDOMan.GetAllZDOsWithPrefabIterative walks all 262,144
        // sectors (ZNet.cs:339 new ZDOMan(512)) comparing each ZDO's prefab hash, 400 populated sectors a frame; on a mature
        // server that is about a million compares over some 50 frames, whatever the number of stones. At most one forced scan
        // every 10 s keeps a flood of requests to well under a tenth of the frame time, while a placement still counts within
        // about 12 s instead of the 300 s periodic scan.
        private const float ForcedScanFloorSeconds = 10f;

        // Server side of a client's request. It carries no argument: the server finds new stones itself. It is taken only from a
        // CONNECTED PLAYER, identified by the connection the packet arrived on, never by the sender id inside the packet (that
        // id is the client's own claim; ROUTED-RPC-SENDER-AND-COMPANION-LINK-FACTS.md section 1). Requests COALESCE: one that
        // arrives while a scan is pending only marks one more as owed. (A first version dropped requests inside a 2 s window:
        // player B placing 1.5 s after player A could miss A's scan and wait for the 300 s one.)
        private static void RPC_RequestRescan(long sender)
        {
            ZNetPeer peer = ArrivedPeer();
            if (peer == null || peer.m_uid != sender || !peer.IsReady() || peer.m_characterID.IsNone()) return;
            QueueRescan();
        }

        private static void QueueRescan()
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || Plugin.Instance == null) return;
            if (_rescanPending) { _rescanAgain = true; return; }
            _rescanPending = true;
            Plugin.Instance.StartCoroutine(RescanSoon());
        }

        // 2 s late, so a ZDO a client just created or removed has reached the server before the scan reads the world; never
        // sooner than the floor after the last forced scan; never two scans at once (a scan already running, the periodic one
        // included, is waited out, not raced). A request that comes meanwhile is owed one more pass, and gets it.
        private static IEnumerator RescanSoon()
        {
            try
            {
                do
                {
                    _rescanAgain = false;
                    yield return new WaitForSeconds(2f);
                    while (Time.realtimeSinceStartup < _lastForcedScanAt + ForcedScanFloorSeconds) yield return new WaitForSeconds(0.5f);
                    while (_scanning) yield return null;
                    _lastForcedScanAt = Time.realtimeSinceStartup;
                    ForcedScans++;
                    yield return Rescan();
                }
                while (_rescanAgain);
            }
            finally { _rescanPending = false; }
        }

        // ---- who really sent a routed RPC ----
        // Vanilla ZRoutedRpc.RPC_RoutedRPC (decompile ZRoutedRpc.cs:175) reads the sender id from the packet and never compares
        // it with the connection the packet came in on, then calls the handler synchronously. This prefix notes that connection
        // for the handlers below; the finalizer clears it whatever happens. It never skips the original and changes nothing, so
        // it sits safely beside another mod's prefix on the same method (Wonderland's gate).
        private static ZRpc _arrivedOn;

        [HarmonyPatch(typeof(ZRoutedRpc), "RPC_RoutedRPC")]
        public static class RoutedRpcArrival
        {
            [HarmonyPrefix] private static void Prefix(ZRpc rpc) => _arrivedOn = rpc;
            [HarmonyFinalizer] private static Exception Finalizer(Exception __exception) { _arrivedOn = null; return __exception; }
        }

        // The peer the routed RPC now being handled came in on; null when it was called in-process (no connection).
        private static ZNetPeer ArrivedPeer() => _arrivedOn != null && ZNet.instance != null ? ZNet.instance.GetPeer(_arrivedOn) : null;

        // True when the packet came in on a connection whose own id is NOT the sender it claims: a forged sender. In-process
        // calls (a host's own request) have no connection and keep the old behaviour.
        private static bool ForgedSender(long sender)
        {
            if (_arrivedOn == null) return false;
            ZNetPeer peer = ArrivedPeer();
            if (peer != null && peer.m_uid == sender) return false;
            Plugin.Log.LogWarning($"AwayFromHome: dropped a request that claimed sender {sender} but came in on {(peer != null ? "peer " + peer.m_uid : "an unknown connection")}.");
            return true;
        }

        // ---- admin removal ----

        public static void RequestAdminRemove(ZDOID id)
        {
            try { ZRoutedRpc.instance?.InvokeRoutedRPC(AdminRemoveRpc, id); }
            catch (Exception ex) { Plugin.Log.LogError($"AwayFromHome: requesting an admin site removal failed (non-fatal). Reason: {ex}"); }
        }

        private static void RPC_AdminRemove(long sender, ZDOID id)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
            if (ForgedSender(sender)) return;   // 1.0.19: the admin check below keys on the sender; it must be the real one
            try
            {
                if (!IsAuthorizedAdmin(sender))
                {
                    Plugin.Log.LogWarning($"AwayFromHome: refused an admin site-removal from a non-admin sender ({sender}).");
                    Reply(sender, false, "You are not an admin on this server.");
                    return;
                }

                ZDO zdo = ZDOMan.instance?.GetZDO(id);
                if (zdo == null) { Reply(sender, false, "That Keeper Stone is already gone."); return; }

                // A STOCKED STONE IS NOT REMOVED, IT IS REFUSED. This path calls ZDOMan.DestroyZDO
                // directly, which never runs WearNTear.Destroy - so Container's OnDestroyed hook never
                // fires and the food inside would be deleted rather than dropped. Hammering a stone down
                // in the world spills its contents properly; removing one at a distance from the admin
                // panel cannot, so the honest thing is to say so rather than quietly eat somebody's
                // stock. The stone is still removable the moment it is empty.
                int stored = KeeperStore.StoredItemCount(zdo);
                if (stored > 0)
                {
                    Reply(sender, false, $"That Keeper Stone still holds {stored} item(s) - empty it first, or knock it down in the world so the contents drop.");
                    return;
                }

                // Take ownership before destroying: DestroyZDO only broadcasts the removal properly from
                // the owner, and a stone at an unloaded site is owned by whoever last held it.
                zdo.SetOwner(ZDOMan.GetSessionID());
                ZDOMan.instance.DestroyZDO(zdo);

                Reply(sender, true, "Keeper Stone removed.");
                RequestImmediateRescan();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: {nameof(RPC_AdminRemove)} failed (non-fatal). Reason: {ex}");
                Reply(sender, false, "Server error removing the stone.");
            }
        }

        // ---- leash ----

        public static void RequestSetLeash(ZDOID id, int shape, float halfX, float halfZ, float yaw)
        {
            try { ZRoutedRpc.instance?.InvokeRoutedRPC(SetLeashRpc, id, shape, halfX, halfZ, yaw); }
            catch (Exception ex) { Plugin.Log.LogError($"AwayFromHome: requesting a leash change failed (non-fatal). Reason: {ex}"); }
        }

        // THE HALF THAT BINDS. KeeperStoneHover checks ownership before it will even open the panel, but
        // that check runs on the player's own machine and a client can be running anything - so the real
        // rule lives here, on the server, where the adminlist actually is and where the server's own cap
        // is the one that counts.
        private static void RPC_SetLeash(long sender, ZDOID id, int shape, float halfX, float halfZ, float yaw)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
            if (ForgedSender(sender)) return;   // 1.0.19: the owner and admin checks below key on the sender; it must be the real one
            try
            {
                ZDO zdo = ZDOMan.instance?.GetZDO(id);
                if (zdo == null) { Reply(sender, false, "That Keeper Stone is gone."); return; }

                // The stone's own creator, or an admin. Note the creator is a per-CHARACTER id, which is
                // the same identity the placement cap and the admin bypass both key on.
                bool admin = IsAuthorizedAdmin(sender);
                if (!admin && !IsSenderTheCreator(sender, zdo))
                {
                    Reply(sender, false, "That Keeper Stone is not yours.");
                    return;
                }

                // EVERY FIELD IS RE-DERIVED HERE, not trusted. A client is free to run a patched assembly,
                // so the shape is range-checked against the enum rather than cast blind (a rogue 7 would
                // otherwise be stored and read back as an unhandled shape forever), and both extents are
                // clamped to the server's own dial so asking for a kilometre gains nothing. 0 is allowed
                // and means "no leash on this stone".
                float cap = Configuration.maxLeashMeters.Value;

                PenShape wanted = (PenShape)shape;
                if (wanted != PenShape.Square && wanted != PenShape.Rectangle) wanted = PenShape.Circle;

                float useX = Mathf.Clamp(halfX, 0f, cap);
                float useZ = wanted == PenShape.Rectangle ? Mathf.Clamp(halfZ, 0f, cap) : useX;
                float useYaw = wanted == PenShape.Circle ? 0f : Mathf.Repeat(yaw, 180f);

                zdo.SetOwner(ZDOMan.GetSessionID());   // write from the owner so the change replicates
                zdo.Set(LivestockPin.LeashKey, useX);
                zdo.Set(LivestockPin.ShapeKey, (int)wanted);
                zdo.Set(LivestockPin.DepthKey, useZ);
                zdo.Set(LivestockPin.YawKey, useYaw);

                // Described back through the same code the hover text and the log use, so what the player
                // is told is literally what the keeper will enforce rather than a second rendering of it.
                PenArea pen = new PenArea(wanted, zdo.GetPosition(), useX, useZ, useYaw);

                Reply(sender, true, pen.IsNone
                    ? "Leash removed from that Keeper Stone."
                    : $"Leash set to a {pen.Describe()}.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: {nameof(RPC_SetLeash)} failed (non-fatal). Reason: {ex}");
                Reply(sender, false, "Server error setting the leash.");
            }
        }

        // Resolves the sender's peer to the character id that Piece.m_creator records. Same chain
        // AdminSites uses, and it is here rather than duplicated because both need it.
        private static bool IsSenderTheCreator(long sender, ZDO stone)
        {
            long creator = stone.GetLong(ZDOVars.s_creator, 0L);
            if (creator == 0L) return false;

            ZNetPeer peer = ZNet.instance.GetPeer(sender);
            if (peer == null || peer.m_characterID.IsNone()) return false;

            ZDO character = ZDOMan.instance?.GetZDO(peer.m_characterID);
            if (character == null || !character.IsValid()) return false;

            return character.GetLong(ZDOVars.s_playerID, 0L) == creator;
        }

        private static void RPC_Reply(long sender, bool ok, string message)
        {
            // Only the server gets to tell us how a request went. This is a routed RPC, so without this
            // check any connected client could invoke it addressed at another player and write arbitrary
            // text into their menu under the mod's name.
            if (!IsFromServer(sender)) return;

            LastReplyOk = ok;
            // 9L: the server speaks English on the wire (so a 1.0.15 client still reads it); shown in this player's language.
            LastReply = AFHText.FromWire(message ?? "");
            try { OnReply?.Invoke(); }
            catch (Exception ex) { Plugin.Log.LogError($"AwayFromHome: a site-reply listener threw (non-fatal). Reason: {ex}"); }
        }

        private static void Reply(long sender, bool ok, string message)
        {
            try { ZRoutedRpc.instance?.InvokeRoutedRPC(sender, ReplyRpc, ok, message); }
            catch (Exception ex) { Plugin.Log.LogError($"AwayFromHome: sending a site-reply failed (non-fatal). Reason: {ex}"); }
        }

        private static bool IsSelf(long sender) => sender == ZDOMan.GetSessionID();

        private static bool IsFromServer(long sender)
        {
            if (ZNet.instance == null) return false;
            if (ZNet.instance.IsServer()) return IsSelf(sender);
            ZNetPeer server = ZNet.instance.GetServerPeer();
            return server != null && sender == server.m_uid;
        }

        public static bool IsAuthorizedAdmin(long sender)
        {
            // The host machine has full authority over its own save regardless of the adminlist file.
            if (IsSelf(sender)) return true;

            ZNetPeer peer = ZNet.instance.GetPeer(sender);
            string host = peer != null && peer.m_socket != null ? peer.m_socket.GetHostName() : "";
            return !string.IsNullOrEmpty(host) && ZNet.instance.IsAdmin(host);
        }

        // ---- wire format ----

        private static string Encode(List<SiteRecord> sites)
        {
            ZPackage pkg = new ZPackage();
            pkg.Write(FormatVersion);
            pkg.Write(sites.Count);
            foreach (SiteRecord s in sites)
            {
                pkg.Write(s.Id);
                pkg.Write(s.OwnerId);
                pkg.Write(s.OwnerName ?? "");
                pkg.Write(s.Pos);
            }
            return pkg.GetBase64();
        }

        private static void Decode(string blob, List<SiteRecord> into)
        {
            into.Clear();
            if (string.IsNullOrEmpty(blob)) return;

            ZPackage pkg = new ZPackage(blob);
            byte version = pkg.ReadByte();
            if (version != FormatVersion)
            {
                Plugin.Log.LogWarning($"AwayFromHome: site index format {version} is not the expected {FormatVersion} - the server is running a different version of the mod.");
                return;
            }

            int count = pkg.ReadInt();
            for (int i = 0; i < count; i++)
            {
                into.Add(new SiteRecord
                {
                    Id = pkg.ReadZDOID(),
                    OwnerId = pkg.ReadLong(),
                    OwnerName = pkg.ReadString(),
                    Pos = pkg.ReadVector3()
                });
            }
        }
    }
}
