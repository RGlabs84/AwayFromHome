using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AwayFromHome
{
    // The rotation: visits each registered site in turn, loads it, claims it, holds it long enough for
    // production to drain and a few real animal ticks to land, then releases it and moves on. Holding N
    // sites at once is N x one extra player's streaming cost - the wrong shape - so only ONE site is ever
    // anchored at a time (AwayFromHome.md, "Many pens").
    public static class KeeperManager
    {
        private const int SettledPolls = 6;          // consecutive 0.25s polls of a stable, ready area
        private const float PollInterval = 0.25f;
        // Safety margin under Smelter's real 3600s-per-gap forfeiture (see the decompile notes on
        // Smelter.UpdateSmelter/GetDeltaTime): a full rotation slower than this risks a smelter losing
        // production between visits even while the keeper is faithfully running the whole time.
        private const float SmelterSafeCycleSeconds = 3300f;

        private static Coroutine _routine;
        private static volatile bool _wantRunning;
        private static float _lastCycleWarnAt = float.NegativeInfinity;
        private static bool _saidStandingDown;
        private static float _lastCapWarnAt = float.NegativeInfinity;
        // Per site, not one float for all of them: two over-cap stones should each be named, not the
        // first one silencing the second for ten minutes.
        private static readonly Dictionary<ZDOID, float> ObjectCapWarnedAt = new Dictionary<ZDOID, float>();
        private const float ObjectCapWarnInterval = 600f;

        public static ZDOID ActiveSiteId { get; private set; } = ZDOID.None;
        public static string ActiveSiteLabel { get; private set; }
        public static string ActiveSiteOwner { get; private set; }
        public static string ActivePhase { get; private set; } = "Idle";

        public static void Start()
        {
            if (_routine != null) return;
            _wantRunning = true;
            _routine = Plugin.Instance.StartCoroutine(Loop());
            Plugin.Log.LogInfo("AwayFromHome: keeper started.");
        }

        // StopCoroutine does NOT dispose the iterator's `finally` - it only unschedules it (the exact bug
        // ZoneAnchor.md's Lifecycle rule 1 documents TortalPortal shipping once). Teardown is therefore an
        // explicit, idempotent method called here directly, not left to a `finally` that a stop request
        // might never actually run.
        public static void Stop()
        {
            _wantRunning = false;
            if (_routine != null)
            {
                Plugin.Instance.StopCoroutine(_routine);
                _routine = null;
            }
            TearDownActiveSite();
            ObjectCapWarnedAt.Clear();
            Plugin.Log.LogInfo("AwayFromHome: keeper stopped.");
        }

        private static void TearDownActiveSite()
        {
            // FIRST, before the anchor is dropped. Once ZoneAnchor.Clear() runs the zone begins unloading
            // and the live instances go with it, so this is the last moment a drifted animal can be moved
            // by its transform rather than only by its ZDO. Living here rather than in HoldSite's finally
            // means the keeper being STOPPED mid-visit - a server shutting down, the mod being switched
            // off - also puts the animals back instead of leaving them wherever they had wandered to.
            LivestockPin.RestoreAndClear();

            // AFTER the sweep and unconditionally. On the normal path the animals were already released
            // once the site was confirmed built, so this does nothing. It matters on every OTHER path -
            // a keeper stopped mid-settle, a settle that timed out, an exception unwinding HoldSite -
            // where animals are still held and must not be left that way. Putting it after
            // RestoreAndClear means a stray is carried home while nothing can drive it back out.
            LivestockPin.Release();

            ZoneAnchor.Clear();
            if (IsRemoteClient()) SectorSubscription.Release();
            ActiveSiteId = ZDOID.None;
            ActiveSiteLabel = null;
            ActiveSiteOwner = null;
            ActivePhase = "Idle";
        }

        private static bool IsRemoteClient()
        {
            // Host and singleplayer already hold every ZDO - only a pure client of someone else's
            // dedicated server needs the sector subscription to reach a site it is not standing near.
            return ZNet.instance != null && !ZNet.instance.IsServer();
        }

        private static IEnumerator Loop()
        {
            while (_wantRunning)
            {
                if (!Configuration.enabled.Value || ZNet.instance == null)
                {
                    yield return new WaitForSeconds(2f);
                    continue;
                }

                // ONLY THE SERVER TENDS. This mod is mandatory server-side already (an unresolvable
                // prefab hash makes the server DestroyZDO the stone permanently - see KeeperStone's
                // header), so the server is always present, always running this loop, and always tending
                // every site. A client that also tended its own sites was therefore never adding reach,
                // only a second worker on ground the server already had, and the v1.0.0 test showed both
                // costs of that plainly:
                //
                //   * Ownership tug-of-war. Server and client each claimed the same site's ZDOs from the
                //     other, so the area never held still and the settle check timed out - "did not
                //     settle within 20s" fired repeatedly, and hardest when there was exactly ONE site
                //     and the two rotations therefore overlapped constantly.
                //   * A flood of vanilla NullReferenceExceptions in TerrainComp.Load, each preceded by
                //     "Terrain compiler could not find hmap". Anchoring a remote zone client-side pulls
                //     that zone's terrain-modification ZDOs to a client with no Heightmap generated for
                //     them yet, and vanilla TerrainComp.Load does not guard against it. Not our code, so
                //     not ours to fix - but ours to stop causing.
                //
                // Snapshotted with ToList(): this foreach holds site N across many yield returns (up to
                // SettleTimeoutSeconds + DwellSeconds each) while a new site index can arrive at any time
                // (another player adding/removing a site, or just the admin menu polling every OnGUI
                // frame). GetAllKnownSites() returns its own live decode cache - iterating THAT directly
                // across a yield would throw "Collection was modified" the instant a publish landed
                // mid-rotation, an uncaught exception that would wedge the keeper for the rest of the
                // session (see Loop()'s own `_routine = null`, which a mid-iteration throw would skip).
                if (!ZNet.instance.IsServer())
                {
                    // Said once per session, not once per poll: this is the normal, correct state for
                    // every player on a dedicated server, not a fault worth repeating into the log.
                    if (!_saidStandingDown)
                    {
                        _saidStandingDown = true;
                        Plugin.Log.LogInfo("AwayFromHome: connected to a server, so the keeper is standing down here - the server tends every site, including yours.");
                    }
                    TearDownActiveSite();
                    yield return new WaitForSeconds(5f);
                    continue;
                }
                _saidStandingDown = false;   // re-armed for the next world, which may be a local one

                IReadOnlyList<SiteRecord> sites = null;
                try
                {
                    // Refreshed against the CURRENT peer list, one rotation before the cap reads it, so an
                    // admin promoted or demoted since the last lap is answered correctly on this one.
                    List<SiteRecord> all = SiteRegistry.GetAllKnownSites().ToList();
                    AdminSites.Refresh(all);
                    sites = ApplyPerPlayerCap(all);
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError($"AwayFromHome: reading the site list failed (non-fatal). Reason: {ex}");
                }

                if (sites == null)
                {
                    yield return new WaitForSeconds(5f);
                    continue;
                }

                if (sites.Count == 0)
                {
                    yield return new WaitForSeconds(5f);
                    continue;
                }

                WarnIfCycleUnsafe(sites.Count);

                float lapStarted = Time.realtimeSinceStartup;

                foreach (SiteRecord site in sites)
                {
                    if (!_wantRunning || !Configuration.enabled.Value) break;
                    yield return HoldSite(site);
                }

                // PACE THE LAP. Without this the rotation runs flat out: three sites at the old 25s dwell
                // completed a full lap in about 84 seconds, so every site was loaded and unloaded roughly
                // once a minute, all day. Each of those cycles destroys and rebuilds the site's objects
                // and re-seats its creatures from saved positions - and a boar standing against a fence
                // only has to be resolved onto the wrong side of it once. Penned animals were escaping.
                //
                // Nothing needs that cadence. Smelters only need the cycle under their ~1 hour
                // forfeiture window, and animals need loaded wall-clock TIME, which longer dwells give
                // just as well with a fraction of the load/unload churn.
                float lapTook = Time.realtimeSinceStartup - lapStarted;
                float rest = Configuration.minimumCycleSeconds.Value - lapTook;
                if (rest > 0f)
                {
                    if (Configuration.verboseLogging.Value)
                        Plugin.Log.LogInfo($"AwayFromHome: rotation finished in {lapTook:0}s; resting {rest:0}s to keep the cycle at {Configuration.minimumCycleSeconds.Value:0}s and spare the sites needless load/unload churn.");

                    // In slices, so a stop request or a newly-placed stone is noticed promptly rather
                    // than after a potentially ten-minute sleep.
                    float wakeAt = Time.realtimeSinceStartup + rest;
                    while (Time.realtimeSinceStartup < wakeAt && _wantRunning && Configuration.enabled.Value)
                        yield return new WaitForSeconds(1f);
                }
            }
            _routine = null;
        }

        // The binding half of MaxSitesPerPlayer. The hammer already refuses to place past the limit, but
        // that check runs on the player's own machine and a client can be running anything, so the server
        // independently tends only this many stones per character. Nothing is destroyed - an over-limit
        // stone still stands, still shows in the admin list, and starts being tended again the moment the
        // player knocks an older one down or an admin raises the cap. Choosing which ones count by ZDOID.ID
        // ascending keeps it OLDEST-FIRST and, more importantly, STABLE: a cap enforced in a shifting order
        // would rotate the penalty around a player's sites instead of applying it to the ones they added
        // past the line.
        private static IReadOnlyList<SiteRecord> ApplyPerPlayerCap(List<SiteRecord> sites)
        {
            int max = Configuration.maxSitesPerPlayer.Value;
            if (max <= 0 || sites.Count == 0) return sites;

            var kept = new List<SiteRecord>(sites.Count);
            var capped = new List<SiteRecord>(sites.Count);
            int dropped = 0;

            foreach (SiteRecord site in sites)
            {
                // OwnerId 0 means the creator was never stamped (a stone spawned by a world editor or a
                // console `spawn`). Grouping those together would cap every unowned stone on the server as
                // if one player owned them all, so they are exempt rather than lumped.
                //
                // Admin-owned stones are exempt for a stated reason: an admin is the person who SETS this
                // economy, and the cap's whole purpose is stopping one player lengthening the rotation for
                // everyone else - which is not a thing the server's own operator needs protecting from.
                // The exemption is separated out BEFORE the grouping rather than filtered after it, so an
                // admin's stones do not occupy slots in their own count and push their non-exempt ones
                // over the line. See AdminSites for why this cannot just ask Configuration.IsAdmin here.
                if (site.OwnerId == 0L || AdminSites.IsAdminOwned(site.Id, site.OwnerId)) kept.Add(site);
                else capped.Add(site);
            }

            foreach (var byOwner in capped.GroupBy(s => s.OwnerId))
            {
                var ordered = byOwner.OrderBy(s => s.Id.ID).ToList();
                kept.AddRange(ordered.Take(max));
                dropped += Mathf.Max(0, ordered.Count - max);
            }

            if (dropped > 0 && Time.realtimeSinceStartup - _lastCapWarnAt > 600f)
            {
                _lastCapWarnAt = Time.realtimeSinceStartup;
                Plugin.Log.LogWarning($"AwayFromHome: {dropped} Keeper Stone(s) are past the per-player limit of {max} and are not being tended. They are still standing - raise MaxSitesPerPlayer or have the owner remove the extras.");
            }

            return kept;
        }

        private static void WarnIfCycleUnsafe(int siteCount)
        {
            // The pacing rest is part of the cycle, so a generous MinimumCycleSeconds can push a
            // perfectly modest site list over the smelter window on its own. Whichever of the two
            // dominates IS the cycle time.
            float workTime = siteCount * (Configuration.dwellSeconds.Value + Configuration.settleTimeoutSeconds.Value * 0.25f);
            float estimatedCycle = Mathf.Max(workTime, Configuration.minimumCycleSeconds.Value);
            if (estimatedCycle <= SmelterSafeCycleSeconds) return;
            // Once every ~10 minutes at most - this is a standing configuration problem, not a per-visit
            // event, and it should not spam the log every rotation.
            if (Time.realtimeSinceStartup - _lastCycleWarnAt < 600f) return;
            _lastCycleWarnAt = Time.realtimeSinceStartup;
            Plugin.Log.LogWarning(
                $"AwayFromHome: with {siteCount} site(s) at {Configuration.dwellSeconds.Value:0}s dwell each and a {Configuration.minimumCycleSeconds.Value:0}s minimum cycle, a full rotation takes roughly {estimatedCycle:0}s - over the ~1 hour a vanilla smelter/kiln can catch up in one gap. Any site with production buildings may lose progress between visits. Lower DwellSeconds or MinimumCycleSeconds (whichever is larger here), or split sites across a second keeper install, to bring the cycle under ~55 minutes.");
        }

        // WHAT "READY" MEANS, and it is not what an earlier build of this mod meant by it. The old gate was
        //
        //     count > 0 && count == lastCount && ZNetScene.IsAreaReady(pos) && !HaveQueuedRebuild(...)
        //
        // and only its LAST term had a ground-truth answer. The other three all asked the local ZDOMan
        // about its own contents: a bare count with no notion of what the count should be, a stability
        // test that cannot tell settled from stalled, and IsAreaReady - which reads like the real check
        // and is vacuously true over a sector that is missing things, because it only verifies that
        // everything it KNOWS about was built. SiteCensus's header has the decompile and the full
        // argument. The upshot was that terrain, the one thing a machine generates for itself, was the
        // only thing genuinely being waited on, while the player's build - which has to come off the
        // disk - was not being waited on at all. Hence boars in a field, walking through where a fence
        // had not been instantiated yet.
        //
        // Three of the four terms are now absolute:
        //   ZonesLoaded  - EVERY zone in the ring, not vanilla's centre-only test. PokeZones builds one
        //                  zone per 0.25s poll, so a Ring 1 site needs 2.25s of them; the settle streak
        //                  used to be able to finish in 1.5s, before the ring existed.
        //   Unbuilt == 0 - every resolvable object in the FULL ring instantiated, not vanilla's
        //                  hardcoded 3x3 (which left 16 of 25 zones unexamined at Ring 2).
        //   MeetsMark    - the site is as big as it was last visit. The one test that can say "the pen
        //                  is not here" rather than "nothing is happening".
        //
        // Not an iterator - a plain method, so it is free to try/catch around calls an iterator's own
        // try/finally (no catch, by the yield-in-try-catch restriction) cannot guard directly. A vanilla
        // call throwing (e.g. mid-teardown, world unloading under us) would otherwise escape HoldSite
        // entirely - which is worse than a single missed settle poll, because it would unwind past
        // Loop()'s own `_routine = null` and leave the keeper permanently wedged for the rest of the
        // session. Fails safe: any exception here reads as "not ready yet", never as "ready".
        private static bool IsSiteReady(Vector3 pos, int mark, int lastTotal, out SiteCensus.Result census)
        {
            try
            {
                census = SiteCensus.Take(pos, ZoneAnchor.Ring);
                return census.Valid &&
                       census.Total > 0 &&
                       census.Total == lastTotal &&
                       census.ZonesLoaded &&
                       census.Unbuilt == 0 &&
                       census.MeetsMark(mark) &&
                       !Heightmap.HaveQueuedRebuild(pos, Configuration.settleRadius.Value);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: checking whether a site had settled failed (non-fatal, treated as not-ready). Reason: {ex}");
                census = default;
                return false;
            }
        }

        // Split out of IsSiteReady so the failure report can name this term too. Guarded for the same
        // reason IsSiteReady is: it runs from a coroutine that cannot catch around a yield, and a
        // heightmap query during teardown must not be allowed to unwind the keeper. Unknown reads as
        // "not rebuilding", because this is only ever used to describe a failure, never to permit one.
        private static bool TerrainStillRebuilding(Vector3 pos)
        {
            try { return Heightmap.HaveQueuedRebuild(pos, Configuration.settleRadius.Value); }
            catch { return false; }
        }

        // THE HARD GUARD ON THE SIZE OF A VISIT, ported from LetItGrow 0.2.8 (libs-Tools/IMPLEMENTATIONS/
        // ZoneAnchor.md, addendum 2026-09-14). Holding a site instantiates EVERY object in its ring and
        // destroys them all again when the visit ends, and Unity does not hand all of that memory back -
        // what it retains per instantiate/destroy cycle is still unpinned (the 2026-09-05 audit), but the
        // lever is the volume of churn, and the ring is otherwise fed blind. One LetItGrow farm at 39,354
        // stacked mushrooms cost the Wonderland server ~1 GB of RSS per visit and an OOM kill a night with
        // nobody online. A Keeper Stone's ring is ~1,400 objects today, and nothing stops a player raising
        // a 20,000-piece base around one - at which point this keeper would pay the same bill.
        //
        // So the ring is COUNTED before anything is loaded - straight off the ZDO table, the same
        // FindSectorObjects call the census makes, nothing instantiated - and a site over the cap is
        // refused. It stays in the rotation and is re-counted every lap, so it resumes the moment the
        // site is trimmed or the cap raised. A count that could not be taken (-1) tends as before rather
        // than refusing blind: the cap is a guard against a known cost, not a reason to stop working when
        // the question cannot be asked.
        private static bool UnderObjectCap(SiteRecord site, out int objects)
        {
            objects = SiteCensus.CountRingObjects(site.Pos, ZoneAnchor.Ring);
            int cap = Configuration.maxObjectsPerSite.Value;
            if (objects <= cap)
            {
                ObjectCapWarnedAt.Remove(site.Id);
                return true;
            }

            float now = Time.realtimeSinceStartup;
            if (!ObjectCapWarnedAt.TryGetValue(site.Id, out float warnedAt) || now - warnedAt >= ObjectCapWarnInterval)
            {
                ObjectCapWarnedAt[site.Id] = now;
                float lapSeconds = Mathf.Max(Configuration.minimumCycleSeconds.Value, 60f);
                Plugin.Log.LogWarning(
                    $"AwayFromHome: NOT tending the stone at {site.Label} - its zones hold {objects} objects (cap {cap}, MaxObjectsPerSite). " +
                    $"Tending it would instantiate all of them ~{Mathf.RoundToInt(3600f / lapSeconds)}x/hour and the server cannot afford that. " +
                    "Trim the site (or, if a LetItGrow field stacked up inside this ring, 'letitgrow purge' it as an admin standing there) or raise the cap; it is re-counted every lap. Reported at most every 10 minutes.");
            }
            return false;
        }

        private static IEnumerator HoldSite(SiteRecord site)
        {
            // Before the anchor, not after: the count is the reason NOT to set it.
            if (!UnderObjectCap(site, out _)) yield break;

            // The seal: refused (and logged) when LetItGrow's keeper already holds this ground.
            if (!ZoneAnchor.Set(site.Pos)) yield break;
            ActiveSiteId = site.Id;
            ActiveSiteLabel = site.Label;
            ActiveSiteOwner = string.IsNullOrEmpty(site.OwnerName) ? "unknown" : site.OwnerName;
            ActivePhase = "Loading";
            bool remote = IsRemoteClient();

            try
            {
                if (remote) SectorSubscription.Renew(site.Pos);
                float nextRenew = Time.realtimeSinceStartup + SectorSubscription.RenewSeconds;

                float deadline = Time.realtimeSinceStartup + Configuration.settleTimeoutSeconds.Value;
                int settledStreak = 0;
                int lastTotal = -1;
                int prevTotal = -1;
                int mark = SiteCensus.ReadMark(site.Id);
                SiteCensus.Result census = default;
                bool lastPollStable = false;

                while (Time.realtimeSinceStartup < deadline)
                {
                    if (ZNet.instance == null || ZoneSystem.instance == null || ZDOMan.instance == null || ZNetScene.instance == null)
                    {
                        yield return null;
                        continue;
                    }

                    ZoneAnchor.PokeZones();
                    if (remote && Time.realtimeSinceStartup >= nextRenew)
                    {
                        SectorSubscription.Renew(site.Pos);
                        nextRenew = Time.realtimeSinceStartup + SectorSubscription.RenewSeconds;
                    }

                    // BEFORE the readiness test, on every poll, for the whole load. Animals instantiate
                    // progressively alongside everything else, so waiting until the site is ready to
                    // hold them still would hold them still exactly when it no longer matters - the
                    // ones worth catching are the ones that came up while their pen had not.
                    LivestockPin.HoldStill(site.Pos, ZoneAnchor.Ring);

                    bool ready = IsSiteReady(site.Pos, mark, lastTotal, out census);
                    lastPollStable = census.Valid && census.Total > 0 && census.Total == lastTotal;
                    // Kept for the failure report only. lastTotal is overwritten on the very next line,
                    // so by the time anything downstream reads it, it always equals census.Total and can
                    // never show the movement that is the whole point of reporting it.
                    prevTotal = lastTotal;
                    lastTotal = census.Total;

                    settledStreak = ready ? settledStreak + 1 : 0;
                    if (settledStreak >= SettledPolls) break;

                    yield return new WaitForSeconds(PollInterval);
                }

                bool settled = settledStreak >= SettledPolls;
                if (!settled)
                {
                    // A SITE THAT SHRANK, not a site that failed to load. Everything about the place is
                    // up - every zone built, every object instantiated, the count holding still - and
                    // the only failing term is that there is less here than the mark remembers. That is
                    // a player having taken a pen down, and refusing to tend the site forever over it
                    // would be the mark outliving the build it was describing. Costs one wasted visit.
                    //
                    // The stone has to be OURS before the mark can be written, and here - before the claim
                    // pass, which only a good settle reaches - it usually is not. Until 1.0.11 this write
                    // was made unconditionally and WriteMark refused it in silence whenever the stone's
                    // owner was not this session, which after a server restart is every stone (the
                    // session id is new, every old owner id is dead): the mark stayed put, the next visit
                    // failed the same term, and a site that had merely shrunk was never tended again in
                    // that instance. Wonderland, 2026-09-14: 52 "taking that as a rebuild" lines in one
                    // instance, 312 all-time, one stone, zero visits that got past this point. So the
                    // stone is claimed first - from nobody or an abandoned owner only, same rule as the
                    // claim pass - and the log says which of the two things actually happened.
                    if (census.Valid && lastPollStable && census.ZonesLoaded && census.Unbuilt == 0 && !census.MeetsMark(mark))
                    {
                        bool recorded = OwnershipClaim.ClaimStone(site.Id) && SiteCensus.WriteMark(site.Id, census.Pieces);
                        if (recorded)
                            Plugin.Log.LogInfo($"AwayFromHome: the stone at {site.Label} is fully loaded but smaller than it was ({census.Describe(mark)}) - taking that as a rebuild and remembering the new size.");
                        else
                            Plugin.Log.LogWarning($"AwayFromHome: the stone at {site.Label} is fully loaded but smaller than it was ({census.Describe(mark)}) - taking that as a rebuild, but the new size could NOT be recorded (most likely the stone is owned by a connected player); it will be tried again next rotation.");
                    }
                    else
                    {
                        // Always, not only when verbose, and carrying the census. The old line said only
                        // "did not settle" - which of the conditions was holding it up was exactly the
                        // information nobody had, and answering it from a log beats a flight out to the
                        // pen. A site skipped every rotation is a real fault and should be visible.
                        //
                        // THE CENSUS ALONE DOES NOT ANSWER IT. IsSiteReady gates on six terms and
                        // Describe covers four, so a site blocked on either of the other two logged as
                        // "8 piece(s) of an expected 8, 0 not yet instantiated, zones all loaded" - every
                        // stated term satisfied, no stated reason for the failure, and a message that
                        // reads like a bug in the gate rather than the gate doing its job. The two
                        // missing terms are the ones the census cannot see: whether the object count is
                        // HOLDING STILL (anything spawning, despawning or being dropped in the ring keeps
                        // it moving - the usual culprit, and benign), and whether the terrain still has a
                        // queued rebuild.
                        string blockedOn = lastPollStable
                            ? (TerrainStillRebuilding(site.Pos) ? "terrain still has a queued rebuild" : "no single term - it never held still long enough for the streak")
                            : $"the object count was still moving ({prevTotal} -> {census.Total})";
                        Plugin.Log.LogWarning($"AwayFromHome: the stone at {site.Label} did not settle within {Configuration.settleTimeoutSeconds.Value:0}s ({census.Describe(mark)}; blocked on: {blockedOn}); skipping this pass, will retry next rotation.");
                    }
                    yield break; // finally below still tears the anchor down
                }

                ActivePhase = "Claiming";

                // BEFORE the claim, and the order genuinely matters. Snapshot decides whether an animal
                // has been moved by a PLAYER by asking who owns it, and the claim pass is about to make
                // the answer "the keeper" for everything it can take - including animals a player
                // re-penned and then logged off from. Claiming first would erase the only evidence that
                // the pen had moved, and the animal would be dragged back to a home it no longer has.
                //
                // Safe this late regardless: the site has already settled, so animals are standing on
                // real terrain rather than mid-fall through terrain that has not finished building.
                LivestockPin.Snapshot(site.Pos, ZoneAnchor.Ring, site.Id);

                ClaimResult first = OwnershipClaim.ClaimPass(site.Pos, ZoneAnchor.Ring);

                // After the claim (the stone is ours to write to) and before anything walks: the warning
                // Snapshot decided on goes onto the stone's readout, or comes off it once the herd is home.
                LivestockPin.RecordHerdVerdict(site.Id);

                // NOW, and not one poll sooner, is it safe for anything to walk. The site is confirmed
                // built, every animal's home has been read off the position it was actually left in
                // rather than wherever it had got to while its pen was still instantiating, and the
                // keeper owns them - so the AI that resumes here is AI the pin is already watching.
                LivestockPin.Release();

                // Recorded only on a good settle, and after the claim so the stone is ours to write to.
                // Written on every good settle rather than only when it grows: a build that legibly
                // shrank inside SiteCensus's tolerance then tracks downward on its own, with no wasted
                // visit and nothing for anyone to reset by hand.
                SiteCensus.WriteMark(site.Id, census.Pieces);

                // Once per visit and only here. This hands each producer the world time a frozen server
                // clock never gave it, and vanilla's UpdateSmelter spends it on its very next tick - so
                // it must run AFTER the claim (we can only write to what we own) and must NOT be repeated
                // during the hold, where it would credit the same interval over and over.
                ProductionCatchUp.Credit(site.Pos, ZoneAnchor.Ring);
                if (Configuration.verboseLogging.Value)
                {
                    Plugin.Log.LogInfo($"AwayFromHome: the stone at {site.Label} settled - {census.Describe(mark)}; claimed {first.Claimed} object(s){(first.HasSmelter ? " (includes a smelter/kiln)" : "")}.");
                }

                ActivePhase = "Holding";
                float holdDeadline = Time.realtimeSinceStartup + Configuration.dwellSeconds.Value;
                float nextClaim = Time.realtimeSinceStartup + Configuration.claimIntervalSeconds.Value;

                while (Time.realtimeSinceStartup < holdDeadline)
                {
                    ZoneAnchor.PokeZones();

                    if (remote && Time.realtimeSinceStartup >= nextRenew)
                    {
                        SectorSubscription.Renew(site.Pos);
                        nextRenew = Time.realtimeSinceStartup + SectorSubscription.RenewSeconds;
                    }

                    if (Time.realtimeSinceStartup >= nextClaim)
                    {
                        OwnershipClaim.ClaimPass(site.Pos, ZoneAnchor.Ring);

                        // Checked on the claim cadence rather than per-frame: an animal only strays over
                        // seconds, and a distance test per animal per frame would be pure waste. Doing it
                        // DURING the visit rather than only at release matters - an animal that gets out
                        // early would otherwise spend the entire visit loose, breeding with the wrong
                        // group or being eaten, and arrive home only in the last frame.
                        LivestockPin.EnforceLeash();

                        nextClaim = Time.realtimeSinceStartup + Configuration.claimIntervalSeconds.Value;
                    }

                    // Per-frame so every InvokeRepeating loop on the newly-owned instances (TamingUpdate,
                    // Procreate, UpdateSmelter, UpdateCooking) fires on its own natural vanilla cadence -
                    // Away From Home never calls those methods directly, it just gives them somewhere to
                    // run and somebody to run them for.
                    yield return null;
                }

                // Last thing while the site is still loaded and owned. Reporting the state of the very
                // things the mod claims to advance is what turns "the keeper visited" into "the keeper
                // achieved something" - diff two consecutive visits and the answer is in the log rather
                // than at the end of a flight out to the pen.
                SiteTelemetry.Report(site.Pos, ZoneAnchor.Ring, site.Label);
            }
            finally
            {
                TearDownActiveSite();
            }
        }
    }
}
