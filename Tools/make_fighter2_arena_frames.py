"""Turns the raw side-view renders from Tools/fighter2_arena_frames.py into LANKYLEGS' training arena sprites.

Same steps as Tools/make_fighter1_arena_frames.py (SENTRY): crops every frame to one shared box so they line up,
scales them to the arena's pixels per unit, sharpens them, and records the ground point between his feet as the
sprite pivot. Also writes the hologram copies of his stance for the sparring dummy.
Writes Assets/Art/Characters/Fighter2/ArenaFrames/*.png and Arena.json. (His character select art comes from
Tools/make_fighter2_menu_frames.py.)

Arena.json, on top of SENTRY's fields (see MenuSceneGenerator.ArenaFramesLayout):
  punchHit / chain2Hit / chain3Hit   hit frames of Kick1 / Kick2 / Kick3 (the J chain)
  uppercutHit, kickHit, sweepHit     UpKick (W + J), ForwardKick (A / D + J), DownKick (S + J)
  attackReach, uppercutReach, kickReach, sweepReach   how far ahead of him each move connects (arena units), from
                                     where the kicking foot really is at the hit
  impactHeights, sweepImpactHeight   how high the foot is at the hit (sparks go there)
  pistonFoot, pistonCharge, pistonHold, pistonRetract   the Piston Strike: the sole when the leg locks out, timing

Run:  python Tools/make_fighter2_arena_frames.py <raw_dir>
"""
import glob
import json
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FIGHTER_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "Fighter2")
OUT_DIR = os.path.join(FIGHTER_DIR, "ArenaFrames")
ARENA_PPU = 108.0
PAD = 12
GROUPS = ("Idle", "Run", "CrouchWalk", "Crouch", "Jump", "Block", "BlockHit",
          "Kick1", "Kick2", "Kick3", "UpKick", "ForwardKick", "DownKick", "Piston")
BODY_HALF_WIDTH = 0.45      # a hit connects when the foot reaches the front of the target's body, not its middle


