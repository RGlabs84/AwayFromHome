using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // Keeps penned animals where their owner left them.
    //
    // THE PROBLEM. The keeper's whole job is to give a site's repeating loops somebody to run for, and
    // for a ranch that means creature AI ticks too - a boar has to be able to walk to food or it never
    // tames. But a site the keeper is holding has NO PLAYER anywhere near it, and a wild creature with
    // nothing to path toward simply wanders, continuously, for the whole visit. Valheim's fence colliders
    // are thin, and a rigidbody leaning on a thin collider for minutes of accumulated simulation
    // eventually penetrates it. Normal play never provokes this: a player is only near a pen briefly and
    // the animals orient on them instead of grinding into the walls.
    //
    // WHY THE FIRST ATTEMPT WAS NOT ENOUGH, which is the important part of this file's history. The
    // original pin snapshotted positions when a site was CLAIMED and restored them when it was RELEASED,
    // undoing the net drift of that one visit. It faithfully did that - the logs showed it putting animals
    // back from 80-100m away, every visit - and boars were still reported outside their pens.
    //
    // The flaw is that "where it was at the start of THIS visit" is not the same as "where it belongs".
    // An animal that got out during the settle window, or in the gap between a release and the next
    // claim, is snapshotted OUTSIDE the pen - and from then on the pin faithfully restores it to the
    // wrong side of the fence, forever. One bad moment became permanent, and the mechanism that was
    // supposed to fix escapes was quietly cementing them.
    //
    // WHAT IT DOES NOW. Each animal's home is recorded the FIRST time the keeper ever sees it and stored
    // on the animal's own ZDO, so it survives zone unloads, keeper restarts and server restarts. Home is
    // re-recorded whenever the animal is owned by somebody who is not the keeper, because an animal a
    // real player is standing next to is being moved deliberately - if you walk your boars to a new pen,
    // the new pen becomes home without anyone having to tell the mod.
    //
    // And rather than only correcting at the end, straying is now checked DURING the visit: an animal
    // past LivestockLeashMeters from home is put back immediately. Letting one run 100m and hauling it
    // back at the end technically ends the visit tidily, but it spends the whole visit somewhere it
    // should not be - breeding with the wrong group, aggroing things, or being eaten.
    //
    // AND WHY THAT STILL WAS NOT ENOUGH. Everything above is correction - it acts on an animal that has
    // already moved. The remaining escapes happened in a window where correction cannot help, because
    // the pin is not watching yet: the site's LOAD. See HoldStill below; the short version is that the
    // fence and the boar are two entries in the same instantiation queue with no ordering between them,
    // so the boar can be alive and walking through ground where its pen has not been built. The animals
    // are now simply held still until the site is confirmed built, which makes that race unwinnable
    // rather than merely usually-won.
    //
    // SCOPE, and it is NOT "has a Tameable component" - that is the trap this file already fell into
    // once and IsKept below exists to close. Wolves, boars, lox and everything else worth keeping are
    // tameable PREFABS whether or not a player has ever touched them, so the prefab alone cannot tell a
    // prized wolf pack from a wild one passing through the same field. The real gate is tameable AND
    // (tamed OR ever-fed). A tamed wolf is squarely in scope - it is among the most expensive things on
    // a server to lose and players keep them by the pen-full - while a wild one standing next to it is
    // none of this mod's business.
    public static class LivestockPin
    {
        // Stored on the ANIMAL, not in a dictionary here, so it cannot be lost to a restart and does not
        // need saving alongside the site list. Prefixed because a ZDO's key space is shared with vanilla
        // and every other mod on the server.
        // LEGACY, no longer read or written. Every animal on a world that ran a pre-release build still
        // carries one of these, and it is deliberately left alone rather than migrated away: a stray key
        // on a ZDO costs a few bytes and nothing else, while a migration pass would touch every animal on
        // every site to delete something harmless. Kept named here so the next person to find an
        // "afh_home" in a ZDO dump can tell immediately what wrote it and that nothing reads it.
        private const string HomeKey = "afh_home";

        // THE LEASH IS A SHAPE CENTRED ON THE KEEPER STONE, and it lives on the stone's own ZDO so each
        // pen can be sized to the pen rather than to a server-wide guess. The old per-animal afh_home is
        // no longer what the leash is measured against - see the note on _pen below for why the change is
        // a simplification rather than a feature swap.
        //
        // FOUR KEYS, NOT ONE, and afh_leash keeps its old name and its old meaning on purpose. A circle
        // is still one number, so every stone placed by a pre-release build reads back as exactly the circle
        // it already was with no migration pass and no version check: the shape key is absent, GetInt
        // returns 0, and PenShape.Circle IS 0. Renaming afh_leash to something tidier like afh_pen_x would
        // have quietly unleashed every stone on every existing server.
        public const string LeashKey = "afh_leash";

        /// <summary>Which outline, as a <see cref="PenShape"/>. Absent = 0 = Circle, which is the old behaviour.</summary>
        public const string ShapeKey = "afh_leash_shape";

        /// <summary>Half the pen's depth, for a rectangle only. Absent or 0 means "same as the width".</summary>
        public const string DepthKey = "afh_leash_z";

        /// <summary>The pen's rotation about Y in degrees. Absent = 0 = aligned to the world, not to the stone.</summary>
        public const string YawKey = "afh_leash_yaw";

        // WHERE PUT-BACK ANIMALS GO. The author's rule: within 2m of the stone, and if that ring is
        // occupied, any open position inside the leash. Putting them at the middle - rather than at the
        // pen's edge, which was the other candidate - pairs with the feeder: the food comes out at the
        // stone, so the middle is where an animal wants to be anyway, and an animal returned there has a
        // reason to stay rather than immediately resuming its walk outward.
        private const float ReturnRadius = 2f;

        // How much clear space a returned animal needs. Roughly a boar's footprint; below this they
        // interpenetrate and the physics solver flings them apart, which is its own escape mechanism.
        private const float ReturnClearance = 1.1f;

        // HOW FAR OUTSIDE COUNTS AS OUT, and it is not "at all". Found by an accelerated soak, which
        // logged `1 of 2 animal(s) had strayed outside the leash ... furthest was a Boar at 0.0m` - an
        // animal reported as being zero metres outside its own pen and teleported to the middle for it.
        //
        // Nothing was wrong with the test; the boar was genuinely a centimetre over the line, leaning on
        // its fence the way boars do. But the pen's edge is a mathematical line and an animal's body is
        // not, so a bare `> 0` makes the fence an electric one: stand against it and you are yanked to the
        // middle, walk back, get yanked again, once per poll for the whole visit. That is churn that
        // achieves nothing, it buries the real escapes it exists to report under a drip of 0.0m ones, and
        // every one of those teleports is a physics re-seat - the exact event this whole file exists
        // because Valheim sometimes resolves onto the wrong side of a collider.
        //
        // Half a metre is comfortably inside a boar's own footprint, so an animal this corrects has
        // visibly left rather than merely touched the boundary. It is not a leash that is half a metre
        // bigger: the RETURN still targets the middle, so nothing accumulates at the edge.
        private const float StrayTolerance = 0.5f;

        // A STONE STANDING AWAY FROM ITS PEN (1.0.18). Found on New Dawn, 2026-12-08: a player raised his
        // stone in his workshop, 18-20m from his hen coop, so the default 12m leash did not reach the coop
        // at all. Every visit counted all 13 hens as strays and carried them out of their coop to the
        // stone - the exact opposite of the leash's purpose, repeated every ReclaimIntervalSeconds while he
        // was away, so he logged in to loose hens every time.
        //
        // Escapes happen one or two animals at a time. A herd of several with NOT ONE animal inside the
        // pen is not a breakout, it is a pen drawn in the wrong place - and the only party who can say
        // where the pen really is, is the player. So such a herd is left exactly where it stands, the
        // visit says so in the log, and the stone carries a warning on its readout until the leash or the
        // stone is moved. A lone animal outside is still walked back: one animal cannot tell the two
        // cases apart, and that is the case the leash exists for.
        internal const int MisplacedHerdMinimum = 2;

        /// <summary>On the stone: how many kept animals stood outside its leash with none inside, last visit. 0 or absent = fine.</summary>
        public const string HerdOutsideKey = "afh_herd_outside";

        // This visit's verdict, decided once in Snapshot from where the animals were left.
        private static bool _herdOutside;
        private static int _herdOutsideCount;

        /// <summary>True while the visit has decided the whole herd lives outside this stone's leash.</summary>
        public static bool HerdOutside => _herdOutside;

        // WHERE ON THE Y AXIS A PUT-BACK ANIMAL LANDS (1.0.18). Vanilla's GetSolidHeight casts down from
        // 1000m above (assembly_valheim.decompiled.cs:116783, heightMargin default 1000), so it returns the
        // TOPMOST solid surface: the roof over a pen, or - New Dawn again - a stone floor 8.7m above the
        // stone, where the hens were found. The ray now starts just above the stone's own base, so it can
        // only find the floor the stone stands on (or something lower), and a spot whose floor is more than
        // a step away from the stone's is refused rather than used.
        private const int ReturnRayHeadroom = 2;       // metres above the stone's base the ray starts (int: vanilla's parameter)
        private const float MaxFloorStep = 1.5f;       // how far a spot's floor may sit above or below the stone's

        // The pen for the site currently being held - centre, shape, size and rotation in one value. Cached
        // per visit in Snapshot so the sweep is not re-reading four ZDO keys once per animal per poll.
        private static PenArea _pen = PenArea.None;

        // Resolving a prefab and checking components per creature per visit would be wasteful, and the
        // answer never changes for a given prefab.
        private static readonly Dictionary<int, bool> TameableByPrefab = new Dictionary<int, bool>();

        private static readonly List<ZDOID> Tracked = new List<ZDOID>();
        private static readonly List<ZDO> Scratch = new List<ZDO>();

        // ANSWERS "HOW DID IT GET OUT", which guesswork could not.
        //
        // A penned animal leaving has two completely different possible causes needing opposite fixes:
        // it WALKED out (wild AI wandering, unopposed for far longer than vanilla ever allows), or it
        // JUMPED - clipped through a fence collider, or was re-seated somewhere else when the zone
        // reloaded. Distance alone cannot tell those apart, but SPEED can, and the only thing needed to
        // measure speed is to remember where each animal was a moment ago.
        private static readonly Dictionary<ZDOID, Vector3> LastSeen = new Dictionary<ZDOID, Vector3>();
        private static float _lastSeenAt;

        // Faster than anything on four legs in this game manages (a wolf tops out around 10 m/s), so
        // anything above this did not get there by walking.
        private const float ImpossibleSpeed = 15f;

        public static int TrackedCount => Tracked.Count;

        /// <summary>
        /// This stone's leash radius: its own setting if it has one, otherwise the server default. Always
        /// clamped to the server value, so LivestockLeashMeters is simultaneously the default for an
        /// unconfigured stone and the ceiling no player may exceed - lowering it reins in every existing
        /// site at once without touching a single stone.
        /// </summary>
        public static float LeashFor(ZDO stone)
        {
            float cap = Configuration.maxLeashMeters.Value;
            float fallback = Mathf.Min(Configuration.livestockLeashMeters.Value, cap);

            if (stone == null) return fallback;

            // THE SENTINEL IS -1, NOT 0, and that distinction is the whole reason this reads the way it
            // does. "Nobody has set a leash on this stone" and "somebody deliberately set NO leash" are
            // different answers that must not collide: the first falls back to the server default, the
            // second means zero. Defaulting the read to 0 made a stored 0 indistinguishable from unset,
            // so the panel would say "no leash on this stone", the server would reply "leash removed",
            // and the stone would carry on enforcing the default anyway - three places disagreeing about
            // one number, none of them wrong on their own.
            float own = stone.GetFloat(LeashKey, -1f);
            if (own < 0f) return fallback;      // never set
            if (own == 0f) return 0f;           // set to none, deliberately

            // Clamped on READ as well as on write, so lowering the server ceiling reins in every stone
            // already standing without anyone having to touch them.
            return Mathf.Min(own, cap);
        }

        /// <summary>
        /// The whole pen for a stone: where it is, what shape it is, how big and which way round. THE one
        /// reader of the four leash keys - the sweep, the return search, the feeder's range and the ring
        /// drawn on the ground all come through here, so none of them can hold a different opinion about
        /// where the fence is.
        /// </summary>
        public static PenArea PenFor(ZDO stone)
        {
            if (stone == null) return PenArea.None;

            float halfX = LeashFor(stone);
            if (halfX <= 0f) return PenArea.None;

            // Clamped on READ, exactly as the radius already was, so lowering MaxLeashMeters reins in every
            // box on the server without anyone editing a stone. Note the honest consequence for a
            // rectangle: the cap bounds each half-extent, so a corner reaches up to about 1.41x it. That is
            // documented on the config entry rather than silently corrected, because clamping the corner
            // instead would mean the number the player set and the box they got were different.
            float cap = Configuration.maxLeashMeters.Value;

            PenShape shape = (PenShape)stone.GetInt(ShapeKey, 0);
            if (shape != PenShape.Square && shape != PenShape.Rectangle) shape = PenShape.Circle;

            float halfZ = halfX;
            if (shape == PenShape.Rectangle)
            {
                // 0 or absent means "never written" - a rectangle that has only ever had its width set is
                // a square, which is the same answer a square would give and so is safe either way.
                float z = stone.GetFloat(DepthKey, 0f);
                halfZ = z > 0f ? Mathf.Min(z, cap) : halfX;
            }

            return new PenArea(shape, stone.GetPosition(), halfX, halfZ, stone.GetFloat(YawKey, 0f));
        }

        /// <summary>The pen for a site by its stone's id. Convenience for callers holding an id.</summary>
        public static PenArea PenForSite(ZDOID siteId)
        {
            try { return PenFor(ZDOMan.instance?.GetZDO(siteId)); }
            catch { return PenArea.None; }
        }

        // WHERE AN ANIMAL GOES WHEN IT IS PUT BACK.
        //
        // Dropping every stray on the exact same point would stack a whole pen's worth of boars inside
        // one another, and Valheim's solver resolves interpenetration by shoving - which is an escape
        // mechanism, not a fix. So this walks outward in rings from the stone looking for a spot with
        // clear space, starting inside the 2m the author asked for and only widening when that band is
        // genuinely full.
        private static Vector3 FindReturnSpot(ZDOID moving)
        {
            // Ring radii: the 2m band first, then outward through the pen. Deliberately coarse - this runs
            // per strayed animal, and "somewhere sensible and clear" is the whole requirement.
            float[] bands = { 1.2f, 1.8f, ReturnRadius, 3.5f, 5f, 7f, 10f };

            // Rings are still the search pattern even for a box, and that is a deliberate choice rather
            // than an oversight. Walking a box inward from its edges would spread animals along the fence
            // line - the one place a keeper least wants them, since the fence is what they lean on and
            // eventually walk through. Rings put them near the stone, where the food is, and the
            // Contains test below simply rejects the parts of each ring that stick out of a narrow pen.
            float reach = _pen.IsNone ? ReturnRadius : _pen.OuterRadius;

            foreach (float band in bands)
            {
                if (band > reach && band > ReturnRadius) break;   // never place outside the pen itself

                // Offset each ring so successive animals do not all land on the same bearing.
                int slots = Mathf.Max(6, Mathf.RoundToInt(band * 4f));
                for (int i = 0; i < slots; i++)
                {
                    float angle = (i / (float)slots) * Mathf.PI * 2f + band;
                    Vector3 at = _pen.Centre + new Vector3(Mathf.Cos(angle) * band, 0f, Mathf.Sin(angle) * band);

                    // A ring of radius 5 around a 6x30 pen is mostly OUTSIDE it. Putting an animal there
                    // would have the sweep pick it up again on the very next poll and move it again, for
                    // the whole visit - the pin fighting itself, once per second, in the log.
                    if (!_pen.Contains(at)) continue;

                    if (FloorAt(at, _pen.Centre.y, out float h))
                        at.y = h;
                    else
                        continue;                                  // no floor at the stone's level here - do not drop anything

                    if (IsSpotClear(at, moving)) return at;
                }
            }

            // Everything is full, or the pen is too small/thin for any ring to fit inside it. Put the
            // animal at the stone rather than leaving it outside the pen - a crowded pen is a far smaller
            // problem than an animal walking away, and the centre is the one point always inside. Its own
            // height is already the stone's floor, so it is kept when the ray finds nothing better.
            Vector3 fallback = _pen.Centre;
            if (FloorAt(fallback, fallback.y, out float fh)) fallback.y = fh;
            return fallback;
        }

        /// <summary>
        /// The floor under <paramref name="at"/> on the stone's own level: a ray from just above
        /// <paramref name="floorY"/> straight down, never from the sky. False when there is none within a step.
        /// </summary>
        internal static bool FloorAt(Vector3 at, float floorY, out float height)
        {
            height = floorY;
            if (ZoneSystem.instance == null) return false;
            Vector3 from = new Vector3(at.x, floorY, at.z);
            if (!ZoneSystem.instance.GetSolidHeight(from, out float h, ReturnRayHeadroom)) return false;
            if (Mathf.Abs(h - floorY) > MaxFloorStep) return false;
            height = h;
            return true;
        }

        private static bool IsSpotClear(Vector3 at, ZDOID moving)
        {
            float sqr = ReturnClearance * ReturnClearance;

            foreach (ZDOID id in Tracked)
            {
                if (id == moving) continue;
                ZDO other = ZDOMan.instance?.GetZDO(id);
                if (other == null || !other.IsValid()) continue;
                if ((other.GetPosition() - at).sqrMagnitude < sqr) return false;
            }
            return true;
        }

        internal static bool IsLivestock(ZDO zdo)
        {
            int prefab = zdo.GetPrefab();
            if (TameableByPrefab.TryGetValue(prefab, out bool known)) return known;

            bool tameable = false;
            try
            {
                GameObject go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
                tameable = go != null && go.GetComponent<Tameable>() != null;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: could not tell whether a prefab was livestock (treated as not). Reason: {ex}");
            }

            TameableByPrefab[prefab] = tameable;
            return tameable;
        }

        // "Has a Tameable component" is NOT the same question as "is this somebody's livestock", and
        // conflating them made the keeper leash WILD ANIMALS. Wolves, boars and lox are all tameable
        // prefabs whether or not anyone has ever touched them, so a wild wolf that happened to wander
        // near a site was being teleported back to wherever it was first seen, every few seconds, for as
        // long as the site was held. Harmless but absurd, and it buried the real pen data in noise.
        //
        // Tamed OR ever-fed is the discriminator that actually means "someone is keeping this animal".
        // It cannot be just tamed: an animal part-way through taming is exactly the case this mod exists
        // to serve, and it is not tamed yet. s_tameLastFeeding is non-zero only once something has
        // actually eaten from a player's supply, which no wild animal ever does.
        internal static bool IsKept(ZDO zdo)
        {
            if (zdo.GetBool(ZDOVars.s_tamed, false)) return true;
            return zdo.GetLong(ZDOVars.s_tameLastFeeding, 0L) > 0L;
        }

        // THE ESCAPE THE PIN COULD NOT FIX, because it happens before the pin is watching.
        //
        // ZNetScene instantiates a site's objects ten per frame, sorted by object type and then by
        // distance from ZNet.GetReferencePosition() - which on a headless server is the world origin,
        // nowhere near the site. A boar and the fence around it are two entries in that queue and
        // NOTHING orders one before the other. BaseAI starts ticking the frame the GameObject exists, so
        // an animal can be alive and walking across ground whose pen has not been built. It does not
        // even need to clip anything: it walks through where the fence is going to be. By the time
        // Snapshot runs it is already outside, and Snapshot then dutifully records outside as home.
        //
        // Rather than try to win that race, remove it. Every kept animal is held still from the moment
        // it appears until KeeperManager has confirmed the site is actually built (SiteCensus). An
        // animal nothing is driving cannot lean on a thin collider, cannot penetrate one, and cannot
        // stroll through a gap that has not loaded yet.
        //
        // isKinematic is deliberately NOT used, though it looks like the stronger lever. It also stops
        // gravity, and an animal left floating through the load window instead of seating onto its
        // terrain is the same family of bug wearing a different hat. Letting the body fall normally
        // while nothing steers it is both safer and quieter - Character writes m_body.velocity every
        // FixedUpdate whether or not its AI is enabled, and Unity complains about velocity writes to
        // kinematic bodies.
        private sealed class Held
        {
            public BaseAI Ai;
            public bool AiWasEnabled;
        }

        private static readonly Dictionary<ZDOID, Held> Frozen = new Dictionary<ZDOID, Held>();

        public static int FrozenCount => Frozen.Count;

        /// <summary>
        /// Holds every kept animal in the ring still. Idempotent and cheap to repeat - call it on every
        /// settle poll, because animals instantiate progressively and the ones that appear LAST are
        /// exactly the ones with the least of their pen around them.
        /// </summary>
        public static void HoldStill(Vector3 pos, int ring)
        {
            if (ZDOMan.instance == null || ZoneSystem.instance == null || ZNetScene.instance == null) return;

            try
            {
                Scratch.Clear();
                ZoneCompat.FindSector(ZoneSystem.GetZone(pos), ring, 0, Scratch);

                foreach (ZDO zdo in Scratch)
                {
                    if (zdo == null || !zdo.Persistent) continue;
                    if (!IsLivestock(zdo) || !IsKept(zdo)) continue;

                    ZNetView view = ZNetScene.instance.FindInstance(zdo);
                    if (view == null) continue;   // not instantiated yet - a later poll catches it

                    if (!Frozen.ContainsKey(zdo.m_uid))
                    {
                        BaseAI ai = view.GetComponentInChildren<BaseAI>();
                        Frozen[zdo.m_uid] = new Held { Ai = ai, AiWasEnabled = ai != null && ai.enabled };
                        if (ai != null) ai.enabled = false;
                    }

                    // Re-applied every poll, not once at freeze time. Switching the AI off does not
                    // consume the momentum an animal already had, and a frozen animal can still be
                    // shoved by a neighbour's collider resolving as the pen instantiates around it.
                    Rigidbody body = view.GetComponentInChildren<Rigidbody>();
                    if (body != null && !body.isKinematic)
                    {
                        body.velocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: holding animals still while a site loaded failed (non-fatal, they simply are not held this visit). Reason: {ex}");
            }
        }

        /// <summary>Gives the animals their legs back. Idempotent - safe on any teardown path.</summary>
        public static void Release()
        {
            if (Frozen.Count == 0) return;

            int thawed = 0;
            try
            {
                foreach (KeyValuePair<ZDOID, Held> entry in Frozen)
                {
                    // The stored component reference, not a fresh lookup by ZDO. If the zone unloaded
                    // under us the GameObject is gone and this reference reads as null through Unity's
                    // own operator - and a re-instantiated animal comes back with a fresh BaseAI at the
                    // prefab's own enabled state, so there is nothing to restore and no way for one to
                    // stay frozen by accident.
                    BaseAI ai = entry.Value.Ai;
                    if (ai == null) continue;
                    ai.enabled = entry.Value.AiWasEnabled;
                    thawed++;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: releasing held animals failed (non-fatal). Reason: {ex}");
            }
            finally
            {
                Frozen.Clear();
            }

            if (thawed > 0 && Configuration.verboseLogging.Value)
                Plugin.Log.LogInfo($"AwayFromHome: released {thawed} animal(s) that were held still while the site loaded.");
        }

        /// <summary>Notes every animal at the site and makes sure each one has a home recorded.</summary>
        public static void Snapshot(Vector3 pos, int ring, ZDOID siteId)
        {
            Tracked.Clear();

            // The pen for this visit. Everything the sweep does is measured against it, so it is read once
            // per visit rather than four ZDO keys per animal per poll.
            _pen = PenForSite(siteId);

            // Cleared per visit. A position remembered from the LAST time this site was held is minutes
            // stale, and dividing that distance by a fraction of a second would report every animal on
            // the site as having teleported.
            LastSeen.Clear();
            _lastSeenAt = 0f;
            if (ZDOMan.instance == null || ZoneSystem.instance == null) return;

            try
            {
                Scratch.Clear();
                ZoneCompat.FindSector(ZoneSystem.GetZone(pos), ring, 0, Scratch);
                foreach (ZDO zdo in Scratch)
                {
                    if (zdo == null || !zdo.Persistent) continue;
                    if (!IsLivestock(zdo) || !IsKept(zdo)) continue;

                    Tracked.Add(zdo.m_uid);
                }

                JudgeHerd();

                // NO PER-ANIMAL BOOKKEEPING HAPPENS HERE ANY MORE, and that is the whole saving. The old
                // version recorded, adopted and re-homed a position on every animal on every visit, plus
                // a rule for noticing that a player had moved one so its home could follow them. All of
                // that existed to answer one question - "where does this animal belong?" - which a circle
                // centred on the stone answers for the entire pen at once, for free, and which the player
                // can now see and set for themselves. An animal that a player leads somewhere new is
                // handled by the same rule as everything else: if it is inside the circle it is fine, and
                // if it is not, it was going to be walked back anyway.
                if (Configuration.verboseLogging.Value && Tracked.Count > 0)
                    Plugin.Log.LogInfo($"AwayFromHome: watching {Tracked.Count} animal(s) inside a {_pen.Describe()} leash around this site's stone.");
            }
            catch (Exception ex)
            {
                Tracked.Clear();
                Plugin.Log.LogError($"AwayFromHome: noting animal positions failed (non-fatal, they simply will not be pinned this visit). Reason: {ex}");
            }
        }

        /// <summary>Puts back anything that has wandered past the leash. Called repeatedly while held.</summary>
        public static void EnforceLeash()
        {
            if (_pen.IsNone || Tracked.Count == 0 || _herdOutside) return;
            Sweep("strayed outside the leash", quiet: true);
        }

        /// <summary>Final sweep at release, then forgets the site. Safe to call twice.</summary>
        public static void RestoreAndClear()
        {
            try
            {
                // Under the old per-animal homes this ran at half a metre, so a visit ended with every
                // animal returned to its exact recorded spot. That is WRONG for a pen and would be a
                // serious regression if left: the target is now the middle of the pen, so sweeping at
                // half a metre would haul every animal on the site into a heap around the stone at the
                // end of every single visit. The pen is the whole rule - inside it is fine, outside it
                // is not - so the release sweep uses the same pen the visit did.
                if (Tracked.Count > 0 && !_pen.IsNone && !_herdOutside) Sweep("drifted outside the leash", quiet: false);
            }
            finally
            {
                Tracked.Clear();
                _herdOutside = false;
                _herdOutsideCount = 0;
            }
        }

        // Decides, once per visit and before anything is moved, whether this herd lives outside the leash.
        // Read from the ZDO positions the animals were LEFT in (Snapshot runs after the settle and before
        // the claim), so it judges the pen the player built, not one the keeper has already rearranged.
        private static void JudgeHerd()
        {
            _herdOutside = false;
            _herdOutsideCount = 0;
            if (_pen.IsNone || ZDOMan.instance == null) return;

            int inside = 0, outside = 0;
            float nearest = float.MaxValue;
            foreach (ZDOID id in Tracked)
            {
                ZDO zdo = ZDOMan.instance.GetZDO(id);
                if (zdo == null || !zdo.IsValid()) continue;
                if (IsWorkingAndFed(zdo)) continue;          // a Dvergr at its post is outside on purpose
                float d = _pen.HowFarOutside(zdo.GetPosition());
                if (d <= StrayTolerance) { inside++; continue; }
                outside++;
                if (d < nearest) nearest = d;
            }

            if (inside == 0 && outside >= MisplacedHerdMinimum)
            {
                _herdOutside = true;
                _herdOutsideCount = outside;
                Plugin.Log.LogWarning(
                    $"AwayFromHome: all {outside} kept animal(s) at the stone at ({_pen.Centre.x:0}, {_pen.Centre.z:0}) stand outside its " +
                    $"{_pen.Describe()} leash (the nearest {nearest:0.0}m out) and none inside - that is a stone away from its pen, not {outside} escapes, " +
                    "so nothing is moved this visit. The owner can move the stone into the pen or widen its leash (Shift+E); the stone shows a warning until then.");
            }
        }

        /// <summary>
        /// Writes this visit's verdict onto the stone so its readout can warn the owner, or clears it once
        /// the herd is back inside. Only when the keeper owns the stone, for the same reason as
        /// SiteCensus.WriteMark: the stone's ZDO also carries the store's inventory.
        /// </summary>
        public static void RecordHerdVerdict(ZDOID siteId)
        {
            try
            {
                ZDO stone = ZDOMan.instance?.GetZDO(siteId);
                if (stone == null || !stone.IsValid()) return;
                int value = _herdOutside ? _herdOutsideCount : 0;
                if (stone.GetInt(HerdOutsideKey, 0) == value) return;   // no revision bump for no change
                if (stone.GetOwner() != ZDOMan.GetSessionID()) return;
                stone.Set(HerdOutsideKey, value);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: recording the herd's place on the stone failed (non-fatal). Reason: {ex}");
            }
        }

        private static void Sweep(string what, bool quiet)
        {
            int moved = 0;
            float furthest = 0f;
            string furthestName = "?";

            // Seconds since the previous sweep, for the speed test below. Taken once for the whole pass
            // rather than per animal - they are all read within the same frame.
            float now = Time.realtimeSinceStartup;
            float dt = _lastSeenAt > 0f ? now - _lastSeenAt : 0f;
            _lastSeenAt = now;

            try
            {
                long myId = ZDOMan.GetSessionID();

                foreach (ZDOID id in Tracked)
                {
                    ZDO zdo = ZDOMan.instance?.GetZDO(id);
                    if (zdo == null || !zdo.IsValid()) continue;   // died, or despawned

                    // Only ever move what the KEEPER still owns. If a real player has arrived and taken
                    // the site over, the animal is theirs and is being moved by someone who is actually
                    // standing there - teleporting it out from under them would be indefensible.
                    if (zdo.GetOwner() != myId) continue;

                    Vector3 at = zdo.GetPosition();

                    // Reported the moment it happens, and separately from the leash, because a jump is a
                    // DIFFERENT BUG from wandering and would otherwise be averaged into the same "strayed
                    // Nm" line that walking produces.
                    if (dt > 0.1f && LastSeen.TryGetValue(id, out Vector3 was))
                    {
                        float speed = Vector3.Distance(at, was) / dt;
                        if (speed > ImpossibleSpeed)
                        {
                            GameObject jp = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
                            Plugin.Log.LogWarning(
                                $"AwayFromHome: a {(jp != null ? jp.name : "?")} JUMPED {Vector3.Distance(at, was):0.0}m in {dt:0.0}s " +
                                $"({speed:0} m/s) - too fast to have walked, so it went THROUGH something or was re-seated. " +
                                "This is the escape mechanism worth chasing, not ordinary wandering.");
                        }
                    }
                    // A DvergrAllies worker out on its job is not a stray. See IsWorkingAndFed.
                    if (IsWorkingAndFed(zdo)) { LastSeen[id] = at; continue; }

                    // Measured against the PEN, which is the whole point of the change: one outline for
                    // the whole site instead of one remembered spot per animal. An animal inside it is
                    // doing nothing wrong, however far it has walked from where it stood last visit.
                    // Reported as distance OUTSIDE rather than distance from the stone - for a 40m-long
                    // pen those are wildly different numbers, and only the first one is a problem.
                    float strayed = _pen.HowFarOutside(at);
                    if (strayed <= StrayTolerance) { LastSeen[id] = at; continue; }

                    // Only searched once we know it is actually moving - the search walks rings looking
                    // for clear ground and there is no reason to pay for it on an animal that is fine.
                    Vector3 home = FindReturnSpot(id);

                    // Recorded as the DESTINATION rather than as `at` - otherwise the pin's own teleport
                    // is the fastest thing on the site and every correction would report itself as a jump.
                    LastSeen[id] = home;
                    if (strayed > furthest)
                    {
                        furthest = strayed;
                        // Named because "an animal strayed 58m" reads very differently depending on
                        // whether it is a penned boar or a wild wolf that merely happens to be tameable
                        // and was passing the site - and this class cannot tell those apart by design.
                        GameObject p = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
                        furthestName = p != null ? p.name : "?";
                    }

                    // The live instance first, then the ZDO. ZSyncTransform copies the owner's transform
                    // into the ZDO every frame, so writing only the ZDO would be overwritten on the next
                    // frame by an instance that is still standing in the wrong place.
                    ZNetView view = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(zdo) : null;
                    if (view != null)
                    {
                        view.transform.position = home;

                        // THE TRANSFORM ALONE IS NOT ENOUGH, and believing it was is why the first
                        // version of this pin logged successful restores that never happened - the same
                        // animal came back reported at the identical distance, to a tenth of a metre,
                        // check after check. Valheim creatures are non-kinematic rigidbodies with
                        // interpolation on: Unity drives the transform FROM the body, so assigning
                        // transform.position is silently reverted on the next physics step. Writing
                        // Rigidbody.position is the actual teleport.
                        Rigidbody body = view.GetComponentInChildren<Rigidbody>();
                        if (body != null)
                        {
                            body.position = home;

                            // Kill the momentum too. A boar that spent the visit shoving into a fence is
                            // still travelling; put back without this it simply resumes pushing from
                            // where it was, and arrives at the same place again a little faster.
                            if (!body.isKinematic)
                            {
                                body.velocity = Vector3.zero;
                                body.angularVelocity = Vector3.zero;
                            }
                        }
                    }

                    zdo.SetPosition(home);
                    moved++;
                }

                // Logged at Info even when quiet, because this number IS the evidence for the drift the
                // pin exists to correct: a steady non-zero count means animals really are trying to leave
                // and are being put back, and a permanent zero means the problem has gone away by itself.
                if (moved > 0)
                    Plugin.Log.LogInfo($"AwayFromHome: {moved} of {Tracked.Count} animal(s) had {what} and were walked back to the stone (furthest was a {furthestName} at {furthest:0.0}m).");
                else if (!quiet && Configuration.verboseLogging.Value)
                    Plugin.Log.LogInfo($"AwayFromHome: all {Tracked.Count} animal(s) were where they belong - nothing to put back.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: putting animals back failed (non-fatal). Reason: {ex}");
            }
        }

        // DVERGRALLIES WORKERS (1.0.16). DvergrAllies 1.1.0 gives a tamed Dvergr a job (guard, woodcutter,
        // miner, fisher, hunter) stored as an int on its own ZDO, and its work post can be 40-60m from the
        // stone. DvergrTameable is a Tameable, so the leash treated every one of them as a penned animal and
        // carried it back to the stone every ReclaimIntervalSeconds - no job could get done at a kept site.
        //
        // EXEMPT ONLY WHILE FED, and that half is the point. The stone's feeder only serves tames inside the
        // pen's range (KeeperFeeder.FeedRange), so a worker exempted outright would go hungry at its post and
        // never be served. A HUNGRY worker therefore stays on the leash: it is walked back to the stone, the
        // feeder serves it there, and once fed it is exempt again and its own job walks it back to work.
        // Hunger is the feeder's own ZDO arithmetic, so the two can never disagree about it.
        //
        // Read by key, not by reference: neither mod depends on the other. The key and the values are
        // DvergrAllies' (DESIGN.md, ZDO keys): 0 none, 1 follow, 2 stay, 3 and up are jobs. Follow and stay
        // keep the old leash behaviour. The freeze while a site loads (HoldStill) still applies to workers.
        private const string DvergrJobKey = "dvergr_job";
        private const int DvergrFirstJob = 3;

        private static bool IsWorkingAndFed(ZDO zdo)
        {
            if (zdo.GetInt(DvergrJobKey, 0) < DvergrFirstJob) return false;

            Tameable tame = null;
            ZNetView view = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(zdo) : null;
            if (view != null) tame = view.GetComponent<Tameable>();
            if (tame == null && ZNetScene.instance != null)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                if (prefab != null) tame = prefab.GetComponent<Tameable>();
            }
            if (tame == null) return false;   // cannot tell whether it is fed - leash it, the old behaviour

            return !KeeperFeeder.IsHungryByZdo(zdo, tame);
        }

        /// <summary>Drops the site without moving anything - for a teardown that is not a normal release.</summary>
        public static void Forget() => Tracked.Clear();
    }
}
