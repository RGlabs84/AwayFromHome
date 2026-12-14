using System;
using HarmonyLib;
using UnityEngine;

namespace AwayFromHome
{
    // The player-facing surface of the whole mod, for anyone who is not an admin: look at the stone and
    // it tells you what it is doing. There is deliberately no menu for players any more - the stone is
    // placed with a hammer and removed with one, and this is the readout.
    //
    // Hoverable is implemented rather than patched onto the donor, because sign_notext carries no
    // Hoverable of its own (that was the point of choosing it - see KeeperStone's donor notes).
    // Interactable is on THIS class and deliberately nowhere else. Container implements both Hoverable
    // and Interactable too, and Hud.UpdateCrosshair/Player.Interact both resolve their target with
    // GetComponentInParent<...>() - which returns whichever match Unity happens to order first. Two of
    // them on one object means the stone's readout and its Use key are decided by component order, which
    // is not something worth betting a player's pen on. KeeperStore therefore parks the Container on a
    // colliderless child where nothing can ever hit it, and this class calls into it explicitly.
    public class KeeperStoneHover : MonoBehaviour, Hoverable, Interactable
    {
        private ZNetView _nview;
        private KeeperStore _store;
        private KeeperStoneRing _ring;
        private KeeperSupply _supply;

        private void Awake()
        {
            _nview = GetComponentInParent<ZNetView>();
            _store = GetComponentInParent<KeeperStore>();
            _ring = GetComponentInParent<KeeperStoneRing>();
            _supply = GetComponentInParent<KeeperSupply>();
        }

        public string GetHoverName() => AFHText.L(KeeperStone.NameToken);

        // Valheim 1.0 added this to Hoverable: extra reach added to Player.m_maxInteractDistance for
        // this object's hover/interact raycast. 0 is what every stock piece returns and is the
        // pre-1.0 behaviour exactly - a stone is used from touching distance, like a chest.
        public float GetHoverOffset() => 0f;

