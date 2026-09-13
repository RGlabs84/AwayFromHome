# AwayFromHome — Valheim 1.0.7 migration instructions

> **2026-09-12 — cross-mod finding from LetItGrow (0.2.6): `Pickable.RPC_Pick` throws headless on 1.0.12,
> AwayFromHome confirmed unaffected.** 1.0.12 added `Player.m_localPlayer.GetZDOID()` to the FIRST line of
> `RPC_Pick` (server decompile 71031, unguarded - controller-rumble scoping that does nothing but crash
> before `Drop`/`RPC_SetPicked` when `m_localPlayer` is null, i.e. every server-owned pickable a dedicated
> server harvests with nobody standing near). LetItGrow hit it for real: 3,778 failed Scarecrow harvest
> ticks, zero harvests, on Wonderland. AFH never references `Pickable`/`RPC_Pick` at all (grep empty), and
> this session independently re-audited every vanilla method this mod invokes headless against the 1.0.12
> decompile **bodies**, not just signatures: `Smelter.RPC_AddOre` (142264), `RPC_AddFuel` (142351),
> `ItemDrop.DropItem` (70675 - `KeeperFeeder`'s serving spawn), `Smelter.UpdateSmelter` (142407 - runs
> constantly under this mod's whole premise), and `SnapToGround.Snap`/`SnappAll` (142724/142745 - called
> directly by `TraderRepair.cs`) - none reference `Player.m_localPlayer`. **Methodology correction to the
> audit below: it compared signatures, not bodies.** A signature-stable vanilla method can still grow an
> internal `m_localPlayer` dependency, so any future 1.0.x bump needs a body-diff pass on every vanilla
> method this mod invokes headless (`InvokeRPC` targets and direct calls alike), not only the ones whose
> signature moved. LetItGrow's fix (`Patches/HeadlessPickPatches.cs` in their repo - an idempotent Harmony
> transpiler swapping the `ldsfld m_localPlayer; call GetZDOID()` pair for a null-safe helper, safe to ship
> from both mods at once) is drop-in if this mod ever drives `RPC_Pick` - not needed today. This engine fact
> is generic, not AFH/LetItGrow-specific; it likely belongs in
> `libs-Tools/HEADLESS-AND-EMPTY-SERVER-FACTS.md` too, not copied here since that file is shared/read-only
> for this lane.

