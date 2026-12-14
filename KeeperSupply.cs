using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // THE STONE FEEDS THE WORKSHOP, the same way it already feeds the pen.
    //
    // WHY THIS IS THE OTHER HALF OF A FEATURE THAT WAS ONLY HALF BUILT. ProductionCatchUp hands a smelter
    // back the wall-clock time a frozen server owed it, so a kept site's furnaces actually advance instead
    // of sitting at zero forever. That fixed the clock and nothing else. A smelter with ten ore and forty
    // coal in it now genuinely burns through the lot while nobody is there - and then stops, because
    // there is nobody there to reload it. The mod's headline promise is "smelters smelting while you're
    // elsewhere", and until this file existed that promise expired the moment the hopper ran dry, which on
    // a full load is about seventeen minutes of a rotation that can run for days.
    //
    // WHY IT IS SO MUCH SIMPLER THAN THE ANIMAL FEEDER. Feeding an animal was hard because Valheim has no
    // path from a container to a creature's mouth - the whole of KeeperFeeder exists to work around
    // MonsterAI only ever perceiving food as a physical ItemDrop lying on the ground. A smelter has the
    // opposite problem, which is to say none: it has a first-class "somebody just handed me an ore" entry
    // point, `RPC_AddOre`, and vanilla's own hopper switch does nothing more than call it. So this file
    // walks the SAME path a player's hand walks -
    //
    //     if (!IsItemAllowed(item.m_dropPrefab.name)) refuse;
    //     inventory.RemoveItem(item, 1);
    //     m_nview.InvokeRPC("RPC_AddOre", item.m_dropPrefab.name, item.m_cheated);
    //
    // (1.0.19: the call carries TWO arguments, the name and the item's cheated flag: Register<string, bool> at
    // Smelter.cs:115, sent at :225, RPC_AddOre(long sender, string name, bool cheated) at :277, Valheim 1.0.32, and
    // already so in 1.0.31. Until 1.0.19 this file sent the name alone: the owner's handler threw reading the missing
    // bool, after the ore had left the store, so every ore and barley the stone handed over was lost.)
    //
    // - copied from Smelter.OnAddOre, in that order, including the check BEFORE the removal. The order is
    // not stylistic. RPC_AddOre re-validates on arrival and silently drops anything it does not like, so
    // removing first and asking afterwards is how you delete a player's iron ore into nothing.
    //
    // OWNERSHIP IS REQUIRED ON BOTH ENDS, and that is a deliberate tightening over what vanilla needs.
    // InvokeRPC routes to whoever owns the smelter, and ZRoutedRpc runs it IMMEDIATELY AND LOCALLY when
    // that is us (InvokeRoutedRPC: `if (targetPeerID == m_id) HandleRoutedRPC(...)`). Requiring that we
    // own the smelter as well as the stone therefore makes the take-and-give a single synchronous step
    // with no packet in flight that a disconnect could swallow half of. It costs nothing in practice: the
    // keeper claims every ZDO at a site it holds, so during a visit it owns all of them, and a player
    // standing at their own base owns them for the same reason.
    //
    // WHAT IT WILL NOT SPEND. Food that the animals here eat - see the reservation below. A stone holding
    // barley for a lox pen next to a windmill would otherwise grind the herd's dinner into flour, and the
    // player would be entirely right to call that a bug.
    //
    // SCOPE IS `Smelter`, which is one component covering the smelter, charcoal kiln, blast furnace,
    // windmill, spinning wheel and eitr refinery - everything with a hopper. Fermenters and fireplaces are
    // NOT touched: a fermenter is single-shot and measured in in-game days, and a fireplace burning down
    // is a lighting decision rather than a production one. Both are separate pieces of work, not lines to
    // sneak in here, and the same reasoning ProductionCatchUp gives for leaving Fermenter alone applies.
    public sealed class KeeperSupply : MonoBehaviour
    {
        // Slower than the feeder's one second. Nothing about a furnace is urgent - it burns one item every
        // several seconds at best - and this walks a list and reads two ZDO fields per producer.
        private const float TickSeconds = 2f;

        // 1.0.19: the hand-over guard's count (read by the server smoke's check P5) and its once-per-tick warning.
        internal static int HandOverFailures;
        private bool _handOverWarned;

        // How often the list of nearby producers is rebuilt. Buildings do not move, so this only has to be
        // often enough to notice a newly-built furnace or one that has just streamed in.
        private const float RescanSeconds = 15f;

        // Per producer, per tick. NOT a throughput limit - a smelter consumes far slower than this - but a
        // FAIRNESS one. Without it the first furnace in the list would swallow the whole container before
        // the second was looked at, and a workshop's near kiln would be permanently full while its far one
        // sat cold. Combined with the rotating cursor below, everything fills at about the same rate.
        private const int PerProducerPerTick = 2;

        // Whole-tick ceiling, so a stone in the middle of a big workshop cannot turn one frame into fifty
        // inventory writes and fifty RPCs.
        private const int MaxTransfersPerTick = 12;

        private ZNetView _nview;
        private KeeperStore _store;

        private float _rescanAt;
        private int _cursor;

        // Purely so the verbose log can say "this is what I can see" once rather than every fifteen
        // seconds. Worth the field: without it, a stone that restocks nothing is indistinguishable from a
        // stone that found no producers, found full ones, or had nothing in its slots - three different
        // problems with three different fixes, and no way to tell them apart from a log that stays silent.
        private int _lastReported = -1;

        private readonly List<Smelter> _producers = new List<Smelter>();

        // Resolving a prefab and checking components per ZDO per scan would be wasteful, and the answer
        // never changes for a given prefab. Same cache shape as ProductionCatchUp.IsProducer and
        // LivestockPin.IsLivestock - deliberately a separate instance rather than shared, because the two
        // are asking about different things (that one wants ZDOs, this one wants live components) and
        // reaching across files to share a dictionary would couple them for no gain.
        private static readonly Dictionary<int, bool> ProducerByPrefab = new Dictionary<int, bool>();

        private static readonly List<ZDO> Scratch = new List<ZDO>();
        private static readonly HashSet<string> Reserved = new HashSet<string>();

        /// <summary>How many producers this stone is currently keeping stocked. For the hover readout.</summary>
        public int ProducerCount => _producers.Count;

        // Start, not Awake: KeeperStore builds the Container from its own Start, and this needs it.
        private void Start()
        {
            _nview = GetComponent<ZNetView>();
            _store = GetComponent<KeeperStore>();
            if (_nview == null || !_nview.IsValid()) return;    // placement ghost - nothing to supply

            InvokeRepeating(nameof(Tick), TickSeconds, TickSeconds);
        }

        private void Tick()
        {
            _handOverWarned = false;
            try
            {
                if (!Configuration.restockProduction.Value) return;
                if (_nview == null || !_nview.IsValid()) return;

                // Owner-only, the same guard the feeder and ProductionCatchUp use. Whoever owns the stone
                // does the restocking - the keeper while it holds the site, the player while they stand in
                // their own workshop. Note this also gates the rescan, so a client that is merely near
                // somebody else's stone spends nothing at all.
                if (!_nview.IsOwner()) return;

                float reach = Configuration.productionReachMeters.Value;
                if (reach <= 0f) return;                        // switched off by radius

                // 1.0.19: reloaded first, so this write cannot save over stacks a vacuum just put into the ZDO.
                Inventory inv = _store != null ? _store.FreshInventory() : null;
                if (inv == null || inv.NrOfItems() == 0)
                {
                    // Nothing to give. The producer list is still worth keeping current, because the hover
                    // readout tells the player how many furnaces this stone WOULD serve - which is the
                    // number they need while deciding where to plant it.
                    if (Time.time >= _rescanAt) Rescan(reach);
                    return;
                }

                if (Time.time >= _rescanAt) Rescan(reach);
                if (_producers.Count == 0) return;

                // What the pen has first claim on. Rebuilt each tick rather than cached, because animals
                // walk in and out of range and a stale reservation would either starve a furnace forever
                // or quietly stop protecting a herd that has just been moved in.
                Reserved.Clear();
                ZDO stone = _nview.GetZDO();
                if (stone != null && Configuration.autoFeed.Value)
                    KeeperFeeder.CollectEdibleNames(transform.position, KeeperFeeder.FeedRange(stone), Reserved);

                int budget = MaxTransfersPerTick;
                int served = 0;

                // Start somewhere different each tick so that, when the budget runs out, it runs out on a
                // different producer every time.
                for (int n = 0; n < _producers.Count && budget > 0; n++)
                {
                    Smelter s = _producers[(_cursor + n) % _producers.Count];
                    int moved = TopUp(s, inv, budget);
                    budget -= moved;
                    if (moved > 0) served++;
                }
                _cursor++;

                if (served > 0 && Configuration.verboseLogging.Value)
                    Plugin.Log.LogInfo($"AwayFromHome: the Keeper Stone restocked {served} of {_producers.Count} producer(s) from its own slots.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: the Keeper Stone's supply run failed a tick (non-fatal, it will try again). Reason: {ex}");
            }
        }

        // 1.0.19: what a failed hand-over says. The game calls a station's handler through reflection, so a throw inside it arrives
        // wrapped (TargetInvocationException: "Exception has been thrown by the target of an invocation", which tells an admin
        // nothing); the innermost exception's own message is the cause. Only its message: the guard's warning names no exception
        // type, so the word "Exception" appears in it only when a real exception's own text holds it.
        private static string RootMessage(Exception ex)
        {
            while (ex.InnerException != null) ex = ex.InnerException;
            return ex.Message;
        }

        // 1.0.19: the hand-over guard's put-back. The copy goes back into the stone's store, or onto the ground at the stone when
        // the store is full; never nowhere. One method so the server smoke's P5b can skip it and show P5 able to fail.
        private static bool PutBack(Inventory inv, ItemDrop.ItemData back, Vector3 stone)
        {
            if (inv.AddItem(back)) return true;
            ItemDrop.DropItem(back, 1, stone + Vector3.up, Quaternion.identity);
            return false;
        }

        // ---- one producer ----

        private int TopUp(Smelter s, Inventory inv, int budget)
        {
            if (s == null) return 0;

            ZNetView view = s.m_nview;
            if (view == null || !view.IsValid() || !view.IsOwner()) return 0;   // see the header on ownership

            int moved = 0;

            // ---- the hopper ----
            //
            // GetQueueSize is tracked locally across the loop rather than re-read. RPC_AddOre runs
            // synchronously (we own the smelter), so re-reading would also work - but only by accident of
            // that being true, and a count that stops being right the day somebody changes the ownership
            // rule is exactly the kind of bug that shows up as "the furnace ate my whole chest".
            int queued = s.GetQueueSize();
            int oreThisTick = 0;

            while (queued < s.m_maxOre && oreThisTick < PerProducerPerTick && moved < budget)
            {
                ItemDrop.ItemData ore = FirstAcceptedOre(s, inv);
                if (ore == null) break;

                // Read BEFORE the removal: RemoveItem can free the ItemData, and m_dropPrefab.name is the
                // string the RPC validates against on the far side.
                string prefabName = ore.m_dropPrefab.name;
                bool cheated = ore.m_cheated;   // 1.0.19: the RPC's second argument (Smelter.cs:115/:225/:277, 1.0.32)

                // 1.0.19, THE HAND-OVER GUARD. From 1.0.0 to 1.0.18 this sent RPC_AddOre with the name alone; the game's handler
                // (Register<string, bool>) threw reading the missing bool AFTER the ore had left the store, so every item handed over
                // was lost. The handler runs at once, inside InvokeRPC, because this process owns the station's ZDO (checked above:
                // ZNetView.InvokeRPC -> ZRoutedRpc.InvokeRoutedRPC to the owner, which is us, so HandleRoutedRPC runs in the same call,
                // ZNetView.cs:333, ZRoutedRpc.cs:130-132, 1.0.32); that is where the throw came from, and why it reaches us here.
                // So no future failure of this call may lose an item: a copy is taken before the removal (stack 1; Clone is a
                // MemberwiseClone, so m_cheated, quality and variant ride along), and it goes back into the store if the call throws,
                // or if the station, which we own, did not queue it (RPC_AddOre returns silently on an item it does not allow,
                // Smelter.cs:282-285; otherwise QueueOre always adds one, :293-298). Never a second send after a failure, so never a
                // duplicate. The queue check is valid only while we own the station: if this ever runs for a remote owner, the
                // packet is in flight, the queue cannot have grown yet, and putting the item back WOULD duplicate it - hence `local`.
                ItemDrop.ItemData back = ore.Clone();
                back.m_stack = 1;
                bool local = view.IsOwner();
                int before = s.GetQueueSize();

                inv.RemoveItem(ore, 1);
                string failed = null;
                try { view.InvokeRPC("RPC_AddOre", prefabName, cheated); }
                catch (Exception ex) { failed = $"the call failed ({RootMessage(ex)})"; }
                if (failed == null && local && s.GetQueueSize() != before + 1)
                    failed = $"the station did not queue it (its queue went {before} -> {s.GetQueueSize()})";
                if (failed != null)
                {
                    bool kept = PutBack(inv, back, transform.position);
                    HandOverFailures++;
                    if (!_handOverWarned)
                    {
                        _handOverWarned = true;
                        Plugin.Log.LogWarning($"AwayFromHome: a Keeper Stone could not hand {prefabName} to {Utils.GetPrefabName(s.gameObject)}: {failed}. " +
                                              $"The item {(kept ? "is back in the stone's store" : "was dropped at the stone (its store was full)")}; it will try again next tick.");
                    }
                    break;   // this station, this tick: no further tries, and never a re-send
                }

                queued++;
                oreThisTick++;
                moved++;
            }

            // ---- the fire ----
            //
            // m_fuelItem is NULL on the charcoal kiln, the windmill and the spinning wheel - they convert
            // without burning anything. Skipping on null is not defensive coding, it is the actual rule.
            if (s.m_fuelItem != null && s.m_fuelItem.m_itemData != null && s.m_fuelItem.m_itemData.m_shared != null)
            {
                string fuelName = s.m_fuelItem.m_itemData.m_shared.m_name;

                if (!Reserved.Contains(fuelName))
                {
                    float fuel = s.GetFuel();
                    int fuelThisTick = 0;

                    // Vanilla's own full test, verbatim from OnAddFuel: it refuses at `> m_maxFuel - 1`,
                    // so there is room while fuel is at or below that. Copied rather than simplified to
                    // `< m_maxFuel` because those differ at the boundary and the difference is one wasted
                    // log of wood per top-up, forever.
                    while (fuel <= s.m_maxFuel - 1f && fuelThisTick < PerProducerPerTick && moved < budget)
                    {
                        ItemDrop.ItemData f = inv.GetItem(fuelName);
                        if (f == null) break;

                        // 1.0.19: the same hand-over guard as the ore above. RPC_AddFuel takes no argument (Register at Smelter.cs:116,
                        // handler :364) and on the owner always adds exactly 1 (:366-369), so the fuel must have risen by one; if
                        // the call fails or it did not, the copy goes back and this station is left alone this tick. No re-send.
                        ItemDrop.ItemData fuelBack = f.Clone();
                        fuelBack.m_stack = 1;
                        bool fuelLocal = view.IsOwner();
                        float fuelBefore = s.GetFuel();

                        inv.RemoveOneItem(f);
                        string fuelFailed = null;
                        try { view.InvokeRPC("RPC_AddFuel"); }
                        catch (Exception ex) { fuelFailed = $"the call failed ({RootMessage(ex)})"; }
                        if (fuelFailed == null && fuelLocal && s.GetFuel() < fuelBefore + 0.5f)
                            fuelFailed = $"the station did not take it (its fuel went {fuelBefore:0.#} -> {s.GetFuel():0.#})";
                        if (fuelFailed != null)
                        {
                            bool kept = PutBack(inv, fuelBack, transform.position);
                            HandOverFailures++;
                            if (!_handOverWarned)
                            {
                                _handOverWarned = true;
                                Plugin.Log.LogWarning($"AwayFromHome: a Keeper Stone could not hand {fuelName} to {Utils.GetPrefabName(s.gameObject)}: {fuelFailed}. " +
                                                      $"The item {(kept ? "is back in the stone's store" : "was dropped at the stone (its store was full)")}; it will try again next tick.");
                            }
                            break;
                        }

                        fuel += 1f;
                        fuelThisTick++;
                        moved++;
                    }
                }
            }

            return moved;
        }

        /// <summary>
        /// The first thing in the stone's slots this producer will actually take, or null.
        /// </summary>
        /// <remarks>
        /// Shaped after Smelter.FindCookableItem - it walks m_conversion and asks the inventory for each
        /// input by name - with two additions this mod needs and vanilla does not.
        ///
        /// First, the reservation: anything a tameable near the stone eats is skipped, so the pen's food
        /// is never turned into flour or linen. Second, IsItemAllowed is re-asked against the DROP PREFAB
        /// name. Those are two different strings - m_shared.m_name is the display/localisation token,
        /// m_dropPrefab.name is the prefab - and RPC_AddOre validates the second one. Every path that ends
        /// in a removal has to have asked the same question the receiver will ask, or the item is simply
        /// gone.
        /// </remarks>
        private static ItemDrop.ItemData FirstAcceptedOre(Smelter s, Inventory inv)
        {
            if (s.m_conversion == null) return null;

            foreach (Smelter.ItemConversion conversion in s.m_conversion)
            {
                if (conversion == null || conversion.m_from == null) continue;
                if (conversion.m_from.m_itemData == null || conversion.m_from.m_itemData.m_shared == null) continue;

                string wanted = conversion.m_from.m_itemData.m_shared.m_name;
                if (Reserved.Contains(wanted)) continue;             // the animals here eat this

                ItemDrop.ItemData item = inv.GetItem(wanted);
                if (item == null) continue;

                // A modded item whose own mod has since been removed can sit in a container with no drop
                // prefab at all. It cannot be handed to anything, so it is skipped rather than thrown on.
                if (item.m_dropPrefab == null) continue;
                if (!s.IsItemAllowed(item.m_dropPrefab.name)) continue;

                return item;
            }

            return null;
        }

        // ---- finding producers ----

        private void Rescan(float reach)
        {
            _rescanAt = Time.time + RescanSeconds;
            _producers.Clear();

            if (ZDOMan.instance == null || ZoneSystem.instance == null || ZNetScene.instance == null) return;

            try
            {
                Vector3 here = transform.position;
                float sqr = reach * reach;

                // Ring 1 - the stone's own zone plus its eight neighbours - regardless of the site ring
                // the keeper is holding. A zone is 64m across and ProductionReachMeters is capped below
                // that, so a producer in range cannot possibly be further out than one zone, and scanning
                // the full 5x5 a Ring=2 site loads would be reading four times the ZDOs to find nothing.
                Scratch.Clear();
                ZoneCompat.FindSector(ZoneSystem.GetZone(here), 1, 0, Scratch);

                foreach (ZDO zdo in Scratch)
                {
                    if (zdo == null || !zdo.IsValid()) continue;
                    if ((zdo.GetPosition() - here).sqrMagnitude > sqr) continue;
                    if (!IsProducerPrefab(zdo)) continue;

                    // The live component, not the ZDO. Everything below this point talks to vanilla's own
                    // methods, which need an instantiated Smelter - a producer at an unloaded corner of
                    // the site simply is not stocked this pass and will be once it streams in.
                    ZNetView view = ZNetScene.instance.FindInstance(zdo);
                    if (view == null) continue;

                    Smelter s = view.GetComponentInChildren<Smelter>();
                    if (s != null) _producers.Add(s);
                }
            }
            catch (Exception ex)
            {
                _producers.Clear();
                Plugin.Log.LogError($"AwayFromHome: looking for producers near a Keeper Stone failed (non-fatal, nothing is restocked this pass). Reason: {ex}");
            }
            finally
            {
                Scratch.Clear();
            }

            // Only when the number CHANGES, so a held site does not repeat itself every fifteen seconds.
            if (Configuration.verboseLogging.Value && _producers.Count != _lastReported)
            {
                _lastReported = _producers.Count;
                Plugin.Log.LogInfo(
                    $"AwayFromHome: the Keeper Stone at ({transform.position.x:0}, {transform.position.z:0}) " +
                    $"can see {_producers.Count} producer(s) within {reach:0.#}m.");
            }
        }

        private static bool IsProducerPrefab(ZDO zdo)
        {
            int prefab = zdo.GetPrefab();
            if (ProducerByPrefab.TryGetValue(prefab, out bool known)) return known;

            bool producer = false;
            try
            {
                GameObject go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefab) : null;
                producer = go != null && go.GetComponentInChildren<Smelter>(true) != null;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: could not tell whether a prefab was a producer (treated as not). Reason: {ex}");
            }

            ProducerByPrefab[prefab] = producer;
            return producer;
        }
    }
}
