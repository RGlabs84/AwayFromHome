# Away From Home — handoff, 2026-08-15 (v1.1.2)

> **2026-09-14 — 1.0.11, THE LIVE RELEASE (built, 0 warnings; refchecked client + server, 6720 refs / 30
> targets OK; hex-folded to `HexiumDist/AwayFromHome-v1.0.11.zip`; Rohan published it to hexium.gg the same
> afternoon — confirmed via the read API: `latest_version` 1.0.11, created 16:14 UTC, changelog non-null —
> and was putting it on the Wonderland server "shortly" as this session closed. NOT git-committed as of the
> wrap; nothing was smoke-booted on the testbed — refcheck + the live server are the verification.)**
> Two things, both out of the Wonderland OOM investigation that valheimserver-76 and let-it-grow-4b ran
> on 09-13/14 (cause: one LetItGrow farm at 39k stacked crops, ~1 GB RSS per keeper visit; LetItGrow
> 0.2.8 closes it). (1) **The object cap**, ported from LetItGrow 0.2.8 per `ZoneAnchor.md` addendum
> 2026-09-14: `SiteCensus.CountRingObjects` (the census's own `FindSectorObjects`, ring 0 distant, no
> zone loaded) and `KeeperManager.UnderObjectCap` run BEFORE `ZoneAnchor.Set`; over `MaxObjectsPerSite`
> (new synced entry, "2 - Rotation", default 10,000, range 500-50,000) the lap is refused, warned per
> site at most every 10 min, re-counted every lap. (2) **A real bug found while reading the peer's
> log**: the (1301,-1549) stone logged "fully loaded but smaller than it was (1217..1247 of an expected
> 1440) - taking that as a rebuild" 52x this instance / 312 all-time. The rebuild path's
> `SiteCensus.WriteMark` runs BEFORE the claim pass and refuses unless this session owns the stone; the
> anchor never moves the reference position so vanilla never hands ownership over, and every restart
> mints a new session id - so on a fresh instance the write was a silent no-op on every visit, the mark
> stayed 1440, and the site never settled, never claimed, never fed. Fix: `OwnershipClaim.ClaimStone`
> (one ZDO, same abandoned-owner rule as `ClaimPass`, safe pre-settle - the stone is static) runs first,
> `WriteMark` now returns bool, and the log says whether the size was recorded or not. `CurrentVersion`
> 1.0.11, minimum stays 1.0.2 (the new entry is keeper-only; a 1.0.10 client logs ServerSync's
> "unknown config entry" once). Also corrected five README defaults left stale since 1.0.8 (dwell 270,
> cycle 900, scan 300, settle 40, reclaim 10). **How the 1440 got there, settled the same afternoon by
> valheimserver-76's census pull:** it is a stale first mark from before 09-06 (the first census line in
> the log), the base was remodelled by players on 09-06 (piece count moved only while players were
> online: 1247 -> 1211..1230 -> 1202 -> 1217 -> 1244 -> 1237, every step inside a connection window or
> the 09-12 maintenance day), and at an unattended site the piece count NEVER moves - only "objects total"
> wanders by +1..+7, non-persistent spawns at zone load. No crops within 130 zones. So that stone has been
> untended since at least 09-06 00:42: ~313 visits, every one "taking that as a rebuild".

