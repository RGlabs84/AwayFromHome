using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // What the debug log is FOR on this mod.
    //
    // Every other mod in this stable can be tested by looking at it. This one's entire promise is that
    // nothing is there to look at - so "the keeper visited the site" is not evidence that the keeper did
    // anything USEFUL, and until now that was all the log said. Confirming a boar was actually taming
    // meant flying out to the pen and reading a tooltip, which is exactly the trip the mod exists to make
    // unnecessary.
    //
    // This reports the state of the things the mod claims to advance, at the end of every visit, so two
    // consecutive visits can be diffed to answer "is this working" without leaving wherever you are.
    //
    // Only runs under VerboseLogging - it is a test instrument, not something to inflict on a live server.
    public static class SiteTelemetry
    {
        private static readonly List<ZDO> Scratch = new List<ZDO>();

        public static void Report(Vector3 pos, int ring, string siteLabel)
        {
            if (!Configuration.verboseLogging.Value) return;
            if (ZDOMan.instance == null || ZoneSystem.instance == null || ZNetScene.instance == null) return;

            try
            {
                Scratch.Clear();
                ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(pos), ring, 0, Scratch);

                var animals = new List<string>();
                var producers = new List<string>();

                foreach (ZDO zdo in Scratch)
                {
                    if (zdo == null || !zdo.Persistent) continue;

                    GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                    if (prefab == null) continue;

                    Tameable tameable = prefab.GetComponent<Tameable>();
                    if (tameable != null) { animals.Add(DescribeAnimal(zdo, prefab, tameable)); continue; }

                    if (prefab.GetComponent<Smelter>() != null) producers.Add(DescribeSmelter(zdo, prefab));
                }

                if (animals.Count == 0 && producers.Count == 0) return;

                Plugin.Log.LogInfo($"AwayFromHome: [{siteLabel}] end-of-visit state:");
                foreach (string line in animals) Plugin.Log.LogInfo("    " + line);
                foreach (string line in producers) Plugin.Log.LogInfo("    " + line);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: reporting site state failed (non-fatal, diagnostics only). Reason: {ex}");
            }
        }

        private static string DescribeAnimal(ZDO zdo, GameObject prefab, Tameable tameable)
        {
            bool tamed = zdo.GetBool(ZDOVars.s_tamed, false);
            if (tamed) return $"{prefab.name}: TAMED";

            // Counts DOWN from m_tamingTime. Absent until taming first progresses, so the default has to
            // be the full time or an untouched animal reads as finished.
            float total = Mathf.Max(1f, tameable.m_tamingTime);
            float left = zdo.GetFloat(ZDOVars.s_tameTimeLeft, total);
            float pct = Mathf.Clamp01(1f - left / total) * 100f;

            // THE FIELD THAT EXPLAINS A PEN STUCK AT 0%. Valheim gates taming on the creature being FED -
            // progress only advances while it is still full from a recent meal, so an animal with no food
            // it can reach sits at zero forever no matter how long the keeper holds the site. A pen at 0%
            // with "never fed" is a missing-food problem, not a keeper problem, and those two look
            // identical from the outside.
            // THE FIELD IS A LONG OF DateTime.Ticks, NOT A FLOAT. Reading it with GetFloat returns 0 and
            // makes every animal look like it has never eaten - including ones sitting at 33% tamed,
            // which is what exposed the mistake. Tameable.ResetFeedingTimer writes
            // ZNet.GetTime().Ticks via ZDO.Set(int, long), and IsHungry reads it back the same way.
            long fedTicks = zdo.GetLong(ZDOVars.s_tameLastFeeding, 0L);
            string fed;
            if (fedTicks <= 0L)
            {
                // Worded neutrally on purpose. This fires for ANY untamed creature in range, and most of
                // them are wild animals that happen to be wandering near a site - a wolf in the woods
                // behind the smelter is not a pen that needs restocking. Telling the reader to "put food
                // in the pen" for those was actively misleading. If it IS your livestock, "never fed"
                // says everything needed: taming cannot start until it eats.
                fed = "never fed - not taming (wild, or no food it can reach)";
            }
            else if (ZNet.instance == null)
            {
                fed = "fed at some point";
            }
            else
            {
                // Exactly Tameable.IsHungry's own arithmetic: hungry once more than m_fedDuration has
                // elapsed since the last meal, and taming only advances while NOT hungry - so a pen whose
                // animals are permanently hungry will crawl no matter how long the keeper holds it.
                double since = (ZNet.instance.GetTime() - new DateTime(fedTicks)).TotalSeconds;
                bool hungry = since > tameable.m_fedDuration;
                fed = hungry
                    ? $"HUNGRY (fed {since / 60d:0.0} min ago, goes hungry after {tameable.m_fedDuration / 60f:0.0}) - taming is stalled until it eats"
                    : $"fed {since / 60d:0.0} min ago, still full";
            }

            return $"{prefab.name}: taming {pct:0.0}% ({left / 60f:0.0} min of {total / 60f:0.0} left), {fed}";
        }

        private static string DescribeSmelter(ZDO zdo, GameObject prefab)
        {
            float fuel = zdo.GetFloat(ZDOVars.s_fuel, 0f);
            int queued = zdo.GetInt(ZDOVars.s_queued, 0);

            // s_bakeTimer IS THE PROGRESS FIELD. This was previously reported as s_accTime labelled
            // "banked toward the next unit", which was simply wrong: Smelter.UpdateSmelter adds elapsed
            // time to the accumulator and then spends it in a `while (acc >= 1)` loop, storing only the
            // sub-second REMAINDER back to s_accTime. It is therefore always 0-1s no matter how well the
            // smelter is running, and reading it as progress made a working smelter and a dead one look
            // identical. s_bakeTimer is what actually climbs toward m_secPerProduct.
            float bake = zdo.GetFloat(ZDOVars.s_bakeTimer, 0f);
            Smelter smelter = prefab.GetComponent<Smelter>();
            float perProduct = smelter != null ? smelter.m_secPerProduct : 0f;
            string progress = perProduct > 0f
                ? $"{Mathf.Clamp01(bake / perProduct) * 100f:0}% toward the next unit ({bake:0}s of {perProduct:0}s)"
                : $"{bake:0}s baked";

            // THE GATE THAT EXPLAINS A SMELTER THAT NEVER MOVES. UpdateSmelter returns immediately unless
            // the ZDO is owned, and the keeper owning it is the entire mechanism this mod rests on - so
            // when production is frozen, this is the first thing worth ruling out rather than guessing at.
            string owner = zdo.GetOwner() == ZDOMan.GetSessionID()
                ? "keeper-owned"
                : (zdo.HasOwner() ? "OWNED BY SOMEONE ELSE - not simulating for us" : "UNOWNED - not simulating at all");

            return $"{prefab.name}: {queued} ore queued, {fuel:0.#} fuel, {progress}, {owner}";
        }
    }
}