def main(raw_dir):
    with open(os.path.join(raw_dir, "pivot.json")) as fh:
        pv = json.load(fh)
    with open(os.path.join(raw_dir, "attacks.json")) as fh:
        atk = json.load(fh)
    upm = pv["unitsPerMetre"]
    paths = []
    for group in GROUPS:
        paths += sorted(glob.glob(os.path.join(raw_dir, group + "_*.png")))
    boxes = []
    for p in paths:
        with Image.open(p) as im:
            boxes.append(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
    union = [min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD,
             max(b[2] for b in boxes) + PAD, max(b[3] for b in boxes) + PAD]
    union[3] = max(union[3], int(pv["y"]) + PAD)
    downsample = ARENA_PPU * upm / pv["pxPerMetre"]
    w = round((union[2] - union[0]) * downsample)
    h = round((union[3] - union[1]) * downsample)

    # Replace the frames; .meta files of frames that are written again are kept (Unity keeps their IDs).
    os.makedirs(OUT_DIR, exist_ok=True)
    names = {os.path.basename(p) for p in paths}
    for old in glob.glob(os.path.join(OUT_DIR, "*.png")):
        if os.path.basename(old) not in names and not os.path.basename(old).startswith("HoloIdle_"):
            os.remove(old)
            if os.path.exists(old + ".meta"):
                os.remove(old + ".meta")
    for p in paths:
        with Image.open(p) as im:
            small = im.convert("RGBA").crop(union).resize((w, h), Image.LANCZOS)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=0.8, percent=80, threshold=1))
        rgb.putalpha(small.getchannel("A"))
        rgb.save(os.path.join(OUT_DIR, os.path.basename(p)), optimize=True)

    def top(name):
        with Image.open(os.path.join(OUT_DIR, name)) as im:
            return im.getchannel("A").point(lambda v: 255 if v > 40 else 0).getbbox()[1]
    crouch_names = sorted(n for n in names if n.startswith("Crouch_"))
    walk_names = sorted(n for n in names if n.startswith("CrouchWalk_"))
    match = 0
    if crouch_names and walk_names:
        walk_top = sum(top(n) for n in walk_names) / len(walk_names)
        match = min(range(len(crouch_names)), key=lambda i: abs(top(crouch_names[i]) - walk_top))

    # Hologram copies of the stance for the sparring dummy (as SENTRY's).
    holo = 0
    for old in glob.glob(os.path.join(OUT_DIR, "HoloIdle_*.png")):
        os.remove(old)
    for name in sorted(n for n in names if n.startswith("Idle_")):
        idx = int(name.rsplit("_", 1)[1][:-4])
        if idx % 2:
            continue
        with Image.open(os.path.join(OUT_DIR, name)) as im:
            a = np.asarray(im.convert("RGBA")).astype(np.float32) / 255.0
        lum = np.clip(0.35 + (a[..., :3] @ np.array([0.3, 0.55, 0.15], np.float32)) * 1.6, 0, 1)
        alpha = a[..., 3]
        inner = np.asarray(Image.fromarray((alpha * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(5)), np.float32) / 255.0
        edge = np.clip(alpha - inner, 0, 1)
        rows = np.arange(lum.shape[0])[:, None]
        v = np.clip(lum * np.where(rows % 4 < 2, 1.0, 0.72) + edge * 0.6, 0, 1)
        rgba = np.dstack([v * 0.85, v * 0.97, v, alpha * 0.92])
        Image.fromarray((rgba * 255).astype(np.uint8)).save(os.path.join(OUT_DIR, f"HoloIdle_{idx // 2:03d}.png"), optimize=True)
        holo += 1

    pivot = [(pv["x"] - union[0]) / (union[2] - union[0]), 1 - (pv["y"] - union[1]) / (union[3] - union[1])]
    ppu = pv["pxPerMetre"] * downsample / upm
    sub = pv.get("subframes", 1)

    def a(prefix, field, default=0):
        return atk.get(prefix, {}).get(field, default)

    chain = [p for p in ("Kick1", "Kick2", "Kick3") if p in atk]
    piston = atk.get("Piston", {})
    layout = {
        "pivot": [round(pivot[0], 4), round(pivot[1], 4)], "pixelsPerUnit": round(ppu, 2),
        "idleFps": 24, "runFps": 24 * sub, "crouchFps": 60 * sub, "blockFps": 60 * sub, "subframes": sub,
        "attackFps": a("Kick1", "fps", 60), "uppercutFps": a("UpKick", "fps", 60), "kickFps": a("ForwardKick", "fps", 60),
        "sweepFps": a("DownKick", "fps", 60), "specialFps": piston.get("fps", 60),
        "punchHit": a("Kick1", "hit"), "chain2Hit": a("Kick2", "hit"), "chain3Hit": a("Kick3", "hit"),
        "uppercutHit": a("UpKick", "hit"), "kickHit": a("ForwardKick", "hit"), "sweepHit": a("DownKick", "hit"),
        # One reach for the whole chain (the shortest of the three), so every kick of the chain lands from where the
        # first one did.
        "attackReach": round(min(a(p, "reach") for p in chain) + BODY_HALF_WIDTH, 2) if chain else 0,
        "uppercutReach": round(a("UpKick", "reach") + BODY_HALF_WIDTH, 2),
        "kickReach": round(a("ForwardKick", "reach") + BODY_HALF_WIDTH, 2),
        "sweepReach": round(a("DownKick", "reach") + BODY_HALF_WIDTH, 2),
        "impactHeights": [round(sum(a(p, "height") for p in chain) / max(1, len(chain)), 2),
                          round(a("UpKick", "height"), 2), round(a("ForwardKick", "height"), 2),
                          round(piston.get("pistonFoot", [0, 3])[1], 2)],
        "sweepImpactHeight": round(a("DownKick", "height"), 2),
        "pistonFoot": piston.get("pistonFoot"), "pistonCharge": piston.get("pistonCharge", 0.35),
        "pistonHoldFrame": piston.get("pistonHoldFrame", 12), "pistonHip": piston.get("pistonHip"),
        "pistonKnee": piston.get("pistonKnee"), "pistonAnkle": piston.get("pistonAnkle"),
        "pistonStandingFoot": piston.get("pistonStandingFoot"),
        "pistonHold": piston.get("pistonHold", 0.2), "pistonRetract": piston.get("pistonRetract", 0.1),
        "crouchWalkSpeed": round(pv["crouchWalkSpeed"] * upm, 2), "crouchWalkMatch": match,
        "runSpeed": round(pv["runSpeed"] * upm, 2),
    }
    with open(os.path.join(OUT_DIR, "Arena.json"), "w") as fh:
        json.dump(layout, fh, indent=2)
    print(f"{len(paths)} frames at {w}x{h} (+{holo} hologram), pivot {pivot}, ppu {ppu:.1f}")
    print(json.dumps({k: v for k, v in layout.items() if "Reach" in k or "Height" in k or k.startswith("piston")}))


if __name__ == "__main__":
    main(sys.argv[1])
