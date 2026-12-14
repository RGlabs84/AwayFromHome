"""make_shots.py <client run folder> [--attest] [--images-only]: the README's screenshots from one client autotest run.

Copied from Fatty's tools/make_shots.py (2026-12-13) for AwayFromHome 1.0.19. README schema v4.1, sections 2, 5 and 6
(libs-Tools/README-SCHEMA-v4.md). Takes the rig's 1920x1080 frames from <run>/img/ (phase S writes them, named after the
README files), scales each to 960x540 (never up), saves it as JPEG with NO metadata into screenshots/NN-what.jpg, and writes
screenshots/shots.json's "shots" from the run itself: the staged DLL's hash (checked against the run's dll.sha256), the mod
version, the game version, the date and the rig. Then `forge_readme.py --shots-hash` fills each sha256.

--images-only writes the JPEGs and nothing else (for the review page, before any verdict).
The frame attestation ("overlay/names/paths: none") is a person's word, not this script's: it is written only with --attest,
which is given after looking at every picture (readme-forge skill: "never attest a frame you have not looked at").

    python tools/make_shots.py %USERPROFILE%/valheim-testbed/autotest-awayfromhome/runs/<stamp> [--attest] [--images-only]
Exit 0 written, 1 refused (every reason printed).
"""
import hashlib
import json
import pathlib
import re
import subprocess
import sys

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent.parent
LIBS = ROOT.parent / "libs-Tools"
GAME_VERSION = "1.0.32"   # libs-Tools/CURRENT-GAME-VERSION.md; stale at the next game update
RIG = "tools/afh-autotest/run-autotest.ps1"

# file on the page <- frame from the rig (phase S, tools/afh-autotest/src/PhaseS.cs), kind, covers, what is in it,
# the page's words beside it (hero and feature shots only)
# 7th field: the run the frame comes from, when it is not the run given on the command line (the owner picked hero take A
# from 20261213-155627 on the round-2 page; 02-04 come from 20261213-162823; both runs tested 8066ca36).
# 8th field: the frame attestation, written after looking at each frame. "names": "none" in the schema's meaning (README-SCHEMA-v4.md:151:
# no other player's name or chat, no account name): 04 and 05 show only the rig's own test character, Keepertester, and say so in "shows".
CLEAN = {"overlay": "none", "names": "none", "paths": "none"}
SHOTS = [
    ("01-hero.jpg", "01-hero.png", "hero", "hero",
     "the Keeper Stone (a stump with blue speckled mushroom caps, a wrapped brown band, roots) in the middle of its round leash outline, four tamed boars around it, at midday in open meadow",
     "Raise a Keeper Stone, walk away, and that place keeps living", "20261213-155627", CLEAN),
    ("02-store-size.jpg", "02-store-size.png", "new-in", "store-size",
     "the Keeper Stone's store open at 6 columns by 3 rows (StoreWidth 6, StoreHeight 3): a full row of six stacks, a full column of three, the stump behind",
     None, None, CLEAN),
    ("03-leash-window.jpg", "03-leash-window.png", "window", "leash-window",
     "the leash window open, Square picked at a 12 m side, beside the mushroom-capped Keeper Stone, its square outline drawn on the grass",
     None, None, CLEAN),
    ("05-admin-panel.jpg", "04-admin-panel.png", "window", "admin-panel",
     "the F7 admin panel listing the Keeper Stone (owned by the rig's test character), with the red refusal line for a stone that still holds 10 items",
     None, None, CLEAN),
]

# Optional crop per page file, a box (left, top, right, bottom) in the 1920x1080 capture, taken BEFORE scaling: a window shot is
# shown nearer its real size this way (ITEM-STATS-LIVE-COPIES-AND-SERVERSYNC-FACTS.md section 6 crops 1280x720 for an inventory).
# The recorded resolution stays the capture's; the page file is never upscaled (v4 section 5).
CROPS = {}

# A shot taken in ANOTHER run, written only with --extra (after its own verdict): the owner's crop of the stone away from its
# pen (2026-12-13, "just crop the second one it looks fine"), centred on the Keeper Stone with its whole hover readout, the
# crafting pop-ups on the right left out. 816x459 is 16:9 at 1:1; a centred 960-wide box would reach the pop-ups at x~1330.
EXTRA = [
    ("04-stone-away-from-pen.jpg", "20261213-162823", "H-stone-away-from-pen.png", (512, 335, 1328, 794), "feature", "stone-away-from-pen",
     "the mushroom-capped Keeper Stone with its whole hover readout (raised by the rig's test character), the red line: all 3 animals live outside this leash",
     "A stone away from its pen leaves the herd be",
     {"overlay": "subject", "names": "none", "paths": "none"}),
]


