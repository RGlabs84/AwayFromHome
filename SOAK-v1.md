# v1.0.0 soak — what to test

**Server:** `AfhFresh`, join code **345091** (changes on every restart — check the log).
**Client profile:** Gale → *So far from home - AFH Tester* — already carries AwayFromHome 1.0.0,
AzuAutoStore 3.0.14, VikingOS 0.9.5, JsonDotNET, ServerDevcommands, ConfigurationManager. It matches the
server exactly, which matters: AzuAutoStore and VikingOS both kick clients whose version does not match.

**Accelerated soak profile is ON** (`profile-afh/BepInEx/config/wubarrk.AwayFromHome.cfg`):

| Key | Soak | Ships as | Why |
| :--- | :--- | :--- | :--- |
| `DwellSeconds` | 20 | 180 | short visits → many more load/unload cycles per hour |
| `MinimumCycleSeconds` | 0 | 600 | no pacing at all — maximum churn, which is what shakes out races |
| `StoneScanIntervalSeconds` | 10 | 60 | notice placed/destroyed stones almost immediately |
| `VerboseLogging` | true | false | this mod's whole job is invisible; this is the instrument |

That combination is *deliberately hostile*. The shipped `MinimumCycleSeconds = 600` exists precisely
because every load/unload re-instantiates a site and re-seats its creatures, and those chances add up. A
soak wants them to add up fast.

**Watch:** `tail -f ~/valheim-server/server-console.soak-v1.log`

---

## 1. Producer restocking — the headline

Already confirmed working once before the soak started: three producers found, all three filled, then
tapering as they topped out. What the soak is for is whether it *stays* correct over hundreds of laps.

- [ ] **Nothing is ever destroyed.** Put a stack of iron ore and a stack of coal in a stone next to a
      smelter. Over an hour, `ore in the stone` + `ore in the smelter` + `bars on the ground` must account
      for everything. An item removed from the slots that never arrives in the furnace is the one serious
      failure mode this design has, and it would mean the `IsItemAllowed` check ran too late.
- [ ] **A charcoal kiln takes wood and asks for no fuel.** `m_fuelItem` is null on kilns, windmills and
      spinning wheels; if the log ever shows a kiln being handed coal, the null path is wrong.
- [ ] **A blast furnace gets both** ore and coal.
- [ ] **A windmill/spinning wheel** takes barley/flax and is never handed fuel.
- [ ] **Nothing overfills.** `GetQueueSize()` must never exceed `m_maxOre`, and fuel must stop at
      `m_maxFuel`. Symptom of a bug: restock lines that never stop even with the container full.
- [ ] **Reach behaves.** Put a smelter 30 m away with `ProductionReachMeters = 24`; it must be ignored.
      Move it to 20 m; it must be picked up within 15 s (the rescan interval).
- [ ] **Fairness.** With four furnaces and a thin supply, all four should climb together rather than the
      nearest one swallowing everything.

## 2. The food/fuel reservation — the subtle one

- [ ] **Stock one stone with barley, and stand a lox pen and a windmill inside the same site.** The barley
      must go to the lox, never to the windmill. This is the rule most likely to be subtly wrong, because
      it depends on `CollectEdibleNames` seeing the animal at the moment the supply ticks.
- [ ] Same test with **flax and a spinning wheel**.
- [ ] **Turn `AutoFeed` off** and repeat: now the windmill *should* get the barley. If it still refuses,
      the reservation is not respecting the setting.
- [ ] **Mixed stone**: mushrooms (boar food) + coal + iron in one stone beside both a pen and a smelter.
      Boars eat, smelter smelts, neither starves the other.

## 3. Leash shapes — new, entirely untested in the field

- [ ] **Circle still behaves exactly as before.** Old stones read back as circles with no migration — the
      log already shows `12m circle leash` on a pre-shape stone, but confirm animals are still corrected.
- [ ] **Square.** Set a side, walk the outline, confirm it sits where the sliders say.
- [ ] **Rectangle.** Set width ≠ depth. **This is the one to hammer.** Walk each of the four edges and
      each corner. The outline and the enforcement must agree — if an animal standing *inside* the drawn
      box gets walked back, or one *outside* it is left alone, `Contains` and `PerimeterPoint` have
      diverged and that is a rotation-sign bug.
- [ ] **Rotation.** Set 45°, then 90°, then 135°. Same walk. A yaw that draws right but tests wrong is
      exactly the failure this design was built to make impossible; prove it.
- [ ] **A long thin pen** (say 8 × 40 m). Confirm strays are returned *inside* it and are not immediately
      re-corrected on the next poll — a repeating "walked back" line for the same animal every second
      means `FindReturnSpot` is picking a spot outside the box.
