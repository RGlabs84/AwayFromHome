# Away From Home

**Status: v1.1.2 — the Keeper Stone stops being a marker and becomes the centre of the pen.** It is now a
six-slot container, an autofeeder that puts real food on the ground, and the origin of a leash circle the
player can see and set. Everything through 1.1.1 was verified on a live dedicated server; **none of the
1.1.2 surface has been exercised in a live game yet** — it compiles, it packages, and it is what the next
session is for. See **Handoff** at the bottom for the exact line between the two.

Keeps a place running while nobody is standing in it: ranches breed, smelters and kilns smelt, spinning
wheels and windmills grind - wherever you actually are in the world. Pure BepInEx + Harmony + the shared
ServerSync library, no other mod dependency. **No Jotunn** - the build piece is registered by hand
(see `KeeperStone.cs`), following `Runic/Core/PrefabCloner.cs`.

Crops, fermenters and beehives need nothing from this mod - vanilla already resolves their growth from a
timestamp the moment anyone next looks at them, loaded or not. Away From Home exists for the things that
only genuinely progress while loaded *and* owned: taming, love points, births, hatches, and a
smelter/kiln's fuel-and-ore burn.

> ⚠️ **This mod must be installed on the dedicated server, not only on clients.** `ZNetScene`'s object
> creation does not skip an object whose prefab hash it cannot resolve - it calls `ZDOMan.DestroyZDO` and
> the object is gone **permanently**. A client-only install silently destroys every Keeper Stone placed.
> The same rule is why 1.1.2 raises `MinimumRequiredVersion` — see *Server sync*.

## The stone is the pen now, and the storeroom

Through 1.1.1 the Keeper Stone was a marker: a buildable piece whose only job was to say *this ground is
a site*. That was honest but thin, and it left the mod's headline half-broken in two places at once, both
of which its own telemetry had been reporting for two releases.

Valheim only advances taming and breeding while an animal is **fed**, so an unattended pen stalls at
whatever percentage it reached when the food ran out. That gap was being closed by recommending a second
mod; 1.1.2 closes it in-house. And 1.1.1's production fix handed frozen-clock time back to smelters so
they genuinely burn through their load while nobody is there — after which they **stop, because nobody is
there to reload them.** Both failures have the same shape and the same answer: marking a site was never
the hard part, *keeping it supplied* was, and the only thing standing in the middle of every site is the
stone.

The stone now carries six components, all added at registration in `KeeperStone.TryRegister`:
`RuneGlow`, `KeeperStoneHover`, `KeeperStore`, `KeeperFeeder`, `KeeperSupply` and `KeeperStoneRing`. The
build cost, category and recovery are unchanged: 10 Mushroom, 10 MushroomYellow, 5 SurtlingCore, hammer's
Misc tab, no crafting station.

### It is a container — six slots, on the stone's own ZDO

`KeeperStore` builds a 3×2 `Container` on a **child object that carries no collider**, and points
`m_rootObjectOverride` at the root's `ZNetView`. Three separate traps forced that arrangement and every
one of them fails silently:

1. **Two `Hoverable`s on one object.** `Container` implements `Hoverable` *and* `Interactable`, and so
   does `KeeperStoneHover`. Both `Hud.UpdateCrosshair` and `Player.Interact` resolve their target with
   `GetComponentInParent<...>()`, which returns the first match in an order Unity does not guarantee and
   which can differ between a fresh place and a world reload. Shipping both on the root means the stone's
   readout is sometimes "Keeper Stone — 55 pieces kept" and sometimes "Open Container", and no amount of
   testing on one machine proves which you get. A colliderless child can never be raycast-hit, and
   `GetComponentInParent` walks *up* from the hit collider, so it is never seen. Opening is then something
   this mod does deliberately, by calling `Container.Interact` itself.
2. **`Container.Awake` is private and bails out entirely if the ZDO is not ready** — its whole body is
   inside `if (m_nview.GetZDO() != null)`. A `Container` that loses that race does not throw and does not
   log; it never builds an `Inventory`, never registers its six RPCs, and never starts `CheckForChanges`.
   Being private also means a subclass cannot call it: Unity dispatches only the most-derived `Awake`, so
   `class KeeperContainer : Container` with its own `Awake` silently replaces the real one. Both problems
   disappear by building the child from `Start()` and never subclassing `Container`.
3. **`AddComponent` runs `Awake` immediately**, so setting `m_width`/`m_height` afterwards is too late.
   The child is created **inactive**, configured, then activated.

The child holds only the component; the *data* lives on the root's ZDO under `ZDOVars.s_items`, so the six
slots save with the stone, travel with it, survive restarts, and are visible to the server exactly like
`afh_pieces` and `afh_admin`. Every client builds its own child locally and they all read the same ZDO.
Pointing the override at the root also means `Container` finds the root's `WearNTear` and `Destructible`,
so hammering the stone down spills the food the way a player expects.

Two `Container` settings are set explicitly and both matter. `m_autoDestroyEmpty = false`, because an
empty feeder is this thing's normal resting state and the default would delete a player's site the first
time the animals finished the carrots. `m_privacy = Public`, because `Container`'s own Private mode keys
off `GetComponent<Piece>()` on *its own* GameObject — null for a child — so Private there is a null
dereference rather than a permission check.

**Honest note on access.** With privacy Public and no gate in `KeeperStoneHover.Interact`'s non-alt
branch, the store opens for anyone who can walk up to it, exactly like an unlocked chest. Only the leash
is owner/admin-gated. `KeeperStore`'s header comment describes a creator/admin rule "applied in
`KeeperStoneHover.Interact`"; that rule exists only on the `alt` path. If the store is meant to be
restricted, that is a missing check and not a subtle one.

The inventory background and the open/close effect lists are harvested at registration off the first
vanilla prefab carrying a `Container` with an `m_bkg` (`KeeperStore.HarvestChestLook`). We ship no
inventory art, and a null `m_bkg` is a UI null-reference waiting for the first player to look.

`KeeperStore.StoredItemCount(ZDO)` answers "how much is in that stone" **with no instance at all**, by
reading the base64 `ZPackage` under `s_items` and taking the second int. It deliberately does not call
`Inventory.Load`, which instantiates and destroys a real prefab GameObject per item against `ObjectDB` and
would throw on any item whose mod is not installed here. An unparseable blob reports as empty, because the
only caller uses it to decide whether a removal would destroy something.

### It is an autofeeder — and here is the fact that shapes it

**Valheim animals cannot eat out of an inventory.** There is exactly one eating path,
`MonsterAI.UpdateConsumeItem`, and its only sensor is

```csharp
Physics.OverlapSphere(transform.position, m_consumeSearchRange, LayerMask.GetMask("item"))
```

followed by `collider.attachedRigidbody` → `GetComponent<ItemDrop>()` → `ZNetView.IsValid()`. There is no
container path, no inventory hook, and no vanilla feeder piece anywhere in the game to copy. An animal can
stand against a chest full of carrots and starve.

So `KeeperFeeder` does the only thing the game will accept: it **puts one real serving on the ground**
1.6 m in front of the stone, one at a time, and replaces it once it is gone. That is the same shape as
`Smelter.Spawn` and `Beehive.Extract` — vanilla's own "a piece produces an `ItemDrop`" precedents — so
pickup, stacking, despawn and saving all already know what it is. The serving's ZDOID is stored on the
stone under `afh_serving`, so a reload cannot double-serve.