def main(argv):
    if not argv:
        print(__doc__); return 1
    run = pathlib.Path(argv[0])
    attest = "--attest" in argv
    images_only = "--images-only" in argv
    errors = []
    manifest = json.loads((ROOT / "HexiumDist" / "manifest.json").read_text(encoding="utf-8-sig"))
    version = manifest["version_number"]
    staged = ROOT / "HexiumDist" / "plugins" / "AwayFromHome.dll"
    staged_hash = hashlib.sha256(staged.read_bytes()).hexdigest()
    ran = (run / "dll.sha256").read_text(encoding="utf-8-sig").lower() if (run / "dll.sha256").exists() else ""
    if staged_hash not in ran:
        errors.append(f"the run did not test the staged DLL {staged_hash[:12]} (its dll.sha256 does not list it)")
    date = re.match(r"(\d{4})(\d{2})(\d{2})-", run.name)
    if not date:
        errors.append(f"cannot read the date from the run folder name {run.name}")
    for name, frame, kind, covers, shows, claim, srun, fr in SHOTS:
        r = run.parent / srun if srun else run
        if not (r / "img" / frame).exists():
            errors.append(f"run {r.name} has no img/{frame}")
        ran_s = (r / "dll.sha256").read_text(encoding="utf-8-sig").lower() if (r / "dll.sha256").exists() else ""
        if staged_hash not in ran_s:
            errors.append(f"run {r.name} did not test the staged DLL {staged_hash[:12]}")
    if errors:
        for e in errors: print("make_shots: REFUSED:", e)
        return 1

    out = ROOT / "screenshots"
    out.mkdir(exist_ok=True)
    record = json.loads((out / "shots.json").read_text(encoding="utf-8"))
    shots = []
    for name, frame, kind, covers, shows, claim, srun, fr in SHOTS:
        r = run.parent / srun if srun else run
        img = Image.open(r / "img" / frame).convert("RGB")
        w, h = img.size
        if w < 1920 or h < 1080:
            errors.append(f"{frame} is {w}x{h}, under the 1920x1080 floor"); continue
        if name in CROPS:
            img = img.crop(CROPS[name])
        cw, ch = img.size
        scale = min(960 / cw, 600 / ch, 1.0)
        img = img.resize((round(cw * scale), round(ch * scale)), Image.LANCZOS) if scale < 1.0 else img
        dest = out / name
        quality = 88
        while True:   # 350 KiB a file at most (v4 section 5)
            img.save(dest, "JPEG", quality=quality, optimize=True, progressive=False)   # PIL writes no EXIF unless given one
            if dest.stat().st_size <= 358_400 or quality <= 60: break
            quality -= 6
        entry = {"file": f"screenshots/{name}", "sha256": "", "kind": kind, "covers": covers, "shows": shows,
                 "mod_version": version, "game_version": GAME_VERSION,
                 "date": f"{r.name[0:4]}-{r.name[4:6]}-{r.name[6:8]}", "resolution": f"{w}x{h}",
                 "method": "autotest", "rig": RIG, "dll_sha256": staged_hash}
        if claim: entry["claim"] = claim
        if attest: entry["frame"] = fr
        shots.append(entry)
        print(f"make_shots: {name} <- {frame} ({dest.stat().st_size} bytes, quality {quality})")
    if errors:
        for e in errors: print("make_shots: REFUSED:", e)
        return 1
    if "--extra" in argv:
        runs = run.parent
        for name, stamp, frame, box, kind, covers, shows, claim, fr in EXTRA:
            src = runs / stamp / "img" / frame
            ran_x = (runs / stamp / "dll.sha256").read_text(encoding="utf-8-sig").lower() if (runs / stamp / "dll.sha256").exists() else ""
            if staged_hash not in ran_x:
                print(f"make_shots: REFUSED: run {stamp} did not test the staged DLL"); return 1
            img = Image.open(src).convert("RGB").crop(box)
            dest = out / name
            img.save(dest, "JPEG", quality=88, optimize=True, progressive=False)
            entry = {"file": f"screenshots/{name}", "sha256": "", "kind": kind, "covers": covers, "shows": shows,
                     "mod_version": version, "game_version": GAME_VERSION, "date": f"{stamp[0:4]}-{stamp[4:6]}-{stamp[6:8]}",
                     "resolution": "1920x1080", "method": "autotest", "rig": RIG, "dll_sha256": staged_hash, "claim": claim}
            if attest: entry["frame"] = fr
            shots.append(entry)
            print(f"make_shots: {name} <- {stamp}/img/{frame} crop {box} ({dest.stat().st_size} bytes)")
    if images_only:
        return 0
    record.pop("_planned", None)
    record["shots"] = shots
    (out / "shots.json").write_text(json.dumps(record, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    forge = LIBS / "readme-forge" / "forge_readme.py"
    return subprocess.call([sys.executable, "-X", "utf8", "-I", str(forge), "--shots-hash", str(out / "shots.json")])


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