        public string GetHoverText()
        {
            try
            {
                if (_nview == null || _nview.GetZDO() == null) return AFHText.L(KeeperStone.NameToken);

                string owner = _nview.GetZDO().GetString(ZDOVars.s_creatorName, "");
                Vector3 p = transform.position;
                string label = $"({p.x:0}, {p.z:0})";

                string status;
                if (!Configuration.enabled.Value)
                {
                    status = AFHText.L("$afh_hover_dormant");
                }
                else if (KeeperManager.ActiveSiteId != ZDOID.None && _nview.GetZDO().m_uid == KeeperManager.ActiveSiteId)
                {
                    // Only ever true on the machine actually running the keeper. On a dedicated server
                    // that is the server, so a client will normally read the neutral line below - which
                    // is honest: the client genuinely does not know which site is held right now.
                    status = "<color=#7ec8ff>" + AFHText.L("$afh_hover_here", AFHText.Phase(KeeperManager.ActivePhase)) + "</color>";
                }
                else
                {
                    status = AFHText.L("$afh_hover_waiting");
                }

                // 9L (1.0.16): every word here is an $afh_ token through AFHText.L, in the player's language.
                string line = $"{AFHText.L(KeeperStone.NameToken)}\n{label}\n{status}";
                if (!string.IsNullOrEmpty(owner)) line += "\n" + AFHText.L("$afh_hover_raised", owner);

                // The store, and the two things it supplies. All of it is what the player set, so all of
                // it belongs in the readout rather than in a menu they have to open to discover.
                PenArea pen = LivestockPin.PenFor(_nview.GetZDO());
                int stocked = _store != null ? _store.ItemCount() : 0;
                line += "\n" + AFHText.L("$afh_hover_store", stocked > 0 ? AFHText.L("$afh_hover_items", stocked.ToString()) : "<color=#d08080>" + AFHText.L("$afh_hover_empty") + "</color>")
                      + "   " + AFHText.L("$afh_hover_leash", pen.DescribeLocal());

                // 1.0.18: the keeper found every kept animal outside this leash on its last visit and left
                // them alone (LivestockPin.JudgeHerd). Said here, where the owner looks, in red, until the
                // stone or the leash is moved and a visit finds the herd inside.
                int herdOutside = _nview.GetZDO().GetInt(LivestockPin.HerdOutsideKey, 0);
                if (herdOutside > 0)
                    line += "\n<color=#e07070>" + AFHText.L("$afh_hover_herdoutside", herdOutside.ToString()) + "</color>";

                // Only shown when there is actually something to restock. A player with a pen and no
                // furnaces should not have to read a line about furnaces every time they look at their
                // stone, and "supplying 0 producers" reads like a fault rather than an absence.
                int producers = _supply != null ? _supply.ProducerCount : 0;
                if (producers > 0)
                    line += "\n" + (producers == 1 ? AFHText.L("$afh_hover_supplying_one") : AFHText.L("$afh_hover_supplying", producers.ToString()));

                // Vanilla's own key hint (the bound keys, yellow), so a rebound Use key reads correctly in every language.
                line += "\n" + AFHText.L("[<color=yellow><b>$KEY_Use</b></color>] $afh_hover_open")
                      + "\n" + AFHText.L("[<color=yellow><b>$KEY_AltPlace</b></color> + <color=yellow><b>$KEY_Use</b></color>] $afh_hover_setleash");

                // Drawing the outline from the hover text is vanilla's own idiom - the guard stone does
                // exactly this - and it costs nothing when nobody is looking, because this method only
                // runs while the crosshair is on the stone. The 0.5s fade lives in the ring itself.
                // 1.0.19: while THIS stone's leash panel is open, the panel alone drives the outline (KeeperStoneRing.Update shows
                // the sliders' pen). Vanilla asks for this readout every frame the crosshair rests on the stone (Hud.UpdateCrosshair),
                // and Shift+E is pressed looking at it, so this call put the SAVED pen back every frame and the live preview never
                // showed. The readout text itself is unchanged.
                ZDO here = _nview != null ? _nview.GetZDO() : null;   // a stone destroyed while hovered: no ZDO, no outline, no throw
                if (_ring != null && here != null && KeeperUIManager.LeashPanelSite != here.m_uid) _ring.Show(pen);

                return line;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: Keeper Stone hover text failed (non-fatal). Reason: {ex}");
                return AFHText.L(KeeperStone.NameToken);
            }
        }

        // The bool returned here is NOT success as the player understands it - Player.Interact only uses
        // it to decide whether to play the turn-and-reach animation. A refusal that says why should still
        // return true, which is the pattern TeleportWorld uses and the one the placement cap already
        // follows in this file.
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            // Hold repeats every 0.2s for as long as the key is down. Neither of these actions wants
            // that - one opens a window, the other opens a panel - so it is refused outright.
            if (hold) return false;

            try
            {
                if (_nview == null || !_nview.IsValid()) return false;

                if (alt)
                {
                    OpenLeashPanel(user);
                    return true;
                }

                if (_store == null || _store.Container == null)
                {
                    user.Message(MessageHud.MessageType.Center, AFHText.L("$afh_msg_nostore"));
                    return true;
                }

                // Container's own Interact runs the full RequestOpen round trip, which is what hands
                // ownership to the opener and puts the real inventory window up. Calling it rather than
                // reimplementing it means stacking, take-all, and every other chest behaviour comes free.
                return _store.Container.Interact(user, hold: false, alt: false);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: interacting with the Keeper Stone failed (non-fatal). Reason: {ex}");
                return false;
            }
        }

        private void OpenLeashPanel(Humanoid user)
        {
            ZDO zdo = _nview.GetZDO();

            // Same authority rule the rest of the mod uses: the stone belongs to whoever raised it, and
            // admins can reach anything. Checked HERE on the client for the message, and again on the
            // server when the change is actually requested - a client is free to run a patched assembly,
            // so this half is the courtesy and the server half is the one that binds.
            long creator = zdo.GetLong(ZDOVars.s_creator, 0L);
            bool mine = Player.m_localPlayer != null && creator != 0L && creator == Player.m_localPlayer.GetPlayerID();

            if (!mine && !Configuration.IsAdmin)
            {
                string owner = zdo.GetString(ZDOVars.s_creatorName, "");
                user.Message(MessageHud.MessageType.Center,
                    string.IsNullOrEmpty(owner) ? AFHText.L("$afh_msg_notyours") : AFHText.L("$afh_msg_belongs", owner));
                return;
            }

            KeeperUIManager.ShowLeashPanel(zdo.m_uid, LivestockPin.PenFor(zdo));
        }

