// Phase S (1.0.19): the store the server sizes, in the real client, and the README v4.1 shots (screenshots/shots.json).
//
//   S1  at StoreWidth 6 / StoreHeight 3 a new stone's store opens in the real inventory window 6 by 3, its stack in column 6 drawn
//   S2  the admin panel's removal of a STOCKED stone is refused: the stone stays, and the window shows the "still holds" line
//   S3  the leash window opens over a stone with a square pen and its outline
//   S4  the hero: a Keeper Stone among tamed boars, its round leash outline on the ground
// Shots (img/, named after the README files): 01-hero, 02-store-size, 03-leash-window, 04-admin-panel. The run folder keeps the
// 1920x1080 originals; they are scaled to the page sizes and recorded only after the owner's verdicts on a review page.
// Round 2 (2026-12-13, after round 1 was sent back: every frame dark, the stone and boars unreadable, the pointer in frame):
//   - every shot at midday in clear weather: EnvMan.m_debugTimeOfDay/m_debugTime 0.5 (libs-Tools AUTOTESTER-STANDARD-v2.md
//     point 11; ITEM-STATS-LIVE-COPIES-AND-SERVERSYNC-FACTS.md section 6; EnvMan.cs:358-360) and SetForceEnvironment("Clear")
//     (EnvMan.cs:509; the name from libs-Tools IMPLEMENTATIONS/GraphicsOverdrive.md:177), both put back at the end;
//   - the character's renderers off while a shot is framed, so it never stands in front of the subject;
//   - the pointer hidden through the capture (the game's ZCursor writes Cursor.visible, assembly_utils.decompiled.cs:7861);
//   - 02: a full row of six stacks and a full first column, so 6 by 3 can be counted; the crafting and info panels hidden
//     (ITEM-STATS-LIVE-COPIES-AND-SERVERSYNC-FACTS.md section 6);
//   - 01: a 5 m ring, the boars at 2.6 m, the camera brought in; 03: the stone beside the window at a normal distance.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AwayFromHome;
using UnityEngine;

namespace AFHAutoTest
{
    public partial class AutoTest
    {
        static Container SMounted(GameObject stone)
        {
            Transform t = stone != null ? stone.transform.Find(KeeperStore.ChildName) : null;
            return t != null && t.gameObject.activeSelf ? t.GetComponent<Container>() : null;
        }

        static GameObject SPlaceStone(Vector3 at, Vector3 facing)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(KeeperStone.PrefabName);
            if (prefab == null) return null;
            GameObject s = Object.Instantiate(prefab, OnGround(at), Quaternion.LookRotation(facing));
            ZDO z = s.GetComponent<ZNetView>().GetZDO();
            Player me = Player.m_localPlayer;
            z.Set(ZDOVars.s_creator, me.GetPlayerID());
            z.Set(ZDOVars.s_creatorName, me.GetPlayerName());
            return s;
        }

        static void SStand(Vector3 at, Vector3 lookAt, float pitch)
        {
            Player me = Player.m_localPlayer;
            Vector3 p = OnGround(at);
            me.transform.position = p;
            Rigidbody rb = me.GetComponent<Rigidbody>();
            if (rb != null) { rb.position = p; rb.velocity = Vector3.zero; }
            Face(lookAt - p);
            me.m_lookPitch = pitch;
        }

        // Midday, clear weather, for this client only; put back by SLightRestore.
        static bool sDbgDay; static float sDbgTime; static string sForceEnv;
        static void SLightOn()
        {
            EnvMan e = EnvMan.instance; if (e == null) return;
            sDbgDay = e.m_debugTimeOfDay; sDbgTime = e.m_debugTime; sForceEnv = e.m_forceEnv;
            e.m_debugTimeOfDay = true; e.m_debugTime = 0.5f;
            e.SetForceEnvironment("Clear");
        }
        static void SLightRestore()
        {
            EnvMan e = EnvMan.instance; if (e == null) return;
            e.m_debugTimeOfDay = sDbgDay; e.m_debugTime = sDbgTime;
            e.SetForceEnvironment(sForceEnv ?? "");
        }

