using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    public readonly struct ClaimResult
    {
        public readonly int Claimed;
        public readonly bool HasSmelter;

        public ClaimResult(int claimed, bool hasSmelter)
        {
            Claimed = claimed;
            HasSmelter = hasSmelter;
        }
    }

    // The entire "make it live" mechanism (see AwayFromHome.md). Objects instantiated in an anchored zone
    // are UNOWNED - vanilla assigns simulation ownership by peer proximity, and no peer is near a site the
    // keeper is holding - so every InvokeRepeating loop on them (taming, love points, smelter/kiln
    // production) runs on nobody. Claiming ownership for the keeper's own session is what makes those
    // loops actually tick.
    //
    // Claim only the unowned. A ZDO already owned by anyone else is either a real player's (theirs by
    // right - ZDOMan.ReleaseNearbyZDOS only scans sectors near each peer's OWN reference position, so it
    // never auto-strips a claim on a far site, and a real player arriving simply takes over correctly) or
    // another keeper's (first come, first served). Never fight either.
    public static class OwnershipClaim
    {
        private static readonly int TerrainCompilerPrefab = "_TerrainCompiler".GetStableHashCode();
        private static readonly List<ZDO> Scratch = new List<ZDO>();

        // THE BUG THIS EXISTS TO FIX, which was the single biggest thing wrong with this mod.
        //
        // "Claim only the unowned" was too strict, because Valheim NEVER RELEASES OWNERSHIP OF A
        // PERSISTENT ZDO WHEN ITS OWNER DISCONNECTS. Look at a smelter, load some ore, log off, and that
        // smelter stays stamped with your now-dead session id forever. Every loop on it is gated on
        // m_nview.IsOwner(), which is false for everyone alive - so it simply stops. Vanilla does not
        // care: with no player nearby the zone is unloaded anyway. For this mod it is fatal, because a
        // site the player just finished setting up is EXACTLY the site the keeper is then asked to tend,
        // and the keeper was politely refusing to touch it. Observed live: a smelter and kiln frozen at
        // identical values across every visit for forty minutes, reporting "OWNED BY SOMEONE ELSE".
        //
        // Vanilla has the same notion of staleness - ZDOMan.IsPeerConnected compares an owner id against
        // the local session id and every connected peer's m_uid, which is also the proof that ZDO owner
        // ids and ZNetPeer.m_uid share one id space. Valheim only applies it to NON-persistent ZDOs
        // (RemoveOrphanNonPersistentZDOS); persistent ones are deliberately left alone. That method is
        // private, so the same test is done here against the public peer list rather than reflected into.
        //
        // This does NOT weaken the "never fight a live player" rule - it is the rule stated precisely.
        // A ZDO owned by someone who is CONNECTED is still never touched, whether they are standing at
        // the site or on the other side of the map. Only a claim belonging to nobody at all is taken.
        private static bool IsAbandoned(long owner, long myId)
        {
            if (owner == 0L || owner == myId) return true;
            if (ZNet.instance == null) return false;   // no way to tell - assume it is someone's

            List<ZNetPeer> peers = ZNet.instance.GetPeers();
            if (peers == null) return false;

            for (int i = 0; i < peers.Count; i++)
                if (peers[i] != null && peers[i].m_uid == owner) return false;

            return true;
        }

        // THE ONE CLAIM ALLOWED BEFORE A SETTLE, and only for the stone. The stone's ZDO carries the
        // site's piece-count mark, and SiteCensus.WriteMark refuses to write it unless this session owns
        // the stone - correctly, since the same ZDO holds the feed store's inventory and writing under a
        // live owner's revisions can cost a player their food. The claim pass normally supplies that
        // ownership, but it runs only AFTER a good settle, and the one write that has to happen on a
        // FAILED settle (a site that shrank past its mark, KeeperManager's rebuild path) therefore ran
        // against whoever owned the stone last. On a fresh server instance that is a session id that no
        // longer exists: the write silently did nothing, the mark stayed where it was, and the site
        // failed the same way on every visit until someone happened to stand there. Observed live on
        // Wonderland, 2026-09-14: one stone at 1,217-1,247 pieces against a remembered 1,440, "taking
        // that as a rebuild" 52 times in one instance and 312 all-time - never once tended.
        //
        // Same rule as ClaimPass, applied to one ZDO: taken only from nobody (no owner, or an owner that
        // is not connected), never from a live player. Safe before the settle because the stone is a
        // static piece - the falling-Rigidbody hazard above does not apply to it - and because by the
        // time the rebuild path runs, the site is fully instantiated anyway. True when the stone is ours
        // afterwards, whether it already was or was just taken.
        public static bool ClaimStone(ZDOID siteId)
        {
            if (ZDOMan.instance == null) return false;
            try
            {
                ZDO stone = ZDOMan.instance.GetZDO(siteId);
                if (stone == null || !stone.IsValid()) return false;

                long myId = ZDOMan.GetSessionID();
                if (stone.GetOwner() == myId) return true;
                if (stone.HasOwner() && !IsAbandoned(stone.GetOwner(), myId)) return false;
                stone.SetOwner(myId);
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: claiming a Keeper Stone failed (non-fatal). Reason: {ex}");
                return false;
            }
        }

        // Hard rule, not a tuning choice: an owned Rigidbody on terrain that has not finished building
        // falls through the world, and ZSyncTransform writes the owner's transform into the ZDO every
        // frame - it SAVES ITSELF FALLING. Never call this before the site has settled.
        public static ClaimResult ClaimPass(Vector3 pos, int ring)
        {
            if (ZDOMan.instance == null || ZoneSystem.instance == null) return default;
            try
            {
                Scratch.Clear();
                ZoneCompat.FindSector(ZoneSystem.GetZone(pos), ring, 0, Scratch);
                long myId = ZDOMan.GetSessionID();
                int claimed = 0;
                bool hasSmelter = false;

                foreach (ZDO zdo in Scratch)
                {
                    if (zdo == null || !zdo.Persistent) continue;

                    // Detected by live component, not by guessing prefab name strings - Smelter covers
                    // smelter/blastfurnace/charcoal_kiln/eitrrefinery/spinning wheel/windmill alike, and
                    // this is the ONE component whose production math has the 1-real-hour-per-gap cap
                    // (see KeeperManager's cycle-safety check), so it is the one worth flagging here.
                    if (!hasSmelter && ZNetScene.instance != null)
                    {
                        ZNetView inst = ZNetScene.instance.FindInstance(zdo);
                        if (inst != null && inst.GetComponent<Smelter>() != null) hasSmelter = true;
                    }

                    if (zdo.HasOwner() && !IsAbandoned(zdo.GetOwner(), myId)) continue;
                    // Never own a zone's terrain record. Nothing the keeper does writes terrain, and
                    // an owned compiler is the one thing that turns vanilla's "found another terrain
                    // compiler, removing it" from a GameObject swap into ZDOMan.DestroyZDO on the
                    // zone's only terrain data. See ZoneAnchor for the day that happened.
                    if (zdo.GetPrefab() == TerrainCompilerPrefab) continue;
                    zdo.SetOwner(myId);
                    claimed++;
                }

                return new ClaimResult(claimed, hasSmelter);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: claiming ownership at a held site failed (non-fatal). Reason: {ex}");
                return default;
            }
        }
    }
}
