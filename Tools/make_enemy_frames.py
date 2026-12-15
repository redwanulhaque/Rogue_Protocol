"""Turns the raw renders from Tools/enemy_frames.py into a campaign enemy's arena sprites and portrait: the same
processing as GRUNT's (Tools/make_grunt_enemy_frames.py), into the enemy's own stage folder.

  Assets/Art/Campaign/Stages/Stage_N_RANK/Frames/<Prefix>_NN(N).png   cropped to one shared box, scaled to the
                                         arena's pixels per unit, sharpened, flipped to face right (as GRUNT's)
  Assets/Art/Campaign/Stages/Stage_N_RANK/Frames/Enemy.json   pivot, pixelsPerUnit, idleFps, the moves' rates and
                                         speeds, and per attack its frames, hits and fps (GRUNT's format), plus
                                         "madeBy": "enemy_frames" (Rogue Protocol > Set Up Campaign Stage Enemies
                                         fills the stage scenes whose frames carry it)
  Assets/Art/Campaign/Stages/Stage_N_RANK/Portrait.png   the three-quarter-front render, cropped (facing left)

Run:  python Tools/make_enemy_frames.py <RANK> <raw_dir>
With "wide" after it, only the attacks rendered by enemy_frames.py's wide mode are replaced: they are cropped to their
own (larger) box, and Enemy.json gets their own pivot (attacks.<Prefix>.pivot).
"""
import glob
import json
import os
import sys

from PIL import Image, ImageFilter, ImageOps

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
# Order matches Assets/Scripts/Core/CampaignRoster.cs (the stage scene / folder is Stage_<n>_<RANK>).
RANKS = ["GRUNT", "SOLDIER", "CORPORAL", "SERGEANT", "LIEUTENANT", "CAPTAIN", "COMMANDER", "GENERAL"]
UNITS_PER_METRE = 2.2     # the fighters' and GRUNT's scale
HEIGHT = {"GENERAL": 1.2}     # VOID CAESAR stands taller than the other ranks (arena units per metre x this)
ARENA_PPU = 108.0
PAD = 12
PORTRAIT_HEIGHT = 940     # about GRUNT's


def wide(rank, raw_dir):
    """Replaces the attacks in raw_dir, each with its own box and pivot. Their timing must not have changed."""
    rank = rank.upper()
    upm = UNITS_PER_METRE * HEIGHT.get(rank, 1.0)
    out_dir = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", f"Stage_{RANKS.index(rank) + 1}_{rank}", "Frames")
    with open(os.path.join(raw_dir, "pivot.json")) as fh:
        pv = json.load(fh)
    with open(os.path.join(raw_dir, "attacks.json")) as fh:
        rendered = json.load(fh)
    with open(os.path.join(out_dir, "Enemy.json")) as fh:
        info = json.load(fh)
    scale = ARENA_PPU * upm / pv["pxPerMetre"]
    for prefix in sorted({os.path.basename(p).rsplit("_", 1)[0] for p in glob.glob(os.path.join(raw_dir, "*_*.png"))}):
        paths = sorted(glob.glob(os.path.join(raw_dir, prefix + "_*.png")))
        attack = info["attacks"][prefix]
        if len(paths) != attack["frames"] or rendered[prefix]["hits"] != attack["hits"]:
            sys.exit(f"{rank} {prefix}: {len(paths)} frames, hits {rendered[prefix]['hits']}; the game has {attack}")
        boxes = []
        for p in paths:
            with Image.open(p) as im:
                boxes.append(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
        x0, y0 = min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD
        x1, y1 = max(b[2] for b in boxes) + PAD, max(max(b[3] for b in boxes), int(pv["y"])) + PAD
        size = (round((x1 - x0) * scale), round((y1 - y0) * scale))
        for p in paths:
            with Image.open(p) as im:
                small = im.convert("RGBA").crop((x0, y0, x1, y1)).resize(size, Image.LANCZOS)
            rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=0.8, percent=80, threshold=1))
            rgb.putalpha(small.getchannel("A"))
            ImageOps.mirror(rgb).save(os.path.join(out_dir, os.path.basename(p)), optimize=True)
        attack["pivot"] = [round(1 - (pv["x"] - x0) / (x1 - x0), 4), round(1 - (pv["y"] - y0) / (y1 - y0), 4)]
        print(f"{rank} {prefix}: {len(paths)} frames at {size[0]}x{size[1]}, pivot {attack['pivot']}")
    with open(os.path.join(out_dir, "Enemy.json"), "w") as fh:
        json.dump(info, fh, indent=2)


