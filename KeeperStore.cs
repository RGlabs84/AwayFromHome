using System;
using UnityEngine;

namespace AwayFromHome
{
    // THE KEEPER STONE'S STORE (4 x 2 = eight slots by default; the server sets the size since 1.0.19).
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
        // 4 x 2 BY DEFAULT. Bumped from the original 3 x 2 (6 slots) - still a plain rectangular grid, so it
        // needs no special-casing anywhere in the vanilla UI. 1.0.19: the server sets the size (StoreWidth /
        // StoreHeight, synced, 1 to 8 each); these are the defaults, and readme_gen.py reads them for the page.
        public const int DefaultWidth = 4;
        public const int DefaultHeight = 2;
        public const int MinSize = 1;
        public const int MaxSize = 8;

        // Every stone before 1.0.19 was 3 or 4 wide. A blob this mod cannot read the positions out of is
        // therefore never shown narrower than this, so not even an unreadable store loses a column.
        private const int WidestBefore1019 = 4;

        // 1.0.19 CONTRACT WITH WONDERLAND (written down in both mods): the store is a Container on a child of
        // this exact name, and the PREFAB carries it too, as an inactive template. Wonderland lists container
        // prefabs once, from ZNetScene.m_prefabs, through GetComponentInChildren<Container>(true) - a Container
        // added only at runtime is invisible to that scan, which is why 1.0.18's stone was never vacuumed.
        public const string ChildName = "AFH_Store";

        // 1.0.19 CONTRACT WITH WONDERLAND: a ground item whose ZDO carries this int (not 0) is a serving this
        // mod put out for animals, and a vacuum must leave it on the ground. The value is the stone's id hash.
        public const string ServingOfKey = "afh_serving_of";

        public static int ConfiguredWidth => Mathf.Clamp(Configuration.storeWidth != null ? Configuration.storeWidth.Value : DefaultWidth, MinSize, MaxSize);
        public static int ConfiguredHeight => Mathf.Clamp(Configuration.storeHeight != null ? Configuration.storeHeight.Value : DefaultHeight, MinSize, MaxSize);

        // The template on the registered prefab, kept so a size change from the server reaches it.
        private static Container _template;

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

        /// <summary>The stone's store, or null before Start has run / on a stone with no ZDO.</summary>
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

        /// <summary>
        /// 1.0.19: puts the store on the PREFAB as an inactive template child, so a mod that lists container
        /// prefabs (Wonderland's vacuum) sees the Keeper Stone as one. Called on every registration pass, before
        /// the prefab goes into ZNetScene; idempotent. Inactive, so its Container.Awake never runs on the prefab
        /// (TRAP 2 and TRAP 3 still hold), and every instance inherits it inactive for Start to finish.
        /// </summary>
        public static void EnsureTemplate(GameObject prefab)
        {
            try
            {
                if (prefab == null) return;
                Transform t = prefab.transform.Find(ChildName);
                GameObject child;
                if (t == null)
                {
                    child = new GameObject(ChildName);
                    child.SetActive(false);                      // before AddComponent: Awake must not run
                    child.transform.SetParent(prefab.transform, false);
                }
                else
                {
                    child = t.gameObject;
                    child.SetActive(false);
                }

                Container c = child.GetComponent<Container>();
                if (c == null) c = child.AddComponent<Container>();
                // The override is a reference inside the prefab's own hierarchy, so Instantiate points each copy at
                // that copy's ZNetView. Start sets it again anyway.
                Configure(c, prefab.GetComponent<ZNetView>(), ConfiguredWidth, ConfiguredHeight);
                _template = c;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: putting the store template on the Keeper Stone prefab failed (non-fatal - stones still get their store, but a vacuum mod will not see them). Reason: {ex}");
            }
        }

        /// <summary>The prefab's template store, or null before registration. Read by the test rigs.</summary>
        public static Container Template => _template;

        /// <summary>
        /// A size change from the server reaches the template at once, for stones built from now on and for any
        /// mod that reads the template later. A mod that already read it (Wonderland caches each prefab's size)
        /// sees the new size after a server restart, which is what the README says.
        /// </summary>
        public static void RefreshTemplate()
        {
            try
            {
                if (_template == null) return;
                _template.m_width = ConfiguredWidth;
                _template.m_height = ConfiguredHeight;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: resizing the store template failed (non-fatal). Reason: {ex}");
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

                // 1.0.19: the prefab brings the child (inactive), so it is REUSED here, never doubled: two
                // Containers on one stone would be two inventories saving over each other into one s_items.
                Transform t = transform.Find(ChildName);
                Container existing = t != null ? t.GetComponent<Container>() : null;
                if (existing != null && t.gameObject.activeSelf)  // already mounted
                {
                    _container = existing;
                    return;
                }

                GameObject child;
                if (t == null)
                {
                    // A prefab without the template (it failed to build, or another mod rebuilt the stone):
                    // the 1.0.18 path, the child made here.
                    child = new GameObject(ChildName);
                    child.SetActive(false);                      // TRAP 3: configure before Awake runs
                    child.transform.SetParent(transform, false);
                }
                else
                {
                    child = t.gameObject;
                    child.SetActive(false);
                }

                Container c = existing != null ? existing : child.AddComponent<Container>();

                // WIDTH ONLY GROWS. Vanilla's Inventory refuses an item at x >= m_width even while loading
                // (Inventory.AddItem, the first check), so a store opened narrower than its widest occupied
                // column loses those items from memory and the owner's next save deletes them. A server that
                // lowers StoreWidth therefore gets narrower NEW stones, and a stocked stone keeps the columns it
                // has items in. Height is safe to lower: Container.UpdateRows grows the rows back to fit.
                int width = EffectiveWidth(ConfiguredWidth, ReadExtent(_nview.GetZDO().GetByteArray(ZDOVars.s_items)));
                if (width > ConfiguredWidth)
                    Plugin.Log.LogInfo($"AwayFromHome: a Keeper Stone has items out to column {width} - kept {width} wide (StoreWidth is {ConfiguredWidth}), so nothing in its store is lost.");
                Configure(c, _nview, width, ConfiguredHeight);

                child.SetActive(true);                           // Container.Awake runs HERE, ZDO ready
                _container = c;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: building the Keeper Stone's store failed (non-fatal - the stone still keeps the site, it just has no slots). Reason: {ex}");
            }
        }

