// AwayFromHome 1.0.19 x Wonderland 1.13.1 joint test: two boots of one world (run-wonderland-joint.ps1).
//
// Boot 1 (joint1), StoreWidth 6 written into the AFH config by the runner:
//   J0  Wonderland's container registry lists AFH_KeeperStone (the template child is found; the registry was rebuilt after AFH
//       registered its prefab)
//   J1  a matching item dropped near a stocked stone ends up in the stone's s_items, and leaves the ground
//   J2  the serving the stone's feeder puts out stays on the ground through the vacuum passes (afh_serving_of)
//   J3  control: an identical item WITHOUT the mark, near the same stone, IS vacuumed (so J2 was the mark, not range)
//   J4  Wonderland grows no rows on the stone: nothing is parked below the configured rows
//   then the store is stocked out to column 6, the world is saved and the state written to state.txt.
// Boot 2 (joint2), StoreWidth lowered to 4 by the runner:
//   J5  the stone opens 6 wide at StoreWidth 4 (grow-only), with every stack of boot 1 still in its ZDO
//   J6  Wonderland vacuums into it again (a fresh matching drop), and after that write every stack of boot 1 is STILL there,
//       the column-6 stack included (Wonderland must not load it at the template's narrower width, nor move the column out)
//   J8  W4's option (a): on that narrowed stone a NEW vacuumed stack lands at x < StoreWidth (4); outer stacks stay
//   (J7, a 1.0.18 client refused, is not assessed by this rig: no client joins. The server smoke's C4 shows the version floor.)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using AwayFromHome;
using UnityEngine;