        // The character's renderers off (true) or back on (false), so it never stands between the camera and the subject.
        static readonly List<Renderer> sHidden = new List<Renderer>();
        static void SHideMe(bool hide)
        {
            Player me = Player.m_localPlayer;
            if (hide)
            {
                if (me == null) return;
                foreach (Renderer r in me.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; sHidden.Add(r); }
            }
            else { foreach (Renderer r in sHidden) if (r != null) r.enabled = true; sHidden.Clear(); }
        }

        // The pointer off every frame while a window shot is taken (a window open asks the game's ZCursor to show it).
        IEnumerator SNoPointer(float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            var eof = new WaitForEndOfFrame();
            while (Time.realtimeSinceStartup - t0 < seconds) { Cursor.visible = false; yield return eof; Cursor.visible = false; yield return null; }
        }

        // Keeps a stone's outline up (KeeperStoneRing.Show lasts half a second) while a shot is framed.
        IEnumerator SKeepRing(KeeperStoneRing ring, PenArea pen, float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (ring != null && Time.realtimeSinceStartup - t0 < seconds) { ring.Show(pen); yield return null; }
        }

        // A clear site for one scene, in OPEN meadow. Round 2's first try searched 35-80 m from the start temple and found only
        // forest. Now: candidates 40-400 m out are ranked by WorldGenerator.GetForestFactor (WorldGenerator.cs:1412; vegetation
        // keeps to its forest band, libs-Tools 1.0/thirdparty/expand-world-data docs/vegetation.md forestTresholdMin/Max: a high
        // factor is open field), dry and flat by WorldGenerator heights (nothing has to be loaded); the player is then walked to
        // the best ones in turn, and the first with nothing solid (trees, rocks, the temple's stones, buildings) within 14 m of the
        // stone's spot or of the camera's is taken. The scene faces AWAY from the temple. Result in sSite / sDir / sClear / sWhy.
        // LESSON for anyone copying this search (run 20261213-145608): the 40 m spacing between scenes was first a 3D
        // Vector3.Distance between a CANDIDATE, which has no height yet (temple + direction * distance, y left at the temple's),
        // and a USED site, which was put on the ground. A hill 41 m above the temple made every candidate "far enough", and all
        // three scenes landed on one spot while S0 passed. Compare such points on the flat (x, z) only.
        static readonly int SSolidMask = LayerMask.GetMask("Default", "static_solid", "piece");
        static Vector3 sSite, sDir; static bool sClear; static string sWhy;
        static int SSolidNear(Vector3 at, float r) =>
            Physics.OverlapSphere(at + Vector3.up, r, SSolidMask).Count(col => col.GetComponentInParent<Player>() == null && col.GetComponentInParent<Character>() == null);
        IEnumerator SFindOpen(Vector3 temple, List<Vector3> used)
        {
            sClear = false; sWhy = "no candidate"; sSite = temple; sDir = Vector3.forward;
            WorldGenerator wg = WorldGenerator.instance;
            float water = ZoneSystem.instance.m_waterLevel;
            var cands = new List<KeyValuePair<float, Vector3>>();
            // A vanilla location within 25 m keeps a spot out (45 m left none in run 20261213-161047: every location counts, down
            // to a grave). If nothing is left, the search runs again without that test; a location is still never cleared.
            for (int pass = 0; pass < 2 && cands.Count == 0; pass++)
            for (float dist = 40f; dist <= 400f; dist += 20f)
                for (int k = 0; k < 24; k++)
                {
                    Vector3 d = Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward;
                    Vector3 p = temple + d * dist;
                    if (used.Any(u => new Vector2(u.x - p.x, u.z - p.z).magnitude < 40f)) continue;
                    if (pass == 0 && ZoneSystem.instance.m_locationInstances.Values.Any(li2 => new Vector2(li2.m_position.x - p.x, li2.m_position.z - p.z).magnitude < 25f)) continue;   // no vanilla location in the scene
                    if (wg.GetBiome(p) != Heightmap.Biome.Meadows) continue;
                    float h = wg.GetHeight(p.x, p.z);
                    if (h < water + 2f) continue;
                    float lo = h, hi = h;
                    for (int j = 0; j < 8; j++) { Vector3 q = p + Quaternion.Euler(0f, j * 45f, 0f) * Vector3.forward * 12f; float y = wg.GetHeight(q.x, q.z); lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                    if (hi - lo > 2.5f || lo < water + 1.5f) continue;
                    cands.Add(new KeyValuePair<float, Vector3>(WorldGenerator.GetForestFactor(p), p));
                }
            int best = int.MaxValue, tried = 0;
            foreach (var kv in cands.OrderByDescending(c => c.Key).Take(10))
            {
                tried++;
                Vector3 d = kv.Value - temple; d.y = 0f; d.Normalize();
                SStand(kv.Value - d * 7f, kv.Value, 15f);
                yield return Sec(4f);                         // the zones round the player build and spawn their objects
                Vector3 p = OnGround(kv.Value);
                int n = SSolidNear(p, 14f) + SSolidNear(p - d * 7f, 8f);
                string why = $"{Vector3.Distance(temple, p):0} m out, forest factor {kv.Key:0.00}, {n} solid collider(s) near the stone or the camera ({tried} tried)";
                Log("site candidate: " + why);
                if (n < best) { best = n; sSite = p; sDir = d; sWhy = why; }
                if (n == 0) break;
            }
            if (cands.Count == 0) { sWhy = "no dry, flat meadow spot 40-400 m from the start temple"; yield break; }

            // Back to the best spot. The camera's heading is the one of eight with the fewest solid objects 15-45 m out (the
            // frame's background: round 2's first 03 had a vanilla location behind the stone); then what is left within 14 m of
            // the stone or 8 m of the camera (small boulders in open meadow) is cleared from this test world, and counted.
            SStand(sSite - sDir * 7f, sSite, 15f);
            yield return Sec(4f);
            int fewest = int.MaxValue; Vector3 bestDir = sDir;
            for (int h = 0; h < 8; h++)
            {
                Vector3 d = Quaternion.Euler(0f, h * 45f, 0f) * Vector3.forward;
                int n = SSolidNear(sSite + d * 30f, 16f);
                if (n < fewest) { fewest = n; bestDir = d; }
            }
            sDir = bestDir;
            int cleared = 0, locations = 0;
            var kinds = new Dictionary<string, int>();
            foreach (Collider col in Physics.OverlapSphere(sSite + Vector3.up, 14f, SSolidMask).Concat(Physics.OverlapSphere(sSite - sDir * 7f + Vector3.up, 8f, SSolidMask)).ToList())
            {
                if (col == null || col.GetComponentInParent<Player>() != null || col.GetComponentInParent<Character>() != null) continue;
                ZNetView nv = col.GetComponentInParent<ZNetView>();
                if (nv == null || !nv.IsValid() || nv.GetComponent<KeeperStoneHover>() != null) continue;
                // Never a location (run 20261213-155627 cleared a LocationProxy, a whole vanilla structure): only small things go.
                if (nv.GetComponentInChildren<LocationProxy>(true) != null || nv.GetComponentInChildren<Location>(true) != null
                    || col.GetComponentInParent<LocationProxy>() != null || col.GetComponentInParent<Location>() != null) { locations++; continue; }
                string kind = Utils.GetPrefabName(nv.gameObject);
                kinds[kind] = kinds.TryGetValue(kind, out int kn) ? kn + 1 : 1;
                ZNetScene.instance.Destroy(nv.gameObject); cleared++;
            }
            yield return Sec(0.5f);
            int left = SSolidNear(sSite, 14f) + SSolidNear(sSite - sDir * 7f, 8f);
            sClear = left == 0;
            string what = kinds.Count == 0 ? "nothing" : string.Join(", ", kinds.OrderByDescending(k => k.Value).Select(k => $"{k.Key} x{k.Value}").ToArray());
            if (locations > 0) sClear = false;
            sWhy += $"; heading with {fewest} solid object(s) in the background; cleared from the test world: {cleared} ({what}); {left} left; vanilla location(s) near, never cleared: {locations}";
        }

        // Tamed animals held where they stand for a shot.
        static void SHold(GameObject g)
        {
            Character ch = g != null ? g.GetComponent<Character>() : null;
            if (ch != null) { ch.m_walkSpeed = ch.m_runSpeed = ch.m_speed = 0f; ch.m_turnSpeed = 0f; }
        }

        IEnumerator PhaseS()
        {
            Player me = Player.m_localPlayer;
            Localization.instance.SetLanguage("English");
            int w0 = Configuration.storeWidth.Value, h0 = Configuration.storeHeight.Value;
            var spawned = new List<GameObject>();
            try
            {
                SLightOn();
                yield return Sec(4f);   // the environment blends over a few seconds
                Log($"light: debug time {EnvMan.instance?.m_debugTimeOfDay} at {EnvMan.instance?.m_debugTime}, forced environment '{EnvMan.instance?.m_forceEnv}'");
                // Each scene on its own clear site in open meadow, facing away from the start temple (round 1 placed the stones beside
                // the temple's sacrifice stones, which then stood in three of four frames). The temple: ZoneSystem.FindClosestLocation,
                // ZoneSystem.cs:2943.
                Vector3 here = me.transform.position;
                Vector3 temple = ZoneSystem.instance.FindClosestLocation("StartTemple", here, out ZoneSystem.LocationInstance li) ? li.m_position : here;
                var used = new List<Vector3>();
                yield return SFindOpen(temple, used); bool clearA = sClear; Vector3 siteA = sSite, fwd = sDir; string whyA = sWhy; used.Add(siteA);
                yield return SFindOpen(temple, used); bool clearB = sClear; Vector3 siteB = sSite, fwdB = sDir; string whyB = sWhy; used.Add(siteB);
                yield return SFindOpen(temple, used); bool clearC = sClear; Vector3 siteC = sSite, fwdC = sDir; string whyC = sWhy; used.Add(siteC);
                Log($"scene sites: start temple {temple}; A (S1, S2) {siteA} clear {clearA}: {whyA}; B (S3) {siteB} clear {clearB}: {whyB}; C (S4) {siteC} clear {clearC}: {whyC}");
                Check(clearA && clearB && clearC, "S0 each shot's scene stands on clear open meadow: nothing solid within 14 m of the stone or the camera",
                      $"A {whyA}; B {whyB}; C {whyC}");
                Vector3 side = Vector3.Cross(Vector3.up, fwd);
                Vector3 origin = siteA - fwd * 3f;
                SStand(origin, siteA, 10f);
                yield return Sec(2f);

                // ---- S1: the store at 6 x 3 ----
                Configuration.storeWidth.Value = 6;
                Configuration.storeHeight.Value = 3;
                GameObject a = SPlaceStone(origin + fwd * 3f, -fwd);
                if (a == null) { Result("FAIL", "S scene", "Keeper Stone prefab not found"); yield break; }
                spawned.Add(a);
                yield return WaitFor(() => SMounted(a) != null, 10f);
                Container c = SMounted(a);
                if (c == null) { Result("FAIL", "S1 the store mounts", "no active AFH_Store child after 10 s"); yield break; }
                Inventory inv = c.GetInventory();
                // A full first row (6 stacks) and a full first column (3 rows), so 6 by 3 can be counted at page size.
                string[] row0 = { "Raspberry", "Carrot", "Blueberries", "Mushroom", "Honey", "Thistle" };
                for (int x = 0; x < 6; x++) inv.AddItem(row0[x], 10 + x, 1, 0, 0L, "", new Vector2i(x, 0), false);
                inv.AddItem("CopperOre", 30, 1, 0, 0L, "", new Vector2i(0, 1), false);
                inv.AddItem("Coal", 40, 1, 0, 0L, "", new Vector2i(1, 1), false);
                inv.AddItem("Wood", 50, 1, 0, 0L, "", new Vector2i(0, 2), false);
                inv.AddItem("TinOre", 20, 1, 0, 0L, "", new Vector2i(5, 2), false);   // column 6, row 3
                int rowFull = 0; for (int x = 0; x < 6; x++) if (inv.GetItemAt(x, 0) != null) rowFull++;
                int stocked = inv.NrOfItems();
                SStand(origin, a.transform.position, 10f);
                SHideMe(true);
                InventoryGui.instance.Show(c);
                yield return Sec(1.2f);
                if (InventoryGui.instance.m_crafting != null) InventoryGui.instance.m_crafting.gameObject.SetActive(false);
                if (InventoryGui.instance.m_info != null) InventoryGui.instance.m_info.gameObject.SetActive(false);
                yield return Sec(0.3f);
                Inventory shown = InventoryGui.instance.m_currentContainer != null ? InventoryGui.instance.m_currentContainer.GetInventory() : null;
                bool drawn = InventoryGui.instance.m_containerGrid != null && InventoryGui.instance.m_containerGrid.GetInventory() == shown;
                Check(InventoryGui.instance.m_currentContainer == c && shown != null && shown.GetWidth() == 6 && shown.GetHeight() == 3 && drawn && shown.GetItemAt(5, 2) != null && rowFull == 6,
                    "S1 at StoreWidth 6 / StoreHeight 3 the stone's store opens in the inventory window 6 by 3, a full first row of 6 and its column-6 stack included",
                    shown != null ? $"window shows {shown.GetWidth()} x {shown.GetHeight()}, grid bound {drawn}, first row {rowFull} of 6 stacks, (5,2) {(shown.GetItemAt(5, 2)?.m_shared.m_name ?? "EMPTY")}" : "the store is not the open container");
                StartCoroutine(SNoPointer(2.5f));
                yield return Shot("02-store-size", keepHud: false);
                if (InventoryGui.instance.m_crafting != null) InventoryGui.instance.m_crafting.gameObject.SetActive(true);
                if (InventoryGui.instance.m_info != null) InventoryGui.instance.m_info.gameObject.SetActive(true);
                InventoryGui.instance.Hide();
                yield return Sec(0.6f);
                Configuration.storeWidth.Value = w0;
                Configuration.storeHeight.Value = h0;

                // ---- S2: the admin panel refuses the stocked stone ----
                if (!Configuration.IsAdmin) Result("SKIP", "S2 the admin panel refuses a stocked stone", "this player is not an admin here");
                else
                {
                    ZDOID aid = a.GetComponent<ZNetView>().GetZDO().m_uid;
                    SiteRegistry.RequestImmediateRescan();
                    yield return WaitFor(() => SiteRegistry.GetAllKnownSites().Any(r => r.Id == aid), 25f);   // the rescan runs 2 s late, at most one per 10 s
                    Configuration.adminWindowX.Value = -1f;
                    Configuration.adminWindowY.Value = -1f;
                    KeeperUIManager.OpenAdmin();
                    yield return Sec(0.5f);
                    SiteRegistry.RequestAdminRemove(aid);
                    yield return Sec(1f);
                    string status = KeeperUIManager._instance != null ? KeeperUIManager._instance._statusText : "";
                    ZDO still = ZDOMan.instance.GetZDO(aid);
                    bool refused = still != null && still.IsValid() && !SiteRegistry.LastReplyOk && (status ?? "").Contains(stocked + " ");
                    Check(refused, "S2 the admin panel's removal of a stocked stone is refused: the stone stays and the window says how many items it holds",
                        $"stone {(still != null ? "still there" : "GONE")}, reply ok {SiteRegistry.LastReplyOk}, line '{status}'");
                    StartCoroutine(SNoPointer(2.5f));
                    yield return Shot("04-admin-panel", keepHud: false);
                    SHideMe(false);
                    KeeperUIManager.CloseAdminWindow();
                    yield return Sec(0.3f);
                }

                // ---- S3: the leash window over a square pen ----
                Vector3 sideB = Vector3.Cross(Vector3.up, fwdB);
                SStand(siteB - fwdB * 9f, siteB, 20f);
                yield return Sec(2f);
                GameObject b = SPlaceStone(siteB, -fwdB);
                spawned.Add(b);
                ZDO bz = b.GetComponent<ZNetView>().GetZDO();
                bz.Set(LivestockPin.ShapeKey, (int)PenShape.Square);
                bz.Set(LivestockPin.LeashKey, 6f);
                yield return Sec(0.5f);
                // The stone at a normal distance, LEFT of the centred window (the camera looks at a point to the stone's right).
                SStand(b.transform.position - fwdB * 6f - sideB * 1.5f, b.transform.position + sideB * 4.5f, 24f);   // the stone left of the centred window
                SHideMe(true);
                Configuration.leashWindowX.Value = -1f;
                Configuration.leashWindowY.Value = -1f;
                KeeperUIManager.ShowLeashPanel(bz.m_uid, LivestockPin.PenFor(bz));
                yield return Sec(1f);
                Check(KeeperUIManager.IsLeashOpen, "S3 the leash window opens over a stone with a square pen", $"open {KeeperUIManager.IsLeashOpen}");
                StartCoroutine(SNoPointer(2.5f));
                yield return Shot("03-leash-window", keepHud: false);
                SHideMe(false);
                KeeperUIManager.HideLeashPanel();
                yield return Sec(0.3f);

                // ---- S4: the hero ----
                Vector3 hc = siteC;
                SStand(hc - fwdC * 6f, hc, 26f);
                yield return Sec(2f);
                GameObject h = SPlaceStone(hc, -fwdC);
                spawned.Add(h);
                ZDO hz = h.GetComponent<ZNetView>().GetZDO();
                hz.Set(LivestockPin.ShapeKey, (int)PenShape.Circle);
                hz.Set(LivestockPin.LeashKey, 5f);
                GameObject boarPrefab = ZNetScene.instance.GetPrefab("Boar");
                int boars = 0;
                Vector3 sideC = Vector3.Cross(Vector3.up, fwdC);
                // Left, right and two in front of the stone as the camera sees it (it stands at -fwdC): none behind the stone.
                Vector3[] spots = { sideC * 2.8f, -sideC * 2.8f, -fwdC * 2.0f + sideC * 1.3f, -fwdC * 2.0f - sideC * 1.3f };
                for (int i = 0; i < 4 && boarPrefab != null; i++)
                {
                    Vector3 at = OnGround(hc + spots[i]) + Vector3.up * 0.2f;
                    GameObject boar = Object.Instantiate(boarPrefab, at, Quaternion.LookRotation(i % 2 == 0 ? sideC : -sideC));
                    spawned.Add(boar);
                    boar.GetComponent<Tameable>()?.Tame();
                    SHold(boar);
                    boars++;
                }
                yield return Sec(2f);
                SStand(hc - fwdC * 6f, hc, 26f);
                SHideMe(true);
                KeeperStoneRing ring = h.GetComponent<KeeperStoneRing>();
                StartCoroutine(SKeepRing(ring, LivestockPin.PenFor(hz), 4f));
                yield return Sec(1.5f);
                Check(ring != null && boars == 4, "S4 the hero scene: a Keeper Stone, four tamed boars, its round leash outline kept up", $"ring {ring != null}, boars {boars}");
                yield return Shot("01-hero", keepHud: false);
                SHideMe(false);
            }
            finally
            {
                SHideMe(false);
                SLightRestore();
                if (InventoryGui.instance != null && InventoryGui.instance.m_crafting != null) InventoryGui.instance.m_crafting.gameObject.SetActive(true);
                Configuration.storeWidth.Value = w0;
                Configuration.storeHeight.Value = h0;
                if (InventoryGui.instance != null && InventoryGui.IsVisible()) InventoryGui.instance.Hide();
                KeeperUIManager.CloseAdminWindow();
                KeeperUIManager.HideLeashPanel();
                if (ZNetScene.instance != null) foreach (GameObject g in spawned) if (g != null) ZNetScene.instance.Destroy(g);
            }
        }
    }
}