        private static void Configure(Container c, ZNetView root, int width, int height)
        {
                c.m_rootObjectOverride = root;                   // items live on the STONE's ZDO
                c.m_name = KeeperStone.NameToken;               // the store window's title, localized by InventoryGui
                c.m_width = width;
                c.m_height = height;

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
        }

        /// <summary>What a stored inventory blob holds: how many stacks, and the furthest column and row in use.</summary>
        public struct StoreExtent
        {
            public int Count;          // stacks in the blob (vanilla's own count, a ushort since item version 108)
            public int MaxX;           // furthest occupied column, -1 when empty or unknown
            public int MaxY;           // furthest occupied row, -1 when empty or unknown
            public bool PositionsKnown; // false when the item records could not be read (an old or foreign format)
        }

        /// <summary>
        /// Reads a Container's s_items blob WITHOUT ObjectDB and without building an Inventory, so the server can
        /// answer for a stone at an unloaded site a thousand metres away, and a store can be sized before it loads.
        /// </summary>
        /// <remarks>
        /// THE 1.0.18 BUG THIS REPLACES. s_items was read with ZDO.GetString, but Container.Save writes a BYTE ARRAY
        /// (ZDO.Set(ZDOVars.s_items, byte[]), 1.0.32 Container.cs:470-476), and a string read of a byte-array key is
        /// always "". So the count was always 0, and the admin panel's guard waved a stocked stone through to a
        /// delete that never drops anything. The layout read here is vanilla's own (Inventory.Save, 1.0.32
        /// Inventory.cs:835-843): an int item version, then (version 108 "Smaller" and later) a ushort count and one
        /// record per stack, each parsed by vanilla's ItemDrop.ItemData.Load - a pure reader, no prefab touched.
        /// A blob it cannot read reports its declared count when that much was readable, otherwise 0: the admin
        /// guard would rather refuse an odd stone than wave it through, and an empty or missing blob is EMPTY.
        /// </remarks>
        public static StoreExtent ReadExtent(byte[] blob)
        {
            var e = new StoreExtent { Count = 0, MaxX = -1, MaxY = -1, PositionsKnown = true };
            if (blob == null || blob.Length == 0) return e;
            try
            {
                ZPackage pkg = new ZPackage(blob);
                int version = pkg.ReadInt();
                if (version < (int)global::Version.Item.Smaller)
                {
                    // The pre-108 layout has a different record per version; only its count is read.
                    e.Count = Mathf.Max(0, pkg.ReadInt());
                    e.PositionsKnown = e.Count == 0;
                    return e;
                }
                e.Count = pkg.ReadUShort();
                for (int i = 0; i < e.Count; i++)
                {
                    var (_, item) = ItemDrop.ItemData.Load(pkg, (global::Version.Item)version);
                    if (item.m_gridPos.x > e.MaxX) e.MaxX = item.m_gridPos.x;
                    if (item.m_gridPos.y > e.MaxY) e.MaxY = item.m_gridPos.y;
                }
                return e;
            }
            catch
            {
                e.PositionsKnown = e.Count == 0;
                return e;
            }
        }

        /// <summary>
        /// The width a store opens at: the configured width, or more when items already sit further out. Never
        /// less than an occupied column; a store whose positions could not be read keeps at least 1.0.18's width.
        /// </summary>
        public static int EffectiveWidth(int configured, StoreExtent e)
        {
            int w = Mathf.Max(MinSize, configured);
            if (e.PositionsKnown) return Mathf.Max(w, e.MaxX + 1);
            return Mathf.Max(w, WidestBefore1019);
        }

        /// <summary>How many stacks a stone is holding, read straight off its ZDO (see ReadExtent).</summary>
        public static int StoredItemCount(ZDO stone)
        {
            if (stone == null) return 0;
            return ReadExtent(stone.GetByteArray(ZDOVars.s_items)).Count;
        }

        /// <summary>
        /// The live inventory, reloaded from the ZDO first. 1.0.19: the feeder and the restocker write the store
        /// outside the window vanilla opens, and since a vacuum (Wonderland's) writes s_items straight into the ZDO,
        /// an inventory held in memory since the last poll would be saved over the stacks it put there.
        /// Container.Load does nothing when the ZDO has not changed since our own last read or write, and refuses
        /// while a player has the store open (then the player's window is the newest copy).
        /// </summary>
        public Inventory FreshInventory()
        {
            if (_container == null) return null;
            try { _container.Load(); }
            catch (Exception ex) { Plugin.Log.LogWarning($"AwayFromHome: reloading the Keeper Stone's store before using it failed (using the copy in memory). Reason: {ex.Message}"); }
            return _container.GetInventory();
        }

        /// <summary>Marks a ground item as a serving this stone put out (the Wonderland contract's afh_serving_of).</summary>
        public static void MarkServing(ZDO serving, ZDO stone)
        {
            if (serving == null || stone == null) return;
            int of = stone.m_uid.GetHashCode();
            serving.Set(ServingOfKey, of != 0 ? of : 1);
        }

        /// <summary>How many items are actually sitting in the store right now, live instance only.</summary>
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
