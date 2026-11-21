"""Turns the raw side-view renders from Tools/fighter1_arena_frames.py into SENTRY's training arena sprites.

Crops every frame (Idle, Run, Crouch, Attack, CrouchAttack, AirAttack, Special, Block) to one shared box so they line up, halves them (the
renders are 2x), sharpens them, and records where the ground point between his feet is, so Unity can
pivot every sprite there. Writes Assets/Art/Characters/Fighter1/ArenaFrames/*.png and Arena.json:
  pivot          [x, y] of the feet point, as fractions of the frame from its bottom-left (Unity's pivot)
  pixelsPerUnit  sprite import setting that makes him HEIGHT_UNITS tall in the arena
  idleFps, runFps, crouchFps, attackFps, specialFps, blockFps

Also writes HoloIdle_NNN (every other idle frame) and HoloAttack_NN: bright, pale, scanlined
versions for the training arena's holographic sparring dummy (tinted cyan or red in Unity).

Run:  python Tools/make_fighter1_arena_frames.py <raw_dir>
"""
import glob
import json
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "Fighter1", "ArenaFrames")
UNITS_PER_METRE = 2.2     # SENTRY is about 2 m tall -> about 4.3 of the arena's 10 units of height
DOWNSAMPLE = 0.5          # renders are made at 2x for clean edges
PAD = 12


def main(raw_dir):
    with open(os.path.join(raw_dir, "pivot.json")) as fh:
        pv = json.load(fh)
    paths = []
    for group in ("Idle", "Run", "Crouch", "Attack", "CrouchAttack", "AirAttack", "Special", "Block"):
        paths += sorted(glob.glob(os.path.join(raw_dir, group + "_*.png")))
    boxes = []
    for p in paths:
        with Image.open(p) as im:
            boxes.append(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
    union = [min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD,
             max(b[2] for b in boxes) + PAD, max(b[3] for b in boxes) + PAD]
    union[3] = max(union[3], int(pv["y"]) + PAD)          # keep the ground point inside the frame
    w = round((union[2] - union[0]) * DOWNSAMPLE)
    h = round((union[3] - union[1]) * DOWNSAMPLE)

    os.makedirs(OUT_DIR, exist_ok=True)
    for old in glob.glob(os.path.join(OUT_DIR, "*.png")):
        os.remove(old)
    for p in paths:
        with Image.open(p) as im:
            small = im.convert("RGBA").crop(union).resize((w, h), Image.LANCZOS)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=1.0, percent=60, threshold=2))
        rgb.putalpha(small.getchannel("A"))
        rgb.save(os.path.join(OUT_DIR, os.path.basename(p)), optimize=True)

    # Hologram versions for the sparring dummy: brightness only, lifted and washed toward white,
    # with dark scanlines and brighter edges, so a tint in Unity gives it its colour.
    for p in paths:
        name = os.path.basename(p)
        idx = name.rsplit("_", 1)[1][:-4]
        if name.startswith("Idle_") and int(idx) % 2 == 0:
            out = f"HoloIdle_{int(idx) // 2:03d}.png"
        elif name.startswith("Attack_"):
            out = f"HoloAttack_{idx}.png"
        else:
            continue
        with Image.open(os.path.join(OUT_DIR, name)) as im:
            a = np.asarray(im.convert("RGBA")).astype(np.float32) / 255.0
        lum = a[..., :3] @ np.array([0.3, 0.55, 0.15], np.float32)
        lum = np.clip(0.35 + lum * 1.6, 0, 1)
        alpha = a[..., 3]
        edge = np.clip(alpha - np.asarray(Image.fromarray((alpha * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(5)),
                                          np.float32) / 255.0, 0, 1)
        rows = np.arange(lum.shape[0])[:, None]
        lum = lum * np.where(rows % 4 < 2, 1.0, 0.72) + edge * 0.6
        v = np.clip(lum, 0, 1)
        rgba = np.dstack([v * 0.85, v * 0.97, v, alpha * 0.92])
        Image.fromarray((rgba * 255).astype(np.uint8)).save(os.path.join(OUT_DIR, out), optimize=True)

    pivot = [(pv["x"] - union[0]) / (union[2] - union[0]), 1 - (pv["y"] - union[1]) / (union[3] - union[1])]
    ppu = pv["pxPerMetre"] * DOWNSAMPLE / UNITS_PER_METRE
    with open(os.path.join(OUT_DIR, "Arena.json"), "w") as fh:
        json.dump({"pivot": [round(pivot[0], 4), round(pivot[1], 4)], "pixelsPerUnit": round(ppu, 2),
                   "idleFps": 12, "runFps": 24, "crouchFps": 24,
                   "attackFps": 36, "specialFps": 30, "blockFps": 30}, fh, indent=2)
    print(f"{len(paths)} frames at {w}x{h}, pivot {pivot}, ppu {ppu:.1f}")


if __name__ == "__main__":
    main(sys.argv[1])
