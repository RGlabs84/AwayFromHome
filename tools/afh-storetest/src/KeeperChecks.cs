// AwayFromHome 1.0.19: the design claims that had no rig (DESIGN-CHECK D1.1-D1.3, D2.8, D3.2, D3.4, D4.1, D4.2, D5.1, D7.1's listing),
// run in MODE store after the store checks (tools\server-smoke.ps1). Written 2026-12-13: under the Autotester Standard a claim with
// no rig is a gap.
//
//   E1-E2  D2.8  a stocked stone knocked down (WearNTear.Destroy, its own drop blocked) spills its store as ItemDrops
//                (Container.OnDestroyed -> DropAllItems, decompile Container.cs:124-150); an emptied stone stays standing
//   A1-A3  D3.4 / D3.2  AutoFeed off: no serving for a hungry boar; AutoFeed on but a site loading (LivestockPin.FrozenCount > 0,
//                KeeperFeeder.cs:94): no serving; control: once nothing is loading, the serving comes
//   P1-P2  D4.1  a smelter within ProductionReachMeters is loaded with ore and coal from the store (vanilla's RPC_AddOre /
//                RPC_AddFuel, KeeperSupply.cs:197/227); control: a smelter just beyond the reach gets nothing
//   P3-P4  D4.2  a windmill beside a stone whose tamed Lox eats barley gets none of the store's barley while AutoFeed is on
//                (KeeperSupply.Reserved); control: AutoFeed off lifts the reservation and the barley goes in
//   K1-K6  the keeper on three far sites, A and B plain, C holding more objects than MaxObjectsPerSite:
//          K1 D7.1  every placed stone is in the server's site list (SiteRegistry.GetAllKnownSites, what the F7 window lists,
//                   UI/KeeperUIManager.cs:417)
//          K2 D1.1  a visit runs Loading -> Claiming -> Holding and claims the stone (server owns its ZDO); the one zone anchor
//                   always sits on the active site (one site at a time); a site let go unloads (its stone's instance is gone)
//          K3 D1.3  C is never visited while it holds more than the cap;
//          K4 D1.3  it is re-counted every lap: trimmed under the cap, it is visited on the next lap
//          K5 D1.2  the same site's visits start at least MinimumCycleSeconds apart
//          K6 D5.1  CreditOfflineProduction hands a smelter at A the real time since it was last tended, less the world clock's
//                   own progress (ProductionCatchUp.cs), and a kiln last tended two hours ago exactly the one-hour cap
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AwayFromHome;
using UnityEngine;

namespace AFHStoreTest
{
    public partial class StoreTest
    {
        IEnumerator StoreAll()
        {
            yield return StoreMode();
            if (!_siteOk) { Result("NA", "E0", "the design-claim checks need the staging site", "no site was loaded"); yield break; }
            yield return SpillAndFeed();
            yield return RescanChecks();
            yield return SiteCapChecks();
            yield return ForgedSenderChecks();
            yield return KeeperLaps();
        }

        static int DropsNear(Vector3 at, float r, string prefab)
        {
            string shared = SharedName(prefab);
            int n = 0;
            foreach (ItemDrop d in UnityEngine.Object.FindObjectsOfType<ItemDrop>())
                if (d != null && d.m_itemData != null && d.m_itemData.m_shared.m_name == shared && Vector3.Distance(d.transform.position, at) <= r) n += d.m_itemData.m_stack;
            return n;
        }

        static void HoldStill(GameObject g)
        {
            Character ch = g != null ? g.GetComponent<Character>() : null;
            if (ch != null) ch.m_walkSpeed = ch.m_runSpeed = ch.m_speed = 0f;
        }