> **2026-09-12 — 1.0.10, THE LIVE RELEASE (hammer-menu fix, found via LetItGrow coordination; built, 0
> errors; hex-folded to `HexiumDist/AwayFromHome-v1.0.10.zip`; Rohan is publishing it to hexium.gg).**
> This is the current shipping version. DLL also staged at `HexiumDist/plugins/AwayFromHome.dll` for the
> shared testbed swap.
> Valheim 1.0's build menu filters by `Piece.UsageTagFlags` (a bitfield on `Piece.m_usage`), not the old
> `m_category`, and a cloned piece keeps its donor's tags rather than earning its own - the stone was
> sorting under whichever tab `sign_notext` happened to carry. Fixed with one line next to the
> `m_category` assignment in `KeeperStone.cs`: `p.m_usage = Piece.UsageTagFlags.Crafting;`. Client-side
> menu grouping only, read locally by the build menu and never synced, so `MinimumRequiredVersion` stays
> 1.0.2 and an old client is unaffected either way. Also: Rohan eyeballed the Keeper Stone on a real
> Valheim 1.0 GPU client (LetItGrow's `letit` Gale profile, running this mod's 1.0.9 DLL) for the first
> time since the 1.0 migration - **renders correctly**, no appearance regression from the sector-API work.
>
> **Cross-mod coordination note.** LetItGrow independently found a genuine Valheim 1.0.12 regression -
> `Pickable.RPC_Pick` dereferences `Player.m_localPlayer` unguarded (server decompile line 71031),
> which throws before `Drop`/`RPC_SetPicked` whenever a dedicated server executes it with nobody
> nearby (their Scarecrow hit it 3,778 times in one session). This mod never touches `Pickable`, and a
> body-level re-audit of every vanilla method this mod invokes headless (`Smelter.RPC_AddOre`,
> `RPC_AddFuel`, `ItemDrop.DropItem`, `Smelter.UpdateSmelter`, `SnapToGround.Snap`/`SnappAll`) found none
> of them reference `Player.m_localPlayer` - confirmed unaffected, not just assumed. Full record and the
> methodology lesson (signature-only audits can miss this class of bug) is a dated addendum at the top
> of `MIGRATE-1.0.md`.

> **2026-09-09 — 1.0.9 (Valheim 1.0.7 compatibility; built, refchecked client + server, booted on the
> real 1.0.7 Linux dedicated server in testbed profile `afh`; hex-folded `HexiumDist/AwayFromHome-v1.0.9.zip` 2026-09-09 23:2x; NOT deployed, NOT on Hexium).**
> The 1.0 sector API (`Vector2s`, `SimulationDistance`, no `m_activeArea`/`m_activeDistantArea`, no 2-arg
> `FindObjects`) is bound through the new `ZoneCompat.cs`; `KeeperStoneHover` implements the new
> `Hoverable.GetHoverOffset()`; `afh_diag` reads the 1.0 `PieceTable` shape. The last two were NOT in the
> morning's `MIGRATE-1.0.md` - the compiler found them. Full record, audit table and evidence: `MIGRATE-1.0.md`
> (top banner); player-facing summary and the overlap behaviour change: `HexiumDist/CHANGELOG.md`.
> `ServerSync CurrentVersion` 1.0.9, minimum stays 1.0.2 (open question - no pre-1.0.9 build loads on 1.0.7 anyway).

