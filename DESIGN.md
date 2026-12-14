# Away From Home: design

Written 2026-12-13 for 1.0.19. Until then the mod had no design document: the store page (`README.src.md`) carried the promises,
and the release gate's design check (SSRG step 5, Order of Ops step 11) could not run. This file states those promises once, by
the store page's chapters, so `DESIGN-CHECK.tsv` can check each with evidence. Where this file and the store page disagree, the
code decides what is true today and both are corrected. IDs in `DESIGN-CHECK.tsv` follow these sections (`D2.3` = section 2, the
third promise). Older releases' promises that no rig checks yet are listed all the same: a promise nobody checked is
`not_assessed`, never dropped.

## 1. The keeper

1. A site is a placed Keeper Stone; a rotating keeper on the server visits one site at a time, claims it, holds it for
   `DwellSeconds`, and lets it go.
2. One full rotation takes at least `MinimumCycleSeconds`.
3. A site with more objects than `MaxObjectsPerSite` is counted without being loaded, refused, and re-counted every lap.
4. `MaxSitesPerPlayer` is enforced twice: the hammer refuses to place past it, and the server tends only that many per character.
5. A stone raised or knocked down counts within seconds: the player's game asks the server to look again, and the server finds it
   itself. (Until 1.0.19 a newly raised stone could take up to five minutes to count on a dedicated server.)

   **What a look costs, for admins.** The server's stone list comes from one scan of the whole world: it checks every saved object
   in the world (all 262,144 map sectors, a few hundred per frame), whatever the number of stones, so on a large, long-played server
   one scan is about a million checks spread over a second or so. The server scans on its own every `StoneScanIntervalSeconds`
   (300 by default); on top of that it looks again when a player asks, at most once every 10 seconds however often it is asked, and
   only for a player connected to it.

## 2. The Keeper Stone and its store

1. The stone is built with the hammer for the `KeeperStoneCost` the server sets (default 10 Mushroom, 10 Stone, 5 Surtling
   Core), and gives that cost back when taken down.
2. Looking at it shows where it stands, whether the keeper is there, who raised it, what its store holds, its leash, and how
   many producers it supplies.
3. **E** opens its store exactly like a chest. The store is saved on the stone, survives a restart, and is the same for everyone.
4. The store is `StoreWidth` columns by `StoreHeight` rows, 4 by 2 unless the server says otherwise, 1 to 8 each; both are
   synced and server-locked. (1.0.19)
5. Lowering `StoreWidth` never cuts a column off a stone that holds something in it: that stone stays as wide as its furthest
   stack until it is emptied; new or empty stones take the new width. Lowering `StoreHeight` keeps a stack in its row. (1.0.19)
6. A 1.0.18 client is refused by a 1.0.19 server, and the other way round (`MinimumRequiredVersion` 1.0.19). (1.0.19)
7. The prefab carries the store as an inactive child `AFH_Store` (the Wonderland contract), and a placed stone reuses it: one
   store per stone. (1.0.19)
8. Knocking the stone down spills its store on the ground, as a chest does; an empty stone never deletes itself.

## 3. It feeds the animals

1. A stocked stone puts ONE real serving on the ground when a tameable animal near it is hungry, and replaces it once eaten.
2. Nothing is served while a site is still loading.
3. The serving carries `afh_serving_of` (the stone's id hash), and a vacuum (Wonderland 1.13.1 and later) leaves it on the
   ground. (1.0.19)
4. `AutoFeed` turns feeding off.

## 4. It reloads the furnaces

1. Smelters, kilns, blast furnaces, windmills, spinning wheels and eitr refineries within `ProductionReachMeters` are reloaded
   from the store through vanilla's own add-ore and add-fuel paths.
2. Food an animal near the stone eats is kept for the animals while `AutoFeed` is on.
3. The feeder and the restocker read the store fresh before taking from it, so a stack another mod has just written into the
   stone is never saved over. (1.0.19)

## 5. The time an empty server stole

1. With `CreditOfflineProduction` on, a machine at a kept site is handed the real time since it was last tended, under
   vanilla's own one-hour cap.

## 6. A leash you can see

1. A stone's pen is a circle, a square or a rectangle centred on it; Shift+E opens the leash window, and the outline follows
   the sliders live.
2. Only the stone's owner or an admin may change a leash; the server checks it; `MaxLeashMeters` caps every pen, on read too.
3. A kept animal that strays outside the pen is walked back; a herd that lives wholly outside the leash is left be, and the
   stone shows a red line. (1.0.18)
4. A put-back animal lands on the stone's own floor. (1.0.18)

## 7. The admin panel

1. F7 opens a window, for admins only, listing every Keeper Stone on the server.
2. An admin may remove any stone; the server checks the admin list.
3. A stone with items in it is refused, with the count, and removable once empty. (Broken until 1.0.19: it always counted 0.)
4. The server takes the sender of an admin removal or a leash change from the connection the message came in on, never from the
   sender named inside it; a message naming someone else is dropped. (Until 1.0.19 a modified game could name an admin.)

## 8. Vanilla interop

1. On a server that runs Wonderland 1.13.1 or later, a matching item dropped near a stocked stone is vacuumed into its store,
   like any chest. (1.0.19)
2. Wonderland grows no rows on the stone, and a size change plus a restart loses nothing. (1.0.19)
3. With DvergrAllies, a fed working Dvergr is left to its job outside the pen; a hungry one is brought in to eat. (1.0.16)
4. With Wonderland 1.13.1 or later, the stone's store is a crafting and building source like any chest: crafting or building
   within 20 m of the station can use up food stocked for the animals. The store page says so. (1.0.19; the owner's "allow" on
   Wonderland's q02-stone-as-source, 2026-12-13)
