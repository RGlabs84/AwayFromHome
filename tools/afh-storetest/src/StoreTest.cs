// AwayFromHome 1.0.19 Keeper Stone store driver, run INSIDE a headless dedicated server (see AFHStoreTest.csproj for the modes).
//
// MODE store (tools\server-smoke.ps1, Away From Home alone):
//   T1-T4  the prefab carries the store as an inactive template child AFH_Store (what Wonderland's prefab scan reads), sized
//          from the settings, pointed at the stone's own ZNetView, and the only Container anywhere on the prefab
//   C1-C4  StoreWidth / StoreHeight exist, default 4 x 2, range 1 to 8, and are synced (in ServerSync's list); versions 1.0.19
//   L1-L2  a placed stone reuses that child (one Container, active, on the stone's ZDO), at the configured size
//   N1-N2  StoredItemCount: 0 when empty, the number of stacks when stocked (1.0.18 read a byte array as a string: always 0)
//   G1-G2  the admin removal guard refuses a stocked stone; control: an empty stone IS removed by the same call
//   W1-W5  width only grows: a raised width widens the template and new stores; a stone with an item in column 6, loaded at
//          StoreWidth 4, opens 6 wide with the item; an empty stone opens 4 wide; StoreHeight 1 keeps a stack in row 2
//   R1-R3  reload before write: a stack written straight into the ZDO (as a vacuum does) survives the store's own next write;
//          control: the same write through the copy in memory loses it (the race this fixes is real)
//   F1     the feeder's serving carries afh_serving_of (the stone's id hash) for a hungry, tameable boar
//
//   E, A, P, K  the design claims that had no rig (2026-12-13): see KeeperChecks.cs
//
// MODE joint1 / joint2 (run-wonderland-joint.ps1, Away From Home + Wonderland, two boots of one world): see JointPhase below.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AwayFromHome;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace AFHStoreTest
{
    [BepInPlugin("wubarrk.afhstoretest", "AFHStoreTest", "0.1.0")]
    [BepInDependency("wubarrk.AwayFromHome")]
    public partial class StoreTest : BaseUnityPlugin
    {
        static string Out, Mode;
        static int nPass, nFail, nNa;

        static StoreTest Inst;   // 1.0.19: K6's sampler starts a coroutine from a Harmony postfix

        void Awake()
        {
            Inst = this;
            Out = Environment.GetEnvironmentVariable("AFHST_OUT");
            Mode = Environment.GetEnvironmentVariable("AFHST_MODE") ?? "store";
            if (string.IsNullOrEmpty(Out)) { Logger.LogInfo("AFHStoreTest: AFHST_OUT not set - idle."); return; }
            Directory.CreateDirectory(Out);
            File.WriteAllText(Path.Combine(Out, "results.tsv"), "result\tid\tcheck\tdetail\n");
            IEnumerator body = Mode == "store" ? StoreAll() : Mode == "joint1" ? Joint1() : Mode == "joint2" ? Joint2() : null;
            if (body == null) { Result("NA", "M0", "a known AFHST_MODE", $"'{Mode}'"); Done("unknown mode"); return; }
            StartCoroutine(Guard(body));
            float timeout = float.TryParse(Environment.GetEnvironmentVariable("AFHST_TIMEOUT"), out float t) ? t : 600f;
            StartCoroutine(Watchdog(timeout));
        }

        // ---------------------------------------------------------------------------------------------------------- plumbing
        static void Log(string s) { Debug.Log("[AFHST] " + s); try { File.AppendAllText(Path.Combine(Out, "driver.log"), $"{DateTime.Now:HH:mm:ss} {s}\n"); } catch { } }

        static void Result(string r, string id, string what, string detail = "")
        {
            if (r == "PASS") nPass++; else if (r == "FAIL") nFail++; else nNa++;
            string row = $"{r}\t{id}\t{what}\t{detail}".Replace("\n", " ");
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

        // Steps the iterators by hand so an exception anywhere is a FAIL row, not a coroutine Unity silently drops.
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

        static void SetCfg<T>(ConfigEntry<T> entry, T value) => entry.Value = value;
        static float Ground(Vector3 p) => ZoneSystem.instance.GetGroundHeight(p);
        static Vector3 OnGround(Vector3 p) => new Vector3(p.x, Ground(p), p.z);

        static GameObject Spawn(string name, Vector3 pos, Quaternion rot)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(name);
            if (prefab == null) { Log($"prefab {name} not found"); return null; }
            return UnityEngine.Object.Instantiate(prefab, pos, rot);
        }

        static ZDO ZdoOf(GameObject g) => g != null && g.GetComponent<ZNetView>() is ZNetView v ? v.GetZDO() : null;

        static Container Mounted(GameObject stone)
        {
            if (stone == null) return null;
            Transform t = stone.transform.Find(KeeperStore.ChildName);
            return t != null && t.gameObject.activeSelf ? t.GetComponent<Container>() : null;
        }

        // Waits for KeeperStore.Start to mount the store; the result lands in _mounted.
        static Container _mounted;
        static IEnumerator WaitMounted(GameObject stone)
        {
            _mounted = null;
            for (int i = 0; i < 40 && _mounted == null; i++) { _mounted = Mounted(stone); if (_mounted == null) yield return new WaitForSeconds(0.25f); }
        }

        static string SharedName(string prefab) => ObjectDB.instance.GetItemPrefab(prefab)?.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_name ?? prefab;

        // What a stored blob holds, read through a scratch Inventory big enough that nothing is refused.
        static Inventory Scratch(byte[] blob)
        {
            var inv = new Inventory("afhst_scratch", null, 32, 32);
            if (blob != null && blob.Length > 0) inv.Load(new ZPackage(blob));
            return inv;
        }
        static int CountIn(byte[] blob, string prefab) => Scratch(blob).CountItems(SharedName(prefab));
        static byte[] Blob(ZDO z) => z?.GetByteArray(ZDOVars.s_items);

        // A stack written straight into a stone's ZDO, the way a vacuum (Wonderland's ZdoInventoryIO) writes one.
        // At the store's own size, as Wonderland loads it (ZdoInventoryIO.Load(zdo, width, height)), so the stack lands in a real slot.
        static void WriteLikeAVacuum(ZDO z, int width, int height, string prefab, int amount)
        {
            var inv = new Inventory("afhst_vacuum", null, width, height);
            byte[] blob = Blob(z);
            if (blob != null && blob.Length > 0) inv.Load(new ZPackage(blob));
            inv.AddItem(prefab, amount, 1, 0, 0L, "", false);
            var pkg = new ZPackage();
            inv.Save(pkg);
            z.Set(ZDOVars.s_items, pkg.GetArray());
        }

        static string Describe(byte[] blob)
        {
            Inventory inv = Scratch(blob);
            return string.Join(", ", inv.GetAllItems().Select(i => $"{i.m_dropPrefab?.name ?? i.m_shared.m_name} x{i.m_stack} @({i.m_gridPos.x},{i.m_gridPos.y})").ToArray());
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

        static IEnumerator WaitWorld()
        {
            Log($"waiting for the dedicated server's world (mode {Mode})");
            while (ZNet.instance == null || !ZNet.instance.IsServer() || ZNetScene.instance == null || ZoneSystem.instance == null ||
                   ObjectDB.instance == null || ZDOMan.instance == null || WorldGenerator.instance == null || !ZoneSystem.instance.IsActiveAreaLoaded())
                yield return new WaitForSeconds(1f);
            yield return new WaitForSeconds(5f);
            // The keeper stays off: these tests own every object they make, and a keeper visit would move ownership around.
            SetCfg(Configuration.enabled, false);
            SetCfg(Configuration.verboseLogging, true);
            Log($"world up; dedicated {ZNet.instance.IsDedicated()}; AwayFromHome {Plugin.PluginVersion}; StoreWidth {Configuration.storeWidth?.Value}, StoreHeight {Configuration.storeHeight?.Value}");
        }

        // A flat dry meadow far from the centre, anchored and loaded; the result lands in _site / _dir.
        static Vector3 _site, _dir;
        static bool _siteOk;
        static IEnumerator LoadSite(Vector3? at)
        {
            _siteOk = false;
            if (at.HasValue) { _site = at.Value; _dir = Vector3.forward; }
            else
            {
                bool found = false;
                for (float r = 900f; r <= 2600f && !found; r += 60f)
                    for (int a = 0; a < 24 && !found; a++)
                    {
                        float ang = a * 15f * Mathf.Deg2Rad;
                        Vector3 s = new Vector3(Mathf.Cos(ang) * r, 0, Mathf.Sin(ang) * r);
                        foreach (Vector3 d in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
                            if (MeadowLine(s - d * 30f, s + d * 45f)) { _site = s; _dir = d; found = true; break; }
                    }
                if (!found) { Result("NA", "S1", "a flat dry meadow found", "none between 900 and 2600 m"); yield break; }
            }
            if (!ZoneAnchor.Set(_site)) { Result("NA", "S2", "anchor the staging area", "ZoneAnchor.Set refused"); yield break; }
            Vector2s cz = ZoneSystem.GetZone(_site);
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 120f)
            {
                int built = 0;
                for (int y = cz.y - 1; y <= cz.y + 1; y++)
                    for (int x = cz.x - 1; x <= cz.x + 1; x++)
                    {
                        var z = new Vector2s(x, y);
                        if (ZoneSystem.instance.m_zones.ContainsKey(z)) built++;
                        else ZoneSystem.instance.PokeLocalZone(z);
                    }
                ZoneAnchor.PokeZones();
                if (built == 9) break;
                yield return new WaitForSeconds(0.25f);
            }
            for (int i = 0; i < 40; i++) { ZoneAnchor.PokeZones(); yield return new WaitForSeconds(0.25f); }
            Log($"site {_site} (zone {cz}) loaded after {Time.realtimeSinceStartup - t0:0} s");
            _siteOk = true;
        }

        static GameObject PlaceStone(Vector3 at)
        {
            GameObject s = Spawn("AFH_KeeperStone", OnGround(at), Quaternion.LookRotation(_dir));
            ZDO z = ZdoOf(s);
            if (z != null)
            {
                z.Set(ZDOVars.s_creator, 424242L);
                z.Set(ZDOVars.s_creatorName, "StoreTestTamer");
                s.GetComponent<WearNTear>()?.OnPlaced();
            }
            return s;
        }

        // ---------------------------------------------------------------------------------------------------------- store
        IEnumerator StoreMode()
        {
            yield return WaitWorld();

            // ---- T: the prefab's template ----
            GameObject prefab = ZNetScene.instance.GetPrefab("AFH_KeeperStone");
            Transform tc = prefab != null ? prefab.transform.Find(KeeperStore.ChildName) : null;
            Container tpl = tc != null ? tc.GetComponent<Container>() : null;
            Container[] onPrefab = prefab != null ? prefab.GetComponentsInChildren<Container>(true) : new Container[0];
            Check(tpl != null && !tc.gameObject.activeSelf, "T1", "the AFH_KeeperStone prefab carries child AFH_Store with a Container, inactive",
                $"prefab {prefab != null}, child {tc != null}, container {tpl != null}, activeSelf {(tc != null ? tc.gameObject.activeSelf.ToString() : "-")}");
            Check(onPrefab.Length == 1 && onPrefab[0] == tpl && prefab.GetComponent<Container>() == null, "T2",
                "Wonderland's scan (GetComponentInChildren<Container>(true)) finds exactly that template; the root has no Container (the hover stays the stone's)",
                $"{onPrefab.Length} Container(s) on the prefab, root Container {(prefab != null && prefab.GetComponent<Container>() != null)}");
            Check(tpl != null && tpl.m_width == 4 && tpl.m_height == 2, "T3", "the template is 4 x 2 at the default settings",
                tpl != null ? $"{tpl.m_width} x {tpl.m_height}" : "no template");
            Check(tpl != null && tpl.m_rootObjectOverride == prefab.GetComponent<ZNetView>() && !tpl.m_autoDestroyEmpty, "T4",
                "the template saves into the stone's own ZDO (m_rootObjectOverride = the stone's ZNetView) and never destroys an empty stone",
                tpl != null ? $"override {(tpl.m_rootObjectOverride != null ? tpl.m_rootObjectOverride.name : "null")}, autoDestroyEmpty {tpl.m_autoDestroyEmpty}" : "no template");

            // ---- C: the settings ----
            ConfigEntry<int> w = Configuration.storeWidth, h = Configuration.storeHeight;
            var wr = w?.Description.AcceptableValues as AcceptableValueRange<int>;
            var hr = h?.Description.AcceptableValues as AcceptableValueRange<int>;
            Check(w != null && h != null && (int)w.DefaultValue == 4 && (int)h.DefaultValue == 2 && w.Definition.Section == "1 - General" && h.Definition.Section == "1 - General",
                "C1", "StoreWidth / StoreHeight exist in '1 - General', default 4 / 2",
                w != null && h != null ? $"[{w.Definition.Section}] {w.Definition.Key}={w.DefaultValue}, {h.Definition.Key}={h.DefaultValue}" : "missing");
            Check(wr != null && hr != null && wr.MinValue == 1 && wr.MaxValue == 8 && hr.MinValue == 1 && hr.MaxValue == 8, "C2", "both are limited to 1 to 8",
                wr != null && hr != null ? $"width {wr.MinValue}-{wr.MaxValue}, height {hr.MinValue}-{hr.MaxValue}" : "no range");
            var synced = SyncedKeys();
            Check(synced.Contains("1 - General_StoreWidth") && synced.Contains("1 - General_StoreHeight"), "C3",
                "both are in ServerSync's synced list (the server's value wins once LockConfiguration is on)", $"{synced.Count} synced entries; StoreWidth {synced.Contains("1 - General_StoreWidth")}, StoreHeight {synced.Contains("1 - General_StoreHeight")}");
            Check(Configuration.configSync.CurrentVersion == "1.0.19" && Configuration.configSync.MinimumRequiredVersion == "1.0.19", "C4",
                "ServerSync handshake: CurrentVersion and MinimumRequiredVersion are 1.0.19 (a 1.0.18 client is refused)",
                $"current {Configuration.configSync.CurrentVersion}, minimum {Configuration.configSync.MinimumRequiredVersion}");

            yield return LoadSite(null);
            if (!_siteOk) yield break;
            Vector3 side = Vector3.Cross(Vector3.up, _dir).normalized;

            // ---- L / N: a placed stone ----
            GameObject a = PlaceStone(_site);
            yield return WaitMounted(a);
            Container ca = _mounted;
            ZDO za = ZdoOf(a);
            Container[] onA = a != null ? a.GetComponentsInChildren<Container>(true) : new Container[0];
            Check(ca != null && onA.Length == 1 && onA[0] == ca, "L1", "a placed stone reuses the template child: one Container, mounted (active)",
                $"{onA.Length} Container(s), mounted {ca != null}");
            Check(ca != null && ca.m_nview == a.GetComponent<ZNetView>() && ca.m_width == 4 && ca.GetInventory()?.GetHeight() == 2, "L2",
                "its store saves on the stone's ZDO and opens 4 x 2", ca != null ? $"nview is the stone's {ca.m_nview == a.GetComponent<ZNetView>()}, {ca.m_width} x {ca.GetInventory()?.GetHeight()}" : "not mounted");
            if (ca == null) yield break;

            Check(KeeperStore.StoredItemCount(za) == 0, "N1", "StoredItemCount of an empty stone is 0", $"{KeeperStore.StoredItemCount(za)}");
            ca.GetInventory().AddItem("Wood", 10, 1, 0, 0L, "", false);
            ca.GetInventory().AddItem("Stone", 5, 1, 0, 0L, "", false);
            yield return null;
            int nA = KeeperStore.StoredItemCount(za);
            Check(nA == 2, "N2", "StoredItemCount of a stone holding 2 stacks is 2 (1.0.18 always said 0)",
                $"count {nA}; blob {Blob(za)?.Length ?? 0} bytes [{Describe(Blob(za))}]; the 1.0.18 string read gives '{za.GetString(ZDOVars.s_items, "")}'");

            // ---- G: the admin guard ----
            ZDOID aId = za.m_uid;
            SiteRegistry.RPC_AdminRemove(ZDOMan.GetSessionID(), aId);
            yield return new WaitForSeconds(1f);
            ZDO stillA = ZDOMan.instance.GetZDO(aId);
            Check(stillA != null && stillA.IsValid() && KeeperStore.StoredItemCount(stillA) == 2, "G1", "the admin removal guard refuses a stocked stone (its ZDO and its 2 stacks stay)",
                $"ZDO {(stillA != null ? "present" : "GONE")}, stacks {(stillA != null ? KeeperStore.StoredItemCount(stillA) : -1)}");
            GameObject d = PlaceStone(_site + _dir * 6f);
            yield return WaitMounted(d);
            ZDOID dId = ZdoOf(d).m_uid;
            SiteRegistry.RPC_AdminRemove(ZDOMan.GetSessionID(), dId);
            yield return new WaitForSeconds(1f);
            ZDO stillD = ZDOMan.instance.GetZDO(dId);
            Check(stillD == null || !stillD.IsValid(), "G2", "control: the same call removes an EMPTY stone (so G1 was the guard, not a broken call)",
                $"empty stone's ZDO {(stillD == null ? "removed" : "still there")}");

            // ---- W: width only grows ----
            SetCfg(Configuration.storeWidth, 6);
            Check(KeeperStore.Template != null && KeeperStore.Template.m_width == 6, "W1", "raising StoreWidth to 6 resizes the prefab's template at once",
                $"template width {KeeperStore.Template?.m_width}");
            GameObject b = PlaceStone(_site + _dir * 12f);
            yield return WaitMounted(b);
            Container cb = _mounted;
            ZDO zb = ZdoOf(b);
            if (cb == null) { Result("FAIL", "W2", "a stone placed at StoreWidth 6 mounts its store", "not mounted"); yield break; }
            cb.GetInventory().AddItem("Wood", 7, 1, 0, 0L, "", new Vector2i(5, 0), false);
            cb.GetInventory().AddItem("Resin", 4, 1, 0, 0L, "", new Vector2i(1, 1), false);
            yield return null;
            KeeperStore.StoreExtent eb = KeeperStore.ReadExtent(Blob(zb));
            Check(cb.m_width == 6 && eb.PositionsKnown && eb.MaxX == 5 && eb.Count == 2, "W2", "a stone placed at StoreWidth 6 opens 6 wide and saves a stack in column 6",
                $"width {cb.m_width}; blob [{Describe(Blob(zb))}], extent count {eb.Count} maxX {eb.MaxX} maxY {eb.MaxY}");

            // Lower both settings, then load a stone whose ZDO already holds that store (the blob is copied in before Start runs).
            SetCfg(Configuration.storeWidth, 4);
            SetCfg(Configuration.storeHeight, 1);
            GameObject c = PlaceStone(_site + _dir * 18f);
            ZDO zc = ZdoOf(c);
            zc.Set(ZDOVars.s_items, Blob(zb));
            yield return WaitMounted(c);
            Container cc = _mounted;
            ItemDrop.ItemData at5 = cc?.GetInventory()?.GetItemAt(5, 0);
            ItemDrop.ItemData at11 = cc?.GetInventory()?.GetItemAt(1, 1);
            Check(cc != null && cc.m_width == 6 && at5 != null && at5.m_stack == 7, "W3",
                "at StoreWidth 4, a stone holding a stack in column 6 opens 6 wide and keeps that stack (grow-only width)",
                cc != null ? $"width {cc.m_width}, item at (5,0): {(at5 != null ? at5.m_shared.m_name + " x" + at5.m_stack : "NONE")}" : "not mounted");
            Check(cc != null && cc.GetInventory().GetHeight() >= 2 && at11 != null && at11.m_stack == 4, "W4",
                "at StoreHeight 1, the same stone keeps its stack in row 2 (vanilla grows the rows back to fit)",
                cc != null ? $"rows {cc.GetInventory().GetHeight()}, item at (1,1): {(at11 != null ? at11.m_shared.m_name + " x" + at11.m_stack : "NONE")}" : "not mounted");
            if (cc != null)
            {
                cc.GetInventory().AddItem("Stone", 1, 1, 0, 0L, "", false);   // make the owner save, then read the ZDO back
                yield return null;
                KeeperStore.StoreExtent ec = KeeperStore.ReadExtent(Blob(zc));
                Check(ec.MaxX == 5 && CountIn(Blob(zc), "Wood") == 7 && CountIn(Blob(zc), "Resin") == 4, "W4b", "after the owner saves that stone, its ZDO still holds both stacks",
                    $"[{Describe(Blob(zc))}]");
            }
            GameObject e = PlaceStone(_site + _dir * 24f);
            yield return WaitMounted(e);
            Check(_mounted != null && _mounted.m_width == 4 && _mounted.GetInventory().GetHeight() == 1, "W5", "an empty stone placed at 4 x 1 opens 4 x 1 (new stones take the lower setting)",
                _mounted != null ? $"{_mounted.m_width} x {_mounted.GetInventory().GetHeight()}" : "not mounted");
            SetCfg(Configuration.storeWidth, 4);
            SetCfg(Configuration.storeHeight, 2);

            // ---- R: reload before write ----
            KeeperStore ks = a.GetComponent<KeeperStore>();
            string resin = SharedName("Resin"), wood = SharedName("Wood");
            WriteLikeAVacuum(za, ca.m_width, ca.GetInventory().GetHeight(), "Resin", 3);
            Inventory fresh = ks.FreshInventory();
            Check(fresh.CountItems(resin) == 3, "R1", "FreshInventory sees a stack written straight into the ZDO (as Wonderland's vacuum writes)",
                $"resin in the store {fresh.CountItems(resin)} of 3");
            fresh.RemoveOneItem(fresh.GetItem(wood));                     // the feeder's / restocker's write
            Check(CountIn(Blob(za), "Resin") == 3 && CountIn(Blob(za), "Wood") == 9, "R2", "the store's own next write (one wood out) keeps that stack in the ZDO",
                $"[{Describe(Blob(za))}]");
            WriteLikeAVacuum(za, ca.m_width, ca.GetInventory().GetHeight(), "Resin", 2);                              // the ZDO now holds 5 resin
            Inventory stale = ca.GetInventory();                           // the copy in memory, no reload: 1.0.18's path
            stale.RemoveOneItem(stale.GetItem(wood));
            int left = CountIn(Blob(za), "Resin");
            if (left == 3) Result("PASS", "R3", "control: the same write through the copy in memory DOES lose the vacuumed stack (the race is real)", $"resin in the ZDO {left} of 5");
            else Result("NA", "R3", "control: the same write through the copy in memory loses the vacuumed stack", $"did not reproduce: resin in the ZDO {left} of 5");

            // ---- F: the serving mark ----
            GameObject f = PlaceStone(_site + side * 30f);
            yield return WaitMounted(f);
            Container cf = _mounted;
            ZDO zf = ZdoOf(f);
            GameObject boar = Spawn("Boar", OnGround(_site + side * 30f - _dir * 5f) + Vector3.up * 0.3f, Quaternion.identity);
            MonsterAI mai = boar != null ? boar.GetComponent<MonsterAI>() : null;
            string food = mai?.m_consumeItems?.Select(i => i != null ? i.gameObject.name : null).FirstOrDefault(n => n != null && ObjectDB.instance.GetItemPrefab(n) != null);
            if (cf == null || boar == null || boar.GetComponent<Tameable>() == null || food == null)
            {
                Result("NA", "F1", "the feeder marks its serving", $"store {cf != null}, boar {boar != null}, tameable {boar?.GetComponent<Tameable>() != null}, food '{food}'");
                yield break;
            }
            Character bc = boar.GetComponent<Character>();
            bc.m_walkSpeed = bc.m_runSpeed = bc.m_speed = 0f;              // it must not walk over and eat the serving before it is read
            cf.GetInventory().AddItem(food, 5, 1, 0, 0L, "", false);
            ZDOID serving = ZDOID.None;
            float t0 = Time.time;
            while (Time.time - t0 < 25f && serving == ZDOID.None) { serving = zf.GetZDOID(KeeperFeeder.ServingKey); yield return new WaitForSeconds(0.2f); }
            ZDO sz = serving != ZDOID.None ? ZDOMan.instance.GetZDO(serving) : null;
            int mark = sz != null ? sz.GetInt(KeeperStore.ServingOfKey) : 0;
            int want = zf.m_uid.GetHashCode() != 0 ? zf.m_uid.GetHashCode() : 1;
            Check(sz != null && mark == want, "F1", "the serving the feeder puts out carries afh_serving_of = the stone's id hash (the vacuum's do-not-take mark)",
                serving == ZDOID.None ? $"no serving within 25 s (food '{food}', hungry boar {Vector3.Distance(boar.transform.position, f.transform.position):0.0} m away)" : $"serving {serving}: afh_serving_of {mark}, expected {want}");
        }

        static HashSet<string> SyncedKeys()
        {
            var keys = new HashSet<string>();
            try
            {
                FieldInfo fi = typeof(ServerSync.ConfigSync).GetField("allConfigs", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (fi?.GetValue(Configuration.configSync) is IEnumerable all)
                    foreach (object o in all)
                    {
                        var own = o as ServerSync.OwnConfigEntryBase;
                        if (own != null && own.SynchronizedConfig) keys.Add(own.BaseConfig.Definition.Section + "_" + own.BaseConfig.Definition.Key);
                    }
            }
            catch (Exception ex) { Log("reading ServerSync's list failed: " + ex.Message); }
            return keys;
        }
    }
}
