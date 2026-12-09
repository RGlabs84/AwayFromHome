// H: a stone away from its pen (AwayFromHome 1.0.18). Reported on New Dawn, 2026-12-08: a Keeper Stone 18-20 m from a hen
// coop, outside its own 12 m leash; every visit carried all 13 hens out of the coop to the stone, onto a floor 8.7 m above it.
// Single-player, so this game holds every ZDO and owns the animals, as the keeper does on a server. The keeper's own steps
// are called in the order KeeperManager.HoldSite calls them: Snapshot, ClaimPass, RecordHerdVerdict, EnforceLeash, RestoreAndClear.
//   H1 a herd wholly outside the leash is judged a stone away from its pen     H2 the leash moves none of it, during or at release
//   H3 the stone carries the count, and its readout shows the warning line      H4 one animal inside: the strays are walked back
//   H5 ... and the warning comes off the stone                                  H6 control: a floor over the pen is what vanilla's ray finds
//   H7 a put-back animal lands on the stone's own floor, not on the floor above
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AwayFromHome;
using UnityEngine;

namespace AFHAutoTest
{
    public partial class AutoTest
    {
        const float HLeash = 5f;         // the stone's own leash in this phase: a 5 m circle
        const float HOutside = 15f;      // where the herd is put: well outside it
        const float HFloorAbove = 6f;    // the floor laid over the pen, metres above the stone

        static GameObject HSpawnHen(Vector3 at, List<GameObject> spawned)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab("Hen");
            if (prefab == null) return null;
            GameObject hen = UnityEngine.Object.Instantiate(prefab, at + Vector3.up * 0.3f, Quaternion.identity);
            spawned.Add(hen);
            hen.GetComponent<ZNetView>().GetZDO().Set(ZDOVars.s_tamed, true);
            BaseAI ai = hen.GetComponentInChildren<BaseAI>();
            if (ai != null) ai.enabled = false;  // held still, so only the keeper can move it
            return hen;
        }

        static void HPlace(GameObject hen, Vector3 at)
        {
            Rigidbody body = hen.GetComponentInChildren<Rigidbody>();
            hen.transform.position = at;
            if (body != null) { body.position = at; body.velocity = Vector3.zero; }
            hen.GetComponent<ZNetView>().GetZDO().SetPosition(at);
        }

        static Vector3 HPos(GameObject hen) => hen.GetComponent<ZNetView>().GetZDO().GetPosition();

