#!/usr/bin/env python3
"""Check Translations/<Language>/awayfromhome.json against the English compiled into AFHLocalization.cs (9L schema;
adapted from DvergrAllies' tools/check_translations.py, token prefix afh_).

Every check ends PASS or FAIL with a denominator. A missing key is not an error (English shows), only reported.
  python -X utf8 -I tools/check_translations.py
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
LANGS = ["English", "German", "French", "Spanish", "Portuguese_Brazilian", "Russian", "Polish", "Chinese", "Korean", "Japanese"]
FORBIDDEN = set(" (){}[]+-!?/\\&%,.:-=<>\n")      # where Valheim's Localization ends a $word
src = (ROOT / "AFHLocalization.cs").read_text(encoding="utf-8")
block = src[src.index("Dictionary<string, string> English"):]
block = block[:block.index("};")]
english = {k: json.loads('"' + v + '"') for k, v in re.findall(r'\{\s*"(afh_\w+)",\s*"((?:[^"\\]|\\.)*)"\s*\}', block)}

checks, fails, notes = 0, [], []


def need(ok, msg):
    global checks
    checks += 1
    if not ok:
        fails.append(msg)


need(len(english) > 0, "no English dictionary found in AFHLocalization.cs")
for key in english:
    need(not (set(key) & FORBIDDEN), f"token {key} holds a character that ends a Valheim $word")

files = list(ROOT.glob("*.cs")) + list((ROOT / "UI").glob("*.cs")) + list((ROOT / "COMPAT").glob("*.cs"))
code = "".join(p.read_text(encoding="utf-8") for p in files if p.name != "AFHLocalization.cs")
# every $afh_ token the code writes, anywhere in a string ("[...] $afh_hover_open" included)
used = set(re.findall(r'\$(afh_[a-z_]+[a-z])', code))
# built tokens: the keeper's phases, from every ActivePhase it sets (AFHText.Phase builds "afh_phase_" + phase)
phases = set(re.findall(r'ActivePhase\s*(?:\{[^}]*\})?\s*=\s*"(\w+)"', (ROOT / "KeeperManager.cs").read_text(encoding="utf-8")))
used |= {"afh_phase_" + p.lower() for p in phases}
# the reply tokens FromWire looks up by name
used |= set(re.findall(r'"(afh_reply_\w+)"', src))
for key in sorted(used):
    need(key in english, f"code uses ${key} but it has no English text")
unused = sorted(set(english) - used - {"afh_reply_holds", "afh_reply_leash_set", "afh_pen_circle", "afh_pen_square", "afh_pen_rect"})
unused = [k for k in unused if ("$" + k) not in src]
need(not unused, f"English has tokens nothing uses: {', '.join(unused)}")

for lang in LANGS:
    path = ROOT / "Translations" / lang / "awayfromhome.json"
    need(path.is_file(), f"{lang}: {path.relative_to(ROOT)} missing")
    if not path.is_file():
        continue
    raw = path.read_bytes()
    need(not raw.startswith(b"\xef\xbb\xbf"), f"{lang}: file has a UTF-8 BOM")
    try:
        data = json.loads(raw.decode("utf-8"))
    except Exception as e:      # noqa: BLE001
        need(False, f"{lang}: not valid UTF-8 JSON ({e})")
        continue
    for key, text in data.items():
        need(key in english, f"{lang}: unknown key {key}")
        need(isinstance(text, str), f"{lang}: {key} is not a string")
        if key not in english or not isinstance(text, str):
            continue
        want = sorted(set(re.findall(r"\$\d", english[key])))
        need(sorted(set(re.findall(r"\$\d", text))) == want, f"{lang}: {key} must keep the placeholders {want}")
        need(re.search(r"\$(?!\d)", text) is None, f"{lang}: {key} holds a '$' that is not $1/$2/$3 (Valheim would read it as a token)")
        need(re.search(r"\[[A-Za-z0-9_]+\]", text) is None, f"{lang}: {key} holds [word], which reads as a missing token")
    if lang == "English":
        need(data == english, "English JSON differs from the English compiled into AFHLocalization.cs")
    missing = [k for k in english if not data.get(k)]
    notes.append(f"{lang}: {len(english) - len(missing)} of {len(english)} keys" + (f" (English shows for: {', '.join(missing)})" if missing else ""))

print(f"  code uses {len(used)} tokens ({len(phases)} keeper phases built by name)")
for n in notes:
    print("  " + n)
print(f"check_translations: {len(fails)} failed of {checks} checks -> {'PASS' if not fails else 'FAIL'}")
for f in fails:
    print("  FAIL", f)
sys.exit(1 if fails else 0)
