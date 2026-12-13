"""Turns the raw side-view renders from Tools/fighter3_arena_frames.py into SOUL's training arena sprites
(the same frame groups and processing as SENTRY's, Tools/make_fighter1_arena_frames.py).

Crops every frame (Idle, Run, CrouchWalk, Crouch, Jump, Block, BlockHit, and his street brawler set: Punch / Chain2 /
Chain3 (jab, cross, hook), Uppercut (flying knee), Kick (hurricane kick), Sweep (leg sweep), Rush (Soul Rush's
pose)) to one shared box so they line up, halves them (the
renders are 2x), sharpens them, and records where the ground point between his feet is, so Unity can
pivot every sprite there. Writes Assets/Art/Characters/Fighter3/ArenaFrames/*.png and Arena.json:
  pivot          [x, y] of the feet point, as fractions of the frame from its bottom-left (Unity's pivot)
  pixelsPerUnit  sprite import setting that makes him HEIGHT_UNITS tall in the arena
  idleFps, runFps, crouchFps
  eye            [x, y] of his eye in the stance, as fractions of the frame from its bottom-left (eye laser origin)
  HoloIdle_NNN   every other stance frame as a bright, pale, scanlined hologram for the test dummy
                 (tinted cyan in Unity)
  runSpeed, crouchWalkSpeed   arena units per second that match the clips' strides (no foot sliding)
  crouchWalkMatch  the Crouch frame whose height matches the crouch-walk (so the game can ease between them)

Run:  python Tools/make_fighter3_arena_frames.py <raw_dir>
"""
import glob
import json
import os
import sys

from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "Fighter3", "ArenaFrames")
UNITS_PER_METRE = 2.2     # the same scale as SENTRY: SOUL is about 1.7 m tall -> about 3.7 of the arena's 10 units
ARENA_PPU = 108.0         # the arena background's pixels per unit: frames are made at exactly this scale, so at
                          # 1080p they draw 1:1 (sharp) instead of being shrunk by the GPU
PAD = 12
BODY_HALF_WIDTH = 0.45      # a hit connects when the fist / foot reaches the front of the target's body, not its middle