        static float HFlat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return (a - b).magnitude; }

        IEnumerator PhaseH()
        {
            Player me = Player.m_localPlayer;
            Localization loc = Localization.instance;
            GameObject prefab = ZNetScene.instance.GetPrefab(KeeperStone.PrefabName);
            if (prefab == null || ZNetScene.instance.GetPrefab("Hen") == null || ZNetScene.instance.GetPrefab("wood_floor") == null)
            { Result("FAIL", "H scene", "Keeper Stone, Hen or wood_floor prefab not found"); yield break; }

            string langBefore = loc.GetSelectedLanguage();
            var spawned = new List<GameObject>();
            GameObject stone = null;
            try
            {
                loc.SetLanguage("English");
                Vector3 fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, fwd);
                Vector3 at = OnGround(me.transform.position + fwd * 8f);
                stone = UnityEngine.Object.Instantiate(prefab, at, Quaternion.LookRotation(-fwd));
                ZDO sz = stone.GetComponent<ZNetView>().GetZDO();
                ZDOID sid = sz.m_uid;
                sz.Set(ZDOVars.s_creator, me.GetPlayerID());
                sz.Set(ZDOVars.s_creatorName, me.GetPlayerName());
                sz.Set(LivestockPin.LeashKey, HLeash);
                Vector3 home = sz.GetPosition();

                // three hens 15 m past the stone, side by side: a coop the leash does not reach
                var hens = new List<GameObject>();
                for (int i = 0; i < 3; i++)
                    hens.Add(HSpawnHen(OnGround(at + fwd * HOutside + side * (i - 1) * 1.5f), spawned));
                if (hens.Any(h => h == null)) { Result("FAIL", "H scene", "a Hen did not spawn"); yield break; }
                yield return Sec(1.5f);
                var before = hens.Select(HPos).ToList();

                LivestockPin.Snapshot(home, ZoneAnchor.Ring, sid);
                OwnershipClaim.ClaimPass(home, ZoneAnchor.Ring);
                LivestockPin.RecordHerdVerdict(sid);
                Check(LivestockPin.HerdOutside, "H1 a herd wholly outside the leash is judged a stone away from its pen",
                    $"HerdOutside {LivestockPin.HerdOutside}; hens {string.Join(", ", before.Select(p => HFlat(p, home).ToString("0.0")))} m from the stone, leash {HLeash} m");

                LivestockPin.EnforceLeash();
                yield return Sec(0.5f);
                LivestockPin.EnforceLeash();
                LivestockPin.RestoreAndClear();
                yield return Sec(0.5f);
                var after = hens.Select(HPos).ToList();
                float moved = Enumerable.Range(0, 3).Max(i => HFlat(after[i], before[i]));
                Check(moved < 0.5f, "H2 the leash moves none of that herd, during the visit or at release",
                    $"furthest a hen moved {moved:0.00} m (want under 0.5)");

                int flag = sz.GetInt(LivestockPin.HerdOutsideKey, 0);
                // Stood 3 m off, as phase L does: the readout only draws while the stone is under the crosshair, inside
                // the player's interact reach (the first run's shot from 8 m showed no readout at all).
                Vector3 standAt = OnGround(at - fwd * 3f);
                me.transform.position = standAt;
                Rigidbody pb = me.GetComponent<Rigidbody>();
                if (pb != null) { pb.position = standAt; pb.velocity = Vector3.zero; }
                yield return Sec(0.5f);
                Face(at - me.transform.position);
                me.m_lookPitch = 18f;
                Hoverable hov = stone.GetComponent<KeeperStoneHover>();
                string want = AFHText.English["afh_hover_herdoutside"].Replace("$1", "3");
                string htext = hov != null ? loc.Localize(hov.GetHoverText()) : "";
                Check(flag == 3 && htext.Contains(want), "H3 the stone carries the count, and its readout shows the warning",
                    $"{LivestockPin.HerdOutsideKey} = {flag} (want 3); readout has the line: {htext.Contains(want)}");
                yield return Sec(1f);
                GameObject under = me.GetHoverObject();
                bool onStone = under != null && under.GetComponentInParent<KeeperStoneHover>() == stone.GetComponent<KeeperStoneHover>();
                Check(onStone, "H3b the stone is under the crosshair, so the screenshot shows its readout",
                    onStone ? "hovering the Keeper Stone" : $"hovering {(under != null ? under.name : "nothing")}");
                yield return Shot("H-stone-away-from-pen");

                // one hen walked into the pen: now it is strays from a pen the stone sits in, and they are walked back
                HPlace(hens[0], OnGround(at + side * 1.5f));
                yield return Sec(0.5f);
                LivestockPin.Snapshot(home, ZoneAnchor.Ring, sid);
                OwnershipClaim.ClaimPass(home, ZoneAnchor.Ring);
                LivestockPin.RecordHerdVerdict(sid);
                bool judged = LivestockPin.HerdOutside;
                LivestockPin.EnforceLeash();
                yield return Sec(0.5f);
                var back = hens.Select(HPos).ToList();
                float worst = back.Max(p => HFlat(p, home));
                Check(!judged && worst <= HLeash + 0.5f, "H4 with one animal inside, the strays are walked back into the pen",
                    $"HerdOutside {judged}; furthest hen now {worst:0.0} m from the stone (want within {HLeash + 0.5f:0.0})");
                int flag2 = sz.GetInt(LivestockPin.HerdOutsideKey, -1);
                string htext2 = hov != null ? loc.Localize(hov.GetHoverText()) : "";
                Check(flag2 == 0 && !htext2.Contains("live outside this leash"), "H5 the warning comes off the stone once a visit finds the herd home",
                    $"{LivestockPin.HerdOutsideKey} = {flag2} (want 0); readout still warns: {htext2.Contains("live outside this leash")}");
                LivestockPin.RestoreAndClear();

                // a floor laid 6 m over the pen, as New Dawn's upper storey was over that stone
                float floorY = at.y + HFloorAbove;
                GameObject floorPrefab = ZNetScene.instance.GetPrefab("wood_floor");
                for (int x = -4; x <= 4; x += 2)
                    for (int z = -4; z <= 4; z += 2)
                    {
                        Vector3 p = new Vector3(at.x + x, floorY, at.z + z);
                        spawned.Add(UnityEngine.Object.Instantiate(floorPrefab, p, Quaternion.identity));
                    }
                yield return Sec(1.5f);
                Vector3 probe = at + side * 2f;
                bool vanillaHit = ZoneSystem.instance.GetSolidHeight(probe, out float vanillaY);
                Check(vanillaHit && vanillaY > at.y + HFloorAbove - 1f, "H6 control: vanilla's ray from the sky stops on the floor over the pen",
                    $"vanilla height {vanillaY:0.0}, stone at {home.y:0.0}, floor laid at {floorY:0.0}");

                // two hens inside, one strayed: the stray comes back to the stone's floor, not onto the floor above
                HPlace(hens[1], OnGround(at - side * 1.5f));
                HPlace(hens[2], OnGround(at + fwd * HOutside));
                yield return Sec(0.5f);
                LivestockPin.Snapshot(home, ZoneAnchor.Ring, sid);
                OwnershipClaim.ClaimPass(home, ZoneAnchor.Ring);
                LivestockPin.EnforceLeash();
                yield return Sec(0.3f);
                Vector3 landed = HPos(hens[2]);
                LivestockPin.RestoreAndClear();
                Check(HFlat(landed, home) <= HLeash + 0.5f && Mathf.Abs(landed.y - home.y) <= 1.6f,
                    "H7 a put-back animal lands on the stone's own floor, not on the floor above it",
                    $"landed {HFlat(landed, home):0.0} m from the stone at height {landed.y:0.0}; stone {home.y:0.0}, floor above {floorY:0.0}");
            }
            finally
            {
                try { LivestockPin.RestoreAndClear(); } catch { }
                try { loc.SetLanguage(langBefore); } catch { }
                foreach (GameObject go in spawned) if (go != null && ZNetScene.instance != null) ZNetScene.instance.Destroy(go);
                if (stone != null && ZNetScene.instance != null) ZNetScene.instance.Destroy(stone);
            }
        }
    }
}
