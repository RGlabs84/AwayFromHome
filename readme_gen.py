"""Generated blocks for README.src.md (called by libs-Tools/readme-forge/forge_readme.py).

The mod's own numbers are read from the code (Configuration.cs defaults, the Keeper Stone's build cost in
KeeperStone.cs, the store size in KeeperStore.cs), so the store page shows what the DLL ships with. A number that
cannot be found stops the forge.

VANILLA_CATCHUP_SECONDS is the game's, not the mod's: Smelter.UpdateSmelter forfeits anything over one hour per gap
(mirrored as ProductionCatchUp.MaxCreditSeconds, which this file checks against).
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))

VANILLA_CATCHUP_SECONDS = 3600

# What each rune seals on this page (the rune legend's last column).
RUNE_SEALS = {
    "ᚱ": "the name: the road you are on while home keeps going",
    "ᛞ": "what is new",
    "ᚾ": "what you need to know first",
    "ᛉ": "the Keeper Stone that keeps watch",
    "ᚢ": "the animals it feeds",
    "ᚲ": "the furnaces it keeps lit",
    "ᛁ": "the clock an empty server freezes",
    "ᛜ": "the pen the leash encloses",
    "ᛒ": "the ranch: births and growing up",
    "ᛏ": "the admin's rules",
    "ᛃ": "the ledger of numbers",
    "ᚠ": "the toolbox",
    "ᚷ": "multiplayer",
    "ᛗ": "other mods",
    "ᛚ": "the settings",
    "ᛟ": "the credits",
}

ITEM_NAMES = {"Mushroom": "Mushrooms", "MushroomYellow": "Yellow Mushrooms", "SurtlingCore": "Surtling Cores", "Stone": "Stone"}


def _read(*parts):
    with open(os.path.join(HERE, *parts), encoding="utf-8-sig") as fh:
        return fh.read()


def _default(key):
    """The numeric default of the config entry with this key, from Configuration.cs."""
    m = re.search(r'Bind\("[^"]+",\s*"%s",\s*(-?[\d.]+)f?\s*,' % re.escape(key), _read("Configuration.cs"))
    if not m:
        raise SystemExit(f"readme_gen: no numeric default for {key!r} in Configuration.cs")
    return float(m.group(1))


def _n(value):
    return f"{int(value):,}" if value == int(value) else f"{value:g}"


def _cost_parts():
    # 1.0.17: the cost is the KeeperStoneCost setting; the page shows its default ("Name:amount,Name:amount").
    m = re.search(r'const string DefaultKeeperStoneCost\s*=\s*"([^"]+)"', _read("Configuration.cs"))
    parts = re.findall(r"(\w+):(\d+)", m.group(1)) if m else []
    if not parts or len(parts) != len(m.group(1).split(",")):
        raise SystemExit("readme_gen: no default build cost (DefaultKeeperStoneCost) found in Configuration.cs")
    unknown = [item for item, _ in parts if item not in ITEM_NAMES]
    if unknown:
        raise SystemExit(f"readme_gen: no display name for {unknown}")
    return parts


def cost(forge):
    return ", ".join(f"{count} {ITEM_NAMES[item]}" for item, count in _cost_parts())


def _size():
    src = _read("KeeperStore.cs")
    # 1.0.19: the size is the server's (StoreWidth/StoreHeight); the page quotes the defaults
    w = re.search(r"const int DefaultWidth\s*=\s*(\d+)", src)
    h = re.search(r"const int DefaultHeight\s*=\s*(\d+)", src)
    if not (w and h):
        raise SystemExit("readme_gen: KeeperStore DefaultWidth/DefaultHeight not found")
    return int(w.group(1)), int(h.group(1))


def _slots():
    w, h = _size()
    return w * h


def slots(forge):
    return str(_slots())


def leash(forge):
    return f"{_n(_default('LivestockLeashMeters'))} m"


def reach(forge):
    return f"{_n(_default('ProductionReachMeters'))} m"


def catchup(forge):
    src = _read("ProductionCatchUp.cs")
    m = re.search(r"MaxCreditSeconds\s*=\s*([\d.]+)d?", src)
    if not m or float(m.group(1)) != VANILLA_CATCHUP_SECONDS:
        raise SystemExit("readme_gen: ProductionCatchUp.MaxCreditSeconds no longer matches vanilla's 3600 s")
    return "1 hour"


def ledger(forge):
    max_leash = _default("MaxLeashMeters")
    out = [
        "**What a Keeper Stone works with, out of the box.**",
        "",
        "| What | Out of the box |",
        "|---|---|",
        f"| 🍄 **A Keeper Stone** costs | {cost(forge)}, all back when you take it down |",
        f"| 📦 **Slots** | {_slots()} ({_size()[0]} × {_size()[1]}; the server may set 1 to 8 each way) |",
        f"| 🐗 **A new stone's leash** | a {_n(_default('LivestockLeashMeters'))} m circle |",
        f"| 🔥 **Furnace reach** | {_n(_default('ProductionReachMeters'))} m |",
        f"| 🪨 **Stones per character** | {_n(_default('MaxSitesPerPlayer'))} |",
        "",
        "<details>",
        "<summary>📜 <b>The whole ledger</b> — the rotation and its limits</summary>",
        "",
        "| What | Out of the box |",
        "|---|---|",
        f"| **Each visit holds a site** | {_n(_default('DwellSeconds'))} s |",
        f"| **The shortest full rotation** | {_n(_default('MinimumCycleSeconds'))} s |",
        f"| **Waiting for a site to load** | up to {_n(_default('SettleTimeoutSeconds'))} s, checked over {_n(_default('SettleCheckRadiusMeters'))} m |",
        f"| **A held site is re-claimed** | every {_n(_default('ReclaimIntervalSeconds'))} s |",
        f"| **Zones loaded round a stone** | ring {_n(_default('Ring'))} (3 × 3) |",
        f"| **The world is re-scanned for stones** | every {_n(_default('StoneScanIntervalSeconds'))} s |",
        f"| **Largest leash anyone may set** | {_n(max_leash)} m from the stone (a box up to {_n(max_leash * 2)} m across) |",
        f"| **Objects in a site before it is refused** | {_n(_default('MaxObjectsPerSite'))} |",
        f"| **Offline time a furnace can catch up per gap** | {catchup(forge)} (the game's own limit) |",
        "",
        "</details>",
    ]
    return "\n".join(out)
