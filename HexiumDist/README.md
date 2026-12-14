<!-- README schema v3 -->
<!-- README schema v3.1 -->
<!-- README schema v4 -->
<!-- README schema v4.1 -->
# 🏡 AwayFromHome

![ᚱ AWAYFROMHOME · YOUR PLACES KEEP LIVING](https://img.shields.io/badge/AWAYFROMHOME-YOUR_PLACES_KEEP_LIVING-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNEwzIDdMOCAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYmVhNDhhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)
![VERSION · 1.0.19](https://img.shields.io/badge/VERSION-1.0.19-8b1e1e?style=for-the-badge&labelColor=1b1b1b)
![SERVER & CLIENT · INSTALL ON BOTH](https://img.shields.io/badge/SERVER_%26_CLIENT-INSTALL_ON_BOTH-1f4e79?style=for-the-badge&labelColor=1b1b1b)

| 📦 **8 slots** | 🐗 **12 m** | 🔥 **24 m** | 🌙 **Nobody online** |
|:-:|:-:|:-:|:-:|
| of food, ore and coal (the server sets the size) | leash a new stone draws | its reach for furnaces | and the place still lives |

> *"A farm is not its walls, Viking. A farm is whoever fills the trough while you are three fjords away."*

### Raise a Keeper Stone, walk away, and that place keeps living.

Put a **Keeper Stone** in the middle of a pen, a smelting yard or a workshop. A rotating keeper visits it on your behalf: it claims the ground, holds it long enough for real progress to land, and lets go again. Boars tame. Wolves breed. Kilns burn down their ore. You are somewhere else in the same world, doing as you please.

The stone is not a signpost. It is the middle of the pen. It holds **8 slots** of supplies (or as many as the server sets), **puts food out** when the animals are hungry, **reloads your furnaces**, and draws the **leash** your livestock are kept inside, which you set yourself by looking at the stone and dragging a slider.

![A mushroom-capped Keeper Stone in the middle of four tamed boars, its round leash outline on the grass](https://raw.githubusercontent.com/RGlabs84/AwayFromHome/v1.0.19/screenshots/01-hero.jpg)

*Raise a Keeper Stone in the middle of the pen, walk away, and the pen keeps living.*

---

![ᛞ NEW IN 1.0.19 · A STORE THE SERVER SIZES](https://img.shields.io/badge/NEW_IN_1.0.19-A_STORE_THE_SERVER_SIZES-8b1e1e?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAyVjEyTDkgMlYxMkwxIDIiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2JmODM4MyIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)

**The Keeper Stone's store is now the server's to size, and Wonderland's vacuum fills it like any chest.**

| What | Now |
|---|---|
| **The store's size** | set by the server: `StoreWidth` columns by `StoreHeight` rows, 4 by 2 unless the server says otherwise, 1 to 8 each. Restart the server after changing it. A stone never loses a column it holds something in: it stays that wide until it is emptied |
| **Wonderland's vacuum** (1.13.1 and later) | tops up a stocked stone like any other chest. The serving the stone puts out for the animals is left on the ground for them |
| **Crafting and building with Wonderland** (1.13.1 and later) | the stone's store is a source like any chest: crafting or building within 20 m of the station can use up food you stocked for the animals |
| **Removing a stocked stone from the admin panel** | refused, as the panel always said. It said "empty it first", but it let a stocked stone be deleted with everything in it |

![A Keeper Stone's store open at six columns by three rows, a full row of food and a column of ore](https://raw.githubusercontent.com/RGlabs84/AwayFromHome/v1.0.19/screenshots/02-store-size.jpg)

*A store the server set to 6 by 3, open like any chest.*

🔹 **Update the server and every client together:** a 1.0.18 player is refused by a 1.0.19 server, because an older copy would cut the extra columns off a wider store · 🔹 **Without Wonderland** nothing changes but the size and the admin panel's guard

---
![ᚾ BEFORE YOU INSTALL · READ THIS](https://img.shields.io/badge/BEFORE_YOU_INSTALL-READ_THIS-b8860b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxVjEzTTIgNUw4IDkiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2Q3YmM3OCIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)

| | If… | Then… |
|---|---|---|
| 🛑 | you play on a **dedicated server** | install AwayFromHome **on the server as well as every client**. The Keeper Stone is a new build piece, and a Valheim server **permanently deletes** an object it cannot resolve: a server without the mod silently destroys every stone and everything stored in it. |
| 🤝 | you **update** | update the server and every client together. From 1.0.17 this is enforced: an older copy and a newer one do not join each other. |
| 📦 | you change `StoreWidth` or `StoreHeight` | restart the server. Wonderland reads each chest's size once, when the server starts. |
| 🔥 | you ever turn `BlastFurnaceAcceptsAllOres` off, or remove the mod | empty your blast furnaces first. Vanilla cannot name an ore it has no recipe for, so anything left queued is discarded, not dropped. |
| 🐗 | you run **PetPantry** | pick one feeder: leave the stone's slots empty, or remove PetPantry. Running both only costs you food. |
| ⏳ | you are the **admin** | keep a full rotation of every stone under about **55 minutes**, or furnaces start losing production between visits. `MaxSitesPerPlayer` is the dial. |

---

![ᛉ I · THE KEEPER STONE](https://img.shields.io/badge/I-THE_KEEPER_STONE-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxM1YxTTUgNkwxIDJNNSA2TDkgMiIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYmVhNDhhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**You build the site. The stone is the whole interface.**

| You | It |
|---|---|
| **Build it** with the hammer (**Crafting** tab, no crafting station needed) | 10 Mushrooms, 10 Stone, 5 Surtling Cores unless the server set another cost, all back when you take it down |
| **Look at it** | says where it stands, whether the keeper is there now, who raised it, what is in its slots, its leash, and how many furnaces it keeps stocked |
| **E** | opens its store, exactly like a chest: **8 slots**, or the size the server set |
| **Shift+E** | sets its leash, with the outline drawn live on the ground |
| **Knock it down** | the site leaves the rotation; whatever was in the slots spills on the ground, as from a chest |

<details>
<summary>📖 <b>Read the saga</b> — the relic, and how its slots behave</summary>

Three broad caps erupt from a strapped, iron-banded stalk, and something under the fungus breathes a slow blue pulse. It is an ugly relic and it was never meant to be otherwise: a burial-chamber mushroom lashed to cold iron by somebody's grandmother, planted in the mud, left to watch the herd.

**Put it in the middle of the pen**, not off at the gate. Everything the stone does is measured from where it stands: the food comes out at its feet, the furnaces it reloads are measured from it, and the leash is drawn around it. No crafting station is needed on purpose: the stone belongs at the far-flung outpost, not only where you already live.

**The slots.** Food in one half, ore and coal in the other, and one stone runs a whole yard. The contents are stored on the stone, so they save with it, survive a server restart, and are the same slots for everyone. An empty stone is a normal resting state; it never deletes itself. **The slots open for anyone who can walk up to the stone**, like an unlocked chest (or as your ward decides, if the stone stands inside one). Only the leash is kept to the stone's owner and to admins.

**With Wonderland 1.13.1 or later on the server, the store is also a crafting and building source**, like any chest: a workbench, cauldron or build within 20 m of the station can take from it, and that includes food you stocked for the animals. Keep the pen's food in a stone away from your crafting stations if you want it left for them.

There is no menu for a regular player, and none is needed. Admins get a panel on **F7** (chapter VII).

</details>

---

![ᚢ II · IT FEEDS YOUR ANIMALS](https://img.shields.io/badge/II-IT_FEEDS_YOUR_ANIMALS-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMiAxM1YxTDggNVYxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYmVhNDhhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**Valheim only tames and breeds a fed animal. So the stone carries the food.**

| Feeding | How |
|---|---|
| 🥕 **One real serving on the ground** | in front of the stone, replaced once it has been eaten |
| 🍽️ **Only when something is hungry** | it checks the kept animals inside the leash and spends nothing on a full pen |
| 🐺 **Only food that animal eats** | no carrots in front of a wolf |
| ⏸️ **Never while the site is loading** | the animals are held still then, and food would only rot |
| 📏 **A longer reach for the animals** | kept animals inside the leash can find a serving anywhere in the pen |

<details>
<summary>📖 <b>Read the saga</b> — why the food goes on the ground</summary>

**Here is the honest part, because it changes what you will see.** Valheim's animals find food exactly one way: they look for an item lying on the ground near them. No creature eats out of a container; an animal can stand pressed against a chest full of carrots and starve. So the stone puts **one real serving on the ground** and replaces it once eaten. From your side, that is the feature: the animals walk up to the stone and eat what is in it. Underneath, it is the same act a smelter performs when it drops an iron bar, so the serving stacks, saves and despawns like any dropped item.

A serving nobody present can eat is released rather than left to block the pen. While the stone is feeding, kept animals inside the leash have their **food-search range widened**: Valheim's own is 5 m, measured from the animal, so without it most of a pen would never notice the serving. It is set on the live creature only, never saved, and reverts by itself when the area unloads.

**When it runs:** the stone can only serve while its site is loaded; when you are away, that means **during the keeper's visit**. Feeding is paced by the rotation, as taming is. It is not a continuous trough.

Turn it off with `AutoFeed`, or just leave the slots empty.

</details>

---

![ᚲ III · IT RELOADS YOUR FURNACES](https://img.shields.io/badge/III-IT_RELOADS_YOUR_FURNACES-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNOCAyTDMgN0w4IDEyIiBmaWxsPSJub25lIiBzdHJva2U9IiNiZWE0OGEiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**Ore into the hopper, coal onto the fire, from the stone's own slots.**

| Restocking | How |
|---|---|
| 🔥 **What it reloads** | smelters, charcoal kilns, blast furnaces, windmills, spinning wheels and eitr refineries near the stone |
| ✋ **The same path your hand walks** | it asks the furnace first, then takes the item, then uses the game's own add-ore and add-fuel; a furnace that would refuse you refuses the stone |
| 🌾 **The pen's dinner stays the pen's** | barley a lox would eat never goes into the windmill, flax into the spinning wheel |
| ⚖️ **Fair shares** | a few units per furnace per pass, in turn, so the near kiln doesn't swallow everything |
| 📏 **Its reach** | `ProductionReachMeters`, 24 m by default: an arm's reach for a workshop, not tied to the leash |
| 🧺 **The bars** | land on the ground, as in vanilla. Keep a workbench or a fire by the furnaces: the game clears an item left on the ground for an hour outside a base when nobody is near |

<details>
<summary>📖 <b>Read the saga</b> — why it matters, and what it deliberately leaves alone</summary>

A furnace the keeper hands time back to (chapter IV) burns through its load while nobody is there, and then stops, because nobody is there to reload it. A full hopper is about seventeen minutes of a rotation that can run for days.

Nothing is created and nothing skips a check. And because it calls the game's own hopper actions from the outside, another mod's changes to those still run.

**Food and fuel side by side.** Anything a tameable creature near the stone eats is kept for it. Turn `AutoFeed` off and that reservation lifts: a stone that doesn't feed animals is a pure supply depot.

**Not covered, and said plainly:** fermenters and fireplaces. A fermenter is single-shot and measured in in-game *days*; a fireplace going out is a lighting choice, not production. **Collecting the output** isn't built either: vanilla drops finished bars on the ground, which is why a base nearby matters.

**One furnace for every ore.** A Keeper Stone tends a fixed ring, and every piece inside it is more to load, claim and settle on every visit, so a smelter kept only for the early ores is paid for on every lap. The blast furnace takes them all. It takes effect on world load: the ore list is copied once, so furnaces already standing in a loaded zone keep their list until the zone comes back.

Turn restocking off with `RestockProduction`, or set the reach to 0.

</details>

---

![ᛁ IV · THE TIME AN EMPTY SERVER STOLE](https://img.shields.io/badge/IV-THE_TIME_AN_EMPTY_SERVER_STOLE-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxVjEzIiBmaWxsPSJub25lIiBzdHJva2U9IiNiZWE0OGEiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**An empty dedicated server stops its clock. Your furnaces get that time back.**

| The clock | What happens |
|---|---|
| ⏳ **The rule nobody tells you** | with nobody connected, a dedicated server's world clock stands still, so no smelter, kiln, blast furnace, windmill or spinning wheel moves a second |
| 🔧 **What the keeper does** | hands each machine the real time the frozen clock owed it; the game's own production code spends it, under its own rules |
| 🌙 **What it leaves alone** | everything else: day and night, crops, fermenters and beehives still stand still on an empty server, as Valheim intends |

<details>
<summary>📖 <b>Read the saga</b> — the 55-minute number</summary>

Ownership alone was never going to be enough: on an empty server, no machine advances, no matter who owns it or how long anything holds the site. So each one is given the elapsed time it was owed, and nothing global is touched.

**The number that shapes the rotation:** a vanilla furnace only ever catches up **1 hour** of backlog per gap. Leave a kiln two hours between visits and the first hour is gone for good. The keeper knows this and warns in the log if your stones would make a full rotation slower than that. **Keep the full cycle under about 55 minutes.**

Turn it off with `CreditOfflineProduction` for strictly vanilla timing, and accept production that stops dead whenever the server is empty. It does nothing while players are online, where the clock runs normally.

</details>

---

![ᛜ V · A LEASH YOU CAN SEE](https://img.shields.io/badge/V-A_LEASH_YOU_CAN_SEE-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxTDkgN0w1IDEzTDEgN1oiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2JlYTQ4YSIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)

**One outline for the whole pen, centred on the stone. Stray past it and the keeper walks the animal back.**

| You | It |
|---|---|
| **Look at the stone** | the outline is drawn on the ground, following the hills |
| **Shift+E** | sliders open, and the outline follows them live while you drag |
| **Pick a shape** | **circle** (a radius), **square** (a side) or **rectangle** (width and depth); both boxes **rotate**, to sit square with your fence |
| **Walk out along your fence** | check the outline sits where you think before you apply |
| **Escape**, or walk well clear | closes it |

![The leash window beside a mushroom-capped Keeper Stone, its square outline drawn on the grass](https://raw.githubusercontent.com/RGlabs84/AwayFromHome/v1.0.19/screenshots/03-leash-window.jpg)

*The leash window: pick a shape and drag the sliders, and the outline follows live.*

**A stone away from its pen leaves the herd be.** If every animal on a stone's leash lives outside it, the keeper walks none of them back, and the stone says so in red when you look at it: move the stone into their pen, or widen the leash.

![A mushroom-capped Keeper Stone whose readout warns in red that all its animals live outside the leash](https://raw.githubusercontent.com/RGlabs84/AwayFromHome/v1.0.19/screenshots/04-stone-away-from-pen.jpg)

*A stone away from its pen leaves the herd be, and says so in red.*

<details>
<summary>📖 <b>Read the saga</b> — why a leash at all, and who sets its limits</summary>

**Why.** A site the keeper holds has no player in it. Creature AI still runs, but with nobody to orient on, animals wander and lean on fences for minutes until they push through; drifts of 80–100 m in one visit were measured on a live server. Nothing is per-animal and nothing is remembered: walk your boars to a new pen and there is no command to run.

**Strays are put back near the stone**, not at the edge: where the food is, so a returned animal has a reason to stay. If the middle is crowded it takes the nearest clear spot inside the pen, never one outside it, and never inside another animal. An animal leaning on its own fence isn't yanked back: it has to be clearly past the line first. Penned animals are also held still while their site loads, so none walks off over ground whose fence isn't built yet.

**Each stone carries its own leash; the server sets the ceiling.** `LivestockLeashMeters` is the radius a new stone starts with. `MaxLeashMeters` is the most any player may set, applied when read as well as when written, so lowering it reins in every standing stone at once. Only the stone's owner or an admin may change a leash, checked on the server.

> ⚠️ `MaxLeashMeters` is distance **from the stone**, so it caps each half of a box. A cap of 40 allows a pen 80 m across, whose *corner* is about 57 m out, on purpose, so the size you set and the pen you get are the same numbers.

</details>

---

![ᛒ VI · A RANCH THAT KEEPS LIVING](https://img.shields.io/badge/VI-A_RANCH_THAT_KEEPS_LIVING-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxVjEzTTMgMUw4IDRMMyA3TDggMTBMMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYmVhNDhhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**The server does the tending, for everyone, whether you are logged in or not.**

| The keeper | What it means |
|---|---|
| 🐴 **Taming, love, births, hatching, growing up** | all keep going at a kept site |
| 🤝 **Polite** | never takes anything a real player owns; a player who walks up takes the pen straight back |
| 🕊️ **No fake player** | nothing pretends you are there, so wild creatures never start spawning at a kept site |
| 🧱 **Waits for the ground** | never builds a site on terrain that hasn't finished loading, and never creates ground nobody has explored; a site that isn't ready is simply retried next lap |
| 🧙 **Traders stay on their feet** | Haldor, Hildir and the Bog Witch are no longer sunk under their own huts, even one already buried on your world |
| 🌱 **Crops are left alone** | plants, fermenters and beehives keep their own time, so the keeper spends nothing on them |

<details>
<summary>📖 <b>Read the saga</b> — how the keeper works</summary>

Every animal behaviour in Valheim is a repeating loop that runs only where some game owns that creature. Walk away from a pen and nobody owns it, so it freezes. The keeper's whole job is claiming that ownership on your behalf: never from a real player, never fighting another keeper for it.

**The server does all of it**, for every standing stone, whoever raised it. Clients don't run a rotation of their own (two keepers reaching for the same objects means neither holds them); a client stands down and says so once in the log.

**It waits for ground before it builds on it.** A site's zones come up a few per second. The keeper offers the game only the zones that are ready, one at a time, and before it claims anything it counts the pieces you built against what the stone remembers being there. If they don't match, it skips that pass rather than risk an animal falling through unfinished ground. Nothing is lost.

**One site is held at a time**, which is why `MaxSitesPerPlayer` exists: every extra stone lengthens the rotation for everyone on the server. `MaxObjectsPerSite` is the hard guard: a site with more objects than that is counted without loading it, refused, and re-counted every lap, so a runaway field can't eat the server's memory.

**Traders.** Haldor, Hildir and the Bog Witch each get one chance to find the ground when they load, and loading world away from a player makes that easy to miss. Fixed four ways: the keeper never creates ground nobody has explored (creating it can knock down a trader who happens to be loading elsewhere at that moment), the ground is finished before they stand on it, a trader who isn't ready keeps their place in line, and a short watch after they load lifts one who sank anyway. It only ever lifts a trader *below* the ground, never one on a platform or floor. Turn the watch off with `RepairSunkenTraders`.

**Ownership** is the same character identity the game writes into every piece you build, and it survives reconnects, restarts and reloads. One honest caveat: it belongs to a **character**, not an account, so two characters on one Steam account are two owners.

**The site list is never stored anywhere.** The server asks the world which Keeper Stones are standing, so there is no file to corrupt, and a stone lost to a raid stops being a site the moment it falls.

</details>

---

![ᛏ VII · THE ADMIN PANEL](https://img.shields.io/badge/VII-THE_ADMIN_PANEL-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxM1YxTTEgNUw1IDFMOSA1IiBmaWxsPSJub25lIiBzdHJva2U9IiNiZWE0OGEiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**Every Keeper Stone on the server, in one window, on F7.**

| The panel | What it does |
|---|---|
| 📋 **Every stone** | who raised it, where it stands, how far away it is |
| 🗑️ **Remove any of them** | even ones nobody can walk to: griefed, misplaced, or left by a player long gone |
| 📦 **A stone with items in it is refused** | it tells you how many, so nobody's carrots are quietly deleted; it is removable the moment it is empty |
| 🔒 **Admins only** | the removal is checked on the server against the real admin list |

![The F7 admin panel listing a Keeper Stone and refusing to remove it while it holds items](https://raw.githubusercontent.com/RGlabs84/AwayFromHome/v1.0.19/screenshots/05-admin-panel.jpg)

*The admin panel on F7, refusing a stone that still has items in it.*

<details>
<summary>📖 <b>Read the saga</b> — the window, and the site limit</summary>

The panel is drawn in a gilt frame generated at runtime, with no shipped textures. Its metal colour is `MenuAccentColour`. A headless dedicated server has no window to open, so the console has the same: `afh_admin_list` and `afh_admin_remove <index>`.

`MaxSitesPerPlayer` is enforced twice: the hammer refuses to place past it, and the server tends only that many per character, so an edited client config gains nothing. Over-limit stones are never destroyed; they wait untended until an older one comes down. `AdminBypass` exempts admins, remembered on the stone so it survives them logging off. It is a courtesy dial for keeping the rotation short, not a security boundary, and it is not yet confirmed working on a live server, so don't build a server's rules around it yet.

</details>

---

![ᛃ THE LEDGER · THE NUMBERS OUT OF THE BOX](https://img.shields.io/badge/THE_LEDGER-THE_NUMBERS_OUT_OF_THE_BOX-3d3d3d?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNCAyTDEgNUw0IDhNNiA2TDkgOUw2IDEyIiBmaWxsPSJub25lIiBzdHJva2U9IiM5NDk0OTQiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**What a Keeper Stone works with, out of the box.**

| What | Out of the box |
|---|---|
| 🍄 **A Keeper Stone** costs | 10 Mushrooms, 10 Stone, 5 Surtling Cores, all back when you take it down |
| 📦 **Slots** | 8 (4 × 2; the server may set 1 to 8 each way) |
| 🐗 **A new stone's leash** | a 12 m circle |
| 🔥 **Furnace reach** | 24 m |
| 🪨 **Stones per character** | 3 |

<details>
<summary>📜 <b>The whole ledger</b> — the rotation and its limits</summary>

| What | Out of the box |
|---|---|
| **Each visit holds a site** | 270 s |
| **The shortest full rotation** | 900 s |
| **Waiting for a site to load** | up to 40 s, checked over 100 m |
| **A held site is re-claimed** | every 10 s |
| **Zones loaded round a stone** | ring 1 (3 × 3) |
| **The world is re-scanned for stones** | every 300 s |
| **Largest leash anyone may set** | 40 m from the stone (a box up to 80 m across) |
| **Objects in a site before it is refused** | 10,000 |
| **Offline time a furnace can catch up per gap** | 1 hour (the game's own limit) |

</details>

---

![ᚠ THE TOOLBOX · QUICK START · KEYS · HOW-TO](https://img.shields.io/badge/THE_TOOLBOX-QUICK_START_%C2%B7_KEYS_%C2%B7_HOW--TO-1b1b1b?style=for-the-badge&labelColor=8b1e1e&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTTMgNUw4IDFNMyA5TDggNSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZThjMzVhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**First ten minutes:** install on the server and your client → gather 10 Mushrooms, 10 Stone, 5 Surtling Cores → raise a Keeper Stone **in the middle** of the pen → **E** and stock it (carrots for boars, raw meat for wolves, ore and coal for the yard) → **Shift+E** and fit the leash to your fence → walk away and keep playing.

| Key | Does | Command | Does |
|---|---|---|---|
| **E** | open the stone's slots | `afh_status` | what the keeper is doing right now |
| **Shift+E** | set the leash | `afh_list` | the Keeper Stones you have placed |
| **F7** | admin panel | `afh_diag` | why the stone is or isn't in the build menu |
| | | `afh_admin_list` · `afh_admin_remove <index>` | admins: every stone on the server; remove one by its number in the list |

<details>
<summary>📦 <b>Let AzuAutoStore fill the stone</b></summary>

The Keeper Stone is a real container, so AzuAutoStore stocks it with nothing to set up: walk past and your ore, coal and animal feed go straight in. With AzuAutoStore's own *Must Have Existing Item To Pull* on (its default), a stone only tops up what you already keep in it. To give the stone its own pull radius or an item filter, add it to `Azumatt.AzuAutoStore.yml` by its prefab name:

```yaml
AFH_KeeperStone:
  range: 15
```

</details>

<details>
<summary>🌍 <b>Fix a word, or add your language</b></summary>

The words live in the DLL, one file per language. To change one, make a folder named after the game's language under `BepInEx/config/AwayFromHome/Translations/` (`German`, `Portuguese_Brazilian`, `Chinese`, …) and put any `.json` file in it with only the words you want to change:

```json
{ "afh_stone_name": "Wächterstein" }
```

Your words win over the built-in ones, key by key; a word you leave out stays as shipped (or English). A folder for a language the mod does not ship adds that language. `TEMPLATE-English.json` beside those folders lists every key with its English. A broken file is skipped with a warning in the log, never an error. Setting names in the config stay English (they are the file's keys).

</details>
<details>
<summary>🧹 <b>Stop keeping a site</b></summary>

Take the stone down with the hammer. Your materials come back, and anything still in the slots spills where the stone stood.

</details>

---

![ᚷ MULTIPLAYER · THE SERVER KEEPS EVERY SITE](https://img.shields.io/badge/MULTIPLAYER-THE_SERVER_KEEPS_EVERY_SITE-1f4e79?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAxTDkgMTNNOSAxTDEgMTMiIGZpbGw9Im5vbmUiIHN0cm9rZT0iIzgzOWRiNSIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)

| Runs on the server | Runs on your game | Needs it on both |
|---|---|---|
| the rotation · feeding · restocking · offline production · leash and removal checks | the stone's readout · the leash outline and sliders · the admin window | the Keeper Stone itself |

> ⚠️ **Install it on both.** A server without the mod destroys every Keeper Stone. The server and every player need 1.0.17 or newer: older copies are refused, both ways. `AllowRemoteSites` lets a server refuse to stream far-off sites for its clients, if you'd rather everyone stayed inside vanilla view range.

---

![ᛗ COMPATIBILITY · CHANGES WHO SIMULATES, NOT WHAT](https://img.shields.io/badge/COMPATIBILITY-CHANGES_WHO_SIMULATES%2C_NOT_WHAT-2e5e3a?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAxM1YxTDkgN005IDEzVjFMMSA3IiBmaWxsPSJub25lIiBzdHJva2U9IiM4Y2E2OTIiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

| Mod | With AwayFromHome |
|---|---|
| ⚠️ **PetPantry** (Azumatt) | **A conflict.** Both feed the same animals from different stores; nothing breaks, but you pay twice for one feeding. AwayFromHome notices it, says so in the log, and does nothing else. Leave the stone's slots empty, or remove PetPantry. |
| ✅ **AzuAutoStore** (Azumatt) | **A pairing.** The stone is a real container, so it is stocked for you. Note: on a dedicated server, AzuAutoStore kicks clients who don't have it. |
| ✅ **DvergrAllies 1.1.0** | A Dvergr on a job keeps working at a kept site: the leash leaves it alone while it is fed, and walks it to the stone to eat when it is hungry. Checked together on a dedicated server with nobody online. |
| ✅ **LetItGrow** | Its keeper and this one never hold the same ground; each skips a site the other is already holding. Neither needs the other installed. |
| ✅ **Any ServerSync mod** | AwayFromHome carries its own copy of ServerSync, under its own name. |
| ✅ **Mods that change taming, feeding or production** | Keep their own rules at a kept site. |

<details>
<summary>📖 <b>Read the saga</b> — exactly what it touches</summary>

AwayFromHome patches only `ZNet`, `ZNetScene`, `ZDOMan`, `TerrainComp`, `ObjectDB`, `Player.PlacePiece`, `Piece.SetCreator` and `WearNTear.Destroy`; `Trader.Start` and `SnapToGround` for the sunken-trader fix; `Localization.SetupLanguage` to add its own words and `Player.AddKnownPiece` so the renamed stone stays known; and `Chat` and `GameCamera` so the admin window can take the mouse without clicks leaking into the game. Its built-in copy of ServerSync adds the usual ServerSync hooks. It does **not** touch `Tameable`, `Container`, `Smelter` or any creature AI. The restocker calls the game's own hopper actions from the outside, as a hand does, so another mod's patches on those still run.

The one exception, said because it touches somebody else's object: the widened food-search range on kept animals while the stone is feeding (chapter II), live only, never saved.

</details>

---

![ᛚ SETTINGS · CONFIGURATION MANAGER · F1](https://img.shields.io/badge/SETTINGS-CONFIGURATION_MANAGER_%C2%B7_F1-b8860b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZDdiYzc4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

`BepInEx/config/wubarrk.AwayFromHome.cfg`, or **Configuration Manager** (`F1`) in game. All safe to leave alone.

<details>
<summary>🔒 <b>Server-synced</b> — set on the server</summary>

| Section | Setting | What it does |
|---|---|---|
| 0 – Server Sync | `LockConfiguration` | on: every setting below is the server's for non-admins |
| 1 – General | `Enabled` | master switch; off makes the mod inert |
| 1 – General | `RepairSunkenTraders` | lifts a trader sunk under their hut (on) |
| 1 – General | `BlastFurnaceAcceptsAllOres` | the blast furnace takes the smelter's ores too (on; world load) |
| 1 – General | `AutoFeed` | the stone puts food out (on) |
| 1 – General | `RestockProduction` | the stone reloads furnaces (on) |
| 1 – General | `ProductionReachMeters` | how far it reloads, 0–48 m (24 m) |
| 1 – General | `MaxSitesPerPlayer` | stones per character, 0 = unlimited |
| 1 – General | `AdminBypass` | admins are exempt from the limit (on) |
| 1 – General | `KeeperStoneCost` | what a stone costs: `Name:amount` pairs, up to 4 items (10 Mushrooms, 10 Stone, 5 Surtling Cores) |
| 1 – General | `Ring` | zones loaded round a stone: 1 = 3×3, 2 = 5×5 |
| 1 – General | `StoneScanIntervalSeconds` | how often the world is re-scanned for stones |
| 2 – Rotation | `DwellSeconds` | how long each visit holds a site |
| 2 – Rotation | `MinimumCycleSeconds` | the shortest a full rotation may be: a safety dial |
| 2 – Rotation | `SettleTimeoutSeconds` | how long to wait for a site to load before moving on |
| 2 – Rotation | `SettleCheckRadiusMeters` | radius checked when deciding a site has loaded |
| 2 – Rotation | `MaxObjectsPerSite` | refuse a site with more objects than this |
| 2 – Rotation | `ReclaimIntervalSeconds` | how often a held site is re-claimed |
| 2 – Rotation | `LivestockLeashMeters` | the leash a new stone starts with (12 m) |
| 2 – Rotation | `MaxLeashMeters` | the largest leash anyone may set |
| 2 – Rotation | `CreditOfflineProduction` | give furnaces the time an empty server owed them (on) |
| 3 – Dedicated Server | `AllowRemoteSites` | let clients reach sites beyond their view range (on) |
| 9 – Debug | `VerboseLogging` | log every settle, claim and feed step (off) |

The defaults of every number are in the Ledger above.

</details>

<details>
<summary>🖥️ <b>Local to your game</b> — yours alone</summary>

| Section | Settings |
|---|---|
| **8 – Menu** | `MenuKey` (F7; does nothing for non-admins) · `MenuAccentColour` |

</details>

---

![ᛟ CREDITS · THANK YOU](https://img.shields.io/badge/CREDITS-THANK_YOU-1b1b1b?style=for-the-badge&labelColor=c9a227&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMiAxM0w4IDZMNSAyTDIgNkw4IDEzIiBmaWxsPSJub25lIiBzdHJva2U9IiMxYjFiMWIiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**Needs:** **BepInExPack Valheim** `5.4.2360`, on the server and every client. Install with a mod manager, or unzip into `BepInEx/plugins`. ServerSync by blaxxun is compiled in; there is nothing else to download.

- **AzuAutoStore** and **PetPantry** are Azumatt's.

> 🔗 Also by me: **LetItGrow**, a farm that tends itself, side by side with your Keeper Stones, and **TortalPortal**, a complete overhaul of Valheim's portal network.

*Made by Wubarrk, [ravenirongames.com](https://ravenirongames.com/). Bug reports welcome on [Discord](https://discord.com/invite/GTTCnGS6Ym).* **License:** MIT: use, change and share it freely, commercially too; just keep the copyright notice. Full text in `LICENSE.md`.

<details>
<summary>ᛟ <b>The runes on this page</b> — every banner is sealed with one</summary>

| Rune | Means | Seals |
|---|---|---|
| ![ᚱ Raidho](https://img.shields.io/badge/-RAIDHO-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNEwzIDdMOCAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYmVhNDhhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | the ride, the road | the name: the road you are on while home keeps going |
| ![ᛞ Dagaz](https://img.shields.io/badge/-DAGAZ-8b1e1e?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAyVjEyTDkgMlYxMkwxIDIiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2JmODM4MyIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | dawn, a new day | what is new |
| ![ᚾ Nauthiz](https://img.shields.io/badge/-NAUTHIZ-b8860b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxVjEzTTIgNUw4IDkiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2Q3YmM3OCIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | need, what must be | what you need to know first |
| ![ᛉ Algiz](https://img.shields.io/badge/-ALGIZ-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxM1YxTTUgNkwxIDJNNSA2TDkgMiIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYmVhNDhhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | the elk, protection | the Keeper Stone that keeps watch |
| ![ᚢ Uruz](https://img.shields.io/badge/-URUZ-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMiAxM1YxTDggNVYxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYmVhNDhhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | the aurochs, raw strength | the animals it feeds |
| ![ᚲ Kenaz](https://img.shields.io/badge/-KENAZ-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNOCAyTDMgN0w4IDEyIiBmaWxsPSJub25lIiBzdHJva2U9IiNiZWE0OGEiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | the torch, light in the dark | the furnaces it keeps lit |
| ![ᛁ Isa](https://img.shields.io/badge/-ISA-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxVjEzIiBmaWxsPSJub25lIiBzdHJva2U9IiNiZWE0OGEiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | ice, stillness | the clock an empty server freezes |
| ![ᛜ Ingwaz](https://img.shields.io/badge/-INGWAZ-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxTDkgN0w1IDEzTDEgN1oiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2JlYTQ4YSIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | the seed, a thing complete | the pen the leash encloses |
| ![ᛒ Berkano](https://img.shields.io/badge/-BERKANO-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxVjEzTTMgMUw4IDRMMyA3TDggMTBMMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYmVhNDhhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | the birch, growth | the ranch: births and growing up |
| ![ᛏ Tiwaz](https://img.shields.io/badge/-TIWAZ-8a5a2b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxM1YxTTEgNUw1IDFMOSA1IiBmaWxsPSJub25lIiBzdHJva2U9IiNiZWE0OGEiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | Tyr, law and justice | the admin's rules |
| ![ᛃ Jera](https://img.shields.io/badge/-JERA-3d3d3d?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNCAyTDEgNUw0IDhNNiA2TDkgOUw2IDEyIiBmaWxsPSJub25lIiBzdHJva2U9IiM5NDk0OTQiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | the harvest, the year's reckoning | the ledger of numbers |
| ![ᚠ Fehu](https://img.shields.io/badge/-FEHU-1b1b1b?style=for-the-badge&labelColor=8b1e1e&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTTMgNUw4IDFNMyA5TDggNSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZThjMzVhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | cattle, wealth earned | the toolbox |
| ![ᚷ Gebo](https://img.shields.io/badge/-GEBO-1f4e79?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAxTDkgMTNNOSAxTDEgMTMiIGZpbGw9Im5vbmUiIHN0cm9rZT0iIzgzOWRiNSIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | the gift, give and take | multiplayer |
| ![ᛗ Mannaz](https://img.shields.io/badge/-MANNAZ-2e5e3a?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAxM1YxTDkgN005IDEzVjFMMSA3IiBmaWxsPSJub25lIiBzdHJva2U9IiM4Y2E2OTIiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | humankind, the folk | other mods |
| ![ᛚ Laguz](https://img.shields.io/badge/-LAGUZ-b8860b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZDdiYzc4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | water, the flow | the settings |
| ![ᛟ Othala](https://img.shields.io/badge/-OTHALA-1b1b1b?style=for-the-badge&labelColor=c9a227&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMiAxM0w4IDZMNSAyTDIgNkw4IDEzIiBmaWxsPSJub25lIiBzdHJva2U9IiMxYjFiMWIiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | the homestead, heritage | the credits |

</details>
