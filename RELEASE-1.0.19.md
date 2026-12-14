# Away from Home 1.0.19: the gate record (Order of Ops v1 steps 1-13)

Branch `fix/afh-1.0.19-store-vacuum-and-size` (from main `41b124d`), local only: nothing pushed, merged, published or uploaded.

## THE RELEASE: the gate on DLL 05cc6353, 2026-12-13

Every step below ran on the staged DLL **sha256 05cc635315d19d30043016c2507674cf66ef203300d67443599ad6183a4af071**, built from
commit `baf00ec` and staged in `dcd650a`. The hash is reproducible: two builds of `baf00ec` (in place, and from a clean
`git archive`) give it, and the line endings are pinned (`.gitattributes`, `4f077f7`; chain step 1a). Chain
`chains/chain-20261213-190225`, run back to back, a FAIL stopping it: **every step that ran passed.**

| Step | Verdict line | Where it comes from |
|:--|:--|:--|
| 1a line endings | PASS, 175 tracked files; 0 wrong | chain-20261213-190225 |
| 1 build, Release, `-warnaserror` | PASS (exit 0), 0 Warning(s), 0 Error(s) | chain-20261213-190225 |
| 2 reference check, client and dedicated server | PASS (exit 0), 7946 references and 35 Harmony targets each, RESULT: OK | chain-20261213-190225 |
| 3 translations; offline store checks | PASS, `check_translations: 0 failed of 3663 checks`; `VERDICT: PASS (0 failed of 19 checks)` | chain-20261213-190225 |
| 4 stage the DLL and PDB | PASS, DLL sha256 05cc6353…, staged and offline-checked the same, pinned to 05cc6353: the same build | chain-20261213-190225 |
| 5 build the drivers (store, DvergrAllies joint, client) | PASS, 3 of 3, 0 warnings, 0 errors each | chain-20261213-190225 |
| 6 server smoke with the store driver | `VERDICT: PASS (0 failed, 0 not assessed of 65 checks; ready=True)`; then, for the four design rows (driver `c056c40`), K7, K7b, X6, X6b PASS in run server-20261213-193258, whose `VERDICT: NOT ASSESSED (0 failed, 1 not assessed of 61 checks)` is its random world's ("K0 three far meadow sites for the keeper :: found 2 of 3"): K1-K6b re-judged as carried from 190246 (the same DLL, the same KeeperLaps code; the coordinator, 2026-12-13) | runs server-20261213-190246 and server-20261213-193258 |
| 7a Wonderland joint (Wonderland 1.13.1, `8bcf05b9…`) | `VERDICT: PASS (14 pass, 0 fail, 0 not assessed of 14 checks)`, JP and JR2 included | run wl-joint-20261213-190729 |
| 7b DvergrAllies 1.1.0 joint, pinned seed `Lw0bL8sMiF` | `VERDICT: PASS (16 pass, 0 fail, 0 not assessed of 16 checks)`; K0 "held after 7.2 s of the 240 s budget (earlier: 4 s in 20261213-134454 on 1.0.18, 4 s in 20261213-140904 on ec3eb8f1)"; K5 "most wood seen in the chest: 35 (V1 20, V2 35); trees felled 3/3" | run runs/20261213-190959 |
| 8 client autotest, 1920 x 1080 | CARRIED: `VERDICT: PASS (72 pass, 0 fail, 0 skipped of 72 checks; 0 error lines)` on 8066ca36, all phases, U13 by the real pointer, U14/U14b by the sentinel (see "Carried" below) | run 20261213-174101 (r2h) |
| 9 two-player test | `VERDICT: PASS (32 pass, 0 fail of 32 checks; 0 AwayFromHome error lines across session 1 and the server)`; M1-M10: M9-M9c the F7 window on the server's answer, M10 a 1.0.19 client refused by a 1.0.18 server ("Incompatible version Away From Home may not be higher than version 1.0.18. You have version 1.0.19.") | run autotest-awayfromhome-mp/runs/20261213-193659 (first run 20261213-191814, 22 of 22, M1-M8) |
| 10 pictures | the owner's verdicts read back from the round-2 page: 5 approve, 0 change, 0 retake, 1 with no verdict (hero take B, not used) of 6; each shot carries `rebuilt_ok` (identity bytes plus three changes, none in frame) | `review-1.0.19/round2/PICKS.md`; `screenshots/shots.json` |
| 11 design check | `37 claims - 37 pass, 0 broken, 0 missing, 0 not assessed` (exit 0), evidence from 11 results files and the smoke log; the four rows that had no check (D1.4, D2.6, D6.2, D7.1) got one (the owner: "Block, add the checks") | `DESIGN-CHECK.tsv` |
| 12 fold, then the hash check | fold exit 0: forge 5 of 5 shots, shot build match 5 of 5, store texts 3 of 3, PDB match (id 5664eae2-7966-4f61-9d71-51e9d3930a3f); `PASS step 12: the zip's DLL is the staged and tested DLL` (zip 05cc635315d1, staged 05cc635315d1) | chain-20261213-190225 |
| 13 upgrade case, server side, on the shipped zip | `VERDICT: PASS (9 pass, 0 fail, 0 not assessed of 9 checks)` | run upgrade-runs/20261213-192051 |