        // ---------------------------------------------------------------------------------- spill, feeding, restocking
        IEnumerator SpillAndFeed()
        {
            Vector3 side = Vector3.Cross(Vector3.up, _dir).normalized;

            // ---- E: knocked down, and emptied ----
            Vector3 ep = _site - side * 30f;
            GameObject e = PlaceStone(ep);
            yield return WaitMounted(e);
            Container ce = _mounted;
            if (ce == null) Result("NA", "E1", "a stocked stone knocked down spills its store", "the store did not mount");
            else
            {
                ce.GetInventory().AddItem("Thistle", 7, 1, 0, 0L, "", false);
                ce.GetInventory().AddItem("Dandelion", 4, 1, 0, 0L, "", false);
                yield return new WaitForSeconds(0.5f);
                Vector3 at = e.transform.position;
                ZDOID eid = ZdoOf(e).m_uid;
                e.GetComponent<WearNTear>().Destroy(null, true);              // knocked down; true = the stone's own build cost does not drop
                yield return new WaitForSeconds(2f);
                int th = DropsNear(at, 5f, "Thistle"), da = DropsNear(at, 5f, "Dandelion");
                ZDO gone = ZDOMan.instance.GetZDO(eid);
                Check(th == 7 && da == 4, "E1", "a stocked stone knocked down spills its store on the ground (D2.8)",
                    $"on the ground within 5 m: Thistle {th} of 7, Dandelion {da} of 4; the stone's ZDO {(gone != null && gone.IsValid() ? "still there" : "gone")}");
            }
            GameObject f = PlaceStone(ep - _dir * 12f);
            yield return WaitMounted(f);
            Container cf = _mounted;
            if (cf == null) Result("NA", "E2", "an emptied stone stays standing", "the store did not mount");
            else
            {
                cf.GetInventory().AddItem("Thistle", 1, 1, 0, 0L, "", false);
                yield return new WaitForSeconds(0.5f);
                cf.GetInventory().RemoveItem(cf.GetInventory().GetAllItems()[0]);   // the store's last item taken
                yield return new WaitForSeconds(3f);
                ZDO zf = ZdoOf(f);
                Check(f != null && zf != null && zf.IsValid() && cf.GetInventory().NrOfItems() == 0 && !cf.m_autoDestroyEmpty, "E2",
                    "an emptied stone stays standing (it never deletes itself, D2.8)",
                    $"stone {(f != null && zf != null && zf.IsValid() ? "standing" : "GONE")}, items {cf.GetInventory().NrOfItems()}, m_autoDestroyEmpty {cf.m_autoDestroyEmpty}");
            }

            // ---- A: AutoFeed off, and the load window ----
            Vector3 fp = _site + _dir * 40f;
            GameObject s = PlaceStone(fp);
            yield return WaitMounted(s);
            Container cs = _mounted;
            ZDO zs = ZdoOf(s);
            GameObject boar = Spawn("Boar", OnGround(fp - _dir * 4f) + Vector3.up * 0.3f, Quaternion.identity);
            MonsterAI mai = boar != null ? boar.GetComponent<MonsterAI>() : null;
            string food = mai?.m_consumeItems?.Select(i => i != null ? i.gameObject.name : null).FirstOrDefault(n => n != null && ObjectDB.instance.GetItemPrefab(n) != null);
            if (cs == null || boar == null || food == null)
                Result("NA", "A1", "AutoFeed off: no serving", $"store {cs != null}, boar {boar != null}, food '{food}'");
            else
            {
                HoldStill(boar);
                SetCfg(Configuration.autoFeed, false);
                cs.GetInventory().AddItem(food, 5, 1, 0, 0L, "", false);
                yield return new WaitForSeconds(8f);
                ZDOID served1 = zs.GetZDOID(KeeperFeeder.ServingKey);
                Check(served1 == ZDOID.None, "A1", "AutoFeed off: a stocked stone puts out nothing for a hungry boar beside it (D3.4)",
                    $"after 8 s: serving {(served1 == ZDOID.None ? "none" : served1.ToString())}, {food} in the store {cs.GetInventory().CountItems(SharedName(food))}");

                SetCfg(Configuration.autoFeed, true);
                var fake = new ZDOID(987654321L, 1u);
                LivestockPin.Frozen[fake] = new LivestockPin.Held();           // a site still loading (its animals held)
                yield return new WaitForSeconds(8f);
                ZDOID served2 = zs.GetZDOID(KeeperFeeder.ServingKey);
                Check(served2 == ZDOID.None, "A2", "AutoFeed on, but a site still loading (animals held): nothing is served (D3.2)",
                    $"after 8 s with FrozenCount {LivestockPin.FrozenCount}: serving {(served2 == ZDOID.None ? "none" : served2.ToString())}");
                LivestockPin.Frozen.Remove(fake);

                ZDOID served3 = ZDOID.None;
                float t0 = Time.time;
                while (Time.time - t0 < 25f && served3 == ZDOID.None) { served3 = zs.GetZDOID(KeeperFeeder.ServingKey); yield return new WaitForSeconds(0.2f); }
                Check(served3 != ZDOID.None, "A3", "control: AutoFeed on and nothing loading, the same stone serves the same boar (so A1 and A2 were the gates)",
                    served3 == ZDOID.None ? "no serving within 25 s" : $"serving {served3} after {Time.time - t0:0.0} s");
            }
            SetCfg(Configuration.autoFeed, true);
            LivestockPin.Frozen.Remove(new ZDOID(987654321L, 1u));

            // ---- P: restocking a smelter, and the barley a Lox eats ----
            // P0 (1.0.19): the 1.0.0-1.0.18 hand-over loss showed only as error lines (17 in server-20261213-180524: an
            // EndOfStreamException at ZPackage.ReadBool under ZNetView.InvokeRPC). Every error line carrying ZPackage or InvokeRPC
            // during P1-P4 is counted here; 0 is required.
            var restockErrors = new ErrLines("ZPackage", "InvokeRPC");
            BepInEx.Logging.Logger.Listeners.Add(restockErrors);
            float reach = Configuration.productionReachMeters.Value;
            Vector3 pp = _site - _dir * 40f;
            GameObject p = PlaceStone(pp);
            yield return WaitMounted(p);
            Container cp = _mounted;
            GameObject near = Spawn("smelter", OnGround(pp + side * 6f), Quaternion.identity);
            GameObject far = Spawn("smelter", OnGround(pp + side * (reach + 8f)), Quaternion.identity);
            Smelter sn = near != null ? near.GetComponent<Smelter>() : null, sf = far != null ? far.GetComponent<Smelter>() : null;
            if (cp == null || sn == null || sf == null)
                Result("NA", "P1", "a smelter within reach is restocked", $"store {cp != null}, near smelter {sn != null}, far smelter {sf != null}");
            else
            {
                cp.GetInventory().AddItem("CopperOre", 10, 1, 0, 0L, "", false);
                cp.GetInventory().AddItem("Coal", 10, 1, 0, 0L, "", false);
                float t0 = Time.time;
                while (Time.time - t0 < 20f && (sn.GetQueueSize() == 0 || sn.GetFuel() <= 0f)) yield return new WaitForSeconds(0.5f);
                yield return new WaitForSeconds(2f);
                int oreLeft = cp.GetInventory().CountItems(SharedName("CopperOre")), coalLeft = cp.GetInventory().CountItems(SharedName("Coal"));
                Check(sn.GetQueueSize() > 0 && sn.GetFuel() > 0f && sn.GetQueueSize() == 10 - oreLeft && Mathf.RoundToInt(sn.GetFuel()) == 10 - coalLeft, "P1",
                    $"a smelter within ProductionReachMeters ({reach:0} m) is loaded with ore and coal from the store, item for item (D4.1)",
                    $"near smelter (6 m): ore queued {sn.GetQueueSize()}, fuel {sn.GetFuel():0}; store left: CopperOre {oreLeft} of 10, Coal {coalLeft} of 10");
                Check(sf.GetQueueSize() == 0 && sf.GetFuel() <= 0f, "P2", "control: a smelter just beyond the reach gets nothing",
                    $"far smelter ({reach + 8f:0} m): ore queued {sf.GetQueueSize()}, fuel {sf.GetFuel():0}");
            }

            Vector3 wp = _site - _dir * 40f - side * 45f;
            GameObject w = PlaceStone(wp);
            yield return WaitMounted(w);
            Container cw = _mounted;
            GameObject mill = Spawn("windmill", OnGround(wp + side * 6f), Quaternion.identity);
            GameObject lox = Spawn("Lox", OnGround(wp - _dir * 4f) + Vector3.up * 0.3f, Quaternion.identity);
            Smelter sm = mill != null ? mill.GetComponent<Smelter>() : null;
            MonsterAI lai = lox != null ? lox.GetComponent<MonsterAI>() : null;
            bool loxEatsBarley = lai?.m_consumeItems?.Any(i => i != null && i.gameObject.name == "Barley") == true;
            bool millTakesBarley = sm?.m_conversion?.Any(c => c?.m_from != null && c.m_from.gameObject.name == "Barley") == true;
            if (cw == null || sm == null || lox == null || !loxEatsBarley || !millTakesBarley)
                Result("NA", "P3", "barley an animal eats is kept from a windmill while AutoFeed is on",
                    $"store {cw != null}, windmill {sm != null}, lox {lox != null}, lox eats barley {loxEatsBarley}, windmill grinds barley {millTakesBarley}");
            else
            {
                HoldStill(lox);
                lox.GetComponent<Tameable>()?.Tame();
                cw.GetInventory().AddItem("Barley", 10, 1, 0, 0L, "", false);
                yield return new WaitForSeconds(10f);
                int q1 = sm.GetQueueSize();
                Check(q1 == 0, "P3", "AutoFeed on: a windmill beside a stone whose tamed Lox eats barley gets none of the store's barley (D4.2)",
                    $"after 10 s: windmill queue {q1}, barley in the store {cw.GetInventory().CountItems(SharedName("Barley"))}");
                SetCfg(Configuration.autoFeed, false);
                float t0 = Time.time;
                while (Time.time - t0 < 15f && sm.GetQueueSize() == 0) yield return new WaitForSeconds(0.5f);
                int q2 = sm.GetQueueSize();
                SetCfg(Configuration.autoFeed, true);
                Check(q2 > 0, "P4", "control: AutoFeed off lifts the reservation, and the same windmill is loaded with the barley",
                    $"windmill queue {q2} within 15 s");
            }
            BepInEx.Logging.Logger.Listeners.Remove(restockErrors);
            Check(restockErrors.Count == 0, "P0", "during the restock checks P1-P4, no error line from ZPackage or InvokeRPC (the 1.0.0-1.0.18 hand-over loss showed only as such lines)",
                restockErrors.Count == 0 ? "0 error lines" : $"{restockErrors.Count} error line(s), the first: {restockErrors.First}");

            // P5 (1.0.19): the hand-over guard in KeeperSupply.TopUp. While RPC_AddOre fails (a driver prefix makes it throw, as the
            // one-argument call did), the ore must stay in the store, none lost; once the call works, all of it must arrive, none
            // twice. P5b, its control, skips the guard's put-back (KeeperSupply.PutBack) and must show the store LOSING the ore.
            // 22 m to the other side of P's stone (the first try, 90 m out, never mounted its store: server-20261213-182729): its
            // smelter 6 m further out is 28 m from P's stone and from P's near smelter, beyond the 24 m reach both ways; the
            // windmill stone can reach it, but holds only barley, which a smelter does not take.
            Vector3 gp = _site - _dir * 40f - side * 22f;
            GameObject gst = PlaceStone(gp);
            yield return WaitMounted(gst);
            Container cg = _mounted;
            GameObject gsm = Spawn("smelter", OnGround(gp - side * 6f), Quaternion.identity);
            Smelter sg = gsm != null ? gsm.GetComponent<Smelter>() : null;
            if (cg == null || sg == null)
                Result("NA", "P5", "the hand-over guard keeps the ore when RPC_AddOre fails", $"store {cg != null}, smelter {sg != null}");
            else
            {
                var h = new HarmonyLib.Harmony("wubarrk.afhstoretest.p5");
                h.Patch(HarmonyLib.AccessTools.Method(typeof(Smelter), "RPC_AddOre"), prefix: new HarmonyLib.HarmonyMethod(typeof(StoreTest), nameof(P5FailAddOre)));
                int fails0 = KeeperSupply.HandOverFailures;
                p5Fail = true;
                cg.GetInventory().AddItem("CopperOre", 3, 1, 0, 0L, "", false);
                yield return new WaitForSeconds(7f);   // three supply ticks (KeeperSupply.TickSeconds = 2 s)
                int keptOre = cg.GetInventory().CountItems(SharedName("CopperOre")), q1 = sg.GetQueueSize(), fails = KeeperSupply.HandOverFailures - fails0;
                p5Fail = false;
                float t0 = Time.time;
                while (Time.time - t0 < 12f && sg.GetQueueSize() < 3) yield return new WaitForSeconds(0.5f);
                yield return new WaitForSeconds(2.5f);   // one more tick: nothing more may arrive
                int q2 = sg.GetQueueSize(), left = cg.GetInventory().CountItems(SharedName("CopperOre"));
                Check(fails > 0 && keptOre == 3 && q1 == 0 && q2 == 3 && left == 0, "P5",
                    "the hand-over guard: while RPC_AddOre fails, the ore stays in the store (none lost); once it works, all of it arrives, none twice",
                    $"while failing: {fails} failed hand-over(s), store CopperOre {keptOre} of 3, smelter queue {q1}; after: queue {q2}, store {left}");

                // P5b, the control: the same failure with the put-back skipped. The store must lose the ore, so P5 can fail.
                h.Patch(HarmonyLib.AccessTools.Method(typeof(KeeperSupply), "PutBack"), prefix: new HarmonyLib.HarmonyMethod(typeof(StoreTest), nameof(P5SkipPutBack)));
                int qb0 = sg.GetQueueSize();
                cg.GetInventory().AddItem("CopperOre", 3, 1, 0, 0L, "", false);
                p5Fail = true; p5Skip = true;
                yield return new WaitForSeconds(7f);
                int lostLeft = cg.GetInventory().CountItems(SharedName("CopperOre")), qb1 = sg.GetQueueSize();
                p5Fail = false; p5Skip = false;
                h.UnpatchSelf();
                Check(lostLeft < 3 && qb1 == qb0, "P5b",
                    "control: with the guard's put-back skipped, the same failure loses the ore (so P5 can fail)",
                    $"store CopperOre {lostLeft} of 3 after 7 s, smelter queue {qb0} -> {qb1}: {3 - lostLeft} lost");
            }
        }