Two cheaper designs were considered and rejected on the record:

- **Patching the AI's search.** `FindClosestConsumableItem` must *return* an `ItemDrop`, and
  `UpdateConsumeItem` then walks to its transform and calls `RemoveOne()` on it — so satisfying the patch
  means constructing a real `ItemDrop` anyway, only now behind a hook on the hottest per-creature path in
  the game, running for every `MonsterAI` on the server forever.
- **Just crediting the animal** by writing `s_tameLastFeeding` or invoking `m_onConsumedItem`. Cheaper,
  and it would work with the AI frozen. It deletes the feature: nothing to watch, nothing in the pen, and
  no way to tell a working feeder from a broken one — and it invents a meal that never happened. That is
  a different act from `ProductionCatchUp`, which hands a smelter back wall-clock time a frozen server
  clock genuinely owed it and then lets vanilla spend it under vanilla's own rules.

The tick runs on `InvokeRepeating` at 1 s (matching `Container.CheckForChanges` and `Smelter` — it has to
keep working when nothing is watching) and refuses to spend food unless every one of these holds:

| Guard | Why |
| :--- | :--- |
| `Configuration.autoFeed` | the off switch, synced |
| `_nview.IsOwner()` | same rule `ProductionCatchUp` uses — whoever owns the stone serves |
| `LivestockPin.FrozenCount == 0` | **never dispense into the load window**; a held-still animal cannot walk to anything, so a serving now is pure waste and pure exposure to the 3600 s despawn timer |
| no live serving under `afh_serving` **that anyone hungry can eat** | one at a time, so six slots stay meaningful — but a serving nobody present will touch is released rather than left to block the pen |
| at least one **hungry** animal in range | nothing is spent on a full pen |

Note what is **not** in that list: a leash. `KeeperFeeder.FeedRange` uses the pen's outer radius when there
is one and falls back to a 12 m default when there is not. Tying the two together was a bug worth naming —
a player who turned the leash off, an entirely reasonable thing to want on a fenced pen they trust,
silently lost the feeder as well. Two features, one number, no way to have one without the other.

Note also that the gate is **`Tameable`, not `IsKept`**. Reusing the leash's own scope looked like the same
question and made the feeder useless for the one job it exists to do: a wild boar you have penned to tame
has never been tamed and never been fed, so `IsKept` is false, so the feeder ignored it, so it stayed
hungry, so `TamingUpdate` never advanced, so `s_tameLastFeeding` was never written, so it could never
become kept. A closed loop in which the feeder could only maintain animals somebody had already fed by
hand, and could never *start* a taming. "May I teleport this animal?" must be conservative; "may this
animal eat what the player deliberately stocked in their own pen?" is not a claim over the animal at all.

Hunger is computed **off the ZDO** — `s_tameLastFeeding` against `Tameable.m_fedDuration` — and never by
calling `Tameable.IsHungry()`. With certain other mods installed that method is a patched hook with side
effects, so merely asking the question can feed the animal. That trap predates this file; see
`COMPAT/PetPantryConflict.cs`.

Which item goes out is decided by `m_shared.m_name` equality against a hungry animal's `m_consumeItems`,
which is exactly the question `CanConsume` will ask a second later rather than a guess at food-ness. The
drop is forced to `m_stack = 1` and passed through `ItemDrop.OnCreateNew` (without which it carries
`worldLevel` 0), then one unit is removed from the inventory. The serve point is snapped to
`ZoneSystem.GetSolidHeight`, because `HavePath` uses `requireFullPath` and snaps to the navmesh — a
serving floating in the stone's bowl would be visually nice and functionally unreachable.

**The one instance write.** `m_consumeSearchRange` defaults to 5 m and is centred on the *animal*, not on
the food, so a 12 m leash contains a wide band where an animal could never perceive the stone's serving
however well the rest of this works. `WidenPerception` raises that one field to `leash + 2` on the **live
component instances** of kept animals inside the leash. It is not a Harmony patch, not a prefab edit, and
is never persisted — a zone unload restores the prefab value by itself and nothing accumulates. It widens
perception only; `IsHungry` and `m_consumeItems` still decide everything about whether the animal eats.

**When it runs, stated plainly:** `KeeperFeeder` is a `MonoBehaviour` on the live stone, so it ticks only
while the site is actually loaded. Unattended, that means during the keeper's visit — not continuously
between visits. Feeding is therefore paced by the rotation exactly as taming is.

### It is a supply depot — the same six slots reload your furnaces

`KeeperSupply` is the other half of `ProductionCatchUp`, and the two are only worth much together. That
one hands a smelter back the wall-clock time an empty server's frozen clock owed it, so a kept site's
furnaces genuinely burn through their load while nobody is there — **and then stop, because nobody is
there to reload them.** A full hopper is about seventeen minutes of a rotation that can run for days.

**Where the animal feeder is hard, this is easy, and the asymmetry is worth naming.** Feeding an animal
took a whole file because Valheim has no path at all from a container to a creature's mouth. A `Smelter`
has the opposite problem, which is to say none: it has a first-class *somebody just handed me an ore*
entry point, and vanilla's own hopper switch does nothing more than call it. So this walks the same path a
player's hand walks, copied out of `Smelter.OnAddOre` **in its order**:

```csharp
if (!IsItemAllowed(item.m_dropPrefab.name)) refuse;
inventory.RemoveItem(item, 1);
m_nview.InvokeRPC("RPC_AddOre", item.m_dropPrefab.name);
```

The order is not stylistic. `RPC_AddOre` re-validates on arrival and **silently drops anything it does not
like**, so removing first and asking afterwards is how you delete a player's iron ore into nothing. Fuel
is the same shape against `RPC_AddFuel` (no arguments, +1 each), gated by vanilla's own full test —
`GetFuel() > m_maxFuel - 1`, copied rather than simplified to `< m_maxFuel`, because those differ at the
boundary and the difference is one wasted log per top-up forever.

**Two different strings, and confusing them loses items.** `m_shared.m_name` is the display/localisation
token that `Inventory.GetItem` and `m_conversion` match on; `m_dropPrefab.name` is the prefab name that
`IsItemAllowed` and `RPC_AddOre` validate. Every path that ends in a removal has to have asked the same
question the receiver will ask.

**Ownership is required on both ends**, which is a deliberate tightening over what vanilla needs.
`InvokeRPC` routes to whoever owns the smelter, and `ZRoutedRpc.InvokeRoutedRPC` runs it *immediately and
locally* when that is us (`if (targetPeerID == m_id) HandleRoutedRPC(...)`). Requiring that we own the
smelter as well as the stone therefore makes take-and-give a single synchronous step with no packet in
flight that a disconnect could swallow half of. It costs nothing in practice — the keeper claims every ZDO
at a site it holds, and a player standing in their own base owns them for the same reason.

