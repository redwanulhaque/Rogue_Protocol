"""Turns the raw renders from Tools/grunt_enemy_frames.py into the GRUNT enemy's arena sprites (the same processing as
the fighters', Tools/make_fighter3_arena_frames.py).

Crops every frame (Idle, and the moves Run / CrouchWalk / Crouch / Jump if rendered) to one shared box, scales them to the arena's pixels per unit (the renders are 2x), sharpens
them and flips them to face right (they are filmed facing left; every arena sprite faces right and the game mirrors
it). Writes Assets/Art/Campaign/Stages/Stage_1_GRUNT/Frames/<Prefix>_NN(N).png and Enemy.json:
  pivot          [x, y] of the point between his feet, as fractions of the frame from its bottom-left (Unity's pivot)
  pixelsPerUnit  sprite import setting that makes him the right size next to the fighters
  idleFps        the clip's own frame rate
  runFps, crouchWalkFps, crouchFps      playback rates of the moves (rendered at 48 fps, like SENTRY's)
  runSpeed, crouchWalkSpeed             arena units per second matching the clips' strides (no foot sliding)
  attacks        per attack (Jab, Elbow, Kick, Hurricane): frames, hits, fps; Hurricane: spin [first, last] frames
                 and travel (arena units)

Run:  python Tools/make_grunt_enemy_frames.py <raw_dir>
"""
import glob
import json
import os
import sys

from PIL import Image, ImageFilter, ImageOps

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_1_GRUNT", "Frames")
UNITS_PER_METRE = 2.2     # the fighters' scale (make_fighter*_arena_frames.py)
ARENA_PPU = 108.0         # the arena's pixels per unit: frames are made at exactly this scale (1:1 at 1080p)
PAD = 12


def main(raw_dir):
    with open(os.path.join(raw_dir, "pivot.json")) as fh:
        pv = json.load(fh)
    paths = sorted(p for pre in ("Idle", "Run", "CrouchWalk", "Crouch", "Jump", "Jab", "Elbow", "Kick", "Hurricane")
                   for p in glob.glob(os.path.join(raw_dir, pre + "_*.png")))
    boxes = []
    for p in paths:
        with Image.open(p) as im:
            boxes.append(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
    union = [min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD,
             max(b[2] for b in boxes) + PAD, max(b[3] for b in boxes) + PAD]
    union[3] = max(union[3], int(pv["y"]) + PAD)          # keep the ground point inside the frame
    scale = ARENA_PPU * UNITS_PER_METRE / pv["pxPerMetre"]
    w = round((union[2] - union[0]) * scale)
    h = round((union[3] - union[1]) * scale)

    os.makedirs(OUT_DIR, exist_ok=True)
    for old in glob.glob(os.path.join(OUT_DIR, "*.png")):
        os.remove(old)
    for p in paths:
        with Image.open(p) as im:
            small = im.convert("RGBA").crop(union).resize((w, h), Image.LANCZOS)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=0.8, percent=80, threshold=1))
        rgb.putalpha(small.getchannel("A"))
        ImageOps.mirror(rgb).save(os.path.join(OUT_DIR, os.path.basename(p)), optimize=True)

    px = (pv["x"] - union[0]) / (union[2] - union[0])
    pivot = [1 - px, 1 - (pv["y"] - union[1]) / (union[3] - union[1])]     # x mirrored with the frames
    ppu = pv["pxPerMetre"] * scale / UNITS_PER_METRE
    info = {"pivot": [round(pivot[0], 4), round(pivot[1], 4)], "pixelsPerUnit": round(ppu, 2),
            "idleFps": pv.get("idleFps", 30)}
    moves_path = os.path.join(raw_dir, "moves.json")
    if os.path.exists(moves_path):
        with open(moves_path) as fh:
            mv = json.load(fh)
        sub = mv.get("subframes", 2)
        info.update({"runFps": 24 * sub, "crouchWalkFps": 24 * sub, "crouchFps": 60 * sub,
                     "runSpeed": round(mv["runSpeed"] * UNITS_PER_METRE, 2),
                     "crouchWalkSpeed": round(mv["crouchWalkSpeed"] * UNITS_PER_METRE, 2)})
    attacks_path = os.path.join(raw_dir, "attacks.json")
    if os.path.exists(attacks_path):
        with open(attacks_path) as fh:
            atk = json.load(fh)
        for a in atk.values():
            if "travel" in a:
                a["travel"] = round(a["travel"] * UNITS_PER_METRE, 2)
        info["attacks"] = atk
    with open(os.path.join(OUT_DIR, "Enemy.json"), "w") as fh:
        json.dump(info, fh, indent=2)
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import enemy_card_box
    enemy_card_box.add_idle_box(OUT_DIR)          # where his body is in the idle frames, for his campaign card
    print(f"{len(paths)} frames at {w}x{h}, pivot {pivot}, ppu {ppu:.1f}")


if __name__ == "__main__":
    main(sys.argv[1])