        sealed class K6Capture
        {
            public ZDO S, K, R; public Vector3 A; public int Repaired0; public ErrLines DeltaErrors;
            public bool Taken, Sampled; public long NowReal, NowNet, BS, BK, BR, AS, AK, AR, LaterK, LaterR; public float SampleAfter;
        }
        static K6Capture k6;
        static bool k6This;
        static void K6Before(Vector3 pos)
        {
            k6This = k6 != null && !k6.Taken && k6.S != null && k6.K != null && k6.R != null && (pos - k6.A).sqrMagnitude < 100f;
            if (!k6This) return;
            k6.NowReal = DateTime.UtcNow.Ticks; k6.NowNet = ZNet.instance.GetTime().Ticks;
            k6.BS = k6.S.GetLong(ZDOVars.s_startTime, k6.NowNet); k6.BK = k6.K.GetLong(ZDOVars.s_startTime, k6.NowNet); k6.BR = k6.R.GetLong(ZDOVars.s_startTime, k6.NowNet);
        }
        static void K6After()
        {
            if (!k6This) return;
            k6This = false; k6.Taken = true;
            k6.AS = k6.S.GetLong(ZDOVars.s_startTime, 0L); k6.AK = k6.K.GetLong(ZDOVars.s_startTime, 0L); k6.AR = k6.R.GetLong(ZDOVars.s_startTime, 0L);
            BepInEx.Logging.Logger.Listeners.Add(k6.DeltaErrors);
            Inst.StartCoroutine(K6Sample());
        }
        // 4 s into the hold: vanilla's update has run if the start times were reset to at least the credit's clock.
        static IEnumerator K6Sample()
        {
            float t0 = Time.time;
            yield return new WaitForSeconds(4f);
            k6.LaterK = k6.K.GetLong(ZDOVars.s_startTime, 0L); k6.LaterR = k6.R.GetLong(ZDOVars.s_startTime, 0L);
            k6.SampleAfter = Time.time - t0; k6.Sampled = true;
            Log($"K6 sample: {k6.SampleAfter:0.0} s after the credit, phase {KeeperManager.ActivePhase}, kiln start {k6.LaterK}, repaired smelter start {k6.LaterR}");
        }

