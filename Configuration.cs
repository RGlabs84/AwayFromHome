using BepInEx.Configuration;
using ServerSync;
using UnityEngine;

namespace AwayFromHome
{
    public static class Configuration
    {
        // Every dial in this mod changes what the keeper actually DOES to a shared world - how far it
        // reaches, how long it holds a site, whether it can cross onto a dedicated server's distant
        // sectors. A client quietly running a longer Ring or shorter SettleTimeout than everyone else on
        // the server is a real behavioural split, not a cosmetic one, so every entry below is synced and
        // the server is always the source of truth once LockConfiguration is on (the default).
        public static ConfigSync configSync = new ConfigSync("wubarrk.AwayFromHome")
        {
            DisplayName = "Away From Home",
            // MINIMUM EQUALS CURRENT, and at 1.0.0 that is trivially true - there is no earlier public
            // version for a client to be running. It is spelled out rather than left implicit because the
            // rule for RAISING it later is the thing worth writing down while it is still cheap:
            //
            // Lock out only a client that would BEHAVE differently. A release that is purely server-side
            // does not earn a bump, however large it is - an older client behaves identically against it,
            // and kicking those players buys nothing. A release that changes the PREFAB always earns one,
            // however small it is, and the reason is severe: ZNetScene.CreateObjectsSorted DESTROYS any
            // object whose prefab hash it cannot resolve. A client whose Keeper Stone does not match the
            // server's is not a cosmetic mismatch, it is a route to permanently deleting placed stones.
            // RAISED TO 1.0.2 FOR THE BLAST FURNACE ORES, and this is the rule above being applied rather
            // than an exception to it. The new model does NOT earn a bump on its own - the prefab hash is
            // taken from the name "AFH_KeeperStone", which has not changed, so an older client resolves the
            // stone perfectly and merely renders the previous texture. The ore list does earn one, because
            // a mismatch DESTROYS ITEMS: Smelter.OnAddOre removes the ore from the player's inventory
            // BEFORE sending RPC_AddOre, and RPC_AddOre silently discards anything the OWNER's conversion
            // list does not name. So a 1.0.2 client putting copper into a blast furnace owned by a 1.0.1
            // server watches the copper leave its inventory and arrive nowhere. VersionCheck compares in
            // both directions (CurrentVersion >= their minimum AND their current >= our minimum), so
            // raising this closes both halves of that.
            // 1.0.3 MOVES CurrentVersion ONLY, and the minimum deliberately STAYS at 1.0.2. The whole of
            // 1.0.3 is the ZoneAnchor fix, which runs on the SERVER and nowhere else - KeeperManager
            // stands every client down, so a client's copy of that patch never executes. That is exactly
            // the "purely server-side" case the rule above says does not earn a bump, however large it
            // is. The 1.0.2 floor still stands on its own account, for the blast furnace ore list.
            // 1.0.4 likewise moves CurrentVersion only. It is a shadow lift baked into the shipped albedo
            // - a texture inside the bundle, nothing else. The prefab hash is still the hash of the name
            // "AFH_KeeperStone", so an old client resolves the stone perfectly and simply renders the
            // darker texture it already has. Cosmetic mismatches are not worth locking anyone out over.
            // 1.0.5 is the same story again: 1.0.4's lift fixed the dark end and made the pale end blow
            // out, so the albedo is now tone-remapped instead of merely lifted. Still one texture in our
            // own bundle, still no prefab change, still no floor bump.
            // 1.0.6 moves CurrentVersion only, and it is the end of the texture story: the donor
            // material's texture tiling was sliding the atlas across the mesh (KeeperStone.cs,
            // NeutraliseDonorSurface), so the tone work in 1.0.4/1.0.5 is switched back to identity and the
            // asset ships exactly as authored. Client-side rendering, same prefab, no protocol change.
            // 1.0.10 moves CurrentVersion only: the stone now sets Piece.m_usage = Crafting so 1.0's
            // hammer menu lists it under a tab. A Piece field read locally by the build-menu UI, not
            // part of the prefab hash and never synced - an old client just keeps sorting it wherever
            // the donor's tags put it.
            // 1.0.11 moves CurrentVersion only. MaxObjectsPerSite is a new synced entry, but it is read by
            // the keeper alone and the keeper only runs on the server; a 1.0.10 client receiving it logs
            // ServerSync's "Received unknown config entry" warning once and carries on. The mark-write fix
            // is server-side ownership handling, nothing on the wire.
            // 1.0.12 moves CurrentVersion only: rebuilt for Valheim 1.0, and the duplicate-terrain-
            // compiler warning text changed to describe the game's new tie-break rule. Both are log-only;
            // nothing on the wire changed.
            // 1.0.13 moves CurrentVersion only: rebuilt for Valheim 1.0 (network version 41). Nothing on the
            // wire changed.
            // 1.0.14 was a store-page-only release (same DLL as 1.0.13). 1.0.15 moves CurrentVersion only:
            // rebuilt for Valheim 1.0.31 (network version 42), the zone anchor no longer generates
            // never-visited zones, and a trader watch-list leak is closed. Nothing on the wire changed.
            // 1.0.16 moved neither number (CurrentVersion stayed "1.0.15" in the shipped DLL): languages, menus and the
            // DvergrAllies leash rule, nothing on the wire.
            // RAISED TO 1.0.17 FOR THE KEEPER STONE'S COST, the rule above applied: an older client would BEHAVE
            // differently. Building is the client's own act (Player.PlacePiece takes the materials out of the local
            // inventory, read from the local prefab's Piece.m_resources), and a 1.0.16 client has the old cost fixed in
            // its code and no KeeperStoneCost entry to receive. Against a 1.0.17 server it would charge 10 Yellow
            // Mushrooms for a stone that everybody else builds, and gets refunded, at the server's cost. The check runs
            // both ways, so a 1.0.17 client is also kept off a 1.0.16 server, where its own cost setting would not be
            // the one the other players pay.
            // 1.0.18 moves CurrentVersion only: the leash leaves a herd that lives wholly outside it alone and warns
            // on the stone, and put-back animals land on the stone's own floor. The keeper runs on the server; a
            // 1.0.17 client still joins and only misses the warning line on the stone, so the floor stays 1.0.17.
            // RAISED TO 1.0.19 FOR THE STORE'S SIZE, the rule above applied once more, and for the worst reason it names:
            // a mismatch DELETES ITEMS. The store's width is now the server's (StoreWidth), and vanilla's Inventory refuses
            // an item at x >= m_width even while loading. A 1.0.18 client builds every store 4 wide, so on a server set
            // wider it would drop the outer columns from memory the moment it opened or fed a stone it owns, and its next
            // save would write that narrower store back over everyone's. The check runs both ways, so a 1.0.19 client is
            // also kept off a 1.0.18 server, whose stones' stores it would size by a setting that server never sends.
            CurrentVersion = "1.0.19",
            MinimumRequiredVersion = "1.0.19"
        };