- [ ] **The fence line is not electric.** An animal leaning on its own fence must be left alone. Run 1 of
      this soak caught the opposite — `furthest was a Boar at 0.0m`, i.e. a boar a centimetre over the line
      teleported to the middle, then walked back, then teleported again, once per poll. Fixed with a 0.5 m
      `StrayTolerance` (inside a boar's own footprint, so anything corrected has visibly left). **Any
      "walked back" line reporting under 0.5 m now means the tolerance is not being applied.**
- [ ] **Terrain.** Put a rectangle across a slope. The outline should follow the ground, not float or
      bury.
- [ ] **Drag to 0.** The panel must say "No leash on this stone" *and* the stone must actually stop
      correcting animals. This was broken before the `-1` sentinel; confirm the fix.
- [ ] **The cap binds.** `MaxLeashMeters` is 40, so the width/depth sliders should top out at 80 m
      (40 each side). Confirm the server clamps a bigger request rather than storing it.
- [ ] **Ownership.** Try `Shift+E` on someone else's stone as a non-admin — refused, with the owner named.

## 4. UI and input — the thing that has bitten twice

- [ ] **Dragging a slider must not swing your weapon or turn the camera.** This is the bug VikingOS hit and
      the reason the three-way `WantsCursor` / `BlocksGameInput` / `IsTextInputActive` split exists. Drag
      every slider with a weapon equipped.
- [ ] **Buttons must not overlap the sliders** at any shape. The panel height is derived from the shape, so
      check all three: circle (1 slider), square (2), rectangle (3).
- [ ] **Escape closes it.** So does walking well clear of the pen — but you must be able to walk *past your
      own fence line* on a 40 m pen without it slamming shut.
- [ ] **Tab and M are expected to do nothing while a panel is open.** That is the documented, accepted cost
      of standing the game down; confirm they come back the instant it closes.

## 5. AzuAutoStore pairing — zero config claimed

- [ ] **Walk past a stocked stone with ore in your inventory.** With `Must Have Existing Item To Pull` on
      (the default), it should top up items the stone already holds and ignore the rest.
- [ ] **Confirm the stone appears as `AFH_KeeperStone`**, not `AFH_Store`. AzuAutoStore keys on
      `transform.root.name`, so if the child name leaks through, the YAML snippet in the README is wrong.
- [ ] Add the YAML entry and confirm `range: 15` takes effect.
- [ ] **The full loop:** walk in with ore → it auto-stores into the stone → log out → the keeper restocks
      the smelters from it. That loop is the whole point of the pairing.

## 6. The keeper itself, under churn — what the soak is really for

- [ ] **Settle failures.** `grep "did not settle"`. Should stay at zero. A short dwell does not shorten
      the settle window, so any timeouts here are real.
- [ ] **Animals must not escape.** `grep "walked back"` for a steady low number (correction working) and
      `grep JUMPED` for **zero** — a jump means an animal went *through* something or was re-seated, which
      is the escape mechanism worth chasing. Ordinary walking drift is not.
- [ ] **Census self-correction.** Piece counts should settle and stay; a count that oscillates means the
      settle gate is passing early.
- [ ] **Ownership released on disconnect.** Log in, walk to a site, log out. The keeper must reclaim it —
      look for `claimed N object(s)`.
- [ ] **No error lines at all.** `grep "[Error  :AwayFromHome]"` — the whole run should be zero.
- [ ] **Memory/handle growth.** The stone spawns ring segments, servings and container children; a long
      soak is the only thing that would show a leak.

## 7. Admin bypass — still unconfirmed, and the one open item

The mechanism is built and the diagnostics are in place; it has never been *seen* to persist across a
logout, because verifying it needs a specific sequence.

- [ ] **Log in once** (this populates the connected-admin map — a fresh server process starts empty).
- [ ] **Log out.**
- [ ] Watch the next rotation's diag line for **`flag-written-this-pass=4`**.
- [ ] Confirm the 4th stone is now tended and the `past the per-player limit` warning stops.

Until that line appears, the 4th stone stands untended, which is exactly what the log shows right now and
is expected rather than a fault.

## 8. Version and packaging

- [ ] Server log says **`Loading [AwayFromHome 1.0.0]`** — confirmed at boot.
- [ ] A client on a *different* version is refused with a readable reason.
- [ ] `HexiumDist/AwayFromHome-v1.0.0.zip` installs cleanly through a mod manager.

---

## Returning to shipping defaults

Delete `profile-afh/BepInEx/config/wubarrk.AwayFromHome.cfg` and restart — it regenerates at the shipped
values. **Do not publish soak numbers as if they were normal behaviour**; a 0-second cycle is not what
anybody runs.