        // ---------------------------------------------------------------------------------- the server's per-character cap (1.0.19)
        //   K7  D1.4's server half: with MaxSitesPerPlayer 1, of a character's two stones the server tends only the older; another
        //       character's one stone is counted on its own (KeeperManager.ApplyPerPlayerCap over the server's own site list, as
        //       the rotation calls it). The server never refuses a placement (the client makes the stone); it tends only the cap.
        //   K7b control: the same list at MaxSitesPerPlayer 3 keeps all three, so K7's drop was the cap.
        // The cap keys on s_creator, a per-CHARACTER id (SiteRegistry.cs:175): two characters on one account are two owners.
        IEnumerator SiteCapChecks()
        {
            Vector3 side = Vector3.Cross(Vector3.up, _dir).normalized;
            const long CharA = 990001L, CharB = 990002L;
            var made = new List<ZDO>();
            foreach (var (at, who) in new[] { (_site + side * 45f + _dir * 20f, CharA), (_site + side * 45f + _dir * 32f, CharA), (_site + side * 45f + _dir * 44f, CharB) })
            {
                GameObject st = PlaceStone(at);
                yield return WaitMounted(st);
                ZDO z = ZdoOf(st);
                if (z != null) { z.Set(ZDOVars.s_creator, who); z.Set(ZDOVars.s_creatorName, who == CharA ? "AFHST character A" : "AFHST character B"); made.Add(z); }
            }
            if (made.Count != 3) { Result("NA", "K7", "the server tends only MaxSitesPerPlayer stones per character", $"{made.Count} of 3 stones placed"); yield break; }
            yield return new WaitForSeconds(11f);          // past the forced-scan floor (10 s) the rescan checks just used
            SiteRegistry.RequestImmediateRescan();
            float t0 = Time.time;
            while (Time.time - t0 < 30f && (SiteRegistry._rescanPending || SiteRegistry._scanning || !made.All(z => SiteRegistry.GetAllKnownSites().Any(r => r.Id == z.m_uid)))) yield return new WaitForSeconds(0.5f);
            var ids = made.Select(z => z.m_uid).ToList();
            bool indexed = ids.All(id => SiteRegistry.GetAllKnownSites().Any(r => r.Id == id));
            if (!indexed) { Result("NA", "K7", "the server tends only MaxSitesPerPlayer stones per character", "the three stones were not all in the server's site list within 30 s"); yield break; }

            int before = Configuration.maxSitesPerPlayer.Value;
            List<ZDOID> Tended(int max)
            {
                SetCfg(Configuration.maxSitesPerPlayer, max);
                List<SiteRecord> all = SiteRegistry.GetAllKnownSites().ToList();
                AdminSites.Refresh(all);
                return KeeperManager.ApplyPerPlayerCap(all).Select(r => r.Id).Where(ids.Contains).ToList();
            }
            var at1 = Tended(1);
            var at3 = Tended(3);
            SetCfg(Configuration.maxSitesPerPlayer, before);
            ZDOID olderA = ids[0].ID < ids[1].ID ? ids[0] : ids[1], newerA = olderA == ids[0] ? ids[1] : ids[0];
            Check(at1.Count == 2 && at1.Contains(olderA) && !at1.Contains(newerA) && at1.Contains(ids[2]), "K7",
                "at MaxSitesPerPlayer 1 the server tends only a character's older stone, and another character's stone is counted on its own (D1.4, the server half)",
                $"tended: A's older {at1.Contains(olderA)}, A's newer {at1.Contains(newerA)}, B's {at1.Contains(ids[2])} ({at1.Count} of 3)");
            Check(at3.Count == 3, "K7b", "control: the same three stones at MaxSitesPerPlayer 3 are all tended, so K7's drop was the cap",
                $"tended {at3.Count} of 3");
            foreach (ZDO z in made) if (z != null && z.IsValid()) ZDOMan.instance.DestroyZDO(z);
        }