        // 1.0.17: what a Keeper Stone costs when the server has not said otherwise. One place, read by Init below, by
        // KeeperStone.ApplyCost as the fallback for a value with no usable entry, and by readme_gen.py for the store page.
        public const string DefaultKeeperStoneCost = "Mushroom:10,Stone:10,SurtlingCore:5";

        public static ConfigEntry<bool> lockConfiguration;

        public static ConfigEntry<bool> enabled;
        public static ConfigEntry<bool> repairSunkenTraders;
        public static ConfigEntry<bool> blastFurnaceAcceptsAllOres;
        public static ConfigEntry<int> ring;
        public static ConfigEntry<float> scanIntervalSeconds;
        public static ConfigEntry<float> dwellSeconds;
        public static ConfigEntry<float> minimumCycleSeconds;
        public static ConfigEntry<float> settleTimeoutSeconds;
        public static ConfigEntry<float> settleRadius;
        public static ConfigEntry<int> maxObjectsPerSite;
        public static ConfigEntry<float> claimIntervalSeconds;
        public static ConfigEntry<int> maxSitesPerPlayer;
        public static ConfigEntry<bool> adminBypass;
        public static ConfigEntry<string> keeperStoneCost;
        public static ConfigEntry<float> livestockLeashMeters;
        public static ConfigEntry<float> maxLeashMeters;
        public static ConfigEntry<int> storeWidth;
        public static ConfigEntry<int> storeHeight;
        public static ConfigEntry<bool> autoFeed;
        public static ConfigEntry<bool> restockProduction;
        public static ConfigEntry<float> productionReachMeters;
        public static ConfigEntry<bool> creditOfflineProduction;
        public static ConfigEntry<bool> allowRemoteSites;
        public static ConfigEntry<bool> verboseLogging;