        // Vanilla asks this when a player presses Use with an item selected. Nothing here consumes items
        // - food goes in through the store's own window - so it is refused explicitly rather than left to
        // the interface default, which would silently swallow the press.
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }

    // Placing or destroying a stone changes the site list, and waiting out the scan interval to notice
    // would make the mod feel broken for up to a minute. Both ends poke the server for an immediate
    // re-scan instead; the periodic scan stays as the backstop for changes nothing reported (a stone
    // lost to a raid, or a world edited offline).
    [HarmonyPatch]
    public static class KeeperStoneLifecyclePatch
    {
        // The per-character cap, client end. Same shape as TortalPortal's own portal limit
        // (PlacementPatch.Player_PlacePiece_Prefix): a bool-returning prefix, admins exempt, refusal said
        // through Message(Center) where the player is already looking. Note PlacePiece returns VOID in this
        // build - the prefix's bool is Harmony's "run the original?", not the game's own result.
        //
        // This is the courtesy half of the rule, not the enforcement: it spends no resources and tells the
        // player why. The half that actually binds is server-side, in KeeperManager's rotation, because a
        // client is free to run a patched assembly and this check would be the first thing to go.
        [HarmonyPatch(typeof(Player), nameof(Player.PlacePiece))]
        [HarmonyPrefix]
        public static bool Player_PlacePiece_Prefix(Player __instance, Piece piece)
        {
            try
            {
                if (piece == null) return true;
                if (Utils.GetPrefabName(piece.gameObject) != KeeperStone.PrefabName) return true;

                int max = Configuration.maxSitesPerPlayer.Value;
                if (max <= 0) return true;              // 0 = unlimited
                // Admins are not bound by the economy they set. Configuration.IsAdmin is the right call
                // HERE and only here: this prefix runs on the machine of the player swinging the hammer,
                // so ServerSync's "am I exempt from the lock" is genuinely a question about them. The
                // server-side half of the cap cannot use it - see AdminSites for why.
                if (Configuration.adminBypass.Value && Configuration.IsAdmin) return true;

                int mine = SiteRegistry.GetMySites().Count;
                if (mine < max) return true;

                __instance.Message(MessageHud.MessageType.Center,
                    AFHText.L("$afh_msg_limit", mine.ToString(), max.ToString()));
                return false;
            }
            catch (Exception ex)
            {
                // Never let a limit check be the reason a player cannot build. Fall through to vanilla.
                Plugin.Log.LogError($"AwayFromHome: the Keeper Stone placement limit check failed, allowing the placement. Reason: {ex}");
                return true;
            }
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.SetCreator))]
        [HarmonyPostfix]
        public static void Piece_SetCreator_Postfix(Piece __instance)
        {
            try
            {
                if (__instance == null) return;
                if (Utils.GetPrefabName(__instance.gameObject) != KeeperStone.PrefabName) return;
                SiteRegistry.RequestImmediateRescan();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: reacting to a placed Keeper Stone failed (non-fatal). Reason: {ex}");
            }
        }

        [HarmonyPatch(typeof(WearNTear), nameof(WearNTear.Destroy))]
        [HarmonyPostfix]
        public static void WearNTear_Destroy_Postfix(WearNTear __instance)
        {
            try
            {
                if (__instance == null) return;
                if (Utils.GetPrefabName(__instance.gameObject) != KeeperStone.PrefabName) return;
                SiteRegistry.RequestImmediateRescan();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: reacting to a destroyed Keeper Stone failed (non-fatal). Reason: {ex}");
            }
        }
    }
}
