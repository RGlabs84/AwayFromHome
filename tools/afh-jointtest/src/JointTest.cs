// AwayFromHome 1.0.16 x DvergrAllies 1.1.0 joint test, run INSIDE a headless dedicated server (run-joint.ps1).
//
// The scene is what a real player leaves behind: a Keeper Stone (its 12 m default pen), a tamed Dvergr woodcutter posted 30 m
// from the stone with an axe, a drop chest and trees at its post, and a second tamed Dvergr on STAY 25 m out the other side.
// Then the "tamer" logs off: every object at the base is stamped with an owner id that no connected peer has (a dead session),
// and the area unloads. Nothing is connected to the server, so the world clock is frozen, exactly as on an empty server.
// From there the driver only WATCHES; the keeper loads the base, claims it and runs it.
//
//   V1 (fed worker):    K1 the keeper claims the worker from its offline owner; K2 the worker is not walked back to the stone
//                       while fed (no teleport from outside the pen to the stone); K3 it works outside the pen (the job moves on:
//                       a tree falls, wood in its bag or in the chest); K4 the control Dvergr on stay IS walked back.
//   V2 (hungry worker): H1 while hungry it is brought into the pen; H2 it eats there (its last-fed time is written);
//                       H3 once fed it is left alone again and goes back out past the pen; H4 its job state is a work state again.
//
// Setup the driver does with APIs a player cannot call: generating the far zones (PokeLocalZone), taming (Tameable.Tame, as the
// Haldor contract does), and writing the job keys straight into the ZDO the way DvergrAllies' order handler leaves them saved.
// The order RPC path itself is DvergrAllies' own Phase J (23/23); it is not this test.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using AwayFromHome;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace AFHJointTest
{
    [BepInPlugin("wubarrk.afhjointtest", "AFHJointTest", "0.1.0")]
    [BepInDependency("wubarrk.AwayFromHome")]
    public class JointTest : BaseUnityPlugin
    {
        static string Out;
        static readonly List<string> Rows = new List<string>();
        static int nPass, nFail, nNa;

        const long DeadOwner = 777000777L;          // an owner id no connected peer has: the tamer's session after logging off
        const long FakeTamer = 424242L;              // the player id stamped as the stone's creator and the order's tamer
        const float Pen = 12f;                       // AwayFromHome's default LivestockLeashMeters
        const float Out_ = Pen + 0.5f;               // + LivestockPin.StrayTolerance: "outside" as the leash means it

        static readonly int KJob = "dvergr_job".GetStableHashCode();
        static readonly int KArg = "dvergr_job_arg".GetStableHashCode();
        static readonly int KPost = "dvergr_job_post".GetStableHashCode();
        static readonly int KChest = "dvergr_job_chest".GetStableHashCode();
        static readonly int KTool = "dvergr_job_tool".GetStableHashCode();
        static readonly int KBag = "dvergr_job_bag".GetStableHashCode();
        static readonly int KState = "dvergr_job_state".GetStableHashCode();
        static readonly int KTamer = "dvergr_job_tamer".GetStableHashCode();
        static readonly string[] StateNames = { "Idle", "Walking", "Working", "Hauling", "Depositing", "ChestFull", "ChestMissing", "ChestBusy", "Hungry", "ToolBroken", "ToolTooWeak", "NoTargets", "NoWater", "Defending", "NoTool", "Collecting", "CannotDoJob", "NoArrows" };

        void Awake()
        {
            Out = Environment.GetEnvironmentVariable("AFHJT_OUT");
            if (string.IsNullOrEmpty(Out)) { Logger.LogInfo("AFHJointTest: AFHJT_OUT not set - idle."); return; }
            Directory.CreateDirectory(Out);
            File.WriteAllText(Path.Combine(Out, "results.tsv"), "result\tid\tcheck\tdetail\n");
            // 2026-12-13: the world seed is PINNED by default (run-joint.ps1 -Seed, env AFHJT_SEED). The 1.0.32 server has no seed
            // argument (Player_SERVER.il:378191-378658 lists its arguments), and a world it creates takes World.GenerateSeed()
            // (World.cs:187, Decompiled_1.0.32), so the seed is pinned there. AFHJT_SEED=random keeps a random world for hunting.
            string seed = Environment.GetEnvironmentVariable("AFHJT_SEED");
            if (!string.IsNullOrEmpty(seed) && seed != "random")
            {
                PinnedSeed = seed;
                new Harmony("wubarrk.afhjointtest").Patch(AccessTools.Method(typeof(World), nameof(World.GenerateSeed)),
                    postfix: new HarmonyMethod(typeof(JointTest), nameof(PinSeed)));
                Log($"world seed pinned to '{seed}'");
            }
            else Log("world seed random (hunting mode)");
            StartCoroutine(Guard(Run()));
            float timeout = float.TryParse(Environment.GetEnvironmentVariable("AFHJT_TIMEOUT"), out float t) ? t : 1500f;
            StartCoroutine(Watchdog(timeout));
        }

        // ---------------------------------------------------------------------------------------------------------- plumbing
        static string PinnedSeed;
        static void PinSeed(ref string __result) { if (PinnedSeed != null) __result = PinnedSeed; }

        static void Log(string s) { Debug.Log("[AFHJT] " + s); try { File.AppendAllText(Path.Combine(Out, "driver.log"), $"{DateTime.Now:HH:mm:ss} {s}\n"); } catch { } }

        static void Result(string r, string id, string what, string detail = "")
        {
            if (r == "PASS") nPass++; else if (r == "FAIL") nFail++; else nNa++;
            string row = $"{r}\t{id}\t{what}\t{detail}".Replace("\n", " ");
            Rows.Add(row);
            File.AppendAllText(Path.Combine(Out, "results.tsv"), row + "\n");
            Log($"RESULT {r} {id} {what} :: {detail}");
        }
        static void Check(bool ok, string id, string what, string detail) => Result(ok ? "PASS" : "FAIL", id, what, detail);

        static bool _done;
        static void Done(string why)
        {
            if (_done) return;
            _done = true;
            File.WriteAllText(Path.Combine(Out, "done.txt"), $"{why}\n{nPass} pass, {nFail} fail, {nNa} not assessed of {nPass + nFail + nNa}\n");
            Log($"DONE: {why} ({nPass} pass, {nFail} fail, {nNa} not assessed)");
        }

        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (!_done) { Result("FAIL", "T0", "overall timeout", $"{seconds:0} s"); Done("overall timeout"); }
        }

        // Steps the iterators by hand (nested ones on a stack) so an exception anywhere in the test is a FAIL row, not a
        // coroutine Unity silently drops.
        static IEnumerator Guard(IEnumerator root)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                IEnumerator top = stack.Peek();
                object cur;
                try
                {
                    if (!top.MoveNext()) { stack.Pop(); continue; }
                    cur = top.Current;
                }
                catch (Exception e) { Result("FAIL", "T1", "driver exception", e.ToString()); break; }
                if (cur is IEnumerator nested) { stack.Push(nested); continue; }
                yield return cur;
            }
            Done(nFail > 0 ? "finished with failures" : "finished");
        }

        static float DistXZ(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }
        static ZDO Z(ZDOID id) => ZDOMan.instance.GetZDO(id);
        static Vector3 PosOf(ZDOID id)
        {
            ZDO z = Z(id);
            if (z == null) return Vector3.zero;
            ZNetView v = ZNetScene.instance.FindInstance(z);
            return v != null ? v.transform.position : z.GetPosition();
        }
        static string StateOf(ZDO z) { int s = z.GetInt(KState, 0); return s >= 0 && s < StateNames.Length ? StateNames[s] : s.ToString(); }
        static float Ground(Vector3 p) => ZoneSystem.instance.GetGroundHeight(p);
        static Vector3 OnGround(Vector3 p) => new Vector3(p.x, Ground(p), p.z);

        static void SetCfg(object entry, object value) { entry.GetType().GetProperty("Value").SetValue(entry, value, null); }
        static object DaCfg(string field)
        {
            Type t = AccessTools_TypeByName("DvergrAllies.ConfigManager");
            FieldInfo f = t?.GetField(field, BindingFlags.Public | BindingFlags.Static);
            return f?.GetValue(null);
        }
        static Type AccessTools_TypeByName(string n)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType(n, false); if (t != null) return t; }
            return null;
        }

        // ---------------------------------------------------------------------------------------------------------- the test
        IEnumerator Run()
        {
            Log("waiting for the dedicated server's world");
            while (ZNet.instance == null || !ZNet.instance.IsServer() || ZNetScene.instance == null || ZoneSystem.instance == null ||
                   ObjectDB.instance == null || ZDOMan.instance == null || WorldGenerator.instance == null || !ZoneSystem.instance.IsActiveAreaLoaded())
                yield return new WaitForSeconds(1f);
            yield return new WaitForSeconds(10f);
            // 1.0.19: the world seed, so a scene-dependent result (K5's terrain) can be named and repeated.
            Log($"world up; dedicated {ZNet.instance.IsDedicated()}; peers {ZNet.instance.GetPeers().Count}; session {ZDOMan.GetSessionID()}; ZNet time {ZNet.instance.GetTime():O}; world seed '{WorldGenerator.instance?.m_world?.m_seedName}' ({WorldGenerator.instance?.m_world?.m_seed})");
            string seedName = WorldGenerator.instance?.m_world?.m_seedName ?? "";
            if (PinnedSeed != null)
                Check(seedName == PinnedSeed, "W0", "the world was made from the pinned seed (the scene is the same every run)",
                      $"pinned '{PinnedSeed}', world '{seedName}' ({WorldGenerator.instance?.m_world?.m_seed})");
            else
                Result("NA", "W0", "the world was made from a pinned seed",
                       $"random world (hunting mode): seed '{seedName}' ({WorldGenerator.instance?.m_world?.m_seed}); a random-world run is evidence for a hunt, not a gate verdict");

            // ---- configuration (live entries; nothing on disk changes) ----
            SetCfg(Configuration.enabled, false);                 // the keeper waits until the scene is staged
            SetCfg(Configuration.verboseLogging, true);
            SetCfg(Configuration.dwellSeconds, 210f);
            SetCfg(Configuration.minimumCycleSeconds, 15f);
            SetCfg(Configuration.claimIntervalSeconds, 5f);
            SetCfg(Configuration.settleTimeoutSeconds, 60f);
            SetCfg(Configuration.scanIntervalSeconds, 5f);
            object carry = DaCfg("CarryLimit");
            if (carry != null) SetCfg(carry, 5);                   // a haul inside one visit (Phase J uses 10)
            string taming = DaCfg("TamingItems") is object ti ? (string)ti.GetType().GetProperty("Value").GetValue(ti, null) : "";
            Log($"AFH ring {Configuration.ring.Value}, leash {Configuration.livestockLeashMeters.Value} m (max {Configuration.maxLeashMeters.Value}), dwell 210 s, reclaim 5 s; DvergrAllies CarryLimit -> 5 ({(carry != null ? "set" : "NOT FOUND")}), TamingItems '{taming}'");
            if (carry == null) { Result("NA", "S0", "DvergrAllies ConfigManager found by reflection", "DvergrAllies.ConfigManager.CarryLimit not found: is DvergrAllies loaded?"); yield break; }

            // ---- a meadow far from the world centre: the server's own reference point is (0,0) ----
            Vector3 S = Vector3.zero, dir = Vector3.zero;
            bool found = false;
            for (float r = 900f; r <= 2600f && !found; r += 60f)
                for (int a = 0; a < 24 && !found; a++)
                {
                    float ang = a * 15f * Mathf.Deg2Rad;
                    Vector3 s = new Vector3(Mathf.Cos(ang) * r, 0, Mathf.Sin(ang) * r);
                    foreach (Vector3 d in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
                        if (MeadowLine(s - d * 30f, s + d * 45f)) { S = s; dir = d; found = true; break; }
                }
            if (!found) { Result("NA", "S1", "a flat dry meadow line 75 m long found", "none between 900 and 2600 m"); yield break; }
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
            Vector3 post = S + dir * 30f;
            Log($"site {S} (zone {ZoneSystem.GetZone(S)}), post {post}, {DistXZ(S, Vector3.zero):0} m from the centre");

            // ---- load it (the driver's own anchor: the keeper is switched off) ----
            if (!ZoneAnchor.Set(S)) { Result("NA", "S2", "anchor the staging area", "ZoneAnchor.Set refused"); yield break; }
            Vector2s cz = ZoneSystem.GetZone(S);
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 120f)
            {
                int built = 0;
                for (int y = cz.y - 1; y <= cz.y + 1; y++)
                    for (int x = cz.x - 1; x <= cz.x + 1; x++)
                    {
                        var z = new Vector2s(x, y);
                        if (ZoneSystem.instance.m_zones.ContainsKey(z)) built++;
                        else ZoneSystem.instance.PokeLocalZone(z);     // generates a never-visited zone (the keeper itself never does)
                    }
                ZoneAnchor.PokeZones();
                if (built == 9) break;
                yield return new WaitForSeconds(0.25f);
            }
            for (int i = 0; i < 40; i++) { ZoneAnchor.PokeZones(); yield return new WaitForSeconds(0.25f); }   // let its objects instantiate
            Log($"staging area loaded after {Time.realtimeSinceStartup - t0:0} s");

            // ---- the scene ----
            GameObject stone = Spawn("AFH_KeeperStone", OnGround(S), Quaternion.LookRotation(dir));
            GameObject chest = Spawn("piece_chest_wood", OnGround(post + side * 3f), Quaternion.LookRotation(-dir));
            var trees = new List<GameObject>();
            foreach (Vector3 off in new[] { dir * 8f + side * 4f, dir * 10f - side * 5f, dir * 13f })
            {
                GameObject t = Spawn("Beech1", OnGround(post + off), Quaternion.identity);
                if (t != null) trees.Add(t);
            }
            GameObject worker = Spawn("AllyDvergrRogue", OnGround(post) + Vector3.up * 0.3f, Quaternion.LookRotation(dir));
            GameObject control = Spawn("AllyDvergrRogue", OnGround(S - dir * 25f) + Vector3.up * 0.3f, Quaternion.LookRotation(-dir));
            if (stone == null || chest == null || worker == null || control == null || trees.Count < 3)
            {
                Result("NA", "S3", "spawn the scene", $"stone {stone != null}, chest {chest != null}, worker {worker != null}, control {control != null}, trees {trees.Count}/3");
                yield break;
            }
            foreach (GameObject g in new[] { worker, control }) { BaseAI ai = g.GetComponent<BaseAI>(); if (ai != null) ai.enabled = false; }
            foreach (GameObject g in new[] { stone, chest })
            {
                ZDO pz = g.GetComponent<ZNetView>().GetZDO();
                pz.Set(ZDOVars.s_creator, FakeTamer);
                pz.Set(ZDOVars.s_creatorName, "JointTestTamer");
                WearNTear w = g.GetComponent<WearNTear>(); if (w != null) w.OnPlaced();
            }
            yield return null;
            yield return null;

            Tameable wt = worker.GetComponent<Tameable>(), ct = control.GetComponent<Tameable>();
            if (wt == null || ct == null) { Result("NA", "S4", "the Ally Dvergr carries a Tameable", "no Tameable on AllyDvergrRogue: DvergrAllies prefab setup did not run on the server"); yield break; }
            wt.Tame(); ct.Tame();
            if (worker.GetComponent("DvergrJobs") == null) { Result("NA", "S4", "the Ally Dvergr carries DvergrJobs", "no DvergrJobs component on the server's AllyDvergrRogue"); yield break; }

            ZDO wz = worker.GetComponent<ZNetView>().GetZDO(), kz = control.GetComponent<ZNetView>().GetZDO();
            ZDO sz = stone.GetComponent<ZNetView>().GetZDO(), chz = chest.GetComponent<ZNetView>().GetZDO();
            long now = ZNet.instance.GetTime().Ticks;
            wz.Set(ZDOVars.s_tameLastFeeding, now);
            kz.Set(ZDOVars.s_tameLastFeeding, now);
            ItemDrop axe = ObjectDB.instance.GetItemPrefab("AxeBronze").GetComponent<ItemDrop>();
            float dur = axe.m_itemData.GetMaxDurability();
            Vector3 cp = chest.transform.position;
            string chestKey = string.Join(";", chz.GetPrefab().ToString(CultureInfo.InvariantCulture), cp.x.ToString("R", CultureInfo.InvariantCulture),
                cp.y.ToString("R", CultureInfo.InvariantCulture), cp.z.ToString("R", CultureInfo.InvariantCulture));
            wz.Set(KJob, 4);                                         // Woodcutter
            wz.Set(KArg, "Wood");
            wz.Set(KPost, OnGround(post));
            wz.Set(KChest, chestKey);
            wz.Set(KTool, "AxeBronze;1;" + dur.ToString("R", CultureInfo.InvariantCulture));
            wz.Set(KTamer, FakeTamer);
            kz.Set(KJob, 2);                                         // Stay
            Log($"worker {wz.m_uid} job 4 Wood, post {OnGround(post)}, chest '{chestKey}', tool AxeBronze dur {dur}; control {kz.m_uid} job 2 (stay) at {DistXZ(control.transform.position, S):0} m");

            // food in the stone's store for the hunger visit (the Dvergr's own taming food)
            Container store = null;
            // 1.0.19: by name (the Wonderland contract's child AFH_Store), and only once it is active: the prefab now carries the
            // store as an INACTIVE template, so "any Container in the children" would find the template before Start mounts it
            for (int i = 0; i < 40 && store == null; i++)
            {
                Transform st = stone.transform.Find(KeeperStore.ChildName);
                store = st != null && st.gameObject.activeSelf ? st.GetComponent<Container>() : null;
                if (store == null) yield return new WaitForSeconds(0.25f);
            }
            string food = taming.Split(',').Select(s => s.Trim()).FirstOrDefault(s => s.Length > 0 && ObjectDB.instance.GetItemPrefab(s) != null);
            if (store == null || food == null) { Result("NA", "S5", "stock the Keeper Stone's store with Dvergr food", $"store {store != null}, food '{food}' from '{taming}'"); yield break; }
            store.GetInventory().AddItem(ObjectDB.instance.GetItemPrefab(food), 10);
            Log($"store holds {store.GetInventory().CountItems(ObjectDB.instance.GetItemPrefab(food).GetComponent<ItemDrop>().m_itemData.m_shared.m_name)} {food}");

            ZDOID W = wz.m_uid, K = kz.m_uid, ST = sz.m_uid, CH = chz.m_uid;
            var treeIds = trees.Select(t => t.GetComponent<ZNetView>().GetZDO().m_uid).ToList();
            string woodName = ObjectDB.instance.GetItemPrefab("Wood").GetComponent<ItemDrop>().m_itemData.m_shared.m_name;

            // ---- the tamer logs off: every object at the base belongs to a session nobody holds ----
            yield return new WaitForSeconds(2f);
            var ring = new List<ZDO>();
            ZDOMan.instance.FindSectorObjects(cz, new SimulationDistance(1, 0, true), ring);
            int compiler = "_TerrainCompiler".GetStableHashCode(), stamped = 0;
            foreach (ZDO z in ring) { if (z == null || !z.Persistent || z.GetPrefab() == compiler) continue; z.SetOwner(DeadOwner); stamped++; }
            ZoneAnchor.Clear();
            Log($"{stamped} object(s) stamped with the offline owner {DeadOwner}; anchor dropped, waiting for the base to unload");
            t0 = Time.realtimeSinceStartup;
            while (ZNetScene.instance.FindInstance(Z(W)) != null && Time.realtimeSinceStartup - t0 < 60f) yield return new WaitForSeconds(1f);
            bool unloaded = ZNetScene.instance.FindInstance(Z(W)) == null;
            Log($"base {(unloaded ? "unloaded" : "STILL LOADED")} after {Time.realtimeSinceStartup - t0:0} s; worker owner {Z(W).GetOwner()}, ZNet time {ZNet.instance.GetTime():O}");
            if (!unloaded) { Result("NA", "S6", "the base unloads once its anchor is dropped", "the worker is still instantiated after 60 s"); yield break; }
            Check(Z(W).GetOwner() == DeadOwner, "S7", "before the keeper: the worker belongs to the offline tamer and nothing is simulating it", $"owner {Z(W).GetOwner()}");

            // ================================================================ V1: a fed worker
            SetCfg(Configuration.enabled, true);
            SiteRegistry.RequestImmediateRescan();
            Visit v1 = new Visit("V1");
            yield return WaitHolding(ST, v1);
            // K0 prints its time either way (1.0.19): the rescan request above now waits 2 s, the 10 s floor and any scan in progress
            // (SiteRegistry.QueueRescan), where 1.0.18 and ec3eb8f1 started the scan at once. Earlier figures, from driver.log's
            // "V1: holding after" line: 4 s in run 20261213-134454 (1.0.18) and 4 s in run 20261213-140904 (ec3eb8f1), same pinned seed.
            string k0Time = $"held after {v1.Seconds:0.0} s of the 240 s budget (earlier: 4 s in 20261213-134454 on 1.0.18, 4 s in 20261213-140904 on ec3eb8f1)";
            if (!v1.Held) { Result("FAIL", "K0", "the keeper holds the site within 240 s of being switched on", $"NOT {k0Time}; phase '{KeeperManager.ActivePhase}', active site {KeeperManager.ActiveSiteId}"); yield break; }
            Result("PASS", "K0", "the keeper holds the site within 240 s of being switched on", k0Time);
            long me = ZDOMan.GetSessionID();
            Check(Z(W).GetOwner() == me && Z(CH).GetOwner() == me, "K1", "the keeper claimed the worker and its chest from the offline owner",
                $"worker owner {Z(W).GetOwner()}, chest owner {Z(CH).GetOwner()}, server session {me}");
            int bag0 = BagCount(Z(W));
            yield return Watch(v1, W, K, ST, CH, treeIds, woodName, hunger: false);

            Check(v1.WorkerTeleports == 0, "K2", "while fed, the worker is never walked back to the stone by the keeper's leash",
                $"{v1.WorkerTeleports} teleport(s) from outside the pen to the stone; furthest from the stone {v1.MaxDist:0.0} m (pen {Pen} m); {v1.Samples} samples over {v1.Seconds:0} s");
            bool worked = v1.TreesFelled > 0 || v1.MaxBag > bag0 || v1.MaxChestWood > 0;
            Check(worked && v1.MaxDist > Out_, "K3", "the worker works outside the pen (its job moves on: a tree falls, wood in its bag or in the chest)",
                $"trees felled {v1.TreesFelled}/{treeIds.Count}, most in its bag {v1.MaxBag}, wood in the chest {v1.MaxChestWood}, states {string.Join(" > ", v1.States)}, furthest {v1.MaxDist:0.0} m");
            Check(v1.ControlTeleports > 0, "K4", "control: the Dvergr on STAY outside the pen is still walked back to the stone (leash unchanged for non-workers)",
                $"{v1.ControlTeleports} teleport(s); control distance at start {v1.ControlStart:0.0} m, at end {v1.ControlEnd:0.0} m");

            // ================================================================ between visits: the worker goes hungry
            SetCfg(Configuration.enabled, false);
            t0 = Time.realtimeSinceStartup;
            while (KeeperManager.ActivePhase != "Idle" && Time.realtimeSinceStartup - t0 < 60f) yield return new WaitForSeconds(0.5f);
            yield return new WaitForSeconds(5f);
            Z(W).Set(ZDOVars.s_tameLastFeeding, 0L);
            Log($"worker made hungry (last fed 0) at {DistXZ(Z(W).GetPosition(), S):0.0} m from the stone, state {StateOf(Z(W))}, owner {Z(W).GetOwner()}");

            // ================================================================ V2: a hungry worker
            SetCfg(Configuration.enabled, true);
            Visit v2 = new Visit("V2");
            yield return WaitHolding(ST, v2);
            if (!v2.Held) { Result("FAIL", "H0", "the keeper holds the site again", $"phase '{KeeperManager.ActivePhase}'"); yield break; }
            yield return Watch(v2, W, K, ST, CH, treeIds, woodName, hunger: true);

            Check(v2.TeleportsWhileHungry > 0 || v2.MinDistWhileHungry <= Out_, "H1", "while hungry, the worker is brought into the pen (it stays on the leash)",
                $"{v2.TeleportsWhileHungry} teleport(s) to the stone while hungry; nearest while hungry {v2.MinDistWhileHungry:0.0} m; distance at start {v2.StartDist:0.0} m");
            Check(v2.FedAt >= 0f, "H2", "it eats the keeper's food at the stone (its last-fed time is written)",
                v2.FedAt >= 0f ? $"fed {v2.FedAt:0} s into the hold, {v2.FedDist:0.0} m from the stone" : "never fed during the hold");
            Check(v2.FedAt >= 0f && v2.TeleportsAfterFed == 0 && v2.MaxDistAfterFed > Out_, "H3", "once fed it is left alone again and goes back out past the pen",
                $"after eating: furthest {v2.MaxDistAfterFed:0.0} m, {v2.TeleportsAfterFed} teleport(s)");
            Check(v2.FedAt >= 0f && v2.LastState != "Hungry", "H4", "once fed its job state is no longer Hungry", $"states {string.Join(" > ", v2.States)}");

            // The bar DvergrAllies set for its headless fix (4 Dec): wood in the drop chest during a keeper hold, tamer offline, axe whole.
            int chestWood = Mathf.Max(v1.MaxChestWood, v2.MaxChestWood);
            Check(chestWood > 0, "K5", "wood reaches the drop chest during a keeper hold, with the tamer offline",
                $"most wood seen in the chest: {chestWood} (V1 {v1.MaxChestWood}, V2 {v2.MaxChestWood}); trees felled {v2.TreesFelled}/{treeIds.Count}; most in its bag V1 {v1.MaxBag}, V2 {v2.MaxBag}");
            string tool = Z(W) != null ? Z(W).GetString(KTool, "") : "";
            string[] tp = tool.Split(';');
            float left = tp.Length == 3 && float.TryParse(tp[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float toolLeft) ? toolLeft : -1f;
            bool brokenSeen = v1.States.Contains("ToolBroken") || v2.States.Contains("ToolBroken");
            Check(left > 0f && !brokenSeen, "K6", "the axe is not broken after both holds",
                $"tool '{tool}' ({left:0.#} of {dur:0.#} left); ToolBroken seen {brokenSeen}; states V1 {string.Join(" > ", v1.States)}; V2 {string.Join(" > ", v2.States)}");
        }

        static bool MeadowLine(Vector3 a, Vector3 b)
        {
            for (int i = 0; i <= 15; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / 15f);
                if (WorldGenerator.instance.GetBiome(p.x, p.z) != Heightmap.Biome.Meadows) return false;
                float h = WorldGenerator.instance.GetHeight(p.x, p.z);
                if (h < ZoneSystem.instance.m_waterLevel + 3f || h > ZoneSystem.instance.m_waterLevel + 25f) return false;
            }
            float h0 = WorldGenerator.instance.GetHeight(a.x, a.z), h1 = WorldGenerator.instance.GetHeight(b.x, b.z);
            return Mathf.Abs(h0 - h1) < 6f;
        }

        static GameObject Spawn(string name, Vector3 pos, Quaternion rot)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(name);
            if (prefab == null) { Log($"prefab {name} not found"); return null; }
            return UnityEngine.Object.Instantiate(prefab, pos, rot);
        }

        static int BagCount(ZDO z)
        {
            int n = 0;
            foreach (string part in z.GetString(KBag, "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = part.Split(':');
                if (p.Length == 3 && int.TryParse(p[2], out int c)) n += c;
            }
            return n;
        }

        class Visit
        {
            public string Name; public bool Held; public int Samples; public float Seconds;
            public int WorkerTeleports, ControlTeleports, TreesFelled, MaxBag, MaxChestWood;
            public float MaxDist, ControlStart = -1f, ControlEnd, StartDist = -1f;
            public int TeleportsWhileHungry, TeleportsAfterFed; public float MinDistWhileHungry = 9999f, FedAt = -1f, FedDist, MaxDistAfterFed;
            public List<string> States = new List<string>(); public string LastState = "";
            public Visit(string n) { Name = n; }
        }

        IEnumerator WaitHolding(ZDOID stone, Visit v)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 240f)
            {
                if (KeeperManager.ActivePhase == "Holding" && KeeperManager.ActiveSiteId == stone) { v.Held = true; break; }
                yield return new WaitForSeconds(0.25f);
            }
            v.Seconds = Time.realtimeSinceStartup - t0;
            Log($"{v.Name}: {(v.Held ? "holding" : "NOT holding")} after {Time.realtimeSinceStartup - t0:0} s (phase {KeeperManager.ActivePhase})");
        }

        IEnumerator Watch(Visit v, ZDOID W, ZDOID K, ZDOID ST, ZDOID CH, List<ZDOID> trees, string woodName, bool hunger)
        {
            Vector3 S = Z(ST).GetPosition();
            float t0 = Time.realtimeSinceStartup, lastLog = -99f;
            float prevW = DistXZ(PosOf(W), S), prevK = DistXZ(PosOf(K), S);
            v.StartDist = prevW; v.ControlStart = prevK;
            while (KeeperManager.ActivePhase == "Holding" && Time.realtimeSinceStartup - t0 < 300f)
            {
                yield return new WaitForSeconds(0.5f);
                ZDO wz = Z(W);
                if (wz == null) { Log($"{v.Name}: the worker's ZDO is gone"); break; }
                float el = Time.realtimeSinceStartup - t0;
                float dW = DistXZ(PosOf(W), S), dK = Z(K) != null ? DistXZ(PosOf(K), S) : -1f;
                bool hungry = hunger && v.FedAt < 0f;
                if (hunger && v.FedAt < 0f && wz.GetLong(ZDOVars.s_tameLastFeeding, 0L) > 0L) { v.FedAt = el; v.FedDist = dW; hungry = false; Log($"{v.Name}: the worker ate at {el:0} s, {dW:0.0} m from the stone"); }

                bool wJump = prevW > Out_ && dW < 3.5f, kJump = prevK > Out_ && dK >= 0f && dK < 3.5f;
                if (wJump) { if (!hunger) v.WorkerTeleports++; else if (hungry) v.TeleportsWhileHungry++; else v.TeleportsAfterFed++; Log($"{v.Name}: worker teleported {prevW:0.0} -> {dW:0.0} m at {el:0} s ({(hungry ? "hungry" : "fed")})"); }
                if (kJump) { v.ControlTeleports++; Log($"{v.Name}: control teleported {prevK:0.0} -> {dK:0.0} m at {el:0} s"); }
                if (!hunger) v.MaxDist = Mathf.Max(v.MaxDist, dW);
                if (hungry) v.MinDistWhileHungry = Mathf.Min(v.MinDistWhileHungry, dW);
                if (hunger && v.FedAt >= 0f) v.MaxDistAfterFed = Mathf.Max(v.MaxDistAfterFed, dW);

                string st = StateOf(wz);
                if (v.States.Count == 0 || v.States[v.States.Count - 1] != st) v.States.Add(st);
                v.LastState = st;
                v.MaxBag = Mathf.Max(v.MaxBag, BagCount(wz));
                v.TreesFelled = trees.Count(id => { ZDO t = Z(id); return t == null || !t.IsValid(); });
                ZNetView cv = Z(CH) != null ? ZNetScene.instance.FindInstance(Z(CH)) : null;
                Container cont = cv != null ? cv.GetComponent<Container>() : null;
                if (cont != null) v.MaxChestWood = Mathf.Max(v.MaxChestWood, cont.GetInventory().CountItems(woodName));
                v.ControlEnd = dK; prevW = dW; prevK = dK; v.Samples++; v.Seconds = el;
                if (el - lastLog >= 10f)
                {
                    lastLog = el;
                    Log($"{v.Name} {el,4:0}s worker {dW,5:0.0} m {st,-10} bag {BagCount(wz),2} owner {(wz.GetOwner() == ZDOMan.GetSessionID() ? "keeper" : wz.GetOwner().ToString())} fed {(wz.GetLong(ZDOVars.s_tameLastFeeding, 0L) > 0 ? "yes" : "NO")} | control {dK,5:0.0} m | trees felled {v.TreesFelled} | chest wood {v.MaxChestWood}");
                }
            }
            Log($"{v.Name}: hold ended after {Time.realtimeSinceStartup - t0:0} s (phase {KeeperManager.ActivePhase})");
        }
    }
}