### The package that ships (the zip that was tested; never refold it)

- `HexiumDist/AwayFromHome-v1.0.19.zip`, 6,564,281 bytes, sha256 **a3af68a10eaff1eb3121bfd776aec21bf9bdfd07b77399b5f7a4b6e7e6c31b47**.
- 7 entries (manifest.json, icon.png, README.md, CHANGELOG.md, LICENSE.md, plugins/AwayFromHome.dll, plugins/AwayFromHome.pdb), every one
  stamped 2026-12-13 19:20:42, local time (the owner's ruling: "The build time"). The DLL inside hashes to
  05cc635315d19d30043016c2507674cf66ef203300d67443599ad6183a4af071; the DLL was not rebuilt after the fold.

### The upgrade case on that zip (run upgrade-runs/20261213-192051)

The published 1.0.18 zip installed, started, stopped; the 1.0.19 zip's files put over it with BepInEx's cache kept; started again.
- Real: `PASS S3 server, the new zip's DLL lands with its own build-time stamp, not the old DLL's write time  old 1980-01-01 05:00:00Z, new 2026-12-14 00:20:42Z`;
  `PASS S4 server, second start over the kept cache: BepInEx reports AwayFromHome 1.0.19  BepInEx '1.0.19'`;
  `PASS S5 server, second start: the mod's own line says v1.0.19 loaded  code '1.0.19'`.
- Control: `PASS S6 server, control: with the old write time the kept cache wins and BepInEx reports the stale 1.0.18 while the code is 1.0.19 (the case can fail)  BepInEx '1.0.18', code '1.0.19'`.
- The rig: registry put back; the real game data (337 files) byte-identical before and after; 0 Valheim processes left.

### Carried (the owner's rule, 2026-12-13: "Only what the fix touches")

Each carried run is named with the DLL it ran on and the diff to 05cc6353. The diff since 8066ca36 is: the line-ending pin (72
identity bytes: PE timestamp 4, debug directory 4, PDB id 16, PDB checksum 32, MVID 16; no IL), KeeperSupply's hand-over
(`RPC_AddOre`'s second argument, the guard and its warning text), and ProductionCatchUp's clamp, repair and per-station try.
- **Client run** `20261213-174101` (r2h) on 8066ca36, 72 of 72 (with r2g `20261213-162823`, 69 of 71, its two non-passes U13 and U14
  rerun in r2h). Not reached by the diff: its one station (U17's smelter) gets a store of Wood and Stone, which a smelter does not
  take, so the hand-over never runs; no keeper visit there reaches a site with a station, so the credit finds none.
- **The Keeper Stone craft phase (Q)**, W4's `autotest-alice/runs/20261213-161339`, 51 of 51 on 8066ca36. The phase places two
  stones and no station; its server log has no supply or `RPC_AddOre` line (the coordinator's read).
- **The five shots**, taken on 8066ca36, each with `rebuilt_ok` naming the four changes (no station, restocking or catch-up in frame).
- **Smoke K1-K6b** (the keeper laps), from server-20261213-190246 on 05cc6353 itself, 65 of 65. The driver's diff since (`c056c40`) is
  K7/K7b (a new step before the forged-sender checks) and X6/X6b (after X5); neither touches the keeper laps. The re-run 193258 could
  not reach them: its random world had 2 of 3 far meadow sites.

### NOT ASSESSED

- **Design rows:** none (37 of 37 pass). The four that had no check got one in `c056c40`, the DLL unchanged: D1.4 (smoke K7, K7b),
  D2.6 (run-mp M10), D6.2 (smoke X6, X6b), D7.1 (run-mp M9, M9b, M9c).
- **Shot frames** by machine: 5 of 5 attested; the owner approved each on the round-2 page.
- **Shot addresses**: pinned to tag v1.0.19, checked by `--check-shots-live` only after the tag is pushed.
- **Badges** (`--check-badges`) and **Thunderstore's renderer**: not run; both before an upload, without refolding.
- **Upgrade case, client side**: both sides load the same BepInEx.dll (BepInExPack_Valheim 5.4.2360, sha256 `18caffd2…`) and the
  same cache code; the server side showed the mechanism, its control included.
- **The Hexium installer and r2modman**: whether they keep the zip's entry times (Gale writes the time it extracted).

## Fixes found by the release's own tests (2026-12-13), each shipping in 1.0.18 or earlier

- **The restocker lost every item it handed to a station.** `RPC_AddOre` was sent with one argument; the game registers
  `<string, bool>` (Decompiled_1.0.32 Smelter.cs:115/:225/:277; already so in 1.0.31), so the owner's handler threw after the ore had
  left the store. Since 1.0.0 (`45fa8cf`). Fixed in `e7d7b29` with a guard on ore and fuel (a copy goes back on any failure, never
  a re-send); smoke P0, P1-P5, P5b. libs-Tools `VANILLA-PIECE-INTEROP-FACTS.md` marked stale beside its old snippet.
- **The offline catch-up could stop a station for good on a young world.** The rewind of `s_startTime` (ProductionCatchUp.cs) could
  go below 0 against the world's clock (ZNet.cs:2812-2815); vanilla's `GetDeltaTime` then threw on every update (Smelter.cs:377,
  before the reset at :379). Since 1.0.0. Fixed in `0b06fd8` (clamp, repair of a negative or future start time, a try per station);
  smoke K6 (read in the credit's own frame), K6y, K6r, K6b.
- **A failed hand-over said nothing useful** ("Exception has been thrown by the target of an invocation"): the guard now gives the
  innermost cause (`baf00ec`).
- **A closed window's tooltip showed in the next one** (IMGUI's `GUI.tooltip` is one global string). Since 1.0.16 (`f959eff`). Fixed in
  `f164d54`; client U13, U14, U14b. Menus schema v2.2 rule 7 written from it.
- **The leash outline did not follow the sliders while the player looked at the stone.** Since 1.0.0. Fixed in `eea3345`; client U16, U16b.
- **On a dedicated server a raised or knocked-down stone counted only at the next 300 s scan.** Since 1.0.0. Fixed in `09350de` and
  `bdbf5c4` (requests from a connected player's own connection, coalesced, at most one forced scan per 10 s); smoke K0, K0b, K0c;
  two-player M7.
- **The admin removal and the leash change trusted the sender id inside the routed message.** Since 1.0.0. Fixed in `bdbf5c4`; smoke
  X1-X5; with Wonderland, JP and JR2.
- **The DLL depended on the working copy's line endings**, so a clean checkout could not rebuild the tested DLL. Pinned in `4f077f7`.

## Record lines (accepted by the coordinator, 2026-12-13)

- **K5 on a pinned seed.** 1.0.18 (published `1141d81a…`): 20 wood (run `20261213-134454`); 1.0.19 on ec3eb8f1: 20 wood
  (`20261213-140904`); 1.0.19 on 05cc6353: 35 wood (`20261213-190959`). One run per version: variance, not a shown difference.
- **Stop-game proof.** `tools/stop-game.ps1` (`7913b7d`) is shared by all five runners; every runner in this gate reported "(0 left)".
- **Fold stamp.** Since `42e9dcb` every zip entry carries the build time, taken once per fold (the owner: "The build time").
- **Follow-ups for the next release** (STATUS.md): pin the server smoke's world seed, as the joint's is; `run-autotest.ps1 -Only U`
  is not honoured by the driver.
- **Rig faults found and fixed on the way** (no mod change): the smoke's source-age check counted store files (`b8faa50`), K2 required a
  phase set in the same frame as the next (KeeperManager.cs:479/:519), K4's cap ignored site C's own count, P5's first site never
  loaded, and `run-autotest.ps1 -Only U` is not honoured by the driver (every phase ran; noted, not fixed).

---

## HISTORY: earlier builds of 1.0.19 (superseded; none ships)

A result counts only for the DLL it ran on.
- **ec3eb8f1** (2026-12-13, morning): chain `chain-20261213-094940`; smoke `server-20261213-100834` 35 of 35; Wonderland joint
  `wl-joint-20261213-110745` 12 of 12; DvergrAllies joint `20261213-140904` 14 of 14; client `20261213-134137` 63 of 63.
- **2b51605c** (the tooltip fix): client `20261213-144803`, U13 PASS.
- **8066ca36** (tooltip, outline, rescan, sender): client r2e/r2f/r2g and r2h (`20261213-174101`, 72 of 72); the shots were taken on it.
- **721aa3f8** (the line-ending pin): chain `chain-20261213-175946` steps 1a-5 PASS; step 6 refused to start (the store-file age check).
- **7e14e697 / 2e194750** (the hand-over fix): smoke `server-20261213-180524` found the lost ore (5 of 59 failed);
  `server-20261213-182729` showed it fixed and found the catch-up fault (2 failed, 1 not assessed of 61).
- **5afb3688** (the catch-up fix): smoke `server-20261213-184549` 2 failed of 65, both the rig's (the guard's wrapped message, K4's cap).