> **Verified 2026-09-11 on Valheim 1.0.12 (client build 25253764 / server 25253791, network version 40) -
> AwayFromHome 1.0.9 stays as shipped.** No source, csproj, version, package or staging change. Nothing this
> mod touches moved in the 1.0.7 -> 1.0.12 delta (37 types / 55 body changes, all inside `assembly_valheim`;
> `assembly_utils`, `assembly_guiutils`, `gui_framework`, `assembly_postprocessing` and `Splatform` are
> IL-identical). Delta sources read in full: the decompile diffs
> `scratchpad/decomp-diff/assembly_valheim{,_SERVER}.decompiled.cs.diff` and the IL-aware
> `MigrationStation/diffs/{server,client}_assembly_valheim_1.0.7_to_1.0.12.md`. Decompile line numbers below
> are `libs-Tools/1.0/DECOMPILED/assembly_valheim_SERVER.decompiled.cs` (1.0.12).
>
> **Evidence:**
> - refcheck of the staged 1.0.9 DLL (`~/valheim-testbed/profiles/final-AwayFromHome/BepInEx/plugins/AwayFromHome/AwayFromHome.dll`)
>   against the 1.0.12 client Managed and the 1.0.12 server Managed: `checked 6655 references, 30 Harmony
>   targets (0 dynamic)` - **RESULT: OK** both (exit 0).
>   `scratchpad/refcheck-1012/final-AwayFromHome-AwayFromHome-client.txt` and `-server.txt`.
> - boot on the real 1.0.12 Linux dedicated server, profile `final-AwayFromHome`: **BOOTED after 28 s**
>   (`scratchpad/boot-1012/final-AwayFromHome.txt`; full logs `~/valheim-testbed/profiles/final-AwayFromHome/BepInEx/LogOutput.log`
>   and `server-console.log`, the latter showing `Valheim version: l-1.0.12 (network version 40)`). Key lines:
>   `Loading [AwayFromHome 1.0.9]`, all nine `patched LifecyclePatch / ZoneAnchor / SectorSubscription /
>   InputFocusPatch / KeeperStoneRegistrationPatch / KeeperStoneLifecyclePatch / TerrainCompGuard / SnapGuard /
>   TraderRepair successfully`, `AwayFromHome v1.0.9 loaded successfully`, `registered 'AFH_KeeperStone' (hash
>   -143510365) in ZNetScene`, `added 'Keeper Stone' to the hammer's build table`, `took the Keeper Stone's
>   inventory look from 'CargoCrate'`, `console commands ... registered`, `keeper started` / `keeper stopped`.
>   No Harmony / Missing* / TypeLoad lines; the only errors are Unity's headless video-decode-shader noise.
>   `BepInEx/LogOutput.log` is **line-for-line identical** to the preserved 1.0.7 run of the same profile
>   (`~/valheim-testbed/profiles/final-AwayFromHome/logs-1.0.7-run/LogOutput.log`, 2026-09-09, `l-1.0.7
>   (network version 39)`) once timestamps are stripped (`diff` prints nothing).
>
> **Touchpoints, every one (file:line -> what changed in 1.0.12 -> verdict):**
> 1. **Harmony targets - 30, no transpilers, no dynamic targets** (`grep HarmonyTranspiler|CodeInstruction|CodeMatcher`
>    is empty). Unchanged targets: `ZNetScene.CreateObjects` x2 (ZoneAnchor.cs:172/283), `TerrainComp.Awake`/`Load`
>    (TerrainCompGuard.cs:72/110), `Trader.Start` (TraderRepair.cs:49), `Player.PlacePiece` (KeeperStoneBehaviour.cs:184),
>    `Piece.SetCreator` (:216), `WearNTear.Destroy` (:232), `ZNet.Start`/`Shutdown` (LifecyclePatch.cs:13/42),
>    `ZRpc.HandlePackage`, `ZNet.Awake`, `ZNet.OnNewConnection` x2, `ZNet.Shutdown`, `ZNet.Disconnect`,
>    `FejdStartup.ShowConnectError` (ServerSync.cs:236/245/307/1330/558/1366/1379), `SnapToGround.Snap`/`SnappAll`
>    (SnapGuard.cs:93/110), `ObjectDB.Awake`/`CopyOtherDB`, `ZNetScene.Awake` (KeeperStone.cs:569/573/577),
>    `Chat.HasFocus`, `GameCamera.UpdateMouseCapture` (UI/InputFocusPatch.cs:14/32), `ZDOMan.CreateSyncList`
>    (SectorSubscription.cs:87); `ConfigEntryBase.Get/SetSerializedValue` (ServerSync.cs:948/964) are BepInEx.
>    **The one body-changed target: `ZNet.RPC_PeerInfo`** (ServerSync.cs:753 prefix+postfix at :811/:834, and the
>    version-check prefix at :1305) - only the inlined network-version literal 39 -> 40 in the check and its two
>    log strings changed (diff hunk `@@ -79717 +79788`). The patches bind by name, swap and restore
>    `ZRpc.m_socket` / `ZNetPeer.m_socket` (unchanged fields) and read no IL. **Unaffected.**
> 2. **Reflection string lookups.** `AccessTools.DeclaredMethod(typeof(ZNet), "ListContainsId")` invoked with the
>    peer's `GetHostName()` (ServerSync.cs:264-290, :349-351, :886-888) and `ZNet.instance.IsAdmin(host)`
>    (SiteRegistry.cs:380 -> decompile 81811 -> `ListContainsId`): **body-changed** - `flag = list.Contains(filtered)`
>    became `flag |= list.Contains(filtered)` (80159-80173, the `|=` at 80170). **Behaviour-changed, in the mod's
>    favour, no adaptation:** when `PlatformUserID.FilterPlatformUserID` yields a different form (it remaps the
>    platform prefix to its display prefix and, for Nintendo/PlayStation/Xbox/GameCenter, multiplies the number -
>    `Splatform.PlatformUserID`, IL-identical to 1.0.7), a match on the raw form was previously overwritten by the
>    filtered lookup; now either form in `adminlist.txt` counts. So ServerSync's `lockexempt` (what
>    `Configuration.IsAdmin` is on a client), `SiteRegistry.IsAuthorizedAdmin` (gate of `RPC_AdminRemove`) and
>    `AdminSites`' per-player exemption can only recognise more admins than before, never fewer. The comment at
>    AdminSites.cs:118-121 still holds. All other lookups - `ZNet.m_adminList`, `ZNet.GetPeer(ZRpc)`,
>    `ZNet.m_connectionStatus`, `ZRpc.m_socket`/`m_functions`, `ZNetPeer.m_socket`, `ZPlayFabSocket.m_remotePlayerId`,
>    `ZRoutedRpc.m_peers` (ServerSync.cs), `SnapToGround.m_allSnappers`/`m_inList` (SnapGuard.cs:70-71),
>    `TerrainComp.m_hmap`/`m_modifiedHeight`/`m_nview`, `ZNetView.m_zdo` (TerrainCompGuard.cs:46-54) - unchanged.
>    `AccessTools.TypeByName(OtherAnchorType)` + `GetProperty` (ZoneAnchor.cs:67-73) targets LetItGrow's type, not
>    the game. **Unaffected.**
> 3. **Console commands** (Commands.cs:22-45): `afh_list`, `afh_status`, `afh_admin_list`, `afh_admin_remove`,
>    `afh_diag`, each `isCheat: false, isNetwork: false, onlyServer: false`, everything else default (`isSecret`,
>    `allowInDevBuild`, `hideBehindDevCommands`, `remoteCommand`, `onlyAdmin` all false). The ctor signature is
>    identical on 1.0.7 and 1.0.12 (43094/43112). The `ConsoleCommand.IsValid` / `ShowCommand` /
>    `Chat.isAllowedCommand` rewrite (diff hunks at 41937, 43189, 43202) only changes commands with
>    `HideBehindDevCommands == true` (executable without devcommands, hidden from the list): for these five the
>    removed clause was a constant true and the new `ShowCommand` still returns `!HideBehindDevCommands == true`.
>    Admin gating is the mod's own (`Configuration.IsAdmin` at :187/:203, server-side `IsAuthorizedAdmin`).
>    **Unaffected.**
> 4. **`Player.PlacePiece` prefix** (KeeperStoneBehaviour.cs:184): target unchanged; its caller `TryPlacePiece` is
>    body-changed only because `PlayerProfile.s_bypassCheatChecks` became a property (12492) and still calls
>    `PlacePiece(piece, pos, rot, doAttack: true, cheated)` (12496), so the prefix fires exactly as before.
>    `Player.HaveRequirements(Piece, RequirementMode)` in `afh_diag` (Commands.cs:159-160) is the Piece overload
>    (12241) and never routes through the changed `HaveRequirementItems(Recipe, discover, ...)`. **Unaffected.**
> 5. **Smelter** - `KeeperSupply.cs` mirrors `OnAddOre` (:25-30, :168-200) and `FindCookableItem`/`IsItemAllowed`
>    (:242-260); `ProductionCatchUp.cs:110-120` rewinds `s_startTime` for `UpdateSmelter`/`GetDeltaTime`;
>    `BlastFurnaceOres.cs:61-73` appends `ItemConversion`s; `SiteTelemetry.cs:111-123` reads `s_fuel`/`s_queued`/
>    `s_bakeTimer`. Smelter's only 1.0.12 change is `Spawn` (142533: the bypass read `flag &= !PlayerProfile.s_bypassCheatChecks`
>    is now a property call); zero diff hunks touch the mirrored methods (`grep` of the diff for
>    `OnAddOre|FindCookableItem|IsItemAllowed|UpdateSmelter|GetDeltaTime` is empty). The mod never calls `Spawn`
>    and never reads or sets cheated flags. `CookingStation.m_spawnFullDurability` / `Fermenter.DelayedTap`: not
>    referenced (the mod is scoped to `Smelter`). **Unaffected.**
> 6. **Container** - runtime `AddComponent<Container>` child (KeeperStore.cs:123-155), `GetInventory`, `Interact`,
>    `PrivacySetting`: Container's only change is `AddDefaultItems` (121926, bypass property read); it runs once
>    from `Awake` for the owner over the store's empty default `DropTable`, as it did on 1.0.7. **Unaffected.**
> 7. **Inventory** - `GetAllItems`/`RemoveOneItem`/`RemoveItem`/`NrOfItems` (KeeperFeeder.cs:243-277,
>    KeeperSupply.cs:195/225, KeeperStore.cs:200): `AddItem` (bypass read) and `Changed` (new `m_cheatedPopup`
>    branch, 68781-68795) changed. The removals reach `Changed()` with defaults; the new branch is vanilla's own
>    "dropped cheated item" message for the local player and is skipped on a dedicated server
>    (`Player.m_localPlayer` null). Nothing in the mod depends on it. **Unaffected.**
> 8. **`ItemDrop.DropItem`** (KeeperFeeder.cs:270) -> `Save()` -> `SaveToZDO(itemData, zdo, index = -1)`: the guard
>    flipped (`index < 0` -> `index > -1`, 70655). For index -1 the now-skipped block only wrote `s_quality`/
>    `s_variant` when they differed from what the ZDO already held - never true for a fresh serving ZDO - and the
>    whole `ItemData` still goes into `s_itemData` (70668-70672). No item-stand slots, `LoadFromZDO` or
>    `SaveToZDO` calls anywhere in the mod. **Unaffected.**
> 9. **ZDOMan** - `FindSectorObjects` (via ZoneCompat), `GetZDO`, `GetSessionID`, `DestroyZDO`, `ReleaseNearbyZDOS`,
>    `GetAllZDOsWithPrefabIterative`, `IsPeerConnected`, `m_onZDODestroyed`, `CreateSyncList`, `ZDOPeer.ShouldSend`:
>    unchanged. The changed members (`Load` -> new `ConvertContainers` / `ConvertInventories(List<ZDOID>, World,
>    index)` / `GetConvertHash`, 78062-78161) run only for worlds `< Version.World.ChunkedSave` (76638) and the
>    new indexed pass only touches ZDOs carrying `"{i}_stack"` (item / armour stands). Keeper Stone ZDOs
>    (`s_items` + the mod's hashed keys) are never in that set. **Unaffected.**
> 10. **Unchanged members this mod calls:** `ZoneSystem.GetZone`/`IsZoneLoaded`/`m_zones`/`IsZoneGenerated`/
>    `SpawnZone`/`PokeLocalZone`/`SetLoadingInZone`/`UpdateTTL`/`ZonesWithinRadius`/`SpawnMode` (ZoneSystem's only
>    change is `TestSpawnLocation`, a version literal); `ZNet.GetSyncedSimulationDistance`/`GetReferencePosition`/
>    `GetPeers`/`GetPeer(long)`/`GetTime`/`UpdateNetTime`/`GetConnectionStatus`/`m_onlineBackend`;
>    `Console.IsVisible` (KeeperUIManager.cs:147; `Console.Awake` changed only its version banner);
>    `Chat.HasFocus`/`instance`; `TerrainComp.FindTerrainCompiler`/`Awake`/`Load` (`PaintCleared` changed but is
>    not touched - the guard's reasoning about `Load` dereferencing `m_modifiedHeight` still holds);
>    `Heightmap.FindHeightmap` (SnapGuard.cs:84/100); `ItemDrop.GetPrefabName`; `Piece.m_creator`/`m_icon`/
>    `Requirement`/`PieceCategory`; `Player.Interact`/`TakeInput`/`m_maxInteractDistance`/`GetPlayerID`/
>    `m_knownRecipes`/`m_knownMaterial`; `PieceTable.m_availablePieces`/`m_availablePiecesByCategory`. **Unaffected.**
> 11. **ZDOVars read/written** - `s_bakeTimer`, `s_creator`, `s_creatorName`, `s_fuel`, `s_items`, `s_playerID`,
>    `s_queued`, `s_startTime`, `s_tamed`, `s_tameLastFeeding`, `s_tameTimeLeft`, `s_TCData`: `ZDOVars` is not in the
>    changed-type list. **Unaffected.**
> 12. **Game / network version:** the mod reads neither `Version.CurrentVersion` nor the network version; the only
>    version strings are ServerSync's own mod versions (Configuration.cs:53 `CurrentVersion = "1.0.9"`,
>    `MinimumRequiredVersion` 1.0.2, compared with `System.Version`). The game's own 39/40 gate keeps 1.0.7 clients
>    off a 1.0.12 server irrespective of the mod. **Unaffected.**
> 13. **Not referenced anywhere in the mod** (grepped the source root, `bin`/`obj`/`Unity`/`Assets` excluded):
>    `s_cheated`/`m_cheated`/`s_bypassCheatChecks`/`AnyCheatedItem`, `m_onLand`/`UpdateGroundContact`,
>    `Attack`/`m_snowShovel`, `TerrainOp`/`PaintCleared`, `Destructible.Destroy`, `DropOnDestroyed`, `MineRock`,
>    `ItemSets`, `InventoryGui`, `Achievements`, `GrapplingPoint`, `RuneStone`, `AchievementUnlockPopup`,
>    `PresentManager`, `MasterClient`, `ServerListGui`, `ZSteamMatchmaking`, `ZPlayFab*`, `ZoneSystem.TestSpawnLocation`,
>    `ItemStand`, `Container.AddDefaultItems`, `Inventory.AddItem`, `ZDOMan.ConvertInventories`.
> 14. **The three classes the 1.0.7 reports missed, checked again:** *interfaces* - `KeeperStoneHover : MonoBehaviour,
>    Hoverable, Interactable` (KeeperStoneBehaviour.cs:19); both interfaces are unchanged (131062 / 131305, still
>    `GetHoverText`/`GetHoverName`/`GetHoverOffset` and `Interact`/`UseItem`; zero `interface` hunks in either
>    decompile diff). *New non-defaulted parameters* - none (asmdiff: "Type-only signature changes" empty; the 5
>    added methods are new private members; the one removed, private `ZDOMan.ConvertInventories(List<ZDO>, World)`,
>    is not referenced). *Constructor reshapes* - none (`CookingStation`/`PresentManager` `.ctor` and
>    `PlayerProfile`/`Version` `.cctor` are body-only field-initialiser changes).
>
> **Found while sweeping - PRE-EXISTING since 1.0, not a 1.0.12 matter, deliberately left untouched here and
> flagged for a follow-up:** `KeeperStore.StoredItemCount` (KeeperStore.cs:182) reads `s_items` with
> `ZDO.GetString`. Container has stored `s_items` as a `byte[]` since the 1.0 playtest / world version
> `ChunkedSave` (1.0.7 decompile 122218/122233, 1.0.12 122299/122314; pre-1.0 build 21981559 stored a base64
> string at 103461/103473), and `ZDOExtraData.GetString` consults only `s_strings`, so on every 1.0.x build the
> count is always 0. Consequence: `RPC_AdminRemove` (SiteRegistry.cs:242-248) will remove a **stocked** stone at
> a distance instead of refusing, and its contents are deleted rather than dropped. Fix shape when picked up:
> read `GetByteArray(ZDOVars.s_items)` and fall back to `GetString` for a not-yet-converted world; a version
> bump would then be warranted. Unchanged by 1.0.12 either way.


> **Applied 2026-09-09 - AwayFromHome 1.0.9.** Everything in section 2 is done, in the shape recommended:
> `ZoneCompat.cs` (`FindSector(Vector2s, ring, distantRing, List<ZDO>)` =>
> `FindSectorObjects(sector, new SimulationDistance(ring, distantRing, classic: true), results)`;
> `ActiveArea` / `ActiveDistantArea` from `ZNet.instance.GetSyncedSimulationDistance()` with the
> `SimulationDistance.OriginalNear/OriginalFar` fallback), sector variables retyped to `Vector2s` in
> `ZoneAnchor.cs`, `SectorSubscription.cs`, `SiteCensus.cs`; the eight `FindSectorObjects` call sites in
> section 2.3 and the three distance-field reads in 2.4 replaced; `m_zones.ContainsKey` kept (publicized,
> read only); the 2.4 comments updated. The `Zone(Vector3)` helper from the report's sketch was not added -
> every call site already calls `ZoneSystem.GetZone` directly and that method only changed its return type.
>
> **Three breaks this report missed, all found by the compiler and fixed:**
> 1. `ZoneAnchor.cs:215` called the 2-argument `ZDOMan.FindObjects(zone, Scratch)`. On 1.0.7 the only
>    `FindObjects` is `private void FindObjects(Vector2s, List<ZDO>, HashSet<ZoneSystem.SectorIndex>)`
>    (decompile client 77458 / server 77317). Replaced with `ZoneCompat.FindSector(zone, 0, 0, Scratch)`:
>    with near 0 / far 0 / classic, `FindSectorObjects` runs exactly one `FindObjects` on the centre sector
>    (its ring loop is `for i = 1..Near` and its distant loop `for k = 1+Near..Total`, both empty) - the
>    same single-sector read, and the same call LetItGrow's anchor already made.
> 2. `Hoverable` gained `float GetHoverOffset()` (pre-1.0 it had only `GetHoverText`/`GetHoverName`).
>    `KeeperStoneHover : MonoBehaviour, Hoverable, Interactable` would not compile - and a 1.0.8 DLL fails
>    to load the type at runtime. Implemented as `=> 0f`, what every stock piece returns (the only consumer
>    is `Player`'s `m_maxInteractDistance + GetHoverOffset()`).
> 3. `Commands.cs` (`afh_diag`) indexed `PieceTable.m_availablePieces[i]`. On 1.0.7 that field is
>    `public readonly HashSet<Piece>` and the per-category lists moved to the private
>    `List<List<Piece>> m_availablePiecesByCategory` (decompile 71436/71439; publicized). The command now
>    reports the set's count/Contains and walks the by-category list. Diagnostics only.
>
> **Verified unchanged beyond section 4 (also touched by this mod):** `Terminal.ConsoleCommand(string,
> string, ConsoleEvent, bool isCheat, bool isNetwork, bool onlyServer, ...)` still accepts the three
> named bools `Commands.cs` passes (decompile 43092); `ZNetScene.CreateObjects(List<ZDO> currentNearObjects,
> List<ZDO> currentDistantObjects)` parameter names unchanged (both prefixes bind by name);
> `ZDOMan.CreateSyncList(ZDOPeer peer, List<ZDO> toSync)` unchanged on the server build (77162);
> `ZDOMan.ZDOPeer.ShouldSend(ZDO)`, `ZNetPeer.GetRefPos()`, `ZNet.GetReferencePosition()`,
> `ZDOMan.GetSessionID()`, `ZoneSystem.SpawnMode.Ghost` all present.
>
> **Overlap semantics re-read (the two `ZoneCompat.ActiveArea + Ring` tests):**
> - `ZoneAnchor.ZNetScene_CreateObjects_Prefix`: a Chebyshev (square) bound on "the site's ring touches
>   the reference position's near area"; when it holds the anchor stops appending and lets vanilla carry
>   the zones. On 1.0 vanilla's own near sweep (`FindSectorObjects(zone, GetSyncedSimulationDistance(), ...)`
>   in `ZNetScene.CreateObjects`) is a disc *inside* that square unless the player runs classic mode, so
>   the bound is conservative in the same direction as before, and the Priority.Last dedupe prefix still
>   guards any double listing. On a dedicated server the reference position is the server's own (world
>   origin), so this test only ever fires for sites near the map centre there.
> - `SectorSubscription.ZDOMan_CreateSyncList_Postfix`: same bound against the subscribing peer's reference
>   zone. Vanilla's per-peer sweep uses `peer.m_peer.m_simulationDistance`, which is min(peer request,
>   server setting) once negotiated but `(0,0)` before the peer's `RPC_RequestValidSimulationDistance`
>   lands (the field has no initialiser) - so the server's own synced value is used here, as instructed,
>   rather than the per-peer one. The subscription's distant band is now `ZoneCompat.ActiveDistantArea`.
> - Behaviour change in both: pre-1.0 `m_activeArea` was 1 in code (2 on the shipped prefab); the 1.0
>   default is 2 and player-configurable (`SimulationDistance.GetSimulationDistance(level)` gives Near =
>   1 at level 0, 2 at levels 1-2, 3-5+ above), so the back-off distance is `Near + Ring`. Recorded in
>   `HexiumDist/CHANGELOG.md`.
>
> **Evidence:**
> - `dotnet build AwayFromHome.csproj -c Release`: Build succeeded, 0 errors (post-build MakeDir/Copy
>   staged `HexiumDist/plugins/AwayFromHome.dll`, 6,449,664 bytes). `Vector2s(int,int)` ctor and short
>   x/y confirmed at assembly_utils.decompiled.cs:7521-7564; no int->short round-trips exist - every
>   sector is built from int loop locals through the ctor, and `Mathf.Abs(short - short)` is int math.
> - refcheck CLIENT (`Valheim/valheim_Data/Managed`): `checked 6655 references, 30 Harmony targets (0 dynamic)` - **RESULT: OK**.
> - refcheck SERVER (`Valheim dedicated server/valheim_server_Data/Managed`): `checked 6655 references, 30 Harmony targets (0 dynamic)` - **RESULT: OK**.
> - boot-check on the real 1.0.7 Linux dedicated server, profile `afh`, port 2610: **BOOTED after 25s**.
>   Logs: `~/valheim-testbed/profiles/afh/BepInEx/LogOutput.log` and `.../afh/server-console.log`.
>   Key lines: `Loading [AwayFromHome 1.0.9]`, `patched LifecyclePatch / ZoneAnchor / SectorSubscription /
>   InputFocusPatch / KeeperStoneRegistrationPatch / KeeperStoneLifecyclePatch / TerrainCompGuard /
>   SnapGuard / TraderRepair successfully` (all nine), `AwayFromHome v1.0.9 loaded successfully`,
>   `registered 'AFH_KeeperStone' (hash -143510365) in ZNetScene`, `added 'Keeper Stone' to the hammer's
>   build table`, `console commands ... registered`, `keeper started` / `keeper stopped`,
>   `Registered 'wubarrk.AwayFromHome ConfigSync' RPC`. No Harmony / Missing* / TypeLoad errors; the only
>   error lines are Unity's headless "video decode shader" noise, and the material/icon lines are the
>   mod's own documented no-graphics-device notes.
> - Off-game tests: none exist in this repo.
> - Version 1.0.8 -> 1.0.9 in `AwayFromHome.csproj`, `Plugin.cs`, `Configuration.cs` (ServerSync
>   `CurrentVersion`), `HexiumDist/manifest.json`; `HexiumDist/CHANGELOG.md` has the 1.0.9 entry;
>   `HANDOFF.md` has a pointer banner. Hex-folded `HexiumDist/AwayFromHome-v1.0.9.zip` (coordinator, 2026-09-09). Nothing uploaded, nothing committed.
>
> **Left open:** `MinimumRequiredVersion` stays 1.0.2 (a product call - no pre-1.0.9 build can load its
> `KeeperStoneHover` on 1.0.7 anyway, so raising it would only make the failure mode a clean "update
> your mod"). `libs-Tools/IMPLEMENTATIONS/ZoneAnchor.md` still shows the pre-1.0
> `FindSectorObjects(zone, ring, m_activeDistantArea, ...)` shapes (libs-Tools is shared/read-only for
> this lane). The `TraderRepair.cs` Watched-set follow-up noted in HANDOFF is untouched (not a 1.0 matter).

**Status: BROKEN on 1.0.7. Will not compile against the refreshed refs, and would not load if forced.**
Audited 2026-09-09 against `libs-Tools/1.0/DECOMPILED/` (client 1.0.7, build 25185596, network 39).

Every break is in the **zone / sector API**. Nothing else in this mod is affected: all 12 `ZDOVars`
it uses still exist, and every Harmony target still resolves (see "Verified safe" at the bottom).

---

## 1. What actually changed in the engine

> Note: `libs-Tools/VALHEIM-1.0-MIGRATION-FACTS.md` describes this change as a plain
> `Vector2i -> Vector2s` swap that pass-through bridges can absorb. **That is not what shipped.**
> On the release build the sector API also lost its two `int` distance parameters and its two
> public distance fields. Trust the decompile, not that table.

| Member | pre-1.0 (build 21981559) | 1.0.7 |
|---|---|---|
| `ZDOMan.FindSectorObjects` | `(Vector2i sector, int area, int distantArea, List<ZDO>, List<ZDO> = null)` | `(Vector2s sector, SimulationDistance, List<ZDO>, List<ZDO> = null)` |
| `ZoneSystem.m_activeArea` | `public int = 1` | **removed** |
| `ZoneSystem.m_activeDistantArea` | `public int = 1` | **removed** |
| `ZoneSystem.GetZone(Vector3)` | `-> Vector2i` | `-> Vector2s` |
| `ZoneSystem.GetZonePos` | `(Vector2i)` | `(Vector2s)` |
| `ZoneSystem.IsZoneLoaded` | `(Vector2i)` | `(Vector2s)` |
| `ZoneSystem.PokeLocalZone` | `public (Vector2i)` | `private (Vector2s)` |
| `ZoneSystem.IsZoneGenerated` | `private (Vector2i)` | `private (Vector2s)` |
| `ZoneSystem.SpawnZone` | `private (Vector2i, SpawnMode, out GameObject)` | `private (Vector2s, SpawnMode, out GameObject)` |
| `ZoneSystem.m_zones` | `private Dictionary<Vector2i, ZoneData>` | `private readonly Dictionary<Vector2s, ZoneData>` |

`Vector2i` still exists in `assembly_utils` — it just no longer types sectors. Do **not** delete it
blindly; `ScarecrowController`-style `m_gridPos` uses elsewhere in the codebase are still `Vector2i`.

### The new distance model

`m_activeArea`/`m_activeDistantArea` were replaced by a player-configurable simulation distance:

```csharp
public struct SimulationDistance {
    public int NearSimulationDistance  { get; }   // was m_activeArea
    public int FarSimulationDistance   { get; }   // was m_activeDistantArea
    public int TotalSimulationDistance { get; }   // Near + Far
    public bool IsClassic              { get; }   // true == pre-1.0 square-ring behaviour
    public static readonly SimulationDistance OriginalDistance = new SimulationDistance(2, 2, classic: true);
    public SimulationDistance(int near, int far, bool classic = false);
}
```

Live values: `ZoneSystem.instance.m_simulationDistance` (private field) and
`ZNet.instance.GetSyncedSimulationDistance()`. Vanilla's own near-object sweep builds
`new SimulationDistance(synced.NearSimulationDistance, 0, synced.IsClassic)` — i.e. near-only sweeps
pass `far = 0`, which is exactly the `distantArea: 0` this mod already passes everywhere except
`SectorSubscription`.

**`IsClassic` matters.** When false, `FindSectorObjects` filters each ring through
`ZoneSystem.ZonesWithinRadius(...)`, so the swept set is a disc, not the full square ring this mod's
`Ring` constant assumes. Passing `classic: true` reproduces the old square-ring semantics exactly and
is the correct choice for every call site here — all of them are "count/scan what is near this
anchor", not "match what the client is simulating".

---

## 2. Required edits, file by file

### 2.1 Add a compatibility shim (new file, `ZoneCompat.cs`)

Put the whole change behind one file so the 20-odd call sites stay readable:

```csharp
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    /// <summary>
    /// The 1.0 sector API in the shape this mod used pre-1.0. `Vector2s` replaced `Vector2i` for
    /// sectors and the (area, distantArea) int pair became a SimulationDistance struct; the two
    /// public ZoneSystem distance fields are gone entirely.
    /// `classic: true` is deliberate - it reproduces the pre-1.0 square-ring sweep. Without it
    /// FindSectorObjects filters to a disc and every ring count in this mod changes meaning.
    /// </summary>
    internal static class ZoneCompat
    {
        public static Vector2s Zone(Vector3 pos) => ZoneSystem.GetZone(pos);

        public static void FindSector(Vector2s sector, int ring, int distantRing, List<ZDO> results)
            => ZDOMan.instance.FindSectorObjects(
                   sector, new SimulationDistance(ring, distantRing, classic: true), results);

        /// <summary>Replaces the removed `ZoneSystem.m_activeArea`.</summary>
        public static int ActiveArea =>
            ZNet.instance != null ? ZNet.instance.GetSyncedSimulationDistance().NearSimulationDistance
                                  : SimulationDistance.OriginalNear;   // == 2

        /// <summary>Replaces the removed `ZoneSystem.m_activeDistantArea`.</summary>
        public static int ActiveDistantArea =>
            ZNet.instance != null ? ZNet.instance.GetSyncedSimulationDistance().FarSimulationDistance
                                  : SimulationDistance.OriginalFar;    // == 2
    }
}
```

> **Behaviour note, read before shipping:** pre-1.0 `m_activeArea` was **1**; `SimulationDistance.OriginalNear`
> is **2**, and the player can raise it further. Anywhere this mod added `m_activeArea` to a ring to compute an
> overlap (`ZoneAnchor.cs:182`, `SectorSubscription.cs:106`), the overlap now grows with the player's
> simulation-distance setting. That is the correct new semantics — the vanilla simulated area really is
> bigger — but it does change how far the mod backs off. Re-check the two overlap tests during soak.

### 2.2 `Vector2i` -> `Vector2s` at every sector site

Purely mechanical; `Vector2s` has the same `.x`/`.y` (as `short`) and a `(int,int)` constructor.

| File | Lines |
|---|---|
| `SiteCensus.cs` | 122, 134 |
| `ZoneAnchor.cs` | 89, 90, 123, 128, 180, 181 |
| `SectorSubscription.cs` | 104, 105, 120 (`new Vector2i(x, y)`), 154 |

Beware the loop bounds: `Vector2s.x/y` are `short`. Loops that build `new Vector2s(x, y)` from `int`
locals are fine (the ctor takes ints and casts), but do not assign a sector `.x` into an `int` and back
without noticing the narrowing.

### 2.3 `FindSectorObjects` — 8 call sites

Replace `ZDOMan.instance.FindSectorObjects(zone, ring, distant, list)` with
`ZoneCompat.FindSector(zone, ring, distant, list)`:

| File | Line | Current call |
|---|---|---|
| `KeeperSupply.cs` | 297 | `(GetZone(here), 1, 0, Scratch)` |
| `SiteCensus.cs` | 143 | `(centre, ring, 0, Scratch)` |
| `LivestockPin.cs` | 359, 446 | `(GetZone(pos), ring, 0, Scratch)` |
| `ProductionCatchUp.cs` | 81 | `(GetZone(pos), ring, 0, Scratch)` |
| `SiteTelemetry.cs` | 31 | `(GetZone(pos), ring, 0, Scratch)` |
| `OwnershipClaim.cs` | 77 | `(GetZone(pos), ring, 0, Scratch)` |
| `SectorSubscription.cs` | 132 | `(subZone, ZoneAnchor.Ring, ZoneSystem.instance.m_activeDistantArea, TempSectorZdos)` |

`SectorSubscription.cs:132` also needs `m_activeDistantArea` -> `ZoneCompat.ActiveDistantArea`.

### 2.4 The removed distance fields — 3 call sites

- `ZoneAnchor.cs:182` — `ZoneSystem.instance.m_activeArea + Ring` -> `ZoneCompat.ActiveArea + Ring`
- `SectorSubscription.cs:106` — same substitution
- `SectorSubscription.cs:132` — `m_activeDistantArea` -> `ZoneCompat.ActiveDistantArea`

Also update the three explanatory comments that name the old fields, or they will mislead the next
reader: `ZoneAnchor.cs:144`, `ZoneAnchor.cs:155`.

### 2.5 `ZoneAnchor.cs:266` — `m_zones.ContainsKey`

```csharp
return ZoneSystem.instance.m_zones.ContainsKey(zone);   // zone must now be Vector2s
```

The field is still there and still `Dictionary<K, ZoneData>`, so with the publicizer this keeps
working once `zone` is a `Vector2s`. Two caveats:

- It is now `readonly`. You only read it, so this is fine — but do not try to assign the field.
- The long comment block at `ZoneAnchor.cs:236-266` explaining `IsZoneLoaded` as
  `m_zones.ContainsKey(zone) && !m_loadingObjectsInZones.ContainsKey(zone)` **still holds** on 1.0
  (verified: `ZoneSystem.IsZoneLoaded(Vector2s)` is unchanged in body). Leave the reasoning, retype
  the signature.

### 2.6 `SectorSubscription.cs:121-122` and `ZoneAnchor.cs:128`

`IsZoneGenerated`, `SpawnZone` and `PokeLocalZone` all still exist with the same bodies and the same
parameter *count* — only `Vector2i` -> `Vector2s`. `PokeLocalZone` went from public to private, which
the `<Publicize>true</Publicize>` on the `assembly_valheim` reference already handles (this csproj
sets it, line 34). No reflection needed; just retype the argument.

---

## 3. Rebuild and verify

The csproj `HintPath`s already point at `..\libs-Tools\*.dll`, and that folder **is** the 1.0.7 client
set as of 2026-09-09 — no csproj edit is needed. Just rebuild:

```bash
dotnet build AwayFromHome.csproj -c Release
```

Then confirm no stale binding survived:

```bash
# should print nothing
grep -rnE "m_activeArea|m_activeDistantArea" *.cs | grep -v ZoneCompat | grep -vE ":[0-9]+: *//"
```

Runtime check: load into a 1.0.7 world, place a Keeper Stone, walk out of the zone and confirm
`SiteCensus` still reports the site and production still catches up. A `MissingMethodException` or
`MissingFieldException` at JIT of the *calling* method is the failure signature — the whole method dies,
and a `try/catch` inside it will not save you.

---

## 4. Verified safe — do not change these

Checked member-by-member against the 1.0.7 decompile:

- **All 12 `ZDOVars`** used here still exist: `s_bakeTimer`, `s_creator`, `s_creatorName`, `s_fuel`,
  `s_items`, `s_playerID`, `s_queued`, `s_startTime`, `s_tamed`, `s_tameLastFeeding`,
  `s_tameTimeLeft`, `s_TCData`.
- **`Piece.SetCreator`** gained a parameter (`long uid` -> `long uid, PlatformUserID platformUserID`),
  but there is still exactly one overload and this mod's postfix takes only `Piece __instance`, so the
  patch still resolves. No change needed.
- **`WearNTear.Destroy`** is `private void Destroy(HitData = null, bool = false)` on 1.0.7 — identical
  to pre-1.0. The publicizer covers `nameof(WearNTear.Destroy)`. Unchanged.
- **`TerrainComp`** `m_hmap`, `m_modifiedHeight`, `m_nview`, `Awake`, `Load` — all unchanged.
- **`SnapToGround`** `m_allSnappers`, `m_inList`, `Snap()`, `SnappAll()` — all unchanged.
- **`ZNet`** `Awake`, `Start`, `Shutdown`, `Disconnect`, `OnNewConnection`, `RPC_PeerInfo`,
  `ListContainsId`, `GetPeer(ZRpc)`, `m_onlineBackend` — all unchanged (ServerSync.cs is fine).
- **`ZNetScene.Awake`**, **`ZNetScene.CreateObjects(List<ZDO>, List<ZDO>)`**, **`ZDOMan.CreateSyncList`**,
  **`ObjectDB.Awake`/`CopyOtherDB`**, **`Chat.HasFocus`**, **`GameCamera.UpdateMouseCapture`**,
  **`Trader.Start`**, **`Player.PlacePiece`**, **`FejdStartup.ShowConnectError`**, **`ZRpc.HandlePackage`**
  — all unchanged.
- **`StringExtensionMethods.GetStableHashCode(string)`** is unchanged on the release build. The 2-arg
  playtest signature was reverted before ship, so no `GetStableHashCode` bridge is needed here.