**It will not spend the pen's dinner on a furnace.** Barley is a lox's food *and* a windmill's input; flax
is the same story with a spinning wheel. `KeeperFeeder.CollectEdibleNames` gathers everything a tameable
near the stone eats, and `KeeperSupply` skips all of it — so one stone can hold food and fuel side by
side. Hunger is deliberately **not** part of that question: it flips every few minutes, so a reservation
that tracked it would hand the lox's barley to the windmill during the exact window the lox was full.
(Turning `AutoFeed` off lifts the reservation. A stone that does not feed animals is a pure supply depot,
and that is the right reading of the setting.)

**Fairness, not throughput.** Two ore and two fuel per producer per tick, twelve transfers per tick
overall, and a rotating start index — otherwise the first furnace in the list swallows the whole container
before the second is looked at, and a workshop's near kiln is permanently full while its far one sits
cold. A furnace consumes far slower than any of these limits.

**Scope is `Smelter`**, which is one component covering the smelter, charcoal kiln, blast furnace,
windmill, spinning wheel and eitr refinery — everything with a hopper. `m_fuelItem` is **null** on the
kiln, windmill and spinning wheel, which convert without burning anything; skipping on null is the actual
rule, not defensive coding. Fermenters and fireplaces are not touched, for the same reason
`ProductionCatchUp` leaves `Fermenter` alone: it is single-shot and measured in in-game *days*, and both
are separate pieces of work rather than lines to sneak in here. Collecting the *output* is also not built
— vanilla already spits finished bars onto the ground by itself, and hoovering them back up would be
inventing a behaviour rather than continuing one.

Producers are found by `FindSectorObjects` over **ring 1 only** — the stone's own zone plus its eight
neighbours — regardless of the site ring the keeper is holding. A zone is 64 m and `ProductionReachMeters`
is capped at 48, so a producer in range cannot be further out than one zone, and scanning the full 5×5 a
`Ring = 2` site loads would read four times the ZDOs to find nothing. The list is rebuilt every 15 s
(buildings do not move) and cached between ticks.

### The leash is a shape centred on the stone

Per-animal remembered homes are gone. `afh_home` is still on every animal that lived through 1.1.0/1.1.1
and is deliberately **not migrated away** — a stray key costs a few bytes, while a migration pass would
touch every animal on every site to delete something harmless. It is named in `LivestockPin` so the next
person to find one in a ZDO dump knows what wrote it and that nothing reads it.

The replacement is `PenArea` — shape, centre, two half-extents and a rotation — read from four keys on the
stone by `LivestockPin.PenFor`.

**A circle is the right answer for a round pen and the wrong one for most of them.** Real pens are fenced
boxes. Fitting a circle to a long rectangular run means either a leash that stops short of your own fence
at the ends or one that spills well past it at the sides, and either way the keeper is enforcing a
boundary that is not the one you built. So a stone can be set to a circle (radius), a square (side) or a
rectangle (width and depth) — and both boxes take a rotation, because a fence is rarely built square to
the world axes.

**`afh_leash` keeps its old name and its old meaning, on purpose.** A circle is still one number, so every
stone placed under 1.1.0 or 1.1.1 reads back as exactly the circle it already was: the shape key is
absent, `GetInt` returns 0, and `PenShape.Circle` **is** 0. Renaming it to something tidier would have
quietly unleashed every stone on every existing server.

**One struct owns both the test and the outline, and that is the whole design.** `PenArea.Contains` is
what the sweep enforces; `PenArea.PerimeterPoint` is what the ring draws. A rectangle whose containment
test rotates one way and whose drawn outline rotates the other is a pen that visibly disagrees with
itself — the player sets a box, watches the outline sit over their fence line, and then watches the keeper
haul animals out of it. That failure would look exactly like a broken leash and be nearly impossible to
read from a log. Both go through the same `Quaternion.Euler(0, ±Yaw, 0)`, so the inverse is a minus sign
in one obvious place rather than a transposed matrix somebody has to check by hand.

**Half-extents internally, full widths on screen.** Everything the keeper does is measured *out from the
stone*, so half-extents are the natural internal unit and they keep a circle's radius and a box's reach
directly comparable against one server cap. Players do not think that way — a pen is "twenty metres
across" — so the panel talks in full width and depth and halves them on the way in. The conversion happens
once, at the slider.

**The sentinel is `-1`, not `0`.** "Nobody has set a leash on this stone" and "somebody deliberately set
*no* leash" are different answers that must not collide: the first falls back to the server default, the
second means zero. Defaulting the read to 0 made a stored 0 indistinguishable from unset, so the panel
said *no leash on this stone*, the server replied *leash removed*, and the stone carried on enforcing the
default anyway — three places disagreeing about one number, none of them wrong on its own.

**`LivestockLeashMeters` and `MaxLeashMeters` are separate dials.** Folding them together looked tidy and
was wrong: it made the starting value the ceiling as well, so anybody whose pen was larger than the
default could not set a leash big enough to fit it. The cap bounds distance **from the stone**, so it caps
each half-extent — a cap of 40 allows a pen 80 m across whose *corner* is about 57 m out. That is
deliberate rather than an oversight: clamping the corner instead would mean the size the player set and
the pen they got were different numbers, which is a far worse thing for them to discover. Both extents are
clamped on **read** as well as on write, so lowering the cap reins in every stone already standing.

Two consequences worth knowing:

- **Strays are returned to the middle, not the edge.** `FindReturnSpot` walks outward in rings
  (1.2, 1.8, 2, 3.5, 5, 7, 10 m, never past the pen) looking for 1.1 m of clearance — roughly a boar's
  footprint, below which they interpenetrate and the solver flings them apart, which is its own escape
  mechanism. Rings are still the search pattern for a box, deliberately: walking a box inward from its
  edges would spread animals along the fence line, which is the one place a keeper least wants them. The
  middle also pairs with the feeder — the food comes out at the stone, so an animal returned there has a
  reason to stay. **Candidates outside the pen are rejected**, because a 5 m ring around a 6 × 30 m pen is
  mostly outside it, and placing an animal there would have the sweep pick it up again on the very next
  poll, for the whole visit. If every band is full it is placed at the stone anyway, which is the one point
  always inside.
- **The release sweep uses the pen, not `PinTolerance`.** Under per-animal homes the end-of-visit sweep ran
  at 0.5 m so every animal returned to its exact recorded spot. Left alone that would have been a serious
  regression: the target is now the middle of the pen, so sweeping at half a metre hauls every animal on
  the site into a heap around the stone at the end of every visit. Inside is fine, outside is not — that is
  the whole rule.

Straying is reported as **distance outside the pen** (`HowFarOutside`), not distance from the stone. For a
40 m-long pen those are wildly different numbers and only the first one is a problem.