        // Local-only: which key opens the menu, and cosmetics for the window. These are personal
        // preferences with no effect on shared world state, so - unlike everything above - they are
        // deliberately never added to configSync and stay editable per-client even while locked.
        public static ConfigEntry<KeyCode> menuKey;
        public static ConfigEntry<Color> uiGoldColour;
        public static ConfigEntry<float> adminWindowX, adminWindowY, leashWindowX, leashWindowY;

        public static void Init(ConfigFile config)
        {
            lockConfiguration = config.Bind("0 - Server Sync", "LockConfiguration", true,
                "If true (default), every setting below is locked to the server's value for anyone who is not an admin - the whole point of making this mod server-authoritative. Turn off only for local testing.");
            configSync.AddLockingConfigEntry(lockConfiguration);

            enabled = config.Bind("1 - General", "Enabled", true,
                "Master switch. If false, no sites are kept alive - the mod is completely inert.");
            configSync.AddConfigEntry(enabled);

            repairSunkenTraders = config.Bind("1 - General", "RepairSunkenTraders", true,
                "Watches Haldor, Hildir and the Bog Witch for 30s after they load and puts them back on the ground if they end up buried under their own hut - a vanilla race between SnapToGround and streaming terrain that remote zone loading (this mod's whole mechanism) makes far more likely to hit. Fixes traders already sunk on an existing world too, not just new ones. Only ever corrects DOWN-to-UP, so a trader legitimately standing on a platform or player-built floor is never touched.");
            configSync.AddConfigEntry(repairSunkenTraders);

            blastFurnaceAcceptsAllOres = config.Bind("1 - General", "BlastFurnaceAcceptsAllOres", true,
                "Lets the blast furnace smelt every ore the ordinary smelter takes - copper, tin, iron, silver - on top of its own black metal and flametal, so a keeper site does not have to hold both pieces just to cover the early ores. Copied from the live smelter prefab, so ores added by a game update or by another mod come across too. Read as a switch that takes effect on WORLD LOAD: the ore list is copied onto the prefab once, and pieces already standing in a loaded zone keep the list they were built with. CAUTION when turning this back off or removing the mod - a blast furnace left with, say, copper still queued will quietly discard it, because vanilla has no conversion for it and drops nothing it cannot name.");
            configSync.AddConfigEntry(blastFurnaceAcceptsAllOres);

            ring = config.Bind("1 - General", "Ring", 1,
                new ConfigDescription(
                    "How many zones out from a site's centre get loaded and claimed, per axis. 1 = 3x3 zones (192m across), which covers any sane pen or workshop. 2 = 5x5 (320m). Clamped - a wider ring is a guaranteed hitch on any hardware.",
                    new AcceptableValueRange<int>(1, 2)));
            configSync.AddConfigEntry(ring);

            scanIntervalSeconds = config.Bind("1 - General", "StoneScanIntervalSeconds", 300f,
                new ConfigDescription(
                    "How often the server re-scans the world for standing Keeper Stones. Placing or destroying one triggers an immediate re-scan anyway, so this only catches changes nothing told the server about - a stone destroyed by a raid, or a world edited offline. The scan walks the whole ZDO index, so on a very large world do not set it aggressively low.",
                    new AcceptableValueRange<float>(10f, 600f)));
            configSync.AddConfigEntry(scanIntervalSeconds);

            // 270 as of 1.0.8 (server-friendly defaults after the Wonderland OOM investigation: the lap was
            // lengthened 600 -> 900 to cut load/unload churn by a third, and the dwell stretched 180 -> 270 in
            // the same ratio so a site still gets the same 30% of wall-clock time - churn is set by the cycle,
            // loaded time by the dwell, and only the former hurts the server). Before that 180, up from 25
            // originally and 90 briefly. Dwell is the ONLY dial that buys real throughput:
            // a site can never receive more than 1/N of wall-clock time (one site is held at a time), and
            // a longer dwell walks right up to that ceiling while a shorter cycle cannot move it at all.
            // At 25s with four sites a boar needed the better part of a day to tame; at 180s it is hours.
            //
            // What made this safe to raise was LivestockPin. Long dwells mean more accumulated creature
            // simulation, which is what let penned animals grind their way out of a fence - so before the
            // pin, throughput and keeping your livestock were directly opposed. They no longer are.
            dwellSeconds = config.Bind("2 - Rotation", "DwellSeconds", 270f,
                new ConfigDescription(
                    "How long the keeper holds each site alive per visit, after it settles. Long enough for a smelter/kiln/spinning wheel to drain its full backlog (their production accumulator resets and starts draining the instant the site is owned and loaded - one natural tick is enough) and for a few real taming/love-point ticks to land for animals (those genuinely need loaded+owned wall-clock time, not just a visit). Very small pens/workshops need less; ranches you actually want breeding faster benefit from more.",
                    new AcceptableValueRange<float>(5f, 300f)));
            configSync.AddConfigEntry(dwellSeconds);

            minimumCycleSeconds = config.Bind("2 - Rotation", "MinimumCycleSeconds", 900f,
                new ConfigDescription(
                    "How long a full rotation must take, at minimum. If a lap of every site finishes sooner, the keeper waits out the difference before starting the next one. This is a SAFETY dial, not a performance one. Each visit loads a site and then unloads it again, and every one of those cycles re-instantiates the buildings and re-seats the animals from their saved positions - which is a chance for a creature standing against a fence to be resolved onto the wrong side of it. Left unpaced, three sites are each loaded and unloaded roughly once a minute, about a thousand times a day, and those chances add up: penned animals drift out over time. Fewer, longer visits give the same loaded wall-clock time with a fraction of the churn. The cap on how high this can go is the smelter forfeiture window - keep the whole cycle under ~55 minutes.",
                    new AcceptableValueRange<float>(0f, 3000f)));
            configSync.AddConfigEntry(minimumCycleSeconds);

            settleTimeoutSeconds = config.Bind("2 - Rotation", "SettleTimeoutSeconds", 40f,
                "How long the keeper waits for a site's terrain/objects to finish streaming in before giving up on that visit and moving to the next site. A site that times out is retried next rotation - nothing is lost, the visit is just skipped once.");
            configSync.AddConfigEntry(settleTimeoutSeconds);

            settleRadius = config.Bind("2 - Rotation", "SettleCheckRadiusMeters", 100f,
                "Radius, in metres, checked for queued terrain-mesh rebuilds when deciding a site has finished loading. Matches the anchor's own settle test.");
            configSync.AddConfigEntry(settleRadius);

            // 10000, the same cap LetItGrow 0.2.8 ships, for the same reason: see KeeperManager.UnderObjectCap
            // and libs-Tools/IMPLEMENTATIONS/ZoneAnchor.md, addendum 2026-09-14. A Keeper Stone's ring is
            // ~1,400 objects on the live server today; the cap is there for the base nobody has built yet.
            maxObjectsPerSite = config.Bind("2 - Rotation", "MaxObjectsPerSite", 10000,
                new ConfigDescription(
                    "THE HARD GUARD. Before loading a site the keeper counts the objects in its zones (every ZDO in the ring, read from the server's own table - nothing is instantiated to find out). Above this many, the visit is REFUSED and a warning is logged at most every 10 minutes: a visit instantiates every one of those objects and destroys them again when it ends, several times an hour, and Unity does not hand all of that memory back (a 39,000-object field cost the Wonderland server about 1 GB per visit and an out-of-memory kill a night, with nobody online). The stone stays in the rotation and is re-counted every lap, so it resumes the moment the site is trimmed or this cap is raised. A normal site is one to two thousand objects; a big base is a few thousand. [Range: 500 - 50000]",
                    new AcceptableValueRange<int>(500, 50000)));
            configSync.AddConfigEntry(maxObjectsPerSite);

            claimIntervalSeconds = config.Bind("2 - Rotation", "ReclaimIntervalSeconds", 10f,
                "While a site is held, how often (seconds) the keeper re-scans for newly-unowned ZDOs in range and claims them. Claims are polite: a ZDO already owned by a real player, or by another keeper, is never touched.");
            configSync.AddConfigEntry(claimIntervalSeconds);

            maxSitesPerPlayer = config.Bind("1 - General", "MaxSitesPerPlayer", 3,
                new ConfigDescription(
                    "How many Keeper Stones one character may have standing at once. 0 = unlimited. This is the mod's real economy: every extra site lengthens the rotation for EVERYONE on the server, and a cycle slower than ~55 minutes starts costing smelters production between visits, so an unlimited server is one player away from making the feature useless for the rest. Enforced twice - the hammer refuses to place past the limit, and the server independently tends only this many per character, so a client running an edited config gains nothing.",
                    new AcceptableValueRange<int>(0, 50)));
            configSync.AddConfigEntry(maxSitesPerPlayer);

            adminBypass = config.Bind("1 - General", "AdminBypass", true,
                "Whether server admins are exempt from MaxSitesPerPlayer. On by default, matching the rest of this stable - an admin is the person who SETS the economy and routinely needs stones the limit would refuse (test sites, a server hub, a build they are fixing for someone else). This is enforced in both places the cap is: the hammer stops refusing placements, and the server tends every one of an admin's stones instead of the first few. Turn it off for a server where admins are expected to live under the same rule as everyone else. Note the honest limit of the mechanism: which stones are exempt is remembered ON THE STONE, so it survives the admin logging off - which also means a determined client running a patched assembly could stamp its own. MaxSitesPerPlayer is a courtesy dial for keeping the rotation short, not a security boundary, and never was.");
            configSync.AddConfigEntry(adminBypass);

            // 1.0.17. Was fixed in code (10 Mushroom, 10 MushroomYellow, 5 SurtlingCore). A server's economy is the
            // server's to set, and a dungeon-only mushroom was a poor gate for a piece meant for far outposts.
            keeperStoneCost = config.Bind("1 - General", "KeeperStoneCost", DefaultKeeperStoneCost,
                "What a Keeper Stone costs to build: item prefab names and amounts, written Name:amount and separated by commas, up to " + KeeperStone.MaxCostEntries + " items (the build panel has no room for more). Example: Mushroom:10,Stone:10,SurtlingCore:5. Use the PREFAB name, not the name shown in game (MushroomYellow, SurtlingCore, FineWood); a name the game does not know, an amount below 1 and a repeated item are skipped with a warning in the log, and if nothing usable is left the default cost is charged instead, so a typo can never make the stone free. Amounts stop at 999. Takes effect at once, with no restart, for everyone on the server. Two things to know before changing it on a world that already has stones: a stone always gives back the cost that is set when it is TAKEN DOWN, not what its builder paid, so raising the cost hands the owners of existing stones the difference; and the hammer only shows a piece to a player who has picked up each of its materials at least once, so an exotic material hides the stone from new players until they find one.");
            configSync.AddConfigEntry(keeperStoneCost);
            keeperStoneCost.SettingChanged += (_, __) => KeeperStone.ApplyCost();

            livestockLeashMeters = config.Bind("2 - Rotation", "LivestockLeashMeters", 12f,
                new ConfigDescription(
                    "The leash a Keeper Stone starts with, in metres, before anyone sets one on it. A new stone starts as a CIRCLE of this radius; its owner can change it to a square or a rectangle at the stone, which is what pens that are not round need. Either way it is centred on the stone, which is why the stone belongs in the MIDDLE of the pen: an animal is judged by its distance from the stone, so an off-centre stone means the far corner of the pen is outside the leash and its occupants get walked back from it forever. 0 means new stones start unleashed. This is only the starting value - each stone carries its own radius, set by its owner at the stone, and MaxLeashMeters is the ceiling. The leash exists because a held site has NO PLAYER in it: creature AI still runs, but with nobody to orient on, animals wander continuously and lean on fence colliders for minutes at a time until they penetrate them - drifts of 80-100m in a single visit have been measured.",
                    new AcceptableValueRange<float>(0f, 200f)));
            configSync.AddConfigEntry(livestockLeashMeters);

            maxLeashMeters = config.Bind("2 - Rotation", "MaxLeashMeters", 40f,
                new ConfigDescription(
                    "The largest leash any player may set on their own Keeper Stone, measured as distance FROM THE STONE. This is the dial that actually binds, and it is deliberately SEPARATE from LivestockLeashMeters: folding the two together looked tidy and was wrong, because it made the starting value the ceiling as well, so anybody whose pen was larger than the default could not set a leash big enough to fit it and their animals were hauled back from their own fence line forever. Lower it to rein in every site at once - existing stones are clamped to it on read, so it takes effect immediately without editing a single stone. Note what this means for the square and rectangular pens: it bounds each half-extent, so a 40 here allows a pen 80m across, whose CORNER sits about 57m from the stone. That is deliberate rather than an oversight - clamping the corner instead would mean the size a player set and the pen they got were different numbers, which is a far worse thing for them to discover. Keep it comfortably larger than the biggest pen on the server and comfortably smaller than the distance an escaped animal reaches, since everything inside the outline is territory the keeper will not correct.",
                    new AcceptableValueRange<float>(0f, 200f)));
            configSync.AddConfigEntry(maxLeashMeters);

            // 1.0.19. Was fixed in code at 4 x 2. Synced and server-locked (hard rule 4): the size of a shared store is
            // the server's to set, and a client sized differently would cut columns off the stones it owns (see
            // MinimumRequiredVersion above). Width only ever GROWS on a stone that already holds items further out.
            storeWidth = config.Bind("1 - General", "StoreWidth", KeeperStore.DefaultWidth,
                new ConfigDescription(
                    "How many columns a Keeper Stone's store has (default " + KeeperStore.DefaultWidth + ", 1 to " + KeeperStore.MaxSize + "). Raising it widens every stone's store, the ones already built included, the next time each one loads. Lowering it never cuts a column off a stone that has something in it: that stone stays as wide as its furthest stack until it is emptied, and only new or empty stones get the narrower store, so nothing is ever deleted by this setting. RESTART THE SERVER after changing it: a vacuum mod (Wonderland) reads each chest's size once at startup, and until a restart it would keep using the old one.",
                    new AcceptableValueRange<int>(KeeperStore.MinSize, KeeperStore.MaxSize)));
            configSync.AddConfigEntry(storeWidth);
            storeWidth.SettingChanged += (_, __) => KeeperStore.RefreshTemplate();

            storeHeight = config.Bind("1 - General", "StoreHeight", KeeperStore.DefaultHeight,
                new ConfigDescription(
                    "How many rows a Keeper Stone's store has (default " + KeeperStore.DefaultHeight + ", 1 to " + KeeperStore.MaxSize + "). Lowering it is safe: a stone that holds items in a lower row shows that row until it is empty, exactly as a vanilla chest does. RESTART THE SERVER after changing it, for the same reason as StoreWidth.",
                    new AcceptableValueRange<int>(KeeperStore.MinSize, KeeperStore.MaxSize)));
            configSync.AddConfigEntry(storeHeight);
            storeHeight.SettingChanged += (_, __) => KeeperStore.RefreshTemplate();

            autoFeed = config.Bind("1 - General", "AutoFeed", true,
                new ConfigDescription(
                    "Whether a stocked Keeper Stone puts food out for the animals around it. Valheim only advances taming and breeding while an animal is FED, so on an unattended site this is not a convenience on top of the keeper - it is the thing that lets taming actually finish rather than sitting at the same percentage forever. The stone places ONE real serving on the ground in front of itself and replaces it once it has been eaten, because the game's animals can only ever find food as a physical item in the world; there is no way to make them eat out of a chest, and pretending otherwise would mean inventing meals that never happened. Nothing is spent unless a kept animal within the leash is genuinely hungry, and nothing is put out while a site is still loading. Turn this off to leave feeding entirely to the player, or to another mod.",
                    null));
            configSync.AddConfigEntry(autoFeed);

            restockProduction = config.Bind("1 - General", "RestockProduction", true,
                new ConfigDescription(
                    "Whether a stocked Keeper Stone reloads the smelters, kilns, blast furnaces, windmills, spinning wheels and eitr refineries around it from its own store. This is the other half of CreditOfflineProduction and the two are only worth much together: that one hands a furnace back the time a frozen server clock owed it, so it genuinely burns through its load while nobody is there - and then stops, because nobody is there to reload it. A full hopper is about seventeen minutes of a rotation that can run for days. The stone walks exactly the path a player's hand walks (the same allowed-item check, then vanilla's own add-ore/add-fuel), so nothing is created, nothing skips a validation, and a furnace that would refuse an item from you refuses it from the stone. While AutoFeed is on, food that animals near the stone eat is never spent this way, so a lox pen beside a windmill does not get its barley ground into flour - turning AutoFeed off makes that stone a pure supply depot and lifts the reservation, which is the right reading of 'this stone does not feed animals'. Turn this off to leave restocking entirely to the player, or to another mod.",
                    null));
            configSync.AddConfigEntry(restockProduction);

            productionReachMeters = config.Bind("1 - General", "ProductionReachMeters", 24f,
                new ConfigDescription(
                    "How far from a Keeper Stone its store will reload production pieces, in metres. 0 switches restocking off by radius alone. Deliberately much smaller than a site (which is 192m across) and deliberately NOT tied to the leash: the leash is a pen for animals and this is an arm's reach for a workshop, and a player who wants a big pen has no reason to also want their stone feeding a neighbour's furnaces on the far side of the site. Capped below one zone (64m) because the scan for producers only ever looks at the stone's own zone and its eight neighbours, so a larger number here would silently find nothing beyond that.",
                    new AcceptableValueRange<float>(0f, 48f)));
            configSync.AddConfigEntry(productionReachMeters);

            creditOfflineProduction = config.Bind("2 - Rotation", "CreditOfflineProduction", true,
                "Whether smelters, kilns, blast furnaces, spinning wheels and windmills at a kept site are given the time a DEDICATED SERVER'S FROZEN CLOCK owed them. Valheim's server stops advancing world time entirely while no players are connected (ZNet.UpdateNetTime returns early on zero players), and every one of those machines measures its progress against that clock - so on an empty server they do not advance by a single second no matter who owns them or how long the keeper holds the site. With this on, each machine is given the real elapsed time since the keeper last tended it, and vanilla's own production code does the rest under its own rules, including its one-hour-per-gap ceiling. Nothing global is touched: the world clock, day/night and everything else stay exactly as Valheim intends. Turn this off for strictly vanilla timing, and accept that production stops whenever the server is empty. Has no effect on a server with players on it, where the clock runs normally and the correction computes to zero by itself.");
            configSync.AddConfigEntry(creditOfflineProduction);

            allowRemoteSites = config.Bind("3 - Dedicated Server", "AllowRemoteSites", true,
                "Server-side authority. If this client is a pure client of a DEDICATED server (not the host), sites more than one active-area away need the server to stream their sectors on request. Set false on the server to refuse that streaming entirely - every connected client's Away From Home then only reaches sites inside their own normal view range, same as vanilla.");
            configSync.AddConfigEntry(allowRemoteSites);

            verboseLogging = config.Bind("9 - Debug", "VerboseLogging", false,
                "Logs every settle/claim/hold step at Info level instead of just rotation summaries. Useful for diagnosing a site that never seems to settle.");
            configSync.AddConfigEntry(verboseLogging);

            menuKey = config.Bind("8 - Menu", "MenuKey", KeyCode.F7,
                "Opens/closes the ADMIN panel - every Keeper Stone on the server, with the power to remove any of them. Does nothing if you are not an admin: players mark a site by building a Keeper Stone and read it by looking at it, so there is no player menu to open. Purely local - never locked, never synced.");

            uiGoldColour = config.Bind("8 - Menu", "MenuAccentColour", new Color(0.80f, 0.62f, 0.26f, 1f),
                "The menu's metal accent colour. Purely local cosmetics.");

            // 1.0.16 (Let It Grow's ScarecrowWindowX/Y): where each window was last dragged to. -1 = centred. Purely local,
            // written once when the mouse is let go after a drag, never synced.
            adminWindowX = config.Bind("8 - Menu", "AdminWindowX", -1f, "Where the admin window opens (left edge, pixels). -1 centres it. Set by dragging the window. Purely local.");
            adminWindowY = config.Bind("8 - Menu", "AdminWindowY", -1f, "Where the admin window opens (top edge, pixels). -1 centres it. Set by dragging the window. Purely local.");
            leashWindowX = config.Bind("8 - Menu", "LeashWindowX", -1f, "Where the leash window opens (left edge, pixels). -1 centres it. Set by dragging the window. Purely local.");
            leashWindowY = config.Bind("8 - Menu", "LeashWindowY", -1f, "Where the leash window opens (top edge, pixels). -1 puts it below the middle of the screen. Set by dragging the window. Purely local.");
        }

        // Local self-check, same shape as the sibling mods in this stable: true on the server always,
        // true on a client only once the server has told THIS connection it's exempt from the lock.
        //
        // "TRUE ON THE SERVER ALWAYS" IS A TRAP WORTH SPELLING OUT, because it reads like an admin test
        // and is not one. ServerSync's IsAdmin is `lockExempt || isSourceOfTruth`, and isSourceOfTruth is
        // true on the server - so this answers "may THIS MACHINE edit the config", which server-side is
        // unconditionally yes. Any server-side rule that used it to mean "is the player behind this
        // request an admin" would evaluate true for everyone. Use it only in code running on the machine
        // whose own privileges are the question (a placement prefix, the menu); for a rule about some
        // OTHER player, ask SiteRegistry.IsAuthorizedAdmin or AdminSites.
        public static bool IsAdmin => configSync.IsAdmin;
    }
}
