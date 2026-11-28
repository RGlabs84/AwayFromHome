using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // ANSWERS THE QUESTION THE OLD SETTLE CHECK NEVER ASKED: is the player's BUILD actually here?
    //
    // The original settle gate was four terms, and three of them only ever interrogated the local ZDOMan
    // about its own contents:
    //
    //     count > 0 && count == lastCount && ZNetScene.IsAreaReady(pos) && !Heightmap.HaveQueuedRebuild(...)
    //
    //   * `count` is however many ZDOs happen to be in the sector right now. There is no notion of how
    //     many there SHOULD be, so "none of the fence arrived" and "all of the fence arrived" are the
    //     same reading with a different number.
    //   * `count == lastCount` makes STABLE indistinguishable from STALLED. Nothing happening for 1.5s
    //     is the definition of settled.
    //   * IsAreaReady looks like the real check and is not. The decompile (ZNetScene.IsAreaReady) is:
    //         FindSectorObjects(zone, new SimulationDistance(1, 0), tmp);   // (1, 0, tmp) pre-1.0
    //         foreach (ZDO z in tmp) if (IsPrefabZDOValid(z) && !FindInstance(z)) return false;
    //         return true;
    //     It asks "is everything I know about built?", never "do I know about everything?". Over an
    //     empty or partial sector it is VACUOUSLY TRUE - zero known ZDOs means zero failures. It also
    //     hardcodes an area of 1 (3x3 zones), so at Ring 2 sixteen of the anchor's twenty-five zones
    //     were never examined at all, and it only ever tested IsZoneLoaded on the CENTRE zone.
    //
    // So the only term with a ground-truth answer was the terrain one - and terrain is the one thing a
    // machine can generate for itself from the world seed. Everything a PLAYER built has to come from
    // the save or the wire. A gate whose sole absolute term is the self-generating half will always pass
    // before the half that matters, which is precisely how a boar ends up standing in a field where its
    // pen has not been instantiated yet, walking calmly through where the fence is going to be.
    //
    // This class supplies the missing absolute: a census of the player-built pieces present, checked
    // against a high-water mark stored on the site's own Keeper Stone (see KeeperManager's mark
    // read/write). "There were 214 pieces here last visit and there are 3 now" is a fact the old gate
    // had no way to express.
    public static class SiteCensus
    {
        // Stored on the Keeper Stone's own ZDO rather than in a side file, for the same reasons
        // LivestockPin keeps homes on the animal: it survives restarts, travels with the stone, and
        // needs no save format of its own. Prefixed - the ZDO key space is shared with vanilla and
        // every other mod on the server.
        public const string PiecesKey = "afh_pieces";

        // A site is allowed to be this fraction short of its mark and still count as present. Players
        // remodel: a few posts pulled down while re-shaping a pen must not cost a 20s settle timeout.
        // What this must never tolerate is the failure it exists to catch, and that one is not marginal
        // - an uninstantiated pen reads as ~0%, not 90%.
        private const float PresentFraction = 0.9f;

        // Resolving a prefab and testing for a component per ZDO per poll would be thousands of lookups
        // a second at Ring 2. The answer is a property of the prefab and never changes.
        private static readonly Dictionary<int, bool> PieceByPrefab = new Dictionary<int, bool>();
        private static readonly List<ZDO> Scratch = new List<ZDO>();

        public readonly struct Result
        {
            /// <summary>Every ZDO in the anchored ring - the old gate's whole world view.</summary>
            public readonly int Total;
            /// <summary>Of those, the ones that are something a player placed. The number that matters.</summary>
            public readonly int Pieces;
            /// <summary>Valid-prefab ZDOs with no live instance yet. Must be zero before anything walks.</summary>
            public readonly int Unbuilt;
            /// <summary>Every zone in the ring exists, not just the centre one vanilla checks.</summary>
            public readonly bool ZonesLoaded;
            /// <summary>False if the census could not be taken at all (systems mid-teardown).</summary>
            public readonly bool Valid;

            public Result(int total, int pieces, int unbuilt, bool zonesLoaded, bool valid)
            {
                Total = total;
                Pieces = pieces;
                Unbuilt = unbuilt;
                ZonesLoaded = zonesLoaded;
                Valid = valid;
            }

            /// <summary>Is the build that was here last visit here now?</summary>
            public bool MeetsMark(int mark)
            {
                if (mark <= 0) return true;              // never visited - this visit is what teaches us
                return Pieces >= Mathf.CeilToInt(mark * PresentFraction);
            }

            public string Describe(int mark) =>
                $"{Pieces} piece(s) of an expected {(mark > 0 ? mark.ToString() : "unknown")}, " +
                $"{Total} object(s) total, {Unbuilt} not yet instantiated, zones {(ZonesLoaded ? "all loaded" : "still loading")}";
        }

        private static bool IsPiece(int prefab)
        {
            if (PieceByPrefab.TryGetValue(prefab, out bool known)) return known;

            bool piece = false;
            try
            {
                GameObject go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
                // Piece is the component vanilla puts on everything placed with a hammer/hoe/cultivator -
                // walls, fences, gates, workbenches, chests, beehives. Deliberately NOT a prefab-name
                // whitelist: that would miss every modded build piece on the server, and a modded fence
                // holds boars in exactly as well as a vanilla one.
                piece = go != null && go.GetComponent<Piece>() != null;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: could not tell whether a prefab was a build piece (treated as not). Reason: {ex}");
            }

            PieceByPrefab[prefab] = piece;
            return piece;
        }

        /// <summary>
        /// How many objects an anchor at <paramref name="pos"/> would feed to ZNetScene: every ZDO in the
        /// square ring, straight off the server's own table. A count, nothing instantiated - this is what
        /// the keeper's object cap is judged on BEFORE a zone is force-loaded. -1 when it cannot be taken.
        /// </summary>
        // The same FindSectorObjects call Take makes, on its own so the cap can ask the question with no
        // zone loaded: Take's other terms (instances, IsZoneLoaded) are meaningless before the anchor is
        // set, and the whole point of the cap is to decide whether to set it.
        public static int CountRingObjects(Vector3 pos, int ring)
        {
            if (ZDOMan.instance == null || ZoneSystem.instance == null) return -1;
            try
            {
                Scratch.Clear();
                ZoneCompat.FindSector(ZoneSystem.GetZone(pos), ring, 0, Scratch);
                int count = Scratch.Count;
                Scratch.Clear();
                return count;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: counting the objects at a site failed (non-fatal, treated as unknown). Reason: {ex}");
                return -1;
            }
        }

        /// <summary>One pass over the anchored ring: what is here, what is built, and are the zones up.</summary>
        public static Result Take(Vector3 pos, int ring)
        {
            if (ZDOMan.instance == null || ZoneSystem.instance == null || ZNetScene.instance == null)
                return new Result(0, 0, 0, false, false);

            try
            {
                Vector2s centre = ZoneSystem.GetZone(pos);

                // EVERY zone in the ring, not vanilla's centre-only test. ZoneAnchor.PokeZones builds at
                // most ONE new zone per call and is called once per 0.25s poll, so a Ring 1 site needs
                // 9 polls (2.25s) before its ring even exists - while the old settle streak completed in
                // 6 polls (1.5s). Zones are 64m and a pen very easily straddles a boundary, so "the
                // centre zone is up" was never the same statement as "the pen's ground is up".
                bool zonesLoaded = true;
                for (int y = centre.y - ring; y <= centre.y + ring && zonesLoaded; y++)
                {
                    for (int x = centre.x - ring; x <= centre.x + ring; x++)
                    {
                        if (ZoneSystem.instance.IsZoneLoaded(new Vector2s(x, y))) continue;
                        zonesLoaded = false;
                        break;
                    }
                }

                Scratch.Clear();
                // Distant ring 0 on purpose: ZoneAnchor's CreateObjects prefix feeds this same ring in as
                // NEAR objects, so near is the population that must be instantiated here.
                ZoneCompat.FindSector(centre, ring, 0, Scratch);

                int pieces = 0, unbuilt = 0;
                foreach (ZDO zdo in Scratch)
                {
                    if (zdo == null) continue;

                    int prefab = zdo.GetPrefab();
                    if (prefab == 0) continue;
                    // Same validity rule vanilla's IsAreaReady applies: a ZDO whose prefab this build
                    // cannot resolve is never going to instantiate, and waiting on it would hang the
                    // settle until the timeout on any server running a mod we do not have.
                    if (ZNetScene.instance.GetPrefab(prefab) == null) continue;

                    if (IsPiece(prefab)) pieces++;
                    if (ZNetScene.instance.FindInstance(zdo) == null) unbuilt++;
                }

                return new Result(Scratch.Count, pieces, unbuilt, zonesLoaded, true);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: taking a census of a site failed (non-fatal, treated as not-ready). Reason: {ex}");
                return new Result(0, 0, 0, false, false);
            }
        }

        /// <summary>The piece count this site had at its last good visit. 0 means never measured.</summary>
        public static int ReadMark(ZDOID siteId)
        {
            try
            {
                ZDO stone = ZDOMan.instance?.GetZDO(siteId);
                return stone != null && stone.IsValid() ? stone.GetInt(PiecesKey, 0) : 0;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: reading a site's expected piece count failed (non-fatal, treated as unknown). Reason: {ex}");
                return 0;
            }
        }

        /// <summary>
        /// Records what was actually there. Written after EVERY good settle, not only when it grows, so
        /// a pen a player genuinely dismantled corrects itself on the next visit instead of failing its
        /// mark forever. Returns whether the stone now carries this count - false when the write could
        /// not be made, so a caller that depends on it (the rebuild path in KeeperManager) can say so
        /// instead of reporting a write that silently never happened.
        /// </summary>
        public static bool WriteMark(ZDOID siteId, int pieces)
        {
            if (pieces <= 0) return false;
            try
            {
                ZDO stone = ZDOMan.instance?.GetZDO(siteId);
                if (stone == null || !stone.IsValid()) return false;
                if (stone.GetInt(PiecesKey, 0) == pieces) return true;   // no revision bump for no change

                // ONLY THE OWNER WRITES, and that is load-bearing rather than tidy: the stone's ZDO also
                // carries the feed store's whole inventory under s_items, and Container tracks changes by
                // comparing DataRevision against its own cached copy. Writing a field into a ZDO this
                // machine does not own means racing the real owner's revisions, and losing that race can
                // discard an inventory write - i.e. eat a player's food to record a piece count. Skipping
                // costs nothing: the keeper owns every stone it is actually tending, and a mark it misses
                // because a player was standing there is simply written on the next visit.
                //
                // "On the next visit" holds only where the keeper is going to own the stone by then - i.e.
                // after a good settle, whose claim pass takes it. A write attempted BEFORE the claim has
                // no such guarantee, and after a server restart it has the opposite: every ZDO the old
                // session owned is stamped with a session id that no longer exists, so this test fails
                // on every visit of the new instance. The caller has to claim the stone first (see
                // OwnershipClaim.ClaimStone) - this method only refuses, it never takes.
                if (stone.GetOwner() != ZDOMan.GetSessionID()) return false;

                stone.Set(PiecesKey, pieces);
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: recording a site's piece count failed (non-fatal). Reason: {ex}");
                return false;
            }
        }
    }
}