Everything else in `LivestockPin` is unchanged and still load-bearing: `IsKept` (tameable **and** tamed-or-
ever-fed, so wild wolves are nobody's business), `HoldStill` during the load window, the `rb.position`
teleport rather than `transform.position`, and the `JUMPED` detector at 15 m/s that tells clipping apart
from walking.

### The leash is visible

`KeeperStoneRing` draws it, and as of the shape support it **no longer uses `CircleProjector`**, having
previously been built on it. That component is Valheim's only ground-outline drawer — the workbench build
radius, the guard stone ward, the turret arc — and it draws exactly one thing: a circle. Once pens could
be boxes there were two ways forward: keep it for circles and write a second drawer for boxes, or write
one drawer that does both. Two drawers is the worse answer for a reason that has nothing to do with
tidiness — **the outline is the only feedback a player gets about where the keeper thinks the fence is, so
an outline that comes from different code than the containment test is an outline that can lie.** A box
that draws wrong is now a box that *also* enforces wrong, which is a bug you can see rather than one you
cannot.

`PenProjector` is `CircleProjector.Update` generalised. Three things it does, every one of which a naive
implementation gets wrong and only notices on sloped ground:

1. Each segment is raycast **down** 500 m → 1000 m and seated on whatever it hits, using vanilla's own
   mask. Without this the outline is a flat plane at the stone's height, which on a hillside is either
   buried or floating.
2. Each segment is **rotated** to look along the outline, from its previous neighbour to its next — and
   that is a **second pass**, exactly as vanilla does it. The split is load-bearing: a segment is aimed
   from its neighbours' *final seated* positions, so doing both in one loop aims each segment at where its
   successor used to be, which on a slope reads as a visible twist in the line.
3. Segments are spaced by **arc length** (`PenArea.PerimeterPoint` takes 0..1 around the whole perimeter),
   so density does not change with shape or aspect ratio. An angular parameterisation would bunch them at
   the short ends of a long rectangle, which is what makes a home-made box outline look home-made.

It is deliberately **not** a subclass of `CircleProjector`: that class's `Update` is private and
unconditional, so a subclass would draw its own circle underneath ours forever.

**We still ship no art for this.** What is harvested is no longer a whole marker object but the two fields
that matter: the segment prefab, and — just as importantly — the correctly-authored `LayerMask` for that
downward raycast. Guessing at that mask is how you get an outline that sits on top of trees. Both are
taken by **scanning for the first `CraftingStation` with an `m_areaMarker` carrying a `CircleProjector`**,
not by hardcoding a prefab name: no prefab-name string for the workbench exists anywhere in the decompile
to check a guess against, and a wrong name would fail silently. No template simply means no outline; the
leash still works.

Segment count is set once, to 64, at creation — changing it destroys and rebuilds every segment, which
would happen on every frame of a slider drag. Because spacing is by arc length, 64 stays comfortably
denser than vanilla's 20-at-10 m at any size the cap allows, on a long thin rectangle as much as a circle.
Assigning a new `PenArea` is free: the existing segments are re-laid on the next frame.

The outline is shown from `GetHoverText`, which is vanilla's own idiom — the guard stone does exactly this
— and costs nothing when nobody is looking, because that method only runs while the crosshair is on the
stone. It fades 0.5 s after you look away. While *this stone's* leash panel is open it tracks the **panel**
rather than the saved value and stays up whether or not the crosshair is on the stone, and the panel's own
walk-away dismissal is measured against the pen's outer corner plus 16 m rather than a fixed 8 m — setting
a 40 m box means walking the fence line to check the outline sits on it, and a panel that slams shut eight
metres from the stone makes that impossible. Server-side the whole file is inert: every entry point
returns early when there is no local player.

### Interaction, and who is allowed

`E` opens the feed store. `Shift+E` opens the leash panel. `hold` is refused outright — it repeats every
0.2 s and neither of these wants that. `UseItem` returns false explicitly rather than letting the
interface default silently swallow a press; food goes in through the store's own window.

The leash is checked **twice**, and only the second one binds:

- `KeeperStoneHover.OpenLeashPanel` compares `ZDOVars.s_creator` against `Player.GetPlayerID()`, or
  accepts `Configuration.IsAdmin`. This runs on the player's own machine, so it is the courtesy half — it
  exists to produce a message naming the owner rather than a dead keypress.
- `SiteRegistry.RPC_SetLeash` re-checks server-side, where the adminlist actually is:
  `IsAuthorizedAdmin(sender)` or `IsSenderTheCreator(sender, zdo)`, the latter resolving
  peer → `m_characterID` → character ZDO → `s_playerID` and comparing against `s_creator`. The value is
  then clamped to `LivestockLeashMeters`, the server takes ownership of the ZDO so the write replicates,
  and the result is reported back over the existing reply RPC.

The panel itself is a **slider**, not a text field, deliberately: the ring is drawn the whole time it is
open, so dragging until it looks right is the actual task, and a text field would mean capturing the
keyboard — with all of `InputFocusPatch`'s chat/movement leakage to get right — to serve a worse
interaction. Values snap to 0.5 m, rotation to 5°. Escape closes it, and so does walking further than the
pen's own outer corner plus 16 m.

**Dragging to 0 genuinely removes the leash**, and getting there needed the `-1` sentinel described above.
Before it, a stored `0` was indistinguishable from *unset*, so the panel said "No leash on this stone", the
server replied "Leash removed from that Keeper Stone.", and the stone carried on enforcing
`LivestockLeashMeters` anyway. Three places, one number, two different answers, none of them wrong on its
own. A leashless stone still feeds — see the note under the feeder's guard table.

## A site is a placed object

There is no "register a site" command. A site is a **Keeper Stone**, and the ground it stands on joins the
rotation; knock the stone down and it leaves. Because the stone *is* the record:

- there is no registry file, and nothing to fall out of sync with the world;
- there is no add/remove RPC and no rate limiter;
- ownership is `Piece.m_creator`, which the game itself writes and persists;
- a stone destroyed by a raid stops being a site the moment it falls.

The server derives the list live via
`ZDOMan.GetAllZDOsWithPrefabIterative(KeeperStone.PrefabName, ...)`, which reads the ZDO index directly and
so sees stones in zones nobody has loaded. It is *iterative*: it budgets ~400 sectors per call and returns
`true` only when finished, so `SiteRegistry.Rescan` pumps it across frames rather than spinning it in a
tight loop the way vanilla's console `find` does.

### What now lives on a stone's ZDO

| Key | Type | Written by | Meaning |
| :--- | :--- | :--- | :--- |
| `s_items` | string | `Container` (vanilla) | the six feed slots, via `m_rootObjectOverride` |
| `afh_serving` | ZDOID | `KeeperFeeder` | the serving currently on the ground, or `None` |
| `afh_leash` | float | `SiteRegistry.RPC_SetLeash` | half the pen's width — a circle's radius. `-1`/absent = server default, `0` = deliberately no leash |
| `afh_leash_shape` | int | `SiteRegistry.RPC_SetLeash` | `PenShape`: 0 circle, 1 square, 2 rectangle. **Circle must stay 0** so pre-1.1.2 stones read back as circles |
| `afh_leash_z` | float | `SiteRegistry.RPC_SetLeash` | half the pen's depth, rectangles only; 0/absent = same as the width |
| `afh_leash_yaw` | float | `SiteRegistry.RPC_SetLeash` | the pen's rotation about Y in degrees, 0–180; meaningless for a circle and stored as 0 |
| `afh_pieces` | int | `SiteCensus.WriteMark` | piece high-water mark from the last good settle |
| `afh_admin` | bool | `AdminSites.Stamp` | owner was a connected admin at the last refresh |

**Every write to a stone now happens from the machine that owns it, and that became load-bearing in
1.1.2.** The stone's ZDO carries the feed store's whole inventory, and `Container` tracks changes by
comparing `DataRevision` against its own cached copy. Writing a field into a ZDO this machine does not own
means racing the real owner's revisions, and losing that race can discard an inventory write — i.e. eat a
player's food to record a piece count. The two housekeeping writers, `SiteCensus.WriteMark` and
`AdminSites.Stamp`, therefore **return early** unless `stone.GetOwner() == ZDOMan.GetSessionID()`, which
costs nothing: the keeper owns every stone it is actually tending, and a mark it misses because a player
was standing there is written on the next visit. `RPC_SetLeash` cannot skip — a player asked for that
change — so it **takes ownership first** and then writes, which is also what makes the change replicate.
`KeeperFeeder` is gated on `IsOwner()` for its whole tick.

The same reasoning produced a refusal in the admin panel. `RPC_AdminRemove` calls `ZDOMan.DestroyZDO`
directly, which never runs `WearNTear.Destroy` — so `Container`'s `OnDestroyed` hook never fires and the
food inside would be **deleted rather than dropped**. A stocked stone is therefore refused with a count
and a suggestion, not quietly removed. Hammering it down in the world spills its contents properly; an
admin removal at a distance cannot, and the honest thing is to say so.

## The panel

Press **F7** (configurable, local-only) for the **admin** panel: every Keeper Stone on the server, its
owner, position and distance, with a Remove that reaches stones nobody can walk to (and refuses stocked
ones, above). Non-admins get a one-line message telling them to use the stone instead.

Players get the stone itself. `KeeperStoneHover` implements `Hoverable`, so looking at one reports where
it stands, whether the keeper is currently there, who raised it, **how many items are in its store, and
its leash in metres**, plus the two key prompts. No `$token` localisation pass runs on it: every string is
already literal English, so `Localization` would be a no-op, and the type lives in an assembly this
project deliberately does not reference.

Console commands (the only option on a headless server): `afh_list`, `afh_status`, `afh_diag`, plus
admin-only `afh_admin_list` and `afh_admin_remove <index>`.

## How the keeper works

1. The server scans for standing stones (immediately on place/destroy, and on `StoneScanIntervalSeconds`
   as a backstop), then publishes the list to clients as a ServerSync blob.
2. `AdminSites.Refresh` stamps the admin flag on sites whose owner is connected, then `ApplyPerPlayerCap`
   trims the list to `MaxSitesPerPlayer` per character.
3. The keeper rotates through those sites one at a time: it anchors the zones, holds every kept animal
   still (`LivestockPin.HoldStill`) while they stream in, and waits for the site to genuinely settle —
   which since 1.1.1 means **counting the pieces the player built** against the stone's own high-water
   mark, not merely asking the local `ZDOMan` about its own contents.
4. On settle it snapshots the pen (`LivestockPin.Snapshot`, which caches the stone position and leash once
   per visit), releases the animals, credits production (`ProductionCatchUp`), and holds the site for
   `DwellSeconds`, re-claiming newly-unowned ZDOs every `ReclaimIntervalSeconds` and enforcing the leash
   as it goes. `KeeperFeeder` is ticking on its own the whole time the stone is instantiated.
5. **Only the server tends.** It already holds every ZDO, so it tends *every* standing stone regardless of
   owner. Clients stand down entirely (one log line, once per session).
6. **Laps are paced** (`MinimumCycleSeconds`, default 600). Every visit loads a site and unloads it again,
   re-instantiating buildings and re-seating animals — each cycle is a chance for a creature standing
   against a fence to be resolved onto the wrong side of it. Fewer, longer visits give the same loaded
   wall-clock time with a fraction of the churn.
7. Ownership is claimed politely — never from a real player standing there, never from another keeper.
8. Nothing here makes a site *look* inhabited: no camera, no presence spoofing. `SpawnSystem` stays
   untouched, so kept-alive pens run peacefully.

**A claim count of 0 is normal and not a failure.** `OwnershipClaim.ClaimPass` counts only ZDOs with no
owner, and because `ReleaseNearbyZDOS` only sweeps near a peer's *own* position, the keeper never loses a
claim it already holds — so after the first successful pass a site legitimately reports 0 forever.

## Ownership is per-character, and that is deliberate

`Piece.m_creator` is written from `Player.GetPlayerID()`, which is `PlayerProfile.m_playerID`: minted once
at character creation by `Utils.GenerateUID()` and **saved and reloaded with the `.fch` character file**.
It is durable across sessions, reconnects and restarts. It identifies a *character*, not an account, so
one person with two characters is two owners. The leash's server-side owner check and the admin bypass
both key on this same id.

This replaced the 0.0.1 scheme, which keyed sites to the routed-RPC sender id on the stated belief that it
was "the same per-installation id". It is not: `ZRoutedRpc`'s sender comes from `ZDOMan.GetSessionID()`,
a `readonly` field initialised from `Utils.GenerateUID()` on a `ZDOMan` that `ZNet.Awake` constructs fresh
**on every world join**. Every reconnect therefore orphaned every site a player owned.

## The per-player cap, and the admin bypass

`MaxSitesPerPlayer` (default 3) is the mod's economy dial: one site is held at a time, so every extra
stone lengthens the rotation for everyone, and a cycle slower than ~55 minutes starts costing smelters
production between visits. It is enforced twice — the hammer refuses (`Player.PlacePiece` prefix) and the
server independently tends only that many per character — and it never destroys anything: an over-limit
stone stands, shows in the admin list, and starts being tended again the moment an older one comes down.
Which stones count is chosen by `ZDOID.ID` ascending, i.e. **oldest-first and stable**, so the penalty
does not rotate around a player's sites.

`AdminBypass` (new in 1.1.2, synced, default true) exempts an admin's stones. The obvious one-line
implementation — TortalPortal's `adminBypass.Value && configSync.IsAdmin` — **cannot be copied here**, for
two reasons:

1. ServerSync's `IsAdmin` is `lockExempt || isSourceOfTruth`, and `isSourceOfTruth` is **true on the
   server**. `ApplyPerPlayerCap` runs on the server, so dropping `Configuration.IsAdmin` into it would
   evaluate true for every site belonging to every player and silently switch the cap off for the whole
   world — quietly, and in exactly the wrong direction.
2. The binding half of the cap is enforced over sites whose owner is **not connected**. "Is this player an
   admin right now" is unanswerable for someone who logged off yesterday, and the answer must still be
   yes, or an admin's fourth ranch stops being tended the moment they leave — precisely when a keeper mod
   is supposed to be working.

So `AdminSites` asks the question about **the stone's owner** and writes the answer onto the stone. The
mapping costs no new RPC and no wire-format change: `Player` stamps its own `GetPlayerID()` onto its
character ZDO as `ZDOVars.s_playerID`, which is the same value `Piece.m_creator` stamps on a stone. Walk
`ZNet.GetPeers()`, read each peer's character ZDO, and the server has a live PlayerID → isAdmin map built
from things it already holds. Sites whose owner is offline are left untouched, which is what carries the
exemption through a logout. `IsAdminOwned` fails **closed**.

> **This is implemented and NOT confirmed working.** It has not yet done its job on a live server, and the
> reason is not yet known. `AdminSites` therefore ships with temporary per-rotation instrumentation
> (`[admin-bypass diag]`) that names every point the chain peer → `m_characterID` → character ZDO →
> `s_playerID` → adminlist can give out, plus the owner ids the standing stones actually carry — the one
> thing that cannot be seen from outside the process, and the difference between "the admin lookup failed"
> and "these stones were never this player's to begin with". Remove that logging, or fold it behind
> `VerboseLogging`, once the bypass is confirmed.

**Honest limit, stated as a design choice rather than an oversight:** a client owns its own stone's ZDO
while standing near it, so a patched assembly could stamp `afh_admin` itself and gain extra tended sites
until its next login, when the server overwrites the flag. Closing that needs a server-side persisted
admin list, which is exactly the kind of side file 1.0.0 deliberately deleted. `MaxSitesPerPlayer` is an
economy dial, not a security boundary, and never was.

## Server sync

Built on the same `ServerSync` library the rest of this mod stable uses. With the default
`LockConfiguration = true`, every gameplay-affecting setting is locked to the server's value for anyone
who isn't an admin. Only the menu key and its accent colour stay purely local.

**`MinimumRequiredVersion` moves to 1.1.2 — a hard break, and the first one since 1.1.0.** The rule this
stable follows is "lock out only a client that would *behave* differently", and the two previous releases
did not meet it: 1.1.0 raised the bar because a 1.0.0 client ran its own keeper rotation and fought the
server for ZDO ownership, while 1.1.1 was entirely server-side and a 1.1.0 client behaved identically
against it.

1.1.2 is the first release since that **changes the prefab**. The Keeper Stone now carries a `Container`,
and an older client builds its own copy of that prefab *without* one — so it would stand in front of a
stone holding six slots of food it cannot see, open or fill, and the leash circle it is being asked to
respect would not draw. Worse, prefab mismatch is this stable's hard-won answer to *how does ZDO data get
destroyed*: `ZNetScene.CreateObjectsSorted` destroys any prefab hash it cannot resolve. That is a
behavioural split of exactly the kind the sync exists to prevent.

## Two vanilla rules that make the whole feature impossible until you work around them

Both were found live on 2026-08-13, both are fatal on their own, and together they meant production had
never once advanced on an empty dedicated server. They hid for a full day behind the same illusion:
**taming kept working the whole time**, because `Tameable` counts down on real frame time while every
production machine counts on world time. If something here ever regresses, check these two first.

**1. Valheim never releases a persistent ZDO when its owner disconnects.** `ZDOMan` only reassigns
non-persistent ZDOs (`RemoveOrphanNonPersistentZDOS`); a smelter a player loaded and walked away from
keeps their dead session id forever, and every loop gated on `m_nview.IsOwner()` stops for everyone
alive. Vanilla does not care because the zone is unloaded anyway - this mod's entire premise is that it
is not. `OwnershipClaim.IsAbandoned` now also claims ZDOs whose owner is not a connected peer. The
staleness test compares `zdo.GetOwner()` against `ZDOMan.GetSessionID()` and every
`ZNet.GetPeers()[i].m_uid`; `ZDOMan.IsPeerConnected` is vanilla doing exactly the same comparison, and is
the proof those two are one id space.

**2. A dedicated server stops its world clock while empty.** `ZNet.UpdateNetTime` is, in effect:

```csharp
if (IsServer()) { if (GetNrOfPlayers() <= 0) return; m_netTime += dt; return; }
m_netTime += dt;
```

`Smelter.GetDeltaTime()` is `ZNet.GetTime() - ZDOVars.s_startTime`, so that delta is permanently zero on
an empty server and no smelter, kiln, blast furnace, spinning wheel or windmill advances at all -
ownership and dwell time are both irrelevant. `ProductionCatchUp` rewinds each piece's own `s_startTime`
by the time the clock failed to pass, and lets vanilla's `UpdateSmelter` do the arithmetic under its own
rules including its 3600s ceiling. The global clock is deliberately **not** patched: running day/night on
an empty server is exactly what that freeze exists to prevent. The correction is
`realElapsed - vanillaDelta`, which self-cancels to zero whenever players are online, so it needs no
"is the server empty" test and cannot double-count across a session where players came and went.

**A corollary worth knowing:** production catches up on real elapsed time *between* visits, so
`DwellSeconds` no longer governs smelter throughput - only the total rotation length does.

**And the third rule, which is what 1.1.2 is about:** taming and breeding are *not* like production. They
need loaded, owned wall-clock time **and a fed animal**, and there is no timestamp trick that can fake
either. That is why the feeder had to be real.

## Compatibility

This mod changes **who is simulating** an object, never **what the object does**. The complete patch list
is `ZNet.Start`/`Shutdown`, `ZNetScene.Awake`/`CreateObjects`, `ZDOMan.CreateSyncList`, `TerrainComp.Load`,
`ObjectDB.Awake`/`CopyOtherDB`, `Player.PlacePiece`, `Piece.SetCreator`, `WearNTear.Destroy`, plus
`Chat.HasFocus` and `GameCamera.UpdateMouseCapture` for menu input focus — **nothing on `Tameable`,
`Container`, `Smelter` or creature AI**. So a mod that retunes taming, feeding or production keeps its own
rules at a keeper-held site, unpatched by us. That holds for the producer restocker too: `KeeperSupply`
calls `Smelter`'s own RPCs from the outside exactly as a player's hand does, so another mod's patches on
those methods still run. The one write into somebody else's object is `KeeperFeeder.WidenPerception`,
which raises `m_consumeSearchRange` on live `MonsterAI` instances and is never persisted.

### AzuAutoStore (`Azumatt.AzuAutoStore`) — a real pairing, and it needs no code

The Keeper Stone is a **real `Container`**, not an imitation of one, so
[AzuAutoStore](https://thunderstore.io/c/valheim/p/Azumatt/AzuAutoStore/) picks it up with no
compatibility code on either side and no configuration. That is worth stating precisely, because the
stone's container lives on a colliderless child object and it would be reasonable to assume that breaks
container-aware mods. It does not: AzuAutoStore registers containers from a postfix on `Container.Awake`
and every eligibility test it applies reads the **`m_nview` field** — which respects `m_rootObjectOverride`
and therefore resolves to the stone — rather than re-fetching a `ZNetView` or a `Piece` off the container's
own GameObject. It touches no colliders anywhere. Its per-container config is keyed on
`transform.root.name`, which for a child-mounted container is the **parent piece's** prefab name, so the
stone presents as `AFH_KeeperStone`.

The loop that produces is a good one: walk past your stone and your ore, coal and animal feed go straight
into it; the stone then feeds the pen and reloads the furnaces while you are gone. AzuAutoStore's own
default of *Must Have Existing Item To Pull* means a stone only ever tops up what you have already chosen
to keep in it — exactly the behaviour you want from six slots.

To give the stone its own pull radius or an item filter, add it to `Azumatt.AzuAutoStore.yml`:

```yaml
AFH_KeeperStone:
  range: 15
```

One deployment note that is AzuAutoStore's rather than ours: installing it on a **dedicated server** makes
it kick clients who do not have it, since it version-checks with itself. That is the price of having the
server own the config.

### PetPantry (`Azumatt.PetPantry`) — was recommended, is now a documented conflict

Through 1.1.1 this was the recommended pairing, and the reasoning was sound at the time: Valheim only
advances taming while an animal is fed, Away From Home could hold a pen open with nobody there but could
not keep the trough full, and PetPantry fed hungry tames out of a nearby chest. Two mods, one working
feature.

1.1.2 closes that gap in-house, so the pairing stops being complementary and starts being duplicative:
**both would now feed the same animals from different stores.** Nothing explodes — Valheim is perfectly
happy to have an animal fed twice — but food is consumed out of two places for one feeding's worth of
effect, which is a silent drain on a player's stores and exactly the kind of thing that gets reported as
"the feeder is eating my food".

`COMPAT/PetPantryConflict.cs` therefore detects it and says plainly what will happen, **once, only on the
detected branch** (the old shim logged both branches, which was right for a pairing players were asked to
rely on and wrong for a conflict whose overwhelmingly common case is "not installed"). It does **not**
patch, disable or degrade PetPantry. Sabotaging another author's mod to win an argument about which feeder
is better is not something this stable does, and a player who prefers chest-based feeding can leave the
Keeper Stone's slots empty and lose nothing.

Detection runs from `ZNet.Start`, never from `Plugin.Awake`: BepInEx instantiates plugins one at a time
and adds each to `Chainloader.PluginInfos` as it goes, so during our own `Awake` a mod that sorts after us
probes as absent. The GUID is matched **ignoring case** (`PluginLookup`), because `PluginInfos` is ordinal
and a plugin that re-cases its own GUID between releases silently stops being detected.

What survives from the old shim, because the new feeder is built on it — `Tameable.TamingUpdate` reads, in
this exact order:

```csharp
if (!m_nview.IsValid() || !m_nview.IsOwner()) return;
if (IsTamed()) return;
if (IsHungry()) return;
if (m_monsterAI == null || m_monsterAI.IsAlerted()) return;
```

Three facts fall out of that ordering: `TamingUpdate` runs off an `InvokeRepeating` from `Tameable.Awake`
so it needs an **owner, not a player** (supplying that owner is precisely what `OwnershipClaim` does); the
hunger check runs *before* the alerted check, so a startled animal still gets fed; and taming does not
advance at all on a hungry animal, which is why a feeder is not a convenience on top of unattended taming
but the thing that makes it finish. Plus the hard-won rule that outlived the shim: **never call
`Tameable.IsHungry()` from diagnostics** — with PetPantry installed it is a patched hook whose postfix
consumes food, so merely writing a debug line would feed the animals. `SiteTelemetry` and `KeeperFeeder`
both reimplement the arithmetic from the ZDO instead.

## Configuration (`wubarrk.AwayFromHome.cfg`)

- **LockConfiguration** - if true (default), the settings below are locked to the server's value.
- **Enabled** - master switch.
- **MaxSitesPerPlayer** - stones one character may have standing (default 3, 0 = unlimited). Rotation time
  is a shared resource: every extra site lengthens the cycle for everyone, and past ~55 minutes smelters
  start losing production between visits. Enforced on both ends. Over-limit stones stand untended rather
  than being destroyed.
- **AdminBypass** *(new)* - whether an admin's stones are exempt from the cap. Default true. Implemented in
  both places the cap is enforced; see the caveat above about it not yet being confirmed live.
- **AutoFeed** *(new)* - whether a stocked stone puts food out for the animals around it. Default true.
  Turn it off to leave feeding entirely to the player or to another mod. It does **not** require a leash:
  an unleashed stone still feeds, out to a 12 m default, because losing the feeder was never what a player
  meant by turning the leash off.
- **RestockProduction** *(new)* - whether a stocked stone reloads the smelters, kilns, blast furnaces,
  windmills, spinning wheels and eitr refineries around it. Default true. Food that nearby animals eat is
  never spent this way while `AutoFeed` is on.
- **ProductionReachMeters** *(new)* - how far the stone reaches to restock, default 24, range 0-48. 0
  switches restocking off by radius alone. Deliberately not tied to the leash: the leash is a pen for
  animals, this is an arm's reach for a workshop.
- **LivestockLeashMeters** - default 12, range 0-200. The radius a **new** stone starts with, as a circle;
  its owner can change the shape and size at the stone.
- **MaxLeashMeters** *(new)* - default 40, range 0-200. The ceiling no player may exceed, measured as
  distance **from the stone** — so it caps each half of a box, and a 40 here allows a pen 80 m across whose
  corner is about 57 m out. Applied on read as well as on write, so lowering it reins in every standing
  stone at once.
- **Ring** - how many zones out from a stone get loaded/claimed (1 = 3x3 zones/192m, plenty for any pen or
  workshop; 2 = 5x5/320m).
- **StoneScanIntervalSeconds** - backstop re-scan cadence. Place/destroy already triggers one immediately.
- **DwellSeconds** - how long each visit holds a site (default 180). Smelters drain their backlog on one
  natural tick, so this mostly buys real progress for animals - and, since 1.1.2, the window in which the
  stone can actually serve food.
- **MinimumCycleSeconds** - minimum length of a full rotation (default 600). Fewer, longer visits: every
  load/unload cycle re-instantiates a site and re-seats its creatures, which is how penned animals drift.
- **SettleTimeoutSeconds** - how long to wait for a site to finish streaming in before skipping it for
  this rotation (retried next time, nothing lost).
- **SettleCheckRadiusMeters** - radius checked for queued terrain-mesh rebuilds (default 100).
- **ReclaimIntervalSeconds** - how often a held site is re-scanned for newly-unowned objects.
- **CreditOfflineProduction** - whether production machines are handed the time a frozen server clock owed
  them. Default true; off is strictly vanilla timing.
- **AllowRemoteSites** *(dedicated server only)* - lets clients of this server reach sites outside their
  own normal view range.
- **VerboseLogging** - per-visit settle/claim/feed lines instead of only rotation summaries. **This is the
  test instrument for this mod** - its whole output is invisible by design.
- **MenuKey** *(local)* - opens the admin panel. Default F7.
- **MenuAccentColour** *(local)* - the menu's metal accent colour.

If standing stones × dwell time would make a full rotation take longer than about an hour, the log warns
once: a vanilla smelter only ever catches up the last hour of production in a single gap.

## The art pipeline

The stone's mesh and texture ship as an AssetBundle **embedded in the DLL** (`Assets/awayfromhome_kit`,
logical name `AwayFromHome.awayfromhome_kit`). Nothing was added to it for 1.1.2 — the inventory
background comes off a vanilla chest and the leash ring off a vanilla crafting station, both harvested at
runtime, precisely so this pipeline did not have to grow.

- `Art/` holds the source GLBs, the Meshy request payloads and task ids (so any of it is reproducible or
  re-refinable without paying for a new preview), and `glbcheck.js` - a Node GLB verifier that reports
  counts/bounds and rasterises a silhouette with a barycentric test.
- `Unity/` is a **self-contained Unity 6000.0.61f1 project** whose only job is baking that bundle:
  `Unity/Assets/Editor/KeeperStoneBundleBuilder.cs`, menu **AwayFromHome → Build Keeper Stone Bundle**, or
  headless:

```
"C:\Program Files\Unity 6000.0.61f1\Editor\Unity.exe" -batchmode -quit ^
  -projectPath C:\WubarrkCODING\AwayFromHome\Unity ^
  -executeMethod KeeperStoneBundleBuilder.BuildKit -logFile build.log
```

**Note the absent `-nographics`, and do not put it back.** `BakeCompressed` resizes via `Graphics.Blit` +
`ReadPixels`; with no graphics device the blit never happens and `ReadPixels` reads an empty target — no
exception, exit code 0, and a texture of the right size and name containing nothing, which binds perfectly
at runtime and renders as a pale untextured blob. The tell is file size: **381 KB headless vs 4,779 KB
with a device**, and `BuildKit` now refuses to run without one. Unity writes to `Unity\AssetBundles\`
while the csproj embeds `Assets\awayfromhome_kit`, so the manual copy is still required — a stale copy
ships the old asset with no change in DLL size.

It has its own project rather than borrowing Avalor's because Avalor's builder sweeps **every** `.glb`
under `Assets/` into one bundle, and a shared project would have folded this mesh into Avalor's shipping
bundle.

The bundle carries **mesh, albedo and normal**. The swizzle is a fixed transform rather than a gamble, so
`BakeNormal` does it at bake time: glTF stores tangent normals as plain RGB, Unity's built-in pipeline
unpacks DXT5nm (x from alpha, y from green), so the map is written as `(1, y, 1, x)` and compressed DXT5.
The source layout is **detected** first (a red channel pinned to 1 means Unity already converted it),
because swizzling twice writes a constant into the X axis and silently destroys the map. Normals are
stored **linear**.

> **A generated map is not automatically a useful map, and the builder measures rather than assumes.**
> This asset's emissive came back with two or three stray specks in an otherwise black 2048x2048 texture
> - not runes. Binding that to `_EmissionMap` would have confined the pulse to those specks and removed
> the glow. `HasGlow` therefore gates on **lit area**, not peak brightness: peak passes on a single
> texel, area asks whether there is a shape to mask with. `RuneGlow` reads back whether a mask actually
> bound and picks its brightness accordingly (0.20-0.85 masked, 0.05-0.30 unmasked) - an unmasked pulse
> lights every texel of a dark texture and washes the whole model out, which is exactly what 1.0.0 did.
>
> Measure texture content at **native resolution**. Downscaling to judge it is how a perfectly good
> normal map (real span 76-179) reads as flat neutral: the relief is high-frequency and averages out.

> The csproj **must** keep `<Compile Remove="Unity\**" />`. An SDK-style project globs every `.cs`
> beneath it, which otherwise sweeps Unity's entire `PackageCache` into the build and fails with hundreds
> of duplicate-definition errors.

## Build

```
dotnet build AwayFromHome.csproj -c Release
```

Drops `AwayFromHome.dll` into `HexiumDist/plugins/` and `bin/Release/net48/`. Copy into
`BepInEx/plugins/` on the client **and** the dedicated server - see the data-loss warning above.
**Sanity check: the DLL must be ~4.9 MB.** At ~530 KB it has a blank-texture bundle in it.

Rebuild the asset bundle first if the art changed; the DLL embeds it at compile time.

## Handoff

**Verified on a live dedicated server through 1.1.1:** the plugin loads, all Harmony patches apply, the
ConfigSync RPC registers, and the keeper coroutine never wedges. Settle-then-claim works on real zones — a
site 1.9 km out settled and claimed 937 objects with nothing falling through the world. A 20-minute soak
with **zero players connected** ran 55 visits with 0 failures and no memory growth. The Keeper Stone
registers, places and unregisters, immediately, and site counts track it. Ownership reclaim on a
disconnected owner and the frozen-clock production credit were both confirmed live: a smelter went from
frozen-and-owned-by-a-dead-session to keeper-owned and draining within one visit, and a queue of 6
charcoal + 1 iron bar drained to zero in one credited visit with nobody connected. The livestock pin
genuinely moves animals now (`rb.position`, not `transform.position`), and the `JUMPED` detector stayed
silent across every lap, so the escapes really are animals walking out — which is what makes a leash the
correct fix rather than a workaround.

**What 1.1.2 adds and what is NOT verified — all of it:**

1. **The store.** That the `Container` child builds on every stone, that hover text and Use resolve to
   `KeeperStoneHover` rather than to `Container` (the trap the colliderless child exists to close), that
   the six slots persist across a zone unload and a server restart, and that hammering a stocked stone
   down spills the food.
2. **The feeder.** That a serving actually appears, that an animal perceives it, walks to it and eats it,
   that `s_tameLastFeeding` moves as a result, and that a serving is not put out during the load window.
   `WidenPerception` in particular has never been observed doing anything.
3. **The leash.** That the circle holds a pen at all — this is the first release where straying is
   measured from the stone rather than from a remembered per-animal home, and the end-of-visit sweep
   changed threshold with it.
4. **The ring.** Whether a `CraftingStation` with an `m_areaMarker` carrying a `CircleProjector` is found
   at all in this build, and whether 64 segments at a wide radius looks right or costs anything.
5. **The leash panel.** The full round trip: `Shift+E` → slider → `RPC_SetLeash` → server clamp → ZDO →
   the hover text and ring reading it back. Also that a non-owner is refused *server-side*, which needs
   two real clients.
6. **`AdminBypass`.** Implemented, instrumented, **not working as far as anyone knows**. The
   `[admin-bypass diag]` line prints once per rotation and is the thing to read first. Note a crossplay
   join arrives with a PlayFab id rather than a SteamID64, so an adminlist holding only a Steam id will
   not grant admin over a join-by-code connection — `ZPlayFabSocket.GetHostName()` returns the underlying
   platform id, and both forms belong in `adminlist.txt` on a `-crossplay` server.
7. **The prefab break.** That a pre-1.1.2 client is genuinely refused by ServerSync rather than joining
   and destroying stones.
8. **The PetPantry conflict warning.** The detection path has never run with PetPantry actually installed.
9. **The stone's own appearance.** Carried over unchanged from the 1.1.1 handoff: the model fix was built
   but never eyeballed in game.
10. **A long soak.** Everything is verified over roughly five laps. "Production and pens hold over hours"
    is a different claim.

**Known discrepancies in the shipped code**, both described in full above: a leash of 0 does not remove
the leash (it falls back to the server default, while the UI and the server reply both say otherwise), and
the feed store has no owner check on open despite `KeeperStore`'s header describing one.

**Test rig:** `libs-Tools/DEDICATED-SERVER-TESTBED/wire-afh-server.ps1` + `start-afh-server.ps1` build a
lean profile (this mod + Server Devcommands only) on port 2496 and pre-seed `VerboseLogging = true` before
first boot. Shut it down with a real Ctrl+C, never `Stop-Process`.

**Where the design record lives:** `libs-Tools/IMPLEMENTATIONS/AwayFromHome.md` and
`libs-Tools/IMPLEMENTATIONS/ZoneAnchor.md`. `MASTER_IMPLEMENTATIONS.md` indexes both.
`libs-Tools/HEADLESS-AND-EMPTY-SERVER-FACTS.md` holds the empty-server traps in full.
