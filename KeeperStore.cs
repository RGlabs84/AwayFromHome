using System;
using UnityEngine;

namespace AwayFromHome
{
    // THE KEEPER STONE'S EIGHT SLOTS.
    //
    // The stone needed to become a container without becoming a chest, and the difference is entirely
    // about who answers when the player looks at it. Three separate traps had to be walked around, and
    // every one of them fails SILENTLY, which is why the arrangement below looks more elaborate than
    // "add a Container to the prefab" and is not.
    //
    // TRAP 1: TWO HOVERABLES ON ONE OBJECT. Container implements Hoverable and Interactable, and so does
    // KeeperStoneHover. Both Hud.UpdateCrosshair and Player.Interact resolve their target with
    // GetComponentInParent<...>(), which returns the FIRST match in an order Unity does not guarantee
    // and which can differ between a fresh place and a world reload. Shipping two of them means the
    // stone's readout sometimes says "Keeper Stone - 55 pieces kept" and sometimes says
    // "Open Container", and no amount of testing on one machine proves which. So the Container goes on a
    // CHILD object that carries no collider: nothing can ever raycast-hit it, GetComponentInParent walks
    // UP from the hit collider and so never sees it, and KeeperStoneHover on the root stays the single
    // unambiguous answer. Opening is then something this mod does deliberately, by calling the container
    // itself, rather than something vanilla does behind its back.
    //
    // TRAP 2: `Container.Awake` IS PRIVATE, AND BAILS OUT ENTIRELY IF THE ZDO IS NOT READY. Its whole
    // body sits inside `if (m_nview.GetZDO() != null)`. A Container whose Awake loses the race with
    // ZNetView.Awake does not throw and does not log - it simply never builds an Inventory, never
    // registers its six RPCs, and never starts CheckForChanges, leaving a container that looks present
    // and does nothing forever. Being private also means a subclass cannot call it: Unity dispatches only
    // the MOST DERIVED Awake, so `class KeeperContainer : Container` that declares an Awake silently
    // replaces the real one. Both problems vanish by building the child from `Start()` - which Unity
    // guarantees runs after every Awake in the scene, so the root's ZNetView is fully initialised - and
    // by never subclassing Container at all.
    //
    // TRAP 3: ADDCOMPONENT RUNS AWAKE IMMEDIATELY. Setting m_width/m_height after AddComponent would be
    // too late; the Inventory is already built at the default size. The child is therefore created
    // INACTIVE, configured, and only then activated - the same trick KeeperStone already uses for its
    // prefab Holder, and for the same reason.
    //
    // WHAT LIVES WHERE. The child holds only the component. The DATA lives on the root's ZDO, because
    // m_rootObjectOverride points Container at the root's ZNetView - so the eight slots are saved with the
    // stone, travel with it, survive restarts, and are visible to the server exactly like afh_pieces and
    // afh_admin. Every client builds its own child locally and they all read the same ZDO. Pointing the
    // override at the root also means Container finds the root's WearNTear and Destructible, so knocking
    // the stone down still spills the food the way a player expects.
    public sealed class KeeperStore : MonoBehaviour
    {
        // 4 x 2. Bumped from the original 3 x 2 (6 slots) - still a plain rectangular grid, so it needs
        // no special-casing anywhere in the vanilla UI, same as the 3 x 2 default did.
        public const int Width = 4;
        public const int Height = 2;

        private const string ChildName = "AFH_Store";

        // Harvested from a real vanilla chest at registration rather than left null. m_bkg is the sprite
        // the inventory window draws behind the grid and the open/close effect lists are what make using
        // it sound like using a chest; all three are prefab-authored art we have no business shipping our
        // own copies of, and a null m_bkg is a UI null-reference waiting for the first player to look.
        private static Sprite _bkg;
        private static EffectList _openEffects;
        private static EffectList _closeEffects;
        private static bool _harvested;

        private Container _container;
        private ZNetView _nview;

        /// <summary>The stone's eight slots, or null before Start has run / on a stone with no ZDO.</summary>
        public Container Container => _container;

        /// <summary>
        /// Copies the inventory background and the open/close effects off any vanilla container prefab.
        /// Called once from KeeperStone.TryRegister, where ZNetScene is known to exist. Failure here is
        /// cosmetic only - the slots still work, they just look and sound plainer - so it never throws.
        /// </summary>
        public static void HarvestChestLook()
        {
            if (_harvested) return;
            _harvested = true;

            try
            {
                if (ZNetScene.instance == null) { _harvested = false; return; }   // try again next call

                foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
                {
                    if (prefab == null) continue;
                    Container c = prefab.GetComponent<Container>();
                    if (c == null || c.m_bkg == null) continue;

                    _bkg = c.m_bkg;
                    _openEffects = c.m_openEffects;
                    _closeEffects = c.m_closeEffects;
                    Plugin.Log.LogInfo($"AwayFromHome: took the Keeper Stone's inventory look from '{prefab.name}'.");
                    return;
                }

                Plugin.Log.LogWarning("AwayFromHome: found no vanilla container to copy an inventory background from - the Keeper Stone's slots will look plain, but they work.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: harvesting the chest look failed (non-fatal, cosmetic only). Reason: {ex}");
            }
        }

