using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // WHICH KEEPER STONES BELONG TO AN ADMIN, ANSWERED SERVER-SIDE AND REMEMBERED ON THE STONE.
    //
    // TortalPortal gets this in one line - `adminBypass.Value && configSync.IsAdmin` - because its limit
    // is checked in exactly one place, a placement prefix running on the machine of the player doing the
    // placing. AwayFromHome cannot copy that line, for two reasons that both have to be handled here:
    //
    //   1. ServerSync's IsAdmin is `lockExempt || isSourceOfTruth`, and isSourceOfTruth is TRUE on the
    //      server. ApplyPerPlayerCap runs on the server. Dropping Configuration.IsAdmin into it would
    //      therefore evaluate true for every site belonging to every player and silently switch
    //      MaxSitesPerPlayer off for the whole world - the exact opposite of the intent, and quietly.
    //   2. The cap's binding half is enforced over sites whose owner is NOT CONNECTED. "Is this player an
    //      admin right now" is unanswerable for someone who logged off yesterday, and the answer must
    //      still be yes, or an admin's fourth ranch would stop being tended the moment they left - which
    //      is precisely when a keeper mod is supposed to be doing its job.
    //
    // So the question is asked about THE STONE'S OWNER, not about whoever is asking, and the answer is
    // written onto the stone so it outlives the session. The mapping that makes it possible costs no new
    // RPC and no wire-format change: Player stamps its own GetPlayerID() onto its character ZDO as
    // ZDOVars.s_playerID (decompile 15970), and that is the very same value Piece.m_creator stamps on a
    // stone as SiteRecord.OwnerId. Walk ZNet.GetPeers(), read each peer's character ZDO, and the server
    // has a live PlayerID -> isAdmin map built entirely from things it already holds.
    //
    // HONEST LIMIT, stated plainly because it is a design choice and not an oversight: a client owns its
    // own stone's ZDO while standing near it, so a patched assembly could stamp afh_admin itself and gain
    // extra tended sites until its next login, when the server overwrites the flag. Closing that needs a
    // server-side persisted admin list, which is exactly the kind of side file v1.0.0 deliberately
    // deleted. MaxSitesPerPlayer exists to keep the rotation short enough that smelters do not forfeit
    // production - it is an economy dial, not a security boundary, and it is documented as one.
    public static class AdminSites
    {
        // Same key-space discipline as SiteCensus.PiecesKey: prefixed, because the ZDO key space is
        // shared with vanilla and every other mod on the server.
        public const string AdminKey = "afh_admin";

        private static readonly Dictionary<long, bool> AdminByPlayerId = new Dictionary<long, bool>();

        // One line per peer describing exactly where the chain peer -> characterID -> character ZDO ->
        // playerID -> adminlist either succeeded or gave out. Written every rotation, printed only under
        // VerboseLogging - see Diagnose at the bottom of this file for why it earns its keep permanently
        // rather than being the debugging scaffold it started as.
        private static readonly List<string> PeerTrace = new List<string>();

        /// <summary>
        /// Re-stamps the admin flag on every site whose owner is connected right now. Server-only, and
        /// called once per rotation immediately before the cap is applied. Sites whose owner is OFFLINE
        /// are deliberately left exactly as they are - that untouched flag is what carries the exemption
        /// through the owner logging off, which is the whole point of persisting it.
        /// </summary>
        public static void Refresh(IReadOnlyList<SiteRecord> sites)
        {
            if (sites == null || sites.Count == 0) return;
            if (!Configuration.adminBypass.Value) return;   // nothing reads the flag while it is off

            try
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
                if (ZDOMan.instance == null) return;

                // DELIBERATELY NOT CLEARED, and this one line is the whole bug it fixes.
                //
                // Clearing per pass looked obviously correct - "only trust what is connected right now" -
                // and it made the flag IMPOSSIBLE TO EVER WRITE. The two halves never line up: while the
                // owner is connected we know they are an admin but they OWN their own stones, so Stamp's
                // owner guard refuses the write; once they log off the keeper reclaims the stones and
                // could write, but the map has just been emptied so there is nothing left to write. The
                // stamp existed precisely to outlive the session and could never be created in the first
                // place. Observed exactly that way: matched=4 while connected, then the fourth stone
                // dropping straight back out of the rotation on logout.
                //
                // So entries PERSIST for the life of the server process. A connected peer overwrites its
                // own entry every pass, so a promotion or demotion lands within one rotation; a player who
                // logs off leaves their last known answer behind, which is what lets the next visit -
                // when the keeper finally owns the stone - record it properly.
                //
                // The cost, stated plainly: an admin demoted WHILE OFFLINE keeps their exemption until
                // they next log in. That is a courtesy economy dial, not a security boundary, and it is
                // already documented as one in the header above.

                // The host machine has full authority over its own save regardless of the adminlist file
                // - the same rule SiteRegistry.IsAuthorizedAdmin already applies to its own sender check.
                // A dedicated server has no local player, so this simply does not fire there.
                if (Player.m_localPlayer != null)
                {
                    long hostId = Player.m_localPlayer.GetPlayerID();
                    if (hostId != 0L) AdminByPlayerId[hostId] = true;
                }

                PeerTrace.Clear();

                List<ZNetPeer> peers = ZNet.instance.GetPeers();
                if (peers != null)
                {
                    foreach (ZNetPeer peer in peers)
                    {
                        if (peer == null) { PeerTrace.Add("<null peer>"); continue; }

                        // Every rejection below gets NAMED rather than silently skipped. A stamp that
                        // does not happen has four separate ways to not happen, and "nothing was logged"
                        // cannot tell them apart - which is exactly the vacuous-truth trap SiteCensus
                        // exists to close, repeated one layer up.
                        string who = $"uid={peer.m_uid} host='{(peer.m_socket != null ? peer.m_socket.GetHostName() : "<no socket>")}' name='{peer.m_playerName}'";

                        if (peer.m_characterID.IsNone()) { PeerTrace.Add($"{who} -> NO characterID (character select?)"); continue; }

                        ZDO character = ZDOMan.instance.GetZDO(peer.m_characterID);
                        if (character == null) { PeerTrace.Add($"{who} char={peer.m_characterID} -> ZDO NOT FOUND"); continue; }
                        if (!character.IsValid()) { PeerTrace.Add($"{who} char={peer.m_characterID} -> ZDO INVALID"); continue; }

                        long playerId = character.GetLong(ZDOVars.s_playerID, 0L);
                        if (playerId == 0L) { PeerTrace.Add($"{who} char={peer.m_characterID} -> playerID field ABSENT/0"); continue; }

                        // Adminlist-backed. Over a crossplay join ZPlayFabSocket.GetHostName() returns the
                        // underlying PLATFORM id ("Steam_76561198224105156"), not the playfab/ entity id
                        // that the handshake logs - both forms belong in adminlist.txt on a -crossplay
                        // server, and ZNet.ListContainsId normalises a bare SteamID64 to the same thing.
                        bool isAdmin = SiteRegistry.IsAuthorizedAdmin(peer.m_uid);
                        AdminByPlayerId[playerId] = isAdmin;
                        PeerTrace.Add($"{who} playerID={playerId} -> admin={isAdmin}");
                    }
                }

                int wrote = 0, exempt = 0, matched = 0;
                foreach (SiteRecord site in sites)
                {
                    if (site == null || site.OwnerId == 0L) continue;
                    if (!AdminByPlayerId.TryGetValue(site.OwnerId, out bool isAdmin)) continue;   // owner offline

                    matched++;
                    if (isAdmin) exempt++;

                    // COUNTED SEPARATELY FROM THE EXEMPTION, because conflating them hid this exact bug
                    // for two rotations: the diagnostic proudly read "exempt-after-stamp=4" while not one
                    // byte had been written, so the logout regression looked like a fresh mystery instead
                    // of the obvious consequence it was. A diagnostic that reports the outcome you hoped
                    // for rather than the operation you performed is worse than no diagnostic.
                    if (Stamp(site.Id, isAdmin)) wrote++;
                }

                Diagnose(sites, matched, exempt, wrote);
            }
            catch (Exception ex)
            {
                // A failed refresh must never cost a rotation. The flags simply stay as they were, which
                // is the same state a site whose owner is offline is in anyway.
                Plugin.Log.LogError($"AwayFromHome: refreshing which sites belong to admins failed (non-fatal, the previous answer stands). Reason: {ex}");
            }
        }

        /// <summary>
        /// Is this site exempt from MaxSitesPerPlayer? Always false while AdminBypass is off, so turning
        /// the setting off takes effect immediately without having to unstamp a single stone.
        /// </summary>
        /// <summary>
        /// Is this site exempt? Asks the LIVE peer map first and only falls back to the stamped flag.
        /// </summary>
        /// <remarks>
        /// THE CATCH-22 THIS EXISTS TO BREAK, found live and worth writing down. The server can only tell
        /// that an owner is an admin while they are CONNECTED - that is the whole peer-walk in Refresh.
        /// But a connected player standing next to their own stone OWNS its ZDO, and writes to a ZDO this
        /// machine does not own are discarded. So the one moment we can answer the question is a moment we
        /// cannot record the answer, and an exemption that lived only in the stamp read back as
        /// "matched=1, exempt-after-stamp=0" forever: every link in the chain resolving correctly and
        /// nothing to show for it.
        ///
        /// The fix is to stop treating the stamp as the source of truth. It is a CACHE, for exactly one
        /// job - carrying the exemption through the owner logging off. While they are here, the live map
        /// is a better answer than anything on disk, and it needs no write at all.
        /// </remarks>
        public static bool IsAdminOwned(ZDOID siteId, long ownerId)
        {
            if (!Configuration.adminBypass.Value) return false;
            if (ownerId != 0L && AdminByPlayerId.TryGetValue(ownerId, out bool live)) return live;
            return IsAdminOwned(siteId);
        }

        public static bool IsAdminOwned(ZDOID siteId)
        {
            if (!Configuration.adminBypass.Value) return false;

            try
            {
                ZDO stone = ZDOMan.instance?.GetZDO(siteId);
                return stone != null && stone.IsValid() && stone.GetBool(AdminKey, false);
            }
            catch (Exception ex)
            {
                // Fail CLOSED: an unreadable stone is capped like anyone else's, because the failure mode
                // of guessing the other way is an unbounded rotation.
                Plugin.Log.LogError($"AwayFromHome: reading a site's admin flag failed (non-fatal, treated as not exempt). Reason: {ex}");
                return false;
            }
        }

        // Writing false rather than removing the key: GetBool's default is false, so the two are the same
        // answer, and skipping the write when nothing changed means an unchanged stone never takes a
        // revision bump - which would otherwise republish the site index to every client once a rotation.
        // A player who has never been an admin never gets the key at all.
        private static bool Stamp(ZDOID siteId, bool isAdmin)
        {
            ZDO stone = ZDOMan.instance?.GetZDO(siteId);
            if (stone == null || !stone.IsValid()) return false;

            bool already = stone.GetBool(AdminKey, false);
            if (already == isAdmin) return isAdmin;      // already correct - report the state, not the write

            // Same rule as SiteCensus.WriteMark, and for the same reason: the stone's ZDO now carries the
            // feed store's inventory too, so writing a field into a ZDO this machine does not own races
            // the real owner's revisions and can cost a player their food. The existing flag stands until
            // the keeper next owns the stone, which is exactly the "leave it alone" behaviour an offline
            // owner already relies on.
            if (stone.GetOwner() != ZDOMan.GetSessionID()) return already;

            stone.Set(AdminKey, isAdmin);

            // Read straight back. If this ever disagrees with what was just written, the ZDO layer is
            // rejecting the write and every conclusion drawn from the flag downstream is worthless.
            bool readBack = stone.GetBool(AdminKey, false);
            if (readBack != isAdmin)
            {
                Plugin.Log.LogWarning($"AwayFromHome: wrote admin={isAdmin} to site {siteId} and read back {readBack} - the ZDO refused the write.");
                return false;
            }

            if (Configuration.verboseLogging.Value)
                Plugin.Log.LogInfo($"AwayFromHome: site {siteId} is {(isAdmin ? "now" : "no longer")} flagged as admin-owned, so it is {(isAdmin ? "exempt from" : "subject to")} MaxSitesPerPlayer.");

            return isAdmin;
        }

        // Prints, once per rotation, the whole picture the stamping decision was made from: who is
        // connected, what each peer resolved to, and which owner IDs the standing stones actually carry.
        //
        // THIS STARTED AS DEBUGGING SCAFFOLD AND IS KEPT DELIBERATELY, because it earned its place. The
        // one and only time the bypass looked broken, this line is what proved it was not: the stones
        // carried an owner id belonging to a character that had never logged into that server, because the
        // world had been copied off another machine. Owner ids are the one thing that cannot be seen from
        // outside the process at all, and they are the difference between "the admin lookup failed" and
        // "these stones were never this player's to begin with" - two identical-looking symptoms with
        // completely different fixes. Folded behind VerboseLogging, which this mod already documents as
        // its test instrument, so a normal server never sees it.
        private static void Diagnose(IReadOnlyList<SiteRecord> sites, int matched, int exempt, int wrote)
        {
            if (!Configuration.verboseLogging.Value) return;

            try
            {
                var owners = new Dictionary<long, int>();
                foreach (SiteRecord s in sites)
                {
                    if (s == null) continue;
                    owners.TryGetValue(s.OwnerId, out int n);
                    owners[s.OwnerId] = n + 1;
                }

                var ownerBits = new List<string>();
                foreach (var kv in owners)
                {
                    bool known = AdminByPlayerId.TryGetValue(kv.Key, out bool adm);
                    ownerBits.Add($"{kv.Key} x{kv.Value} ({(known ? (adm ? "connected admin" : "connected, NOT admin") : "no connected peer")})");
                }

                Plugin.Log.LogInfo(
                    $"AwayFromHome [admin-bypass diag]: {sites.Count} site(s); peers=[{string.Join(" | ", PeerTrace)}]; " +
                    $"owners=[{string.Join(" | ", ownerBits)}]; matched={matched}, exempt={exempt}, flag-written-this-pass={wrote}.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: admin-bypass diagnostics failed (non-fatal). Reason: {ex}");
            }
        }
    }
}
