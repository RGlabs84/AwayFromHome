using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // MAKES SMELTERS ACTUALLY SMELT ON AN EMPTY DEDICATED SERVER.
    //
    // THE WALL THIS EXISTS TO GET AROUND. Valheim's dedicated server FREEZES THE WORLD CLOCK when nobody
    // is connected. ZNet.UpdateNetTime, verbatim in effect:
    //
    //     if (IsServer()) { if (GetNrOfPlayers() <= 0) return; m_netTime += dt; return; }
    //     m_netTime += dt;
    //
    // Everything Smelter does is measured against that clock - Smelter.GetDeltaTime is
    // ZNet.GetTime() - ZDOVars.s_startTime - so on an empty server the delta is permanently ZERO and no
    // smelter, kiln, blast furnace, spinning wheel or windmill advances by a single second. Ownership
    // makes no difference. Holding the site longer makes no difference. This is the real reason the mod's
    // headline feature did not work, and it hid for so long because TAMING kept climbing the whole time:
    // Tameable counts down on real frame time, so animals advanced while production sat frozen, which
    // looks like a keeper bug and is not one.
    //
    // WHAT THIS DOES INSTEAD OF PATCHING THE CLOCK. Advancing m_netTime globally would work, but it would
    // run day/night for the entire server with nobody in it, which is exactly what Valheim froze it to
    // prevent. So nothing global is touched. Each production piece gets its OWN real-time stamp, and at
    // the start of a visit its s_startTime is rewound by however much world time failed to pass. Vanilla's
    // UpdateSmelter then runs completely unmodified and does its own arithmetic - including its 3600s
    // cap, which is deliberately left in force rather than worked around.
    //
    // WHY THE CORRECTION IS A SUBTRACTION AND NOT AN ASSIGNMENT. credit = realElapsed - whatVanillaWill-
    // AlreadyCredit. When players ARE online the clock runs normally, vanilla's own delta already equals
    // the real elapsed time, and the credit computes to zero all by itself. That means this needs no
    // "are we empty" test and cannot double-count across a session where players came and went.
    //
    // Scoped to Smelter only. Fermenter also keys off s_startTime and mead would have the same problem,
    // but a fermenter measures in in-game DAYS and crediting it correctly is a separate piece of work
    // rather than a line to sneak in here.
    public static class ProductionCatchUp
    {
        // Our own stamp, in REAL UTC ticks, kept on the piece itself so it survives unloads and restarts.
        // It cannot be derived from anything vanilla stores, because every vanilla timestamp is in the
        // very clock that is not running.
        private const string LastTendKey = "afh_lastTend";

        // Vanilla's own ceiling in UpdateSmelter. Matched rather than chosen: crediting more than the
        // game itself would ever process in one go is how you turn a fix into an exploit.
        private const double MaxCreditSeconds = 3600d;

        private static readonly List<ZDO> Scratch = new List<ZDO>();
        private static readonly Dictionary<int, bool> SmelterByPrefab = new Dictionary<int, bool>();

        private static bool IsProducer(ZDO zdo)
        {
            int prefab = zdo.GetPrefab();
            if (SmelterByPrefab.TryGetValue(prefab, out bool known)) return known;

            bool producer = false;
            try
            {
                GameObject go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
                producer = go != null && go.GetComponent<Smelter>() != null;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: could not tell whether a prefab was a producer (treated as not). Reason: {ex}");
            }

            SmelterByPrefab[prefab] = producer;
            return producer;
        }

        /// <summary>1.0.19: stations whose start time was repaired (negative or in the future); read by the server smoke.</summary>
        internal static int Repaired;

        /// <summary>Called ONCE per visit, after the claim - never during the hold, or it would double-count.</summary>
        public static void Credit(Vector3 pos, int ring)
        {
            if (!Configuration.creditOfflineProduction.Value) return;
            if (ZDOMan.instance == null || ZNet.instance == null || ZoneSystem.instance == null) return;

            try
            {
                Scratch.Clear();
                ZoneCompat.FindSector(ZoneSystem.GetZone(pos), ring, 0, Scratch);

                long myId = ZDOMan.GetSessionID();
                long nowReal = DateTime.UtcNow.Ticks;
                DateTime nowNet = ZNet.instance.GetTime();

                int credited = 0;
                double biggest = 0d;

                foreach (ZDO zdo in Scratch)
                {
                    // 1.0.19: one station per try. Until 1.0.18 the try wrapped the whole loop, so one station that threw ended
                    // the credit for every station after it at the site.
                    try
                    {
                        if (zdo == null || !zdo.Persistent) continue;
                        if (!IsProducer(zdo)) continue;

                        // Writing s_startTime on a ZDO we do not own would be both rude and pointless - the
                        // owner's own instance would overwrite it.
                        if (zdo.GetOwner() != myId) continue;

                        long lastTend = zdo.GetLong(LastTendKey, 0L);
                        zdo.Set(LastTendKey, nowReal);

                        long startTicks = zdo.GetLong(ZDOVars.s_startTime, nowNet.Ticks);

                        // 1.0.19, THE REPAIR. Vanilla's Smelter.GetDeltaTime does new DateTime(s_startTime) (Smelter.cs:377, 1.0.32)
                        // and only then resets it to now (:379), so a negative start time throws on every update and the station
                        // never produces again. 1.0.0-1.0.18 could write one (see the clamp below); a clock reset or a restored
                        // world can leave one in the FUTURE, which vanilla would read as negative time. Either is set to now and
                        // credited nothing, and the station runs again from its next update.
                        if (startTicks < 0L || startTicks > nowNet.Ticks)
                        {
                            zdo.Set(ZDOVars.s_startTime, nowNet.Ticks);
                            Repaired++;
                            Vector3 at = zdo.GetPosition();
                            Plugin.Log.LogWarning($"AwayFromHome: repaired a stuck station at ({at.x:0}, {at.z:0}): its start time was " +
                                                  $"{(startTicks < 0L ? "before the world began" : "in the future")}, so it could not run; it runs again now, with no catch-up this time.");
                            continue;
                        }

                        // First time we have ever seen this piece. We have no idea how long it has been
                        // sitting there, and inventing a number would hand out free production on the first
                        // visit after installing the mod. Start the clock and credit nothing.
                        if (lastTend <= 0L) continue;

                        double realElapsed = (nowReal - lastTend) / (double)TimeSpan.TicksPerSecond;
                        if (realElapsed <= 1d) continue;

                        double vanillaDelta = (nowNet - new DateTime(startTicks)).TotalSeconds;

                        double credit = realElapsed - vanillaDelta;
                        if (credit <= 1d) continue;                    // clock ran fine - players were on
                        if (credit > MaxCreditSeconds) credit = MaxCreditSeconds;

                        // 1.0.19, THE CLAMP. The world's clock (ZNet.GetTime, ZNet.cs:2812-2815) starts at 0 with the world, so on a
                        // young world a rewind longer than the world is old put s_startTime below 0 and broke the station for good
                        // (the repair above). Never rewind past the world's start.
                        double age = startTicks / (double)TimeSpan.TicksPerSecond;
                        if (credit > age) credit = age;
                        if (credit <= 1d) continue;

                        // Rewind the clock THIS PIECE sees. GetDeltaTime is (now - s_startTime), so moving
                        // s_startTime back by `credit` makes vanilla's own next tick see the full elapsed
                        // real time and process it with its own rules.
                        zdo.Set(ZDOVars.s_startTime, Math.Max(0L, startTicks - (long)(credit * TimeSpan.TicksPerSecond)));

                        credited++;
                        if (credit > biggest) biggest = credit;
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogError($"AwayFromHome: crediting one station's production time failed (non-fatal; the others are still credited). Reason: {ex}");
                    }
                }

                if (credited > 0 && Configuration.verboseLogging.Value)
                {
                    Plugin.Log.LogInfo(
                        $"AwayFromHome: gave {credited} smelter/kiln the time the world clock owed them " +
                        $"(up to {biggest / 60d:0.0} min) - a dedicated server freezes its clock while empty, " +
                        "so without this they would never advance at all.");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: crediting production time failed (non-fatal, production simply will not catch up). Reason: {ex}");
            }
        }
    }
}
