"""Turns a fighter's raw Death_NN renders (Tools/fighterN_arena_frames.py <raw_dir> death) into game sprites.

Like the make_fighterN_arena_frames.py scripts (same scale, sharpening and feet-point pivot), but the fall is cropped
to its own box and written to its own folder, Assets/Art/Characters/FighterN/DeathFrames, so the fighter's other
frames keep theirs. Writes Death_NN.png and Death.json:
  pivot          [x, y] of the feet point, as fractions of the frame from its bottom-left (Unity's pivot)
  pixelsPerUnit  sprite import setting (the arena's 108: drawn 1:1 at 1080p)
  fps            playback rate; the game holds the last frame (lying still)

Run:  python Tools/make_death_frames.py <raw_dir> <fighter number 1-4>
A campaign enemy (Tools/grunt_enemy_frames.py, electro_enemy_frames.py or enemy_frames.py ... death):
      python Tools/make_death_frames.py <raw_dir> grunt | electro | corporal | sergeant | lieutenant | captain
(add "rise" for the frames of him getting back up, Rise_NNN into RiseFrames)
writes Assets/Art/Campaign/Stages/Stage_N_RANK/DeathFrames, facing right like their other frames (GRUNT and the
enemy_frames.py enemies are filmed facing left and flipped; ELECTRO is filmed facing right).
"""
import glob
import json
import os
import sys

from PIL import Image, ImageChops, ImageFilter, ImageOps

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ARENA_PPU = 108.0
UNITS_PER_METRE = {1: 2.2, 2: 2.4, 3: 2.2, 4: 2.2}     # as each fighter's make_fighterN_arena_frames.py
PAD = 12
HEIGHT = {"general": 1.2}      # VOID CAESAR stands taller than the other ranks (as make_enemy_frames.py)
SINK = 0.02          # metres below the floor that may still show (soles); below that the floor hides the body,
FADE = 0.03          # fading out over this many metres (AQUASTAR's hair lies thicker than her head)


# Campaign enemies: their stage folder and whether their renders face left (and are flipped to face right).
ENEMIES = {"grunt": ("Stage_1_GRUNT", True), "electro": ("Stage_2_SOLDIER", False),
           "corporal": ("Stage_3_CORPORAL", True), "sergeant": ("Stage_4_SERGEANT", True),
           "lieutenant": ("Stage_5_LIEUTENANT", True), "captain": ("Stage_6_CAPTAIN", True),
           "commander": ("Stage_7_COMMANDER", True), "general": ("Stage_8_GENERAL", True)}


def main(raw_dir, fighter, kind="Death"):
    with open(os.path.join(raw_dir, kind.lower() + ".json")) as fh:
        dv = json.load(fh)
    if fighter in ENEMIES:
        stage, mirror = ENEMIES[fighter]
        upm = 2.2 * HEIGHT.get(fighter, 1.0)
        out_dir = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", stage, kind + "Frames")
    else:
        upm, mirror = UNITS_PER_METRE[fighter], False
        out_dir = os.path.join(ROOT, "Assets", "Art", "Characters", f"Fighter{fighter}", kind + "Frames")
    paths = sorted(glob.glob(os.path.join(raw_dir, kind + "_*.png")))
    cut0 = dv["y"] + SINK * dv["pxPerMetre"]
    cut1 = cut0 + FADE * dv["pxPerMetre"]

    def under_floor_hidden(im):
        """The floor in front of whatever sinks below it: alpha fades to nothing from cut0 to cut1 (render rows)."""
        im = im.convert("RGBA")
        a = im.getchannel("A")
        ramp = Image.new("L", (1, im.height))
        ramp.putdata([255 if y <= cut0 else 0 if y >= cut1 else round(255 * (cut1 - y) / (cut1 - cut0))
                      for y in range(im.height)])
        im.putalpha(ImageChops.multiply(a, ramp.resize(im.size)))
        return im

    boxes = []
    for p in paths:
        with Image.open(p) as im:
            im = under_floor_hidden(im)
        boxes.append(im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox())
    union = [min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD,
             max(b[2] for b in boxes) + PAD, max(b[3] for b in boxes) + PAD]
    union[3] = max(union[3], int(dv["y"]) + PAD)          # keep the ground point inside the frame
    union[2] = max(union[2], int(dv["x"]) + PAD)
    downsample = ARENA_PPU * upm / dv["pxPerMetre"]
    w = round((union[2] - union[0]) * downsample)
    h = round((union[3] - union[1]) * downsample)

    os.makedirs(out_dir, exist_ok=True)
    for old in glob.glob(os.path.join(out_dir, kind + "_*.png")):
        os.remove(old)
    for p in paths:
        with Image.open(p) as im:
            small = under_floor_hidden(im).crop(union).resize((w, h), Image.LANCZOS)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=0.8, percent=80, threshold=1))
        rgb.putalpha(small.getchannel("A"))
        if mirror:
            rgb = ImageOps.mirror(rgb)
        rgb.save(os.path.join(out_dir, os.path.basename(p)), optimize=True)

    pivot = [(dv["x"] - union[0]) / (union[2] - union[0]), 1 - (dv["y"] - union[1]) / (union[3] - union[1])]
    if mirror:
        pivot[0] = 1 - pivot[0]
    ppu = dv["pxPerMetre"] * downsample / upm
    with open(os.path.join(out_dir, kind + ".json"), "w") as fh:
        json.dump({"pivot": [round(pivot[0], 4), round(pivot[1], 4)], "pixelsPerUnit": round(ppu, 2),
                   "fps": dv["fps"]}, fh, indent=2)
    print(f"{fighter}: {len(paths)} {kind.lower()} frames at {w}x{h}, pivot {pivot}, ppu {ppu:.1f}")


if __name__ == "__main__":
    who = sys.argv[2].lower()
    main(sys.argv[1], who if who in ENEMIES else int(who), *(a.title() for a in sys.argv[3:4]))