namespace AFHStoreTest
{
    public partial class StoreTest
    {
        static Type FindType(string n)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType(n, false); if (t != null) return t; }
            return null;
        }

        static MethodInfo _nudge;
        static void Nudge(Vector3 at)
        {
            try
            {
                if (_nudge == null) _nudge = FindType("Wonderland.Subsystems.ItemFlow.VacuumEngine")?.GetMethod("NudgeAround", BindingFlags.Public | BindingFlags.Static);
                _nudge?.Invoke(null, new object[] { at });
            }
            catch (Exception ex) { Log("NudgeAround failed: " + (ex.InnerException?.Message ?? ex.Message)); }
        }

        static string WonderlandVersion()
        {
            Type p = FindType("Wonderland.Plugin");
            return p?.GetField("ModVersion", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string ?? "(not loaded)";
        }

        static ItemDrop DropOnGround(string prefab, int stack, Vector3 at)
        {
            GameObject g = Spawn(prefab, OnGround(at) + Vector3.up * 0.3f, Quaternion.identity);
            ItemDrop d = g != null ? g.GetComponent<ItemDrop>() : null;
            if (d == null) return null;
            d.m_itemData.m_stack = stack;
            d.Save();
            return d;
        }

        static bool Gone(ZDOID id) { ZDO z = ZDOMan.instance.GetZDO(id); return z == null || !z.IsValid(); }

        // Nudges the vacuum every 2 s until `until` holds or `seconds` pass; the background sweep runs as well.
        static IEnumerator Vacuum(Vector3 at, Func<bool> until, float seconds)
        {
            float t0 = Time.time;
            while (Time.time - t0 < seconds && !until()) { Nudge(at); yield return new WaitForSeconds(2f); }
        }

        static string StatePath => Path.Combine(Path.GetDirectoryName(Out.TrimEnd('\\', '/')), "state.txt");

        // ------------------------------------------------------------------------------------------------------- boot 1
        IEnumerator Joint1()
        {
            yield return WaitWorld();
            Log($"Wonderland {WonderlandVersion()}");
            if (FindType("Wonderland.Core.Data.ContainerRegistry") == null) { Result("NA", "J0", "Wonderland is loaded", "no Wonderland.Core.Data.ContainerRegistry type"); yield break; }
            bool listed = false;
            try
            {
                MethodInfo m = FindType("Wonderland.Core.Data.ContainerRegistry").GetMethod("IsContainerPrefab", BindingFlags.Public | BindingFlags.Static);
                listed = (bool)m.Invoke(null, new object[] { "AFH_KeeperStone".GetStableHashCode() });
            }
            catch (Exception ex) { Log("IsContainerPrefab failed: " + ex.Message); }
            Check(listed, "J0", "Wonderland's container registry lists AFH_KeeperStone", $"IsContainerPrefab {listed}; StoreWidth {Configuration.storeWidth.Value}");

            yield return LoadSite(null);
            if (!_siteOk) yield break;
            Vector3 side = Vector3.Cross(Vector3.up, _dir).normalized;

            GameObject stone = PlaceStone(_site);
            yield return WaitMounted(stone);
            Container c = _mounted;
            ZDO z = ZdoOf(stone);
            if (c == null) { Result("FAIL", "J1", "the stone mounts its store", "not mounted"); yield break; }

            // The pen's animal: a hungry, tameable boar that cannot walk to the food (its serving must stay put to be judged).
            GameObject boar = Spawn("Boar", OnGround(_site - _dir * 5f) + Vector3.up * 0.3f, Quaternion.identity);
            MonsterAI mai = boar != null ? boar.GetComponent<MonsterAI>() : null;
            string food = mai?.m_consumeItems?.Select(i => i != null ? i.gameObject.name : null).FirstOrDefault(n => n != null && ObjectDB.instance.GetItemPrefab(n) != null);
            if (boar == null || food == null) { Result("NA", "J2", "a hungry boar and its food", $"boar {boar != null}, food '{food}'"); yield break; }
            Character bc = boar.GetComponent<Character>();
            bc.m_walkSpeed = bc.m_runSpeed = bc.m_speed = 0f;

            Inventory inv = c.GetInventory();
            inv.AddItem("Wood", 10, 1, 0, 0L, "", new Vector2i(0, 0), false);
            inv.AddItem(food, 5, 1, 0, 0L, "", new Vector2i(1, 0), false);
            inv.AddItem("Stone", 5, 1, 0, 0L, "", new Vector2i(5, 0), false);   // column 6: StoreWidth is 6 in this boot
            // A FULL resin stack: boot 2 drops resin, which then cannot top anything up and must open a NEW stack (J8).
            int resinMax = ObjectDB.instance.GetItemPrefab("Resin").GetComponent<ItemDrop>().m_itemData.m_shared.m_maxStackSize;
            inv.AddItem("Resin", resinMax, 1, 0, 0L, "", new Vector2i(2, 0), false);
            yield return null;
            Log($"store stocked: [{Describe(Blob(z))}]; width {c.m_width}");

            // The feeder's serving first, so the vacuum meets it on the ground.
            ZDOID serving = ZDOID.None;
            float t0 = Time.time;
            while (Time.time - t0 < 25f && serving == ZDOID.None) { serving = z.GetZDOID(KeeperFeeder.ServingKey); yield return new WaitForSeconds(0.2f); }
            if (serving == ZDOID.None) { Result("NA", "J2", "the feeder puts out a serving", $"none within 25 s (food '{food}')"); yield break; }
            ZDO sz = ZDOMan.instance.GetZDO(serving);
            Log($"serving {serving} at {sz?.GetPosition()} with afh_serving_of {sz?.GetInt(KeeperStore.ServingOfKey)}");

            int wood0 = CountIn(Blob(z), "Wood"), food0 = CountIn(Blob(z), food);
            ItemDrop wd = DropOnGround("Wood", 7, _site + side * 4f);
            ItemDrop control = DropOnGround(food, 2, _site + side * -7f);      // same item as the serving, no mark, far from it
            if (wd == null || control == null) { Result("NA", "J1", "drop the test items", $"wood {wd != null}, control {control != null}"); yield break; }
            ZDOID wId = ZdoOf(wd.gameObject).m_uid, cId = ZdoOf(control.gameObject).m_uid;
            yield return Vacuum(_site, () => Gone(wId) && Gone(cId), 120f);

            int wood1 = CountIn(Blob(z), "Wood"), food1 = CountIn(Blob(z), food);
            Check(Gone(wId) && wood1 == wood0 + 7, "J1", "a matching item dropped near a stocked stone is vacuumed into the stone's s_items",
                $"ground wood {(Gone(wId) ? "gone" : "still there")}; wood in the store {wood0} -> {wood1} (expected +7)");
            Check(Gone(cId) && food1 == food0 + 2, "J3", "control: the same food dropped WITHOUT the mark is vacuumed into the stone",
                $"control {(Gone(cId) ? "gone" : "still there")}; {food} in the store {food0} -> {food1} (expected +2)");
            yield return Vacuum(_site, () => false, 10f);                       // five more passes with the serving in reach
            Check(!Gone(serving) && CountIn(Blob(z), food) == food1, "J2", "the stone's serving (afh_serving_of) stays on the ground through the vacuum passes",
                $"serving {(Gone(serving) ? "GONE" : "on the ground")}; {food} in the store {CountIn(Blob(z), food)} (was {food1})");
            KeeperStore.StoreExtent ext = KeeperStore.ReadExtent(Blob(z));
            Check(ext.MaxY < Configuration.storeHeight.Value && c.GetInventory().GetHeight() == Configuration.storeHeight.Value, "J4",
                "Wonderland grows no rows on the stone (nothing parked below the configured rows)",
                $"furthest row in the ZDO {ext.MaxY + 1}, rows open {c.GetInventory().GetHeight()}, StoreHeight {Configuration.storeHeight.Value}; [{Describe(Blob(z))}]");

            // ---- 1.0.19: both mods on the routed-RPC entry (ForgedSender.cs) ----
            yield return RoutedPatchesWithWonderland();

            // ---- save for boot 2 ----
            byte[] blob = Blob(z);
            Inventory sc = Scratch(blob);
            var lines = new List<string>
            {
                "pos=" + string.Join(";", new[] { stone.transform.position.x, stone.transform.position.y, stone.transform.position.z }.Select(v => v.ToString("R", CultureInfo.InvariantCulture)).ToArray()),
                "food=" + food,
            };
            foreach (ItemDrop.ItemData i in sc.GetAllItems()) lines.Add($"item={i.m_dropPrefab?.name};{i.m_stack};{i.m_gridPos.x};{i.m_gridPos.y}");
            File.WriteAllLines(StatePath, lines.ToArray());
            ZNet.instance.Save(true);
            yield return new WaitForSeconds(8f);
            Log($"world saved; state for boot 2: {string.Join(" | ", lines.ToArray())}");
        }

        // ------------------------------------------------------------------------------------------------------- boot 2
        IEnumerator Joint2()
        {
            yield return WaitWorld();
            Log($"Wonderland {WonderlandVersion()}");
            if (!File.Exists(StatePath)) { Result("NA", "J5", "boot 1 left its state", $"no {StatePath}"); yield break; }
            string[] st = File.ReadAllLines(StatePath);
            string[] p = st.First(l => l.StartsWith("pos=")).Substring(4).Split(';');
            Vector3 pos = new Vector3(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));
            var expected = st.Where(l => l.StartsWith("item=")).Select(l => l.Substring(5).Split(';')).ToList();

            yield return LoadSite(pos);
            if (!_siteOk) yield break;
            GameObject stone = null;
            for (int i = 0; i < 60 && stone == null; i++)
            {
                stone = UnityEngine.Object.FindObjectsOfType<KeeperStore>().Select(k => k.gameObject).FirstOrDefault(g => Vector3.Distance(g.transform.position, pos) < 1f);
                if (stone == null) yield return new WaitForSeconds(0.5f);
            }
            if (stone == null) { Result("FAIL", "J5", "the boot-1 stone is back after the restart", $"no Keeper Stone within 1 m of {pos}"); yield break; }
            yield return WaitMounted(stone);
            Container c = _mounted;
            ZDO z = ZdoOf(stone);
            string Missing()
            {
                var miss = new List<string>();
                Inventory now = Scratch(Blob(z));
                foreach (string[] e in expected)
                {
                    int have = now.CountItems(SharedName(e[0]));
                    if (have < int.Parse(e[1])) miss.Add($"{e[0]} {have} of {e[1]}");
                }
                return string.Join(", ", miss.ToArray());
            }
            ItemDrop.ItemData col6 = c?.GetInventory()?.GetItemAt(5, 0);
            string miss0 = Missing();
            Check(c != null && Configuration.storeWidth.Value == 4 && c.m_width == 6 && col6 != null && miss0.Length == 0, "J5",
                "after a restart at StoreWidth 4, the stone opens 6 wide with every stack of boot 1 (none lost)",
                c != null ? $"StoreWidth {Configuration.storeWidth.Value}, width {c.m_width}, column 6: {(col6 != null ? col6.m_shared.m_name + " x" + col6.m_stack : "EMPTY")}; missing [{miss0}]; [{Describe(Blob(z))}]" : "not mounted");

            int wood0 = CountIn(Blob(z), "Wood");
            ItemDrop wd = DropOnGround("Wood", 4, pos + Vector3.right * 4f);
            if (wd == null) { Result("NA", "J6", "drop the test item", "no Wood prefab"); yield break; }
            ZDOID wId = ZdoOf(wd.gameObject).m_uid;
            yield return Vacuum(pos, () => Gone(wId), 120f);
            yield return Vacuum(pos, () => false, 10f);                          // more passes: an overflow guard would act here
            string miss1 = Missing();
            int stone5 = Scratch(Blob(z)).GetAllItems().Where(i => i.m_gridPos.x == 5).Sum(i => i.m_stack);
            Check(Gone(wId) && CountIn(Blob(z), "Wood") >= wood0 + 4 && miss1.Length == 0 && stone5 > 0, "J6",
                "Wonderland vacuums into the wider stone again, and its write keeps every stack of boot 1, the column-6 stack included",
                $"ground wood {(Gone(wId) ? "gone" : "still there")}; wood {wood0} -> {CountIn(Blob(z), "Wood")} (expected +4); missing [{miss1}]; column 6 holds {stone5}; [{Describe(Blob(z))}]");
            // J8: W4's option (a) for a narrowed store - a NEW stack goes only into the configured columns (x < StoreWidth),
            // while the stacks already in the outer columns stay and may be topped up.
            var before = Scratch(Blob(z)).GetAllItems().Where(i => i.m_dropPrefab != null && i.m_dropPrefab.name == "Resin")
                .Select(i => $"{i.m_gridPos.x},{i.m_gridPos.y}").ToList();
            ItemDrop rd = DropOnGround("Resin", 3, pos + Vector3.left * 4f);
            if (rd == null) Result("NA", "J8", "drop resin", "no Resin prefab");
            else
            {
                ZDOID rId = ZdoOf(rd.gameObject).m_uid;
                yield return Vacuum(pos, () => Gone(rId), 120f);
                var fresh = Scratch(Blob(z)).GetAllItems().Where(i => i.m_dropPrefab != null && i.m_dropPrefab.name == "Resin" && !before.Contains($"{i.m_gridPos.x},{i.m_gridPos.y}")).ToList();
                string miss2 = Missing();
                Check(Gone(rId) && fresh.Count == 1 && fresh[0].m_gridPos.x < Configuration.storeWidth.Value && miss2.Length == 0, "J8",
                    "on the narrowed stone (6 wide, StoreWidth 4) a NEW vacuumed stack lands in the configured columns (x < 4), and nothing is lost",
                    $"ground resin {(Gone(rId) ? "gone" : "still there")}; new resin stack(s) at [{string.Join(" ", fresh.Select(i => $"({i.m_gridPos.x},{i.m_gridPos.y}) x{i.m_stack}").ToArray())}]; missing [{miss2}]; [{Describe(Blob(z))}]");
            }

            // J7 (a 1.0.18 client refused) is not a row here: no client joins this rig, so it would only ever be NOT ASSESSED.
            // The server smoke's C4 shows MinimumRequiredVersion 1.0.19; the refusal itself needs a real 1.0.18 client.
            Log("note J7: a 1.0.18 client being refused is NOT ASSESSED by this rig (no client joins); see the smoke's C4");
        }
    }
}
