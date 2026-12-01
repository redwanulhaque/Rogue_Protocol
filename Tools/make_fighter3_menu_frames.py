"""Turns the raw renders from Tools/fighter3_menu_frames.py into SOUL's character select frames.

He's on the floor to AQUASTAR's right (as she is, Tools/make_fighter4_menu_frames.py): crops every frame (Wait,
StandUp, Idle: see fighter3_menu_frames.py) to one shared box so they line up, sharpens them, and works out
where that box goes on the locker-room art so his feet are on the floor at FEET_AT. Writes
Assets/Art/Characters/Fighter3/MenuFrames/*.png, Menu.json ({"rect": [x0, y0, x1, y1] in pixels of the 1024x572 art,
and the frame rates}).

Run:  python Tools/make_fighter3_menu_frames.py <raw_dir>
"""
import glob
import json
import os
import sys

from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "Fighter3", "MenuFrames")
# Placement on the 1024x572 locker-room art: his feet (the point between them, written to anchors.json by the Blender
# script) go at FEET_AT, on the floor to AQUASTAR's right, at her scale (ART_PX_PER_M, as in make_fighter4_menu_frames).
FEET_AT = (620.0, 458.0)
ART_PX_PER_M = 120.0
RENDER_PX_PER_M = 2200 / 2.5
OUT_HEIGHT = 640          # about the on-screen size at 1080p, so Unity barely rescales it
PAD = 12                  # render pixels (the render is 2x)


def main(raw_dir):
    paths = []
    for group in ("Wait", "StandUp", "Idle", "SitDown"):
        paths += sorted(glob.glob(os.path.join(raw_dir, group + "_*.png")))
    boxes = {}
    for p in paths:
        with Image.open(p) as im:
            boxes[p] = im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox()
    union = (min(b[0] for b in boxes.values()) - PAD, min(b[1] for b in boxes.values()) - PAD,
             max(b[2] for b in boxes.values()) + PAD, max(b[3] for b in boxes.values()) + 4)

    with open(os.path.join(raw_dir, "anchors.json")) as fh:
        fx, fy = json.load(fh)["feet"]
    k = ART_PX_PER_M / RENDER_PX_PER_M
    rect = [round(FEET_AT[0] + (union[0] - fx) * k, 1), round(FEET_AT[1] + (union[1] - fy) * k, 1),
            round(FEET_AT[0] + (union[2] - fx) * k, 1), round(FEET_AT[1] + (union[3] - fy) * k, 1)]

    os.makedirs(OUT_DIR, exist_ok=True)
    for old in glob.glob(os.path.join(OUT_DIR, "*.png")):
        os.remove(old)
        if os.path.exists(old + ".meta"):
            os.remove(old + ".meta")
    w = round((union[2] - union[0]) * OUT_HEIGHT / (union[3] - union[1]))
    for p in paths:
        with Image.open(p) as im:
            small = im.convert("RGBA").crop(union).resize((w, OUT_HEIGHT), Image.LANCZOS)
        # sharpen colour only (sharpening alpha would put halos on the edges)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=1.1, percent=70, threshold=2))
        rgb.putalpha(small.getchannel("A"))
        rgb.save(os.path.join(OUT_DIR, os.path.basename(p)), optimize=True)
    with open(os.path.join(OUT_DIR, "Menu.json"), "w") as fh:
        json.dump({"rect": rect, "seatedFps": 15, "standUpFps": 15, "loopFps": 12}, fh, indent=2)   # sitting / getting up are 30 fps clips, the stance 24
    print(f"{len(paths)} frames at {w}x{OUT_HEIGHT}, rect {rect}")


if __name__ == "__main__":
    main(sys.argv[1])
