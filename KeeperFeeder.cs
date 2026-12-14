using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // THE STONE FEEDS THE PEN.
    //
    // THE FACT THAT SHAPES THIS ENTIRE FILE: ANIMALS CANNOT EAT OUT OF AN INVENTORY. Valheim has exactly
    // one eating path, MonsterAI.UpdateConsumeItem, and its only sensor is
    //     Physics.OverlapSphere(transform.position, m_consumeSearchRange, LayerMask.GetMask("item"))
    // followed by collider.attachedRigidbody -> GetComponent<ItemDrop>() -> ZNetView.IsValid(). There is
    // no container path, no inventory hook, and no vanilla feeder piece anywhere in the game to copy. An
    // animal can be standing against a chest full of carrots and will starve.
    //
    // So a "container that feeds animals" has to be built the only way the game will accept: the stone
    // PUTS A REAL SERVING ON THE GROUND in front of itself, one at a time, and replaces it when it is
    // gone. From the player's side that is exactly the described feature - animals walk up to the stone
    // and eat what is in it. Underneath it is the same shape as Smelter.Spawn and Beehive.Extract, which
    // is deliberate: those are vanilla's own "a piece produces an ItemDrop" precedents and copying them
    // means every downstream system (pickup, stacking, despawn, saving) already knows what this is.
    //
    // WHY NOT PATCH THE AI'S SEARCH INSTEAD. Considered and rejected. FindClosestConsumableItem must
    // RETURN an ItemDrop, and UpdateConsumeItem then dereferences its transform to walk to it and calls
    // RemoveOne() on it - so satisfying that patch means constructing a real ItemDrop anyway, only now
    // behind a hook on the hottest per-creature code path in the game, running for every MonsterAI on
    // the server forever. It buys nothing this file does not already do, and a mistake in it breaks
    // feeding for every animal in the world rather than just at our own sites.
    //
    // WHY NOT JUST CREDIT THE ANIMAL. Writing s_tameLastFeeding directly, or invoking
    // MonsterAI.m_onConsumedItem, would be cheaper and would work even with the AI frozen. It is left
    // unbuilt on purpose. It deletes the feature the player asked for - there would be nothing to watch,
    // nothing in the pen, and no way to tell a working feeder from a broken one - and it invents a meal
    // that never happened. That is a different act from ProductionCatchUp, which hands a smelter back
    // wall-clock time a frozen server clock genuinely owed it and then lets vanilla spend it under
    // vanilla's own rules.
    //
    // THE RANGE PROBLEM, AND THE ONE INSTANCE WRITE THAT SOLVES IT. m_consumeSearchRange defaults to 5m
    // and is centred on the ANIMAL, not on the food. A leash circle of 12m therefore contains a wide
    // band in which an animal can never perceive the stone's serving at all, however well this file
    // works - "the stone is the trough for the whole pen" would be quietly false for most of the pen. So
    // for kept animals inside the leash that the keeper owns, this widens that one field on the LIVE
    // COMPONENT INSTANCE. It is not a Harmony patch, not a prefab edit, and is never persisted, so a
    // zone unload restores the prefab value by itself and nothing can accumulate. It widens perception
    // only: IsHungry and m_consumeItems still decide everything about whether the animal eats.
    public sealed class KeeperFeeder : MonoBehaviour
    {
        // The ZDOID of the serving currently on the ground, stored on the STONE's own ZDO so it survives
        // a reload and so a second keeper visit cannot double-serve. Same afh_ prefixing discipline as
        // afh_pieces / afh_admin - the ZDO key space is shared with vanilla and every other mod.
        public const string ServingKey = "afh_serving";

        private const float TickSeconds = 1f;

        // How far in front of the stone a serving is placed. Far enough not to be inside the mesh, close
        // enough to read as "at the stone". Animals only need to reach within m_consumeRange (2m) of it.
        private const float ServeDistance = 1.6f;

        // Used when a stone has no leash at all. Comfortably bigger than vanilla's own 5m consume search
        // so the widening below still has something to do, and small enough that an unleashed stone does
        // not start feeding a neighbour's pen.
        private const float DefaultFeedRange = 12f;

        private ZNetView _nview;
        private KeeperStore _store;

        private static readonly List<ItemDrop.ItemData> ScratchItems = new List<ItemDrop.ItemData>();

        // Start, not Awake: KeeperStore builds the Container from its own Start, and this needs it.
        private void Start()
        {
            _nview = GetComponent<ZNetView>();
            _store = GetComponent<KeeperStore>();
            if (_nview == null || !_nview.IsValid()) return;    // placement ghost - nothing to feed

            // InvokeRepeating rather than Update, matching Container.CheckForChanges and Smelter: this
            // has to keep working when nothing is watching, and once a second is plenty for eating.
            InvokeRepeating(nameof(Tick), TickSeconds, TickSeconds);
        }

        private void Tick()
        {
            try
            {
                if (!Configuration.autoFeed.Value) return;
                if (_nview == null || !_nview.IsValid()) return;

                // Owner-only, the same guard ProductionCatchUp uses. Whoever owns the stone does the
                // serving - the keeper while it holds the site, the player while they stand in the pen.
                if (!_nview.IsOwner()) return;

                // NEVER dispense into the load window. LivestockPin disables animal AI until the site is
                // confirmed built; a frozen animal cannot walk to anything, so a serving put out now is
                // pure waste and pure exposure to the despawn timer.
                if (LivestockPin.FrozenCount > 0) return;

                ZDO stone = _nview.GetZDO();
                if (stone == null) return;

                float range = FeedRange(stone);

                // Only spend food on actual hunger. Computed from the ZDO, NEVER by calling
                // Tameable.IsHungry() - that is a patched hook point in other mods and merely asking the
                // question can have side effects. See PetPantryConflict for the full story.
                if (!AnyHungryNearby(range, out List<Character> hungry)) { WidenPerception(range); return; }

                // A SERVING NOBODY WANTS MUST NOT BLOCK THE PEN. One-at-a-time is the right rule and it
                // stays - it is what keeps eight slots meaningful and bounds the despawn-timer exposure -
                // but the first version treated ANY live serving as a reason to do nothing, and that
                // deadlocks a mixed pen dead.
                //
                // Observed exactly as predicted on a two-species site: the stone served deer meat, both
                // wolves ate and became full, and because a dedicated server's clock is frozen at zero
                // players they could never become hungry again. The last piece of meat then sat on the
                // ground in perpetuity, and the two boars beside it starved behind food they cannot eat
                // while their mushrooms sat in the slots. "never fed - not taming", forever.
                //
                // So the question is not "is there a serving?" but "is there a serving anyone who is
                // hungry can actually eat?". If not, stop tracking it - leave the item where it is, since
                // vanilla's own TimedDestruction will clear it and snatching food back out of a pen is a
                // worse behaviour than one stale mushroom - and put out something they can.
                if (ServingAlive(stone))
                {
                    if (ServingWanted(stone, hungry)) { WidenPerception(range); return; }
                    stone.Set(ServingKey, ZDOID.None);
                }

                Serve(stone, hungry);
                WidenPerception(range);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: the Keeper Stone's feeder failed a tick (non-fatal, it will try again). Reason: {ex}");
            }
        }

        // ---- range ----

        /// <summary>
        /// How far from the stone this feeder looks for hungry animals.
        /// </summary>
        /// <remarks>
        /// THE FEEDER IS NOT THE LEASH, and tying them together was a bug worth naming. The first version
        /// reused the leash radius directly and returned early when it was zero - so a player who turned
        /// the leash OFF, an entirely reasonable thing to want on a fenced pen they trust, silently lost
        /// the feeder too. Two features, one number, no way to have one without the other. An unleashed
        /// stone still feeds, out to a sensible default.
        ///
        /// For a shaped pen this takes the pen's OUTER radius - the far corner of a box, not its nearest
        /// edge. Deliberately generous: this number only decides who is CONSIDERED, and an animal standing
        /// just outside a rectangular pen being allowed to eat is the same harmless case a wild tameable
        /// wandering past already is. Using the short side instead would starve the corners of the very
        /// pens the shape support exists to serve.
        /// </remarks>
        internal static float FeedRange(ZDO stone)
        {
            PenArea pen = LivestockPin.PenFor(stone);
            return pen.IsNone ? DefaultFeedRange : pen.OuterRadius;
        }

        /// <summary>
        /// Every item name that a tameable creature near this point would eat, hungry or not.
        /// </summary>
        /// <remarks>
        /// Exists for KeeperSupply, which shares the same eight slots and must not spend the pen's food on a
        /// furnace. HUNGER IS DELIBERATELY NOT PART OF THE QUESTION: an animal's hunger flips every few
        /// minutes, so a reservation that tracked it would hand the lox's barley to the windmill during
        /// the exact window the lox was full and then have nothing left when it got hungry again. What is
        /// reserved is what the animals here EAT, which does not change.
        /// </remarks>
        internal static void CollectEdibleNames(Vector3 centre, float range, HashSet<string> into)
        {
            float sqr = range * range;

            foreach (BaseAI ai in BaseAI.BaseAIInstances)
            {
                if (ai == null) continue;
                if ((ai.transform.position - centre).sqrMagnitude > sqr) continue;
                if (ai.GetComponent<Tameable>() == null) continue;

                MonsterAI mai = ai as MonsterAI;
                if (mai == null || mai.m_consumeItems == null) continue;

                foreach (ItemDrop consumable in mai.m_consumeItems)
                {
                    if (consumable == null || consumable.m_itemData == null || consumable.m_itemData.m_shared == null) continue;
                    into.Add(consumable.m_itemData.m_shared.m_name);
                }
            }
        }

        // ---- the serving ----

        private bool ServingAlive(ZDO stone)
        {
            ZDOID id = stone.GetZDOID(ServingKey);
            if (id == ZDOID.None) return false;

            ZDO drop = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(id) : null;
            if (drop == null || !drop.IsValid())
            {
                stone.Set(ServingKey, ZDOID.None);   // eaten, picked up, or despawned
                return false;
            }
            return true;
        }

        /// <summary>
        /// Can anybody who is hungry right now eat the serving currently on the ground? Resolved through
        /// the drop's PREFAB rather than the live instance, so it answers even when the item is sitting in
        /// a corner of the ring that nothing has instantiated.
        /// </summary>
        private static bool ServingWanted(ZDO stone, List<Character> hungry)
        {
            try
            {
                ZDOID id = stone.GetZDOID(ServingKey);
                if (id == ZDOID.None) return false;

                ZDO drop = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(id) : null;
                if (drop == null || !drop.IsValid()) return false;

                GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(drop.GetPrefab()) : null;
                ItemDrop item = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                if (item == null || item.m_itemData == null || item.m_itemData.m_shared == null) return false;

                return AnyoneEats(hungry, item.m_itemData.m_shared.m_name);
            }
            catch (Exception ex)
            {
                // Treated as WANTED on failure, which is the conservative direction: the worst case is one
                // tick where nothing new is served, versus spraying food because a lookup glitched.
                Plugin.Log.LogError($"AwayFromHome: could not tell what the Keeper Stone's current serving was (non-fatal, leaving it alone). Reason: {ex}");
                return true;
            }
        }

        private void Serve(ZDO stone, List<Character> hungry)
        {
            // 1.0.19: reloaded first, so this write cannot save over stacks a vacuum just put into the ZDO.
            Inventory inv = _store != null ? _store.FreshInventory() : null;
            if (inv == null) return;

            ScratchItems.Clear();
            ScratchItems.AddRange(inv.GetAllItems());
            if (ScratchItems.Count == 0) return;

            // Serve something at least one hungry animal present will actually eat. Eligibility is plain
            // m_shared.m_name equality against that creature's m_consumeItems (CanConsume), so this asks
            // the same question the AI will ask a second later rather than guessing at food-ness.
            foreach (ItemDrop.ItemData item in ScratchItems)
            {
                if (item == null || item.m_shared == null) continue;
                // WHICH animal, not just whether one exists - the serving is placed relative to the
                // eater now, so the caller needs the beast itself.
                Character eater = FirstEater(hungry, item.m_shared.m_name);
                if (eater == null) continue;

                // An item with no drop prefab cannot be put on the ground at all. That should not happen
                // for anything a player could have placed in the slots, but a modded item whose own mod
                // has since been removed is exactly the shape of thing that turns up in a container, so
                // it is skipped rather than allowed to throw.
                if (item.m_dropPrefab == null) continue;

                // Vanilla's own "put this inventory item on the ground", used by Container.DropAllItems.
                // Worth using rather than Instantiate: it clones the ItemData (so the serving is not a
                // reference to the stack still in the slots), carries quality across, fires m_onDrop, and
                // Saves the new ZDO. The amount argument is ONE - serving a whole stack would empty six
                // slots in one go, hand the despawn timer far more than it needs, and let AutoStackItems
                // quietly merge servings back together.
                ItemDrop drop = ItemDrop.DropItem(item, 1, ServePoint(eater), Quaternion.Euler(0f, UnityEngine.Random.Range(0, 360), 0f));
                if (drop == null) continue;

                ZNetView dropView = drop.GetComponent<ZNetView>();
                if (dropView != null && dropView.GetZDO() != null)
                {
                    stone.Set(ServingKey, dropView.GetZDO().m_uid);
                    // 1.0.19, the Wonderland contract: a vacuum leaves a marked serving on the ground for the animals.
                    KeeperStore.MarkServing(dropView.GetZDO(), stone);
                }

                inv.RemoveOneItem(item);

                if (Configuration.verboseLogging.Value)
                    Plugin.Log.LogInfo($"AwayFromHome: the Keeper Stone put out one {item.m_shared.m_name} for {hungry.Count} hungry animal(s).");
                return;
            }
        }

        // WHERE THE SERVING GOES - AND WHY IT IS NOT ALWAYS AT THE STONE.
        //
        // The brief was "animals walk up to the stone", and inside the pen the stone stands in, that is
        // exactly what happens and is what this does. But a SITE is the whole anchored ring - 3x3 zones,
        // about 192m across - and a player can easily have two or three separate pens inside one. Animals
        // in a pen the stone is not standing in cannot reach a serving at the stone: MonsterAI's approach
        // uses HavePath with requireFullPath: true, and a fence is a fence. They would sit beside food
        // they can see and starve, reported as "never fed - not taming" forever, and no amount of tuning
        // the feeder fixes it because the geometry is the problem.
        //
        // So: within StoneReach, the food is put at the stone and the animal walks up, as intended. Beyond
        // that, the stone DELIVERS - the serving is placed just in front of that animal, offset back
        // toward the stone so it reads as having been set down for them rather than dropped on their head.
        // A mod that already walks strays back to their pen is not straining credulity by carrying a
        // mushroom across one, and the alternative is a feature that silently only ever serves one pen.
        private const float StoneReach = 8f;

        private Vector3 ServePoint(Character target)
        {
            Vector3 atStone = transform.position + transform.forward * ServeDistance;
            if (target == null) return OnGround(atStone);

            Vector3 animal = target.transform.position;
            if ((animal - transform.position).sqrMagnitude <= StoneReach * StoneReach) return OnGround(atStone);

            Vector3 toStone = transform.position - animal;
            toStone.y = 0f;
            toStone = toStone.sqrMagnitude > 0.01f ? toStone.normalized : Vector3.forward;
            return OnGround(animal + toStone * 1.2f);
        }

        // Ground level, always. HavePath snaps to the navmesh, so a serving floating at chest height would
        // be visually fine and functionally unreachable.
        private static Vector3 OnGround(Vector3 at)
        {
            if (ZoneSystem.instance != null && ZoneSystem.instance.GetSolidHeight(at, out float h)) at.y = h;
            return at;
        }

        // ---- who is hungry ----

        private bool AnyHungryNearby(float leash, out List<Character> hungry)
        {
            hungry = null;
            float sqr = leash * leash;
            Vector3 here = transform.position;

            // A plain walk of the AI list, not a physics query: these are the objects that already exist
            // and the list is short.
            foreach (BaseAI ai in BaseAI.BaseAIInstances)
            {
                if (ai == null) continue;
                Character ch = ai.GetComponent<Character>();
                if (ch == null) continue;
                if ((ch.transform.position - here).sqrMagnitude > sqr) continue;

                // TAMEABLE, NOT "KEPT" - AND THAT DISTINCTION IS THE WHOLE FEATURE.
                //
                // This gate was originally LivestockPin.IsKept (tamed, or fed at least once), reused from
                // the leash because it looked like the same question. It is not, and reusing it made the
                // feeder useless for the one job it exists to do. A wild boar you have penned to tame has
                // never been tamed and never been fed, so IsKept is false, so the feeder ignored it, so it
                // stayed hungry, so Tameable.TamingUpdate never advanced, so s_tameLastFeeding was never
                // written, so it could never become "kept". A closed loop: the feeder could only ever
                // maintain animals somebody had already fed by hand, and could never START a taming.
                //
                // The two questions are genuinely different. "May I TELEPORT this animal?" must be
                // conservative - that is somebody's property, and the leash rightly refuses anything that
                // is not demonstrably kept. "May this animal EAT what the player deliberately stocked in
                // their own pen?" is not a claim over the animal at all. Anything with a Tameable is
                // welcome to it; that is what dropping food on the ground already does in vanilla, and it
                // is exactly how a taming starts.
                //
                // The cost is honest and small: a wild tameable that wanders into range can eat a serving.
                // That is a few carrots, and it is also how you tame the thing, so it is arguably the
                // feature working. The leash still will not touch it.
                Tameable tame = ai.GetComponent<Tameable>();
                if (tame == null) continue;

                ZNetView view = ai.GetComponent<ZNetView>();
                ZDO zdo = view != null ? view.GetZDO() : null;
                if (zdo == null) continue;

                if (!IsHungryByZdo(zdo, tame)) continue;

                (hungry ?? (hungry = new List<Character>())).Add(ch);
            }

            return hungry != null && hungry.Count > 0;
        }

        // Tameable.IsHungry's own arithmetic, reimplemented off the ZDO. Deliberately NOT a call to
        // IsHungry(): with certain other mods installed that method is a patched hook with side effects,
        // so merely asking would feed the animal. Internal so LivestockPin's working-Dvergr rule asks the
        // exact same question the feeder does.
        internal static bool IsHungryByZdo(ZDO zdo, Tameable tame)
        {
            if (ZNet.instance == null) return false;
            long ticks = zdo.GetLong(ZDOVars.s_tameLastFeeding, 0L);
            if (ticks <= 0L) return true;                     // never fed - definitely hungry
            DateTime last = new DateTime(ticks);
            return (ZNet.instance.GetTime() - last).TotalSeconds > tame.m_fedDuration;
        }

        private static bool AnyoneEats(List<Character> hungry, string itemName) => FirstEater(hungry, itemName) != null;

        private static Character FirstEater(List<Character> hungry, string itemName)
        {
            foreach (Character ch in hungry)
            {
                MonsterAI mai = ch.GetComponent<MonsterAI>();
                if (mai == null || mai.m_consumeItems == null) continue;

                foreach (ItemDrop consumable in mai.m_consumeItems)
                {
                    if (consumable == null || consumable.m_itemData == null || consumable.m_itemData.m_shared == null) continue;
                    if (consumable.m_itemData.m_shared.m_name == itemName) return ch;
                }
            }
            return null;
        }

        // ---- perception ----

        // See the header. One field, on the live instance, never persisted, never lowered.
        private void WidenPerception(float leash)
        {
            float want = leash + 2f;
            float sqr = leash * leash;
            Vector3 here = transform.position;

            foreach (BaseAI ai in BaseAI.BaseAIInstances)
            {
                MonsterAI mai = ai as MonsterAI;
                if (mai == null) continue;
                if ((mai.transform.position - here).sqrMagnitude > sqr) continue;

                // Same widening rule as the feed gate above, and for the same reason: an animal that is
                // allowed to eat has to be able to PERCEIVE the serving, or widening only the ones that
                // already eat successfully helps nobody. Tameable-only, so nothing else in the world has
                // its senses altered.
                if (mai.GetComponent<Tameable>() == null) continue;

                if (mai.m_consumeSearchRange < want) mai.m_consumeSearchRange = want;
            }
        }
    }
}