        static bool p5Fail, p5Skip;
        static bool P5SkipPutBack(ref bool __result) { if (!p5Skip) return true; __result = true; return false; }
        static bool P5FailAddOre() { if (p5Fail) throw new InvalidOperationException("AFHST P5: a forced hand-over failure"); return true; }

        // Counts BepInEx error and fatal lines that carry any of the given words (the game's own log reaches BepInEx's listeners too).
        sealed class ErrLines : BepInEx.Logging.ILogListener
        {
            readonly string[] keys;
            public ErrLines(params string[] keys) { this.keys = keys; }
            public int Count; public string First;
            public void LogEvent(object sender, BepInEx.Logging.LogEventArgs e)
            {
                if ((e.Level & (BepInEx.Logging.LogLevel.Error | BepInEx.Logging.LogLevel.Fatal)) == 0) return;
                string t = e.Data?.ToString() ?? "";
                if (keys.Any(k => t.Contains(k))) { Count++; if (First == null) First = t.Split('\n')[0]; }
            }
            public void Dispose() { }
        }

        // ---------------------------------------------------------------------------------- rescan requests (1.0.19)
        // SiteRegistry.QueueRescan is the server's core; a client reaches it only through RPC_RequestRescan, which takes the sender
        // from the connection the packet arrived on and admits only a connected player.
        //   K0   two requests 1 s apart, the second stone's ZDO made only AFTER the first scan (as a client's late ZDO): both
        //        stones are indexed after the second scan (requests coalesce, none dropped)
        //   K0b  twenty requests within 2 s cause at most two forced scans (the floor: one per 10 s)
        //   K0c  a request with no connected player behind it (no connection at all here) is dropped: no scan is queued
        // The client half of the path (a real connection) is shown by the two-player run, M7.
        IEnumerator RescanChecks()
        {
            Vector3 side = Vector3.Cross(Vector3.up, _dir).normalized;
            float t0 = Time.time;
            while ((SiteRegistry._rescanPending || SiteRegistry._scanning) && Time.time - t0 < 30f) yield return null;

            // K0
            GameObject a = PlaceStone(_site + side * 45f + _dir * 20f);
            ZDOID aid = ZdoOf(a).m_uid;
            int scans0 = SiteRegistry.ForcedScans;
            SiteRegistry.QueueRescan();                                             // A's request
            yield return new WaitForSeconds(1f);
            SiteRegistry.QueueRescan();                                             // B's, 1 s later
            float t1 = Time.time;
            while (SiteRegistry.ForcedScans == scans0 && Time.time - t1 < 15f) yield return null;
            while (SiteRegistry._scanning && Time.time - t1 < 20f) yield return null;
            bool aAfterFirst = SiteRegistry.GetAllKnownSites().Any(r => r.Id == aid);
            GameObject b = PlaceStone(_site + side * 45f + _dir * 32f);              // B's ZDO "arrives" after the first scan
            ZDOID bid = ZdoOf(b).m_uid;
            float tb = Time.time;
            while ((SiteRegistry._rescanPending || SiteRegistry._scanning) && Time.time - tb < 30f) yield return null;
            bool aIn = SiteRegistry.GetAllKnownSites().Any(r => r.Id == aid), bIn = SiteRegistry.GetAllKnownSites().Any(r => r.Id == bid);
            Check(aAfterFirst && aIn && bIn && SiteRegistry.ForcedScans - scans0 == 2, "K0",
                "two rescan requests 1 s apart: both stones are indexed after the second scan (the second request is owed a scan, never dropped)",
                $"A indexed by the first scan {aAfterFirst}; after the second: A {aIn}, B (made after the first scan) {bIn}; forced scans {SiteRegistry.ForcedScans - scans0} (want 2), {Time.time - t1:0.0} s");

            // K0b
            int scans1 = SiteRegistry.ForcedScans;
            float t2 = Time.time;
            for (int i = 0; i < 20; i++) { SiteRegistry.QueueRescan(); yield return new WaitForSeconds(0.1f); }
            while ((SiteRegistry._rescanPending || SiteRegistry._scanning) && Time.time - t2 < 40f) yield return null;
            int ran = SiteRegistry.ForcedScans - scans1;
            Check(ran >= 1 && ran <= 2 && !SiteRegistry._rescanPending, "K0b", "twenty rescan requests within 2 s cause at most two scans",
                $"{ran} forced scan(s) in {Time.time - t2:0.0} s, none pending at the end");

            // K0c
            int scans2 = SiteRegistry.ForcedScans;
            SiteRegistry.RPC_RequestRescan(424242L);                                // no connection behind it: not a connected player
            yield return new WaitForSeconds(3f);
            Check(!SiteRegistry._rescanPending && SiteRegistry.ForcedScans == scans2, "K0c", "a rescan request with no connected player behind it is dropped",
                $"pending {SiteRegistry._rescanPending}, forced scans +{SiteRegistry.ForcedScans - scans2}");
        }