def main(rank, raw_dir):
    rank = rank.upper()
    upm = UNITS_PER_METRE * HEIGHT.get(rank, 1.0)
    stage = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", f"Stage_{RANKS.index(rank) + 1}_{rank}")
    out_dir = os.path.join(stage, "Frames")
    with open(os.path.join(raw_dir, "pivot.json")) as fh:
        pv = json.load(fh)
    paths = sorted(p for pre in ("Idle", "Run", "CrouchWalk", "Crouch", "Jump", "Jab", "Elbow", "Kick", "Special", "Scissor", "Uppercut", "Heavy", "LowKick", "Guard")
                   for p in glob.glob(os.path.join(raw_dir, pre + "_*.png")))
    # Frames left over from an earlier, longer render of an attack (its attacks.json says how many it has now).
    with open(os.path.join(raw_dir, "attacks.json")) as fh:
        counts = {k: v["frames"] for k, v in json.load(fh).items() if isinstance(v, dict) and "frames" in v}

    def current(p):
        pre, num = os.path.basename(p)[:-4].rsplit("_", 1)
        return pre not in counts or int(num) < counts[pre]
    paths = [p for p in paths if current(p)]
    boxes = []
    for p in paths:
        with Image.open(p) as im:
            boxes.append(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
    union = [min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD,
             max(b[2] for b in boxes) + PAD, max(b[3] for b in boxes) + PAD]
    union[3] = max(union[3], int(pv["y"]) + PAD)
    scale = ARENA_PPU * upm / pv["pxPerMetre"]
    w = round((union[2] - union[0]) * scale)
    h = round((union[3] - union[1]) * scale)

    # Replace the frames; .meta files of frames written again are kept (Unity keeps their IDs).
    os.makedirs(out_dir, exist_ok=True)
    names = {os.path.basename(p) for p in paths}
    for old in glob.glob(os.path.join(out_dir, "*.png")):
        if os.path.basename(old) not in names:
            os.remove(old)
            if os.path.exists(old + ".meta"):
                os.remove(old + ".meta")
    for p in paths:
        with Image.open(p) as im:
            small = im.convert("RGBA").crop(union).resize((w, h), Image.LANCZOS)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=0.8, percent=80, threshold=1))
        rgb.putalpha(small.getchannel("A"))
        ImageOps.mirror(rgb).save(os.path.join(out_dir, os.path.basename(p)), optimize=True)

    px = (pv["x"] - union[0]) / (union[2] - union[0])
    pivot = [1 - px, 1 - (pv["y"] - union[1]) / (union[3] - union[1])]     # x mirrored with the frames
    ppu = pv["pxPerMetre"] * scale / upm
    info = {"madeBy": "enemy_frames", "rank": rank,
            "pivot": [round(pivot[0], 4), round(pivot[1], 4)], "pixelsPerUnit": round(ppu, 2),
            "idleFps": pv.get("idleFps", 30)}
    with open(os.path.join(raw_dir, "moves.json")) as fh:
        mv = json.load(fh)
    sub = mv.get("subframes", 2)
    info.update({"runFps": 24 * sub, "crouchWalkFps": 24 * sub, "crouchFps": 60 * sub,
                 "runSpeed": round(mv["runSpeed"] * upm, 2),
                 "crouchWalkSpeed": round(mv["crouchWalkSpeed"] * upm, 2)})
    with open(os.path.join(raw_dir, "attacks.json")) as fh:
        atk = json.load(fh)
    for a in atk.values():
        if "travel" in a:
            a["travel"] = round(a["travel"] * upm, 2)
        if "origin" in a:          # where the special's effect starts: metres -> arena units (facing right)
            a["origin"] = [round(v * upm, 3) for v in a["origin"]]
        if "travelCurve" in a:     # the special's own path, per frame: metres -> arena units
            a["travelCurve"] = [round(v * upm, 3) for v in a["travelCurve"]]
    info["attacks"] = atk
    with open(os.path.join(out_dir, "Enemy.json"), "w") as fh:
        json.dump(info, fh, indent=2)

    portrait = os.path.join(raw_dir, "Portrait.png")
    if os.path.exists(portrait):
        with Image.open(portrait) as im:
            im = im.convert("RGBA")
            im = im.crop(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
        k = PORTRAIT_HEIGHT / im.height
        im = im.resize((round(im.width * k), PORTRAIT_HEIGHT), Image.LANCZOS)
        rgb = im.convert("RGB").filter(ImageFilter.UnsharpMask(radius=0.8, percent=60, threshold=1))
        rgb.putalpha(im.getchannel("A"))
        rgb.save(os.path.join(stage, "Portrait.png"), optimize=True)
    print(f"{rank}: {len(paths)} frames at {w}x{h}, pivot {pivot}, ppu {ppu:.1f}")


if __name__ == "__main__":
    (wide if sys.argv[3:] == ["wide"] else main)(sys.argv[1], sys.argv[2])