        // Start, NOT Awake - see TRAP 2 in the header. This is the whole reason the container is reliable.
        private void Start()
        {
            try
            {
                _nview = GetComponent<ZNetView>();
                if (_nview == null || !_nview.IsValid())
                {
                    // A ghost placement preview has no ZDO. That is normal and silent - the real piece
                    // gets its store when it is actually built.
                    return;
                }

                if (transform.Find(ChildName) != null) return;   // already mounted

                GameObject child = new GameObject(ChildName);
                child.SetActive(false);                          // TRAP 3: configure before Awake runs
                child.transform.SetParent(transform, false);

                Container c = child.AddComponent<Container>();
                c.m_rootObjectOverride = _nview;                 // items live on the STONE's ZDO
                c.m_name = KeeperStone.NameToken;               // the store window's title, localized by InventoryGui
                c.m_width = Width;
                c.m_height = Height;

                // ACCESS IS VANILLA'S, NOT OURS, and this is a deliberate reversal of what an earlier
                // draft of this file claimed. Container's own Private mode keys off `GetComponent<Piece>()`
                // on its OWN GameObject - null for a child object - so Private here is a null dereference
                // rather than a permission check, which is what pushed the first version toward inventing
                // a creator-only rule in KeeperStoneHover.Interact. That rule was never actually written,
                // and on reflection it should not be: a feed store that only its placer can refill is
                // useless on the co-op servers this mod is for, and Valheim already has one answer to
                // "who may open this chest" that players understand and have already built for.
                //
                // So: Public privacy plus the guard-stone check. With no ward nearby the slots behave
                // like any unwarded chest and anyone may stock them, which is what you want for a shared
                // ranch. Inside a ward, PrivateArea.CheckAccess protects them exactly as it protects
                // every other container the player owns. No new rule, no new config, and it respects a
                // decision the player has already made about that ground.
                c.m_privacy = Container.PrivacySetting.Public;
                c.m_checkGuardStone = true;

                // Explicit, because this is the one Container setting that can DELETE THE STONE. An empty
                // feeder is the normal resting state of this thing; auto-destroying on empty would remove
                // a player's site the first time the animals finished the carrots.
                c.m_autoDestroyEmpty = false;

                if (_bkg != null) c.m_bkg = _bkg;
                if (_openEffects != null) c.m_openEffects = _openEffects;
                if (_closeEffects != null) c.m_closeEffects = _closeEffects;

                child.SetActive(true);                           // Container.Awake runs HERE, ZDO ready
                _container = c;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: building the Keeper Stone's store failed (non-fatal - the stone still keeps the site, it just has no slots). Reason: {ex}");
            }
        }

        /// <summary>
        /// How many items a stone is holding, read STRAIGHT OFF ITS ZDO with no instance required - so
        /// the server can answer for a stone at an unloaded site a thousand metres away.
        /// </summary>
        /// <remarks>
        /// Container stores its whole inventory as one base64 ZPackage under ZDOVars.s_items, and the
        /// count is the second int in it. Only those two ints are read: Inventory.Load instantiates and
        /// destroys a real prefab GameObject per item against ObjectDB, which is a heavy and failure-prone
        /// thing to do merely to ask "is this empty?", and it would throw on any item whose mod is not
        /// installed here. An unparseable blob is reported as EMPTY rather than as an error, because the
        /// only caller that matters uses this to decide whether destroying a stone would lose something -
        /// and refusing to destroy stones because of a malformed read would be its own bug.
        /// </remarks>
        public static int StoredItemCount(ZDO stone)
        {
            if (stone == null) return 0;
            try
            {
                string b64 = stone.GetString(ZDOVars.s_items, "");
                if (string.IsNullOrEmpty(b64)) return 0;

                ZPackage pkg = new ZPackage(b64);
                pkg.ReadInt();                 // format version
                return Mathf.Max(0, pkg.ReadInt());
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>How many items are actually sitting in the eight slots right now, live instance only.</summary>
        public int ItemCount()
        {
            try
            {
                Inventory inv = _container != null ? _container.GetInventory() : null;
                return inv != null ? inv.NrOfItems() : 0;
            }
            catch { return 0; }
        }
    }
}
