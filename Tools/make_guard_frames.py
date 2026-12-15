"""Turns the raw renders of an enemy's boxing guard (Tools/guard_frames.py) into sprites, processed as his other frames
(Tools/make_enemy_frames.py) but cropped to their own box:

  Assets/Art/Campaign/Stages/Stage_N_RANK/GuardFrames/Guard_NN.png   facing right
  Assets/Art/Campaign/Stages/Stage_N_RANK/GuardFrames/Guard.json     pivot, pixelsPerUnit, fps

Rogue Protocol > Set Up Campaign Guards then puts them in the stage scenes.
Run:  python Tools/make_guard_frames.py <RANK> <raw_dir>
"""
import glob
import json
import os
import sys

from PIL import Image, ImageFilter, ImageOps

from make_enemy_frames import ARENA_PPU, HEIGHT, PAD, RANKS, ROOT, UNITS_PER_METRE

FILMED_FACING_RIGHT = {"SOLDIER"}         # ELECTRO; the others are filmed facing left


def main(rank, raw_dir):
    rank = rank.upper()
    out_dir = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", f"Stage_{RANKS.index(rank) + 1}_{rank}",
                           "GuardFrames")
    with open(os.path.join(raw_dir, "pivot.json")) as fh:
        pv = json.load(fh)
    with open(os.path.join(raw_dir, "guard.json")) as fh:
        guard = json.load(fh)
    paths = [os.path.join(raw_dir, f"Guard_{n:02d}.png") for n in range(guard["frames"])]
    boxes = []
    for p in paths:
        with Image.open(p) as im:
            boxes.append(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
            if boxes[-1][0] == 0 or boxes[-1][1] == 0 or boxes[-1][2] == im.width or boxes[-1][3] == im.height:
                print(f"warning: {rank} {os.path.basename(p)} reaches the edge of the picture")
    x0, y0 = min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD
    x1, y1 = max(b[2] for b in boxes) + PAD, max(max(b[3] for b in boxes), int(pv["y"])) + PAD
    scale = ARENA_PPU * UNITS_PER_METRE * HEIGHT.get(rank, 1.0) / pv["pxPerMetre"]
    size = (round((x1 - x0) * scale), round((y1 - y0) * scale))
    flip = rank not in FILMED_FACING_RIGHT
    os.makedirs(out_dir, exist_ok=True)
    for old in glob.glob(os.path.join(out_dir, "Guard_*.png")):
        if int(os.path.basename(old)[6:-4]) >= len(paths):
            os.remove(old)
    for p in paths:
        with Image.open(p) as im:
            small = im.convert("RGBA").crop((x0, y0, x1, y1)).resize(size, Image.LANCZOS)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=0.8, percent=80, threshold=1))
        rgb.putalpha(small.getchannel("A"))
        (ImageOps.mirror(rgb) if flip else rgb).save(os.path.join(out_dir, os.path.basename(p)), optimize=True)
    px = (pv["x"] - x0) / (x1 - x0)
    info = {"pivot": [round(1 - px if flip else px, 4), round(1 - (pv["y"] - y0) / (y1 - y0), 4)],
            "pixelsPerUnit": ARENA_PPU, "fps": guard["fps"]}
    with open(os.path.join(out_dir, "Guard.json"), "w") as fh:
        json.dump(info, fh, indent=2)
    print(f"{rank}: {len(paths)} guard frames at {size[0]}x{size[1]}, pivot {info['pivot']}")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