        // ---------------------------------------------------------------------------------- the keeper's laps
        static Vector3 FarMeadow(List<Vector3> away)
        {
            for (float r = 900f; r <= 2600f; r += 60f)
                for (int a = 0; a < 24; a++)
                {
                    float ang = a * 15f * Mathf.Deg2Rad;
                    Vector3 s = new Vector3(Mathf.Cos(ang) * r, 0, Mathf.Sin(ang) * r);
                    if (away.Any(x => Vector3.Distance(new Vector3(x.x, 0, x.z), s) < 400f)) continue;
                    if (MeadowLine(s - Vector3.forward * 20f, s + Vector3.forward * 20f) && MeadowLine(s - Vector3.right * 20f, s + Vector3.right * 20f)) return s;
                }
            return Vector3.zero;
        }

        IEnumerator KeeperLaps()
        {
            int stoneHash = "AFH_KeeperStone".GetStableHashCode();
            // The store checks' stones are cleared first, so the keeper's lap holds only the three sites placed here.
            int removed = 0;
            foreach (ZDO z in ZDOMan.instance.m_objectsByID.Values.ToList())
                if (z != null && z.GetPrefab() == stoneHash) { ZDOMan.instance.DestroyZDO(z); removed++; }
            ZoneAnchor.Clear();
            yield return new WaitForSeconds(3f);

            var placed = new List<Vector3> { _site };
            var pos = new Vector3[3];
            var ids = new ZDOID[3];
            ZDO smelter = null, kiln = null, repairMe = null;
            long tend0Smelter = 0L, tend0Kiln = 0L, start0 = 0L;
            for (int i = 0; i < 3; i++)
            {
                Vector3 at = FarMeadow(placed);
                if (at == Vector3.zero) { Result("NA", "K0", "three far meadow sites for the keeper", $"found {i} of 3"); yield break; }
                placed.Add(at);
                yield return LoadSite(at);
                if (!_siteOk) { Result("NA", "K0", "three far meadow sites for the keeper", $"site {i} did not load"); yield break; }
                GameObject st = PlaceStone(at);
                yield return WaitMounted(st);
                pos[i] = st.transform.position;
                ids[i] = ZdoOf(st).m_uid;
                if (i == 0)
                {
                    // Production at site A for D5.1: last tended 20 minutes and two hours ago (real time), world clock set now.
                    GameObject sm = Spawn("smelter", OnGround(at + Vector3.right * 6f), Quaternion.identity);
                    GameObject kn = Spawn("charcoal_kiln", OnGround(at - Vector3.right * 6f), Quaternion.identity);
                    smelter = ZdoOf(sm); kiln = ZdoOf(kn);
                    long nowReal = DateTime.UtcNow.Ticks;
                    start0 = ZNet.instance.GetTime().Ticks;
                    tend0Smelter = nowReal - 1200L * TimeSpan.TicksPerSecond;
                    tend0Kiln = nowReal - 7200L * TimeSpan.TicksPerSecond;
                    if (smelter != null) { smelter.Set("afh_lastTend", tend0Smelter); smelter.Set(ZDOVars.s_startTime, start0); }
                    if (kiln != null) { kiln.Set("afh_lastTend", tend0Kiln); kiln.Set(ZDOVars.s_startTime, start0); }
                    // K6r (1.0.19): a smelter left stuck by 1.0.0-1.0.18, its start time 1000 s before the world began.
                    GameObject rp = Spawn("smelter", OnGround(at + Vector3.forward * 6f), Quaternion.identity);
                    repairMe = ZdoOf(rp);
                    if (repairMe != null) { repairMe.Set("afh_lastTend", tend0Smelter); repairMe.Set(ZDOVars.s_startTime, -1000L * TimeSpan.TicksPerSecond); }
                }
                ZoneAnchor.Clear();
                yield return new WaitForSeconds(1f);
            }
            yield return new WaitForSeconds(5f);                                 // the three sites unload

            // K6 (1.0.19): read the stations' start times in the SAME frame as the credit, before any vanilla update. Vanilla's
            // UpdateSmelter calls GetDeltaTime on every update (Smelter.cs:433), which banks the time and resets the start time to
            // now (:379); read later, every credit looks like 0 s (the K6 of 1.0.18's rig did exactly that).
            k6 = new K6Capture { S = smelter, K = kiln, R = repairMe, A = pos[0], Repaired0 = ProductionCatchUp.Repaired, DeltaErrors = new ErrLines("GetDeltaTime") };
            var k6h = new HarmonyLib.Harmony("wubarrk.afhstoretest.k6");
            var credit = HarmonyLib.AccessTools.Method(typeof(ProductionCatchUp), nameof(ProductionCatchUp.Credit));
            k6h.Patch(credit, prefix: new HarmonyLib.HarmonyMethod(typeof(StoreTest), nameof(K6Before)), postfix: new HarmonyLib.HarmonyMethod(typeof(StoreTest), nameof(K6After)));

            // C over the cap: counted ZDOs added in its ring while it is unloaded (never instantiated), removed after lap 1.
            int ring = ZoneAnchor.Ring;
            int nA = SiteCensus.CountRingObjects(pos[0], ring), nB = SiteCensus.CountRingObjects(pos[1], ring), nC = SiteCensus.CountRingObjects(pos[2], ring);
            // The cap counts C's own objects too (1.0.19): run server-20261213-184549 had C at 1749 objects of its own against a cap
            // of 1466 taken from A and B alone, so it got no padding, stayed over the cap after the "trim", and K4 could not pass.
            int cap = Mathf.Max(500, Mathf.Max(nA, Mathf.Max(nB, nC)) + 50);
            int extra = Mathf.Max(0, cap - nC + 100);
            var padding = new List<ZDO>();
            int padHash = "Thistle".GetStableHashCode();
            for (int k = 0; k < extra; k++)
                padding.Add(ZDOMan.instance.CreateNewZDO(pos[2] + new Vector3(UnityEngine.Random.Range(-20f, 20f), 0f, UnityEngine.Random.Range(-20f, 20f)), padHash));
            int nC2 = SiteCensus.CountRingObjects(pos[2], ring);
            Log($"keeper sites: A {pos[0]} ({nA} objects), B {pos[1]} ({nB}), C {pos[2]} ({nC} + {extra} padding = {nC2}); cap {cap}; {removed} earlier stone(s) cleared");

            SiteRegistry.RequestImmediateRescan();
            float tk = Time.time;                                                    // the rescan runs 2 s late (QueueRescan)
            while (Time.time - tk < 25f && !ids.All(id => SiteRegistry.GetAllKnownSites().Any(r => r.Id == id))) yield return new WaitForSeconds(0.25f);
            var known = SiteRegistry.GetAllKnownSites().Select(r => r.Id).ToList();
            Check(ids.All(id => known.Contains(id)), "K1", "every placed Keeper Stone is in the server's site list, the list the F7 window draws (D7.1)",
                $"{ids.Count(id => known.Contains(id))} of 3 placed stones listed ({known.Count} in the list)");

            float minCycle = 45f;
            SetCfg(Configuration.maxObjectsPerSite, cap);
            SetCfg(Configuration.dwellSeconds, 5f);
            SetCfg(Configuration.minimumCycleSeconds, minCycle);
            SetCfg(Configuration.settleTimeoutSeconds, 30f);
            SetCfg(Configuration.maxSitesPerPlayer, 0);
            SetCfg(Configuration.creditOfflineProduction, true);
            SetCfg(Configuration.enabled, true);

            // Watch: every change of the active site and phase, with the time.
            var visits = new List<(ZDOID id, float start, List<string> phases, bool claimed, float end)>();
            ZDOID cur = ZDOID.None;
            bool padRemoved = false, anchorOnActive = true, aUnloaded = false;
            int anchorSamples = 0;
            float t0 = Time.realtimeSinceStartup, lapOneEnd = -1f;
            int cVisitsWhilePadded = 0;
            while (Time.realtimeSinceStartup - t0 < 200f)
            {
                ZDOID now = KeeperManager.ActiveSiteId;
                string phase = KeeperManager.ActivePhase;
                if (now != cur)
                {
                    if (cur != ZDOID.None && visits.Count > 0) visits[visits.Count - 1] = (visits[visits.Count - 1].id, visits[visits.Count - 1].start, visits[visits.Count - 1].phases, visits[visits.Count - 1].claimed, Time.realtimeSinceStartup);
                    if (now != ZDOID.None)
                    {
                        visits.Add((now, Time.realtimeSinceStartup - t0, new List<string>(), false, -1f));
                        if (now == ids[2] && !padRemoved) cVisitsWhilePadded++;
                    }
                    cur = now;
                }
                if (cur != ZDOID.None && visits.Count > 0)
                {
                    var v = visits[visits.Count - 1];
                    if (v.phases.Count == 0 || v.phases[v.phases.Count - 1] != phase) v.phases.Add(phase);
                    ZDO sz = ZDOMan.instance.GetZDO(cur);
                    if (phase == "Holding" && sz != null && sz.GetOwner() == ZDOMan.GetSessionID() && !v.claimed) visits[visits.Count - 1] = (v.id, v.start, v.phases, true, v.end);
                }
                if (cur != ZDOID.None && ZoneAnchor.IsActive)
                {
                    int ci = Array.IndexOf(ids, cur);
                    anchorSamples++;
                    if (ci >= 0 && Vector3.Distance(new Vector3(ZoneAnchor.Position.x, 0f, ZoneAnchor.Position.z), new Vector3(pos[ci].x, 0f, pos[ci].z)) > 70f) anchorOnActive = false;
                }
                var aDone = visits.FirstOrDefault(x => x.id == ids[0] && x.end > 0f);
                if (!aUnloaded && aDone.end > 0f && cur != ids[0] && Time.realtimeSinceStartup - aDone.end > 6f && ZNetScene.instance.FindInstance(ids[0]) == null) aUnloaded = true;
                // Lap 1 is over once A and B have each been let go: take C's padding away so it falls under the cap.
                if (!padRemoved && visits.Count(x => x.id == ids[0] && x.end > 0f) >= 1 && visits.Count(x => x.id == ids[1] && x.end > 0f) >= 1 && cur == ZDOID.None)
                {
                    foreach (ZDO z in padding) if (z != null && z.IsValid()) ZDOMan.instance.DestroyZDO(z);
                    padRemoved = true; lapOneEnd = Time.realtimeSinceStartup - t0;
                    Log($"lap 1 over at {lapOneEnd:0} s; C's padding removed, C now {SiteCensus.CountRingObjects(pos[2], ring)} objects (cap {cap})");
                }
                if (padRemoved && visits.Any(x => x.id == ids[2] && x.phases.Contains("Holding")) && visits.Count(x => x.id == ids[0]) >= 2) break;
                yield return new WaitForSeconds(0.2f);
            }
            SetCfg(Configuration.enabled, false);
            yield return new WaitForSeconds(2f);
            Log("keeper visits: " + string.Join("; ", visits.Select(v => $"{(v.id == ids[0] ? "A" : v.id == ids[1] ? "B" : v.id == ids[2] ? "C" : v.id.ToString())} at {v.start:0.0} s [{string.Join(">", v.phases.ToArray())}] claimed {v.claimed}").ToArray()));

            var aVisits = visits.Where(v => v.id == ids[0]).ToList();
            var first = aVisits.FirstOrDefault();
            // K2 (1.0.19 fix to the check): no sampled "Claiming". KeeperManager sets ActivePhase "Claiming" (KeeperManager.cs:479) and
            // "Holding" (:519) in the same frame, with no yield between them, so a poller of ActivePhase never sees "Claiming" (the first
            // smoke run, server-20261213-180524, failed K2 on that alone: [Loading>Holding], claimed True). The claim is shown by what it
            // is: the server owns the stone's ZDO (first.claimed).
            Check(aVisits.Count > 0 && first.phases.Contains("Loading") && first.phases.Contains("Holding") && first.claimed && anchorOnActive && anchorSamples > 0 && aUnloaded, "K2",
                "a visit loads the site, claims it (the server owns the stone's ZDO) and holds it; the one anchor is always on the active site; a site let go unloads (D1.1)",
                aVisits.Count == 0 ? "site A was never visited" : $"A's first visit [{string.Join(">", first.phases.ToArray())}], stone claimed {first.claimed}; anchor on the active site in every one of {anchorSamples} samples {anchorOnActive}; A's stone unloaded after it was let go {aUnloaded}; {visits.Count} visit(s)");
            Check(padRemoved && cVisitsWhilePadded == 0, "K3", "a site holding more objects than MaxObjectsPerSite is not visited (D1.3)",
                $"C held {nC2} objects against a cap of {cap}; visits to C while over the cap: {cVisitsWhilePadded}; lap 1 {(padRemoved ? $"over at {lapOneEnd:0} s" : "never finished")}");
            Check(visits.Any(v => v.id == ids[2] && v.phases.Contains("Holding")), "K4", "it is re-counted every lap: trimmed under the cap, it is visited on the next lap (D1.3)",
                $"C visits after the trim: {visits.Count(v => v.id == ids[2])}");
            float gap = aVisits.Count >= 2 ? aVisits[1].start - aVisits[0].start : -1f;
            Check(gap >= minCycle - 1f, "K5", $"the same site's visits start at least MinimumCycleSeconds ({minCycle:0} s) apart (D1.2)",
                aVisits.Count >= 2 ? $"A visited at {aVisits[0].start:0.0} s and {aVisits[1].start:0.0} s: {gap:0.0} s apart" : $"A visited {aVisits.Count} time(s) in 200 s");

            k6h.UnpatchSelf();
            BepInEx.Logging.Logger.Listeners.Remove(k6.DeltaErrors);
            if (smelter == null || kiln == null || repairMe == null) { Result("NA", "K6", "offline production credit", $"smelter {smelter != null}, kiln {kiln != null}, stuck smelter {repairMe != null}"); yield break; }
            if (!k6.Taken) { Result("FAIL", "K6", "offline production credit: Credit ran for site A", "no Credit call for site A was seen in the whole run"); yield break; }
            const double T = TimeSpan.TicksPerSecond;
            double ageS = k6.BS / T, ageK = k6.BK / T;
            double owedS = (k6.NowReal - tend0Smelter) / T - (k6.NowNet - k6.BS) / T;
            double owedK = (k6.NowReal - tend0Kiln) / T - (k6.NowNet - k6.BK) / T;
            double wantS = Math.Min(Math.Min(owedS, 3600d), ageS), wantK = Math.Min(Math.Min(owedK, 3600d), ageK);
            double creditS = (k6.BS - k6.AS) / T, creditK = (k6.BK - k6.AK) / T;
            Check(first.claimed && Math.Abs(creditS - wantS) < 5d && Math.Abs(creditK - wantK) < 5d && owedS > 1190d, "K6",
                "CreditOfflineProduction: a smelter at a kept site is handed the real time since it was last tended, and a kiln last tended two hours ago the one-hour cap; neither more than the world is old (D5.1)",
                $"read in Credit's own frame: smelter credited {creditS:0} s (owed {owedS:0} s, world clock {ageS:0} s, so {wantS:0} s due); kiln credited {creditK:0} s (owed {owedK:0} s, cap 3600 s, world clock {ageK:0} s, so {wantK:0} s due)");
            if (ageK >= 3600d)
                Result("NA", "K6y", "on a young world the credit stops at the world's start and the station keeps running", $"the test world's clock is {ageK:0} s, not younger than the one-hour credit");
            else
                Check(creditK <= ageK + 0.5d && k6.AK >= 0L && k6.Sampled && k6.LaterK >= k6.NowNet && k6.DeltaErrors.Count == 0, "K6y",
                    "on a young world (its clock below the one-hour credit) a kiln owed two hours is credited at most the world's age, keeps running, and no error names Smelter.GetDeltaTime",
                    $"world clock {ageK:0} s; kiln credited {creditK:0} s, start time after the credit {k6.AK / T:0} s; {(k6.Sampled ? $"{k6.SampleAfter:0.0} s into the hold its start time is {k6.LaterK / T:0} s against the credit's clock {k6.NowNet / T:0} s (vanilla's update ran: {k6.LaterK >= k6.NowNet})" : "the hold was not sampled")}; GetDeltaTime error lines from the credit on: {k6.DeltaErrors.Count}{(k6.DeltaErrors.First != null ? " (" + k6.DeltaErrors.First + ")" : "")}");
            Check(ProductionCatchUp.Repaired > k6.Repaired0 && k6.AR == k6.NowNet && k6.Sampled && k6.LaterR >= k6.NowNet, "K6r",
                "a smelter whose start time was left before the world began (stuck under 1.0.0-1.0.18) is repaired by the visit and runs again",
                $"repaired {ProductionCatchUp.Repaired - k6.Repaired0}; its start time before the credit {k6.BR / T:0} s, after {k6.AR / T:0} s (the credit's clock {k6.NowNet / T:0} s); {(k6.Sampled ? $"{k6.SampleAfter:0.0} s into the hold {k6.LaterR / T:0} s (running: {k6.LaterR >= k6.NowNet})" : "the hold was not sampled")}");
            long nowEnd = ZNet.instance.GetTime().Ticks;
            var bad = new[] { ("smelter", smelter), ("kiln", kiln), ("repaired smelter", repairMe) }
                .Select(x => (x.Item1, t: x.Item2.GetLong(ZDOVars.s_startTime, nowEnd))).Where(x => x.t < 0L || x.t > nowEnd).ToList();
            Check(bad.Count == 0, "K6b", "after the visits, no station at the site has a start time before the world began or in the future",
                bad.Count == 0 ? "smelter, kiln and repaired smelter: all within [0, now]" : string.Join("; ", bad.Select(x => $"{x.Item1} {x.t / T:0} s (now {nowEnd / T:0} s)").ToArray()));
        }
    }
}