> **2026-09-05 — 1.0.8 (built + hex-folded: `HexiumDist/AwayFromHome-v1.0.8.zip`, DLL sha256
> `0586e0cc…fccb67`; NOT deployed — Rohan deploys, rule #3; not on Hexium).** The Wonderland server was
> OOM-killed three times in six days, climbing ~1 GB/hour from boot with nobody online. 1.0.6's anchor gate
> `ZoneSystem.IsZoneLoaded` is also false while a dungeon or delayed-spawn location is streaming assets in
> (`SetLoadingInZone`), so any ring with a crypt in it was instantiated, skipped, destroyed and re-listed
> every other tick for the whole visit (19,682 `Loading dungeon` vs 315 `Spawning dungeon` in one session).
> `ZoneAnchor.cs` now gates on `HasTerrain` (`m_zones.ContainsKey`). Also server-friendlier defaults in
> `Configuration.cs` (cycle 900, dwell 270, settle 40, stone scan 300, reclaim 10 - same 30% loaded time,
> a third fewer load/unload cycles); the live cfg keeps its own values until Rohan edits it. `ServerSync CurrentVersion` 1.0.8,
> minimum stays 1.0.2. Same fix shipped as LetItGrow 0.1.4. Write-up and verification recipe:
> `libs-Tools/IMPLEMENTATIONS/ZoneAnchor.md`, addendum 2026-09-05. **Known small follow-up, not in 1.0.8:** `TraderRepair.cs` line ~79
> only removes a trader from `Watched` when it is still alive, so a trader destroyed inside its 30 s watch (a
> visit ending) stays in the set forever - unbounded but tiny (one dead wrapper per trader instantiation);
> same slip in TortalPortal's copy. Fix by removing unconditionally. Next version.

> **2026-09-04 — 1.0.7 (live on the Wonderland server, not yet on Hexium).** A Keeper Stone and a
> LetItGrow Scarecrow farm shared one zone; both mods' `ZNetScene.CreateObjects` prefixes appended it,
> the game instantiated every ZDO there twice, and the zone's `TerrainComp` destroyed its own
> server-owned ZDO through vanilla's duplicate clean-up — three zones of terrain edits gone in one
> tick. `ZoneAnchor.cs` now appends only ZDOs not already listed and sweeps at `Priority.Last`,
> `OwnershipClaim.cs` never claims `_TerrainCompiler`, `TerrainCompGuard.cs` gained a
> `TerrainComp.Awake` prefix that detaches a same-ZDO stale instance (`m_zdo = null`, never
> `ResetZDO()`), and the seal: `ZoneAnchor.Set` refuses a site (keeper skips the round) while
> LetItGrow's anchor holds an overlapping ring, found by reflection. Minimum client version stays 1.0.2. Full write-up and the restore procedure:
> `libs-Tools/IMPLEMENTATIONS/ZoneAnchor.md`, addendum 2026-09-04.


**1.1.1 is verified live. 1.1.2 is not verified at all.** The 1.1.1 record below stands as written — four
bugs found and fixed, three of which meant the mod's headline feature had never once worked on a dedicated
server. Everything 1.1.2 adds sits on top of that, compiles, packages, and has never been in a running
game.

---

## Read this first

**1.1.2 reframes the mod.** The Keeper Stone stops being a marker and becomes the centre of the pen: a
six-slot container, an autofeeder that drops a real serving on the ground, and the origin of a leash
circle that is drawn on the terrain and set with a slider. The reason is the one thing 1.1.1 could not
fix — Valheim only advances taming and breeding while an animal is **fed**, and no amount of keeper time
moves a hungry pen.

**It is a hard break.** `MinimumRequiredVersion` moves to 1.1.2, the first bump since 1.1.0 and only the
second ever. 1.1.2 is the first release that changes the **prefab**: a pre-1.1.2 client builds a Keeper
Stone with no `Container`, and prefab mismatch is this project's documented route to ZDO data being
destroyed (`ZNetScene.CreateObjectsSorted` destroys any hash it cannot resolve). Server and clients update
together or not at all.

---

## Deployment state — 1.1.2 is built, not deployed

| Where | Build | Contents |
| :--- | :--- | :--- |
| `bin/Release/net48` | 1.1.2, ~4.95 MB | store, feeder, leash circle, ring, leash panel, admin bypass + its diagnostics |
| `HexiumDist/plugins` | same DLL | what the package will ship |
| Server / client profiles | **1.1.1** unless someone has since copied it | nothing from 1.1.2 |

Deploying needs Valheim closed (the client DLL is locked while it runs) and a server restart. Copy
`bin/Release/net48/AwayFromHome.dll` to both:

- `libs-Tools/DEDICATED-SERVER-TESTBED/profile-afh/BepInEx/plugins/AwayFromHome/`
- `%APPDATA%/com.kesomannen.gale/valheim/profiles/AwayFromHome - Tester/BepInEx/plugins/AwayFromHome/`

Sanity check: **the DLL must be ~4.9 MB.** If it is ~530 KB it has the blank-texture bundle in it.

Stop the test server with `taskkill /PID <pid>` — **no `/F`**, which lets it save cleanly and lets the
keeper put livestock back on teardown.

---

## What was wrong in 1.1.1, and what fixing it proved

### 1. Ownership is never released when a player disconnects ✅ fixed, confirmed live

Valheim only reassigns **non-persistent** ZDOs. Load a smelter with ore, log off, and it keeps your dead
session's stamp forever — every loop gated on `IsOwner()` is then false for everyone alive. Vanilla does
not care because the zone unloads anyway; this mod's whole premise is that it does not.

`OwnershipClaim.IsAbandoned` now also claims ZDOs whose owner is absent from `ZNet.GetPeers()`. This does
not weaken "never fight a live player" — it states it precisely. A **connected** player's claim is still
untouchable. Confirmed: the smelter went from frozen-and-`OWNED BY SOMEONE ELSE` to `keeper-owned` and
draining within one visit.

### 2. An empty dedicated server freezes the world clock ✅ fixed, confirmed live

```csharp
if (IsServer()) { if (GetNrOfPlayers() <= 0) return; m_netTime += dt; return; }
```

`Smelter.GetDeltaTime()` is `ZNet.GetTime() - s_startTime`, so with nobody online that delta is
permanently zero and **no** production machine advances, regardless of ownership or dwell time.

`ProductionCatchUp` rewinds each piece's own `s_startTime` by the time the clock failed to pass and lets
vanilla's `UpdateSmelter` do the arithmetic under its own rules, 3600s ceiling included. The global clock
is deliberately untouched — running day/night on an empty server is exactly what that freeze prevents.
The correction is `realElapsed - vanillaDelta`, which self-cancels to zero when players are online, so it
needs no "is the server empty" test and cannot double-count.

Confirmed: credits arrive at a steady ~5.0 min per rotation (never accumulating), and a queue of 6
charcoal + 1 iron bar drained to zero in one credited visit with nobody connected.

**Consequence:** production now catches up on real time *between* visits, so `DwellSeconds` no longer
governs smelter throughput — only total rotation length does. Keep the cycle under ~55 minutes.

### 3. The livestock pin never moved anything ✅ fixed, behaviour confirmed

Two independent faults:

- It wrote `transform.position` on non-kinematic interpolated rigidbodies, which Unity reverts from the
  body on the next physics step. **Every "put the animals back" line in every previous build reported
  work that did not happen.** Now writes `rb.position`.
- It restored animals to where they stood at the *start of the current visit*, which is not where they
  belong. One that got out during the settle window was recorded outside the fence and faithfully put
  back on the wrong side of it forever — the escape-fixer was cementing escapes. Homes are now stored
  **on the animal's own ZDO** (survives unloads and restarts) and re-recorded only when a player owns the
  animal, so walking your boars to a new pen makes it home with no command.

Also: the filter asked whether a creature *can* be tamed, which is true of every wild boar and wolf, so
the keeper was herding passing wildlife. It now asks tamed **or being tamed** (`s_tamed ||
s_tameLastFeeding > 0`) — which correctly still covers a tamed wolf.

> **Superseded in 1.1.2**, and worth knowing when reading old logs: per-animal homes are gone. Straying is
> measured from a circle centred on the Keeper Stone (`afh_leash`), and the `afh_home` key every animal
> from 1.1.0/1.1.1 still carries is deliberately left in place, unread — a migration pass touching every
> animal on every site to delete a few harmless bytes would cost more than it buys. The rigidbody teleport,
> the `IsKept` filter and the `JUMPED` detector above are all unchanged.

### 4. The model shipped with blank textures ✅ fixed, **not yet seen in game**

`BakeCompressed` resizes via `Graphics.Blit` + `ReadPixels`, and the bundle is built with `-nographics`.
No graphics device means the blit never happens and `ReadPixels` reads an empty target — **no exception,
exit code 0**, a texture of the right size and name containing nothing, which binds perfectly at runtime
and renders as a pale untextured blob.

Reported three separate times as "the model looks like crap" and chased through the *material* every
time. The tell was file size: **381 KB headless vs 4,779 KB with a device.**

`BuildKit` now refuses to run without a graphics device. **Rebuild the bundle with the same command minus
`-nographics`**, then remember the manual copy — Unity writes to `Unity\AssetBundles\`, the csproj embeds
`Assets\awayfromhome_kit`, and a stale copy ships the old asset with no change in DLL size.

---

## Open items — everything 1.1.2 adds is on this list

Nothing below has been observed working. The order is roughly "what breaks the release if it is wrong".

1. **The store exists and behaves.** That the `Container` child builds on every stone; that hover text and
   the Use key resolve to `KeeperStoneHover` and **not** to `Container` (this is the entire reason the
   container sits on a colliderless child — `GetComponentInParent` picks whichever match Unity orders
   first, and the wrong answer looks like "Open Container" where the stone's readout should be); that six
   slots persist across a zone unload and a server restart; and that hammering a stocked stone down spills
   the food rather than deleting it.
2. **The feeder actually feeds.** A serving appears 1.6 m in front of the stone, an animal perceives it,
   walks to it, eats it, and `s_tameLastFeeding` moves as a result. Watch specifically that nothing is put
   out while `LivestockPin.FrozenCount > 0` (the load window), and that a second serving does not appear
   while the first is still on the ground. `WidenPerception` — the one live-instance write in the mod,
   raising `m_consumeSearchRange` to `leash + 2` — has never been seen doing anything.
3. **The leash circle holds a pen.** This is the first release where straying is measured from the stone
   rather than from a remembered per-animal home, and the end-of-visit sweep changed threshold with it
   (leash, not `PinTolerance` — sweeping at 0.5 m would now heap every animal around the stone). Watch the
   put-back distribution: `FindReturnSpot` walks bands 1.2/1.8/2/3.5/5/7/10 m looking for 1.1 m of
   clearance.
4. **The ring draws at all.** `KeeperStoneRing.HarvestTemplate` scans for the first `CraftingStation` whose
   `m_areaMarker` carries a `CircleProjector`. If nothing matches in this build there is simply no ring and
   a single warning in the log. Also worth eyeballing: 64 segments at a 30 m radius.
5. **The leash panel round trip.** `Shift+E` → slider → `RPC_SetLeash` → server clamp → ZDO → hover text
   and ring reading it back. The server-side refusal for a non-owner needs **two real clients** to
   exercise; the client-side check is only the courtesy half.
6. **`AdminBypass` — implemented, NOT working as far as anyone knows.** Default true, synced, enforced in
   both places the cap is. The failure is not understood yet, which is why `AdminSites` ships temporary
   per-rotation instrumentation: the `[admin-bypass diag]` line names every point the chain
   peer → `m_characterID` → character ZDO → `s_playerID` → adminlist can give out, **plus the owner ids the
   standing stones actually carry** — the difference between "the admin lookup failed" and "these stones
   were never this player's to begin with". Read that line first. Remove it, or fold it behind
   `VerboseLogging`, once the bypass is confirmed. Note a crossplay join arrives with a PlayFab id rather
   than a SteamID64, so an adminlist holding only a Steam id grants nothing over a join-by-code connection.
7. **The version gate.** Confirm a pre-1.1.2 client is genuinely refused by ServerSync rather than joining
   and destroying stones.
8. **The PetPantry conflict warning.** PetPantry is now a documented conflict, not a pairing — both would
   feed the same animals from different stores, spending food out of two places for one feeding's worth of
   effect. Nothing is patched or disabled; the log says so once and leaves the choice with the player. The
   detection branch has never run with PetPantry actually installed. See `COMPAT/PetPantryConflict.cs`.
9. **Confirm the model in game.** Carried over unchanged from the 1.1.1 handoff — the bundle fix was built
   but never eyeballed. Deploy the ~4.95 MB DLL and look at a stone in daylight.
10. **Long soak.** Everything from 1.1.1 is verified over ~5 laps. "Production and pens hold over hours" is
    a different claim, and now there is a feeder whose failure mode over hours is "quietly empty".
11. **Whether animals still escape.** The `JUMPED` detector (>15 m/s, faster than a wolf runs) stayed
    **silent across every lap** in the 1.1.1 session, and all drift was walking-pace 8–14 m — they simply
    walk out, which is what makes a leash the right fix rather than a workaround. Unchanged as a question;
    the leash it is measured against is not.

## Two discrepancies found while documenting — both now RESOLVED

- **A leash of 0 did not remove the leash.** `RPC_SetLeash` stored `0f`, the panel said "No leash on this
  stone" and the server replied "Leash removed" — but `LeashFor` read a stored 0 as *unset* and fell back
  to the server default. **Fixed with a `-1` sentinel**: `-1`/absent means "never configured, use the
  server default", `0` means "deliberately none". The three strings now agree with the behaviour.
- **The feed store had no access rule** despite `KeeperStore`'s header claiming one applied in
  `KeeperStoneHover.Interact`. **Resolved by using vanilla's**: `m_privacy = Public` plus
  `m_checkGuardStone = true`. With no ward nearby the slots behave like any unwarded chest, which is what
  a shared ranch wants; inside a ward, `PrivateArea.CheckAccess` protects them exactly as it protects every
  other container the player owns. `Container`'s own Private mode was **not** usable: it keys off
  `GetComponent<Piece>()` on its *own* GameObject, which is null for a child object, so Private there is a
  null dereference rather than a permission check.

## Config in this release (all synced)

- `AutoFeed` — default true. Whether a stocked stone dispenses food. **Does not require a leash**; an
  unleashed stone still feeds out to `KeeperFeeder.DefaultFeedRange` (12 m).
- `RestockProduction` — default true. Whether the stone reloads nearby `Smelter` pieces from its slots.
- `ProductionReachMeters` — default 24, range 0–48. Capped below one zone because the producer scan is
  `FindSectorObjects` at ring 1.
- `AdminBypass` — default true. Whether an admin's stones are exempt from `MaxSitesPerPlayer`.
- `LivestockLeashMeters` (default 12) is the radius a **new** stone starts with, as a circle.
  `MaxLeashMeters` (default 40) is the separate ceiling, applied on read as well as write, bounding each
  **half-extent** — so a box may be twice it across and its corner ~1.41× it out.

## Where the knowledge went

- `libs-Tools/HEADLESS-AND-EMPTY-SERVER-FACTS.md` — all four 1.1.1 traps, full write-up.
- `libs-Tools/IMPLEMENTATIONS/MASTER_IMPLEMENTATIONS.md` — bake trap under "Related traps already
  documented"; cross-project patterns 13 (validate the instrument) and 14 (simulating with no player
  present).
- `AwayFromHome/README.md` — the two vanilla rules with the IL, plus the 1.1.2 reframe: the three silent
  `Container` traps, the `OverlapSphere` fact that forces a physical serving, the leash circle and the
  `CircleProjector` ring.
- `HexiumDist/CHANGELOG.md` — player-facing, `[1.1.2]`, breaking change first.
- The source headers remain the real record. `KeeperStore.cs`, `KeeperFeeder.cs` and `KeeperStoneRing.cs`
  each open with the reasoning for their whole design, including what was rejected and why.

## The one process lesson worth keeping

All four bugs produced **confident, well-formed, wrong output**. `_MainTex=keeperstone_albedo` was true
and said nothing about whether the texture had pixels. `put 3 of 3 animals back` was logged whether or
not anything moved. `accTime` is a real field that is not the progress field (`s_bakeTimer` is; `accTime`
is `UpdateSmelter`'s sub-second remainder and reads 0–1s whether a smelter is perfect or dead).

The whole day turned around within minutes of the telemetry reporting `bakeTimer` and ownership instead
of `accTime`. **When a symptom survives several confident fixes, stop fixing and audit the instrument.**
