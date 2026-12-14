# AwayFromHome 1.0.19 decisions: verdicts

Round 1, 2026-12-13. Review page: https://claude.ai/artifact/GzCWZTwALNDsS9Q1oKMgSj (kit decisions page; collection `picks`).
Read back by worker W5 with `db_list` on the page's slug, 2026-12-13, and matching the coordinator's own read-back.
Tally: **4 approved, 0 to change, 0 rejected, 0 still open, of 4.** No notes.

| Card | Proposal | Verdict | Saved (page time) | Note | What was done |
|:--|:--|:--|:--|:--|:--|
| d01-shot-plan | the four README v4.1 shots (01 hero, 02 store 6 x 3, 03 leash window, 04 admin refusal), taken by client phase S at 1920x1080 | approve | 12/13/2026, 9:08:29 AM | "" | planned in screenshots/shots.json; taken in the client run through heavy.ps1, then put on their own shot review page before anything is recorded |
| d02-old-shot | move the approved 1.0.18 feature shot and its PICKS.md out of screenshots/ | approve | 12/13/2026, 9:08:34 AM | "" | moved unchanged (git mv, sha256 identical: c90a367f... png, a7c7f401... PICKS.md) to review-1.0.18/feature-shot/ |
| d03-design-doc | DESIGN.md + DESIGN-CHECK.tsv (34 claims) as AFH's design document | approve | 12/13/2026, 9:08:40 AM | "" | kept; a gap under hard rule 1, so built before the verdict (coordinator, 2026-12-13) |
| d04-two-player-rig | a two-player rig for AFH this release | approve | 12/13/2026, 9:08:43 AM | "" | built: tools/afh-autotest/run-mp.ps1 + src/Multiplayer.cs (M1-M8), chain step 9; run in the screen sitting through heavy.ps1 12G |

The saved records, as read back (one JSON object per card):

```
{"at":"12/13/2026, 9:08:29 AM","note":"","take":"d01-shot-plan","verdict":"approve"}
{"at":"12/13/2026, 9:08:34 AM","note":"","take":"d02-old-shot","verdict":"approve"}
{"at":"12/13/2026, 9:08:40 AM","note":"","take":"d03-design-doc","verdict":"approve"}
{"at":"12/13/2026, 9:08:43 AM","note":"","take":"d04-two-player-rig","verdict":"approve"}
```