def main(raw_dir):
    with open(os.path.join(raw_dir, "pivot.json")) as fh:
        pv = json.load(fh)
    paths = []
    for group in ("Idle", "Run", "CrouchWalk", "Crouch", "Jump", "Block", "BlockHit",
                  "Punch", "Chain2", "Chain3", "Uppercut", "Kick", "Sweep", "Rush"):
        paths += sorted(glob.glob(os.path.join(raw_dir, group + "_*.png")))
    boxes = []
    for p in paths:
        with Image.open(p) as im:
            boxes.append(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
    union = [min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD,
             max(b[2] for b in boxes) + PAD, max(b[3] for b in boxes) + PAD]
    union[3] = max(union[3], int(pv["y"]) + PAD)          # keep the ground point inside the frame
    DOWNSAMPLE = ARENA_PPU * UNITS_PER_METRE / pv["pxPerMetre"]
    w = round((union[2] - union[0]) * DOWNSAMPLE)
    h = round((union[3] - union[1]) * DOWNSAMPLE)

    os.makedirs(OUT_DIR, exist_ok=True)
    for old in glob.glob(os.path.join(OUT_DIR, "*.png")):
        os.remove(old)
    for p in paths:
        with Image.open(p) as im:
            small = im.convert("RGBA").crop(union).resize((w, h), Image.LANCZOS)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=0.8, percent=80, threshold=1))
        rgb.putalpha(small.getchannel("A"))
        rgb.save(os.path.join(OUT_DIR, os.path.basename(p)), optimize=True)

    # Crouch frame closest in height (top of the head) to the crouch-walk cycle.
    def top(name):
        with Image.open(os.path.join(OUT_DIR, name)) as im:
            return im.getchannel("A").point(lambda v: 255 if v > 40 else 0).getbbox()[1]
    crouch_names = sorted(os.path.basename(p) for p in paths if os.path.basename(p).startswith("Crouch_"))
    walk_names = sorted(os.path.basename(p) for p in paths if os.path.basename(p).startswith("CrouchWalk_"))
    match = 0
    if crouch_names and walk_names:
        walk_top = sum(top(n) for n in walk_names) / len(walk_names)
        match = min(range(len(crouch_names)), key=lambda i: abs(top(crouch_names[i]) - walk_top))

    sub = pv.get("subframes", 1)
    atk_path = os.path.join(raw_dir, "attacks.json")
    atk = json.load(open(atk_path)) if os.path.exists(atk_path) else {}
    # Hologram copies of the stance for the test dummy: brightness only, lifted toward white, dark scanlines and
    # brighter edges, so Unity's tint gives the colour.
    import numpy as np
    for p in paths:
        name = os.path.basename(p)
        if not name.startswith("Idle_"):
            continue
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

    eye = None
    if "eye" in pv:            # the eye laser's origin, as a fraction of the frame from its bottom-left (like pivot)
        eye = [round((pv["eye"][0] - union[0]) / (union[2] - union[0]), 4),
               round(1 - (pv["eye"][1] - union[1]) / (union[3] - union[1]), 4)]
    pivot = [(pv["x"] - union[0]) / (union[2] - union[0]), 1 - (pv["y"] - union[1]) / (union[3] - union[1])]
    ppu = pv["pxPerMetre"] * DOWNSAMPLE / UNITS_PER_METRE

    def a(prefix, field, default=0):
        return atk.get(prefix, {}).get(field, default)

    chain = [p for p in ("Punch", "Chain2", "Chain3") if p in atk]

    def reach(*prefixes):
        """The shortest measured reach of these moves (so every hit of the chain lands from where the first did), plus
        the front half of the target's body; 0 (keep TrainingFighter's) if none was measured."""
        got = [a(p, "reach") for p in prefixes if "reach" in atk.get(p, {})]
        return round(min(got) + BODY_HALF_WIDTH, 2) if got else 0

    with open(os.path.join(OUT_DIR, "Arena.json"), "w") as fh:
        json.dump({"pivot": [round(pivot[0], 4), round(pivot[1], 4)], "pixelsPerUnit": round(ppu, 2),
                   "idleFps": 24, "runFps": 24 * sub, "crouchFps": 60 * sub,   # crouch down / up in about a third of a second (2 frames per 60 Hz refresh)
                   "blockFps": 60 * sub, "subframes": sub, "eye": eye,
                   # attacks are rendered for their playback rate (the speed-up is baked into the frames)
                   "attackFps": a("Punch", "fps", 60), "uppercutFps": a("Uppercut", "fps", 60),
                   "kickFps": a("Kick", "fps", 60), "sweepFps": a("Sweep", "fps", 60), "specialFps": a("Rush", "fps", 60),
                   "punchHit": a("Punch", "hit", 8), "chain2Hit": a("Chain2", "hit", 10), "chain3Hit": a("Chain3", "hit", 17),
                   "uppercutHit": a("Uppercut", "hit", 30), "kickHit": a("Kick", "hit", 36), "sweepHit": a("Sweep", "hit", 15),
                   # Measured at each hit by the render script: how far ahead of his feet the fist / foot / knee is
                   # (plus the front half of the target's body), and how high (where the sparks go).
                   "attackReach": reach(*chain), "uppercutReach": reach("Uppercut"), "kickReach": reach("Kick"),
                   "sweepReach": reach("Sweep"),
                   "impactHeights": [round(sum(a(p, "height") for p in chain) / max(1, len(chain)), 2),
                                     round(a("Uppercut", "height"), 2), round(a("Kick", "height"), 2),
                                     round(a("Rush", "height"), 2)],
                   "sweepImpactHeight": round(a("Sweep", "height"), 2),
                   "crouchWalkSpeed": round(pv["crouchWalkSpeed"] * UNITS_PER_METRE, 2), "crouchWalkMatch": match,
                   "runSpeed": round(pv["runSpeed"] * UNITS_PER_METRE, 2)}, fh, indent=2)
    # The eye in every frame (fighter3_arena_frames.py ... eyetrack), for the lightning around his eye.
    track = os.path.join(raw_dir, "EyeTrack.json")
    if os.path.exists(track):
        import shutil
        shutil.copyfile(track, os.path.join(OUT_DIR, "EyeTrack.json"))
    print(f"{len(paths)} frames at {w}x{h}, pivot {pivot}, ppu {ppu:.1f}")


if __name__ == "__main__":
    main(sys.argv[1])
