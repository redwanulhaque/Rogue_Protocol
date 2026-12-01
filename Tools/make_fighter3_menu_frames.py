"""Turns the raw renders from Tools/fighter3_menu_frames.py into SOUL's character select frames
(the same processing as SENTRY's, Tools/make_fighter1_menu_frames.py; laid out for the back-right bench).

Crops every frame (Seated_NNN, StandUp_NNN, SitDown_NNN, Idle_NNN) to one shared box so they line up, sharpens them,
and works out where that box goes on the locker-room art so the first (seated) frame has his hips
mid-seat on the bench. Writes Assets/Art/Characters/Fighter3/MenuFrames/*.png and Menu.json:
{"rect": [x0, y0, x1, y1] in pixels of the 1024x572 art, "standUpFps": 12, "loopFps": 12, "seatedFps": 24},
and Fighter3/Portrait.png (the first seated frame), the fighter's art for the scene generator.

Run:  python Tools/make_fighter3_menu_frames.py <raw_dir>
"""
import glob
import json
import os
import sys

from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "Fighter3", "MenuFrames")
# Scale and placement on the 1024x572 locker-room art: in the seated frame the hip joint goes at HIPS_AT, on the
# back-right bench's seat toward the middle of the room (as LANKYLEGS sits on the front-right one), at ART_PX_PER_M
# art pixels per metre: 0.68 of the front benches' 141, as the back benches are about 0.68 as wide in the art. The renders are RENDER_PX_PER_M (2200 px over a 2.5 m orthographic camera). The
# Blender script writes the seated frame's hip position to anchors.json. His feet stay planted in every frame.
HIPS_AT = (701.0, 371.0)
ART_PX_PER_M = 96.0
RENDER_PX_PER_M = 2200 / 2.5
OUT_HEIGHT = 640          # about the on-screen size at 1080p, so Unity barely rescales it
PAD = 12                  # render pixels (the render is 2x)


def main(raw_dir):
    paths = []
    for group in ("Seated", "StandUp", "SitDown", "Idle"):
        paths += sorted(glob.glob(os.path.join(raw_dir, group + "_*.png")))
    boxes = {}
    for p in paths:
        with Image.open(p) as im:
            boxes[p] = im.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox()
    union = (min(b[0] for b in boxes.values()) - PAD, min(b[1] for b in boxes.values()) - PAD,
             max(b[2] for b in boxes.values()) + PAD, max(b[3] for b in boxes.values()) + 4)

    with open(os.path.join(raw_dir, "anchors.json")) as fh:
        hx, hy = json.load(fh)["hips"]
    k = ART_PX_PER_M / RENDER_PX_PER_M
    rect = [round(HIPS_AT[0] + (union[0] - hx) * k, 1), round(HIPS_AT[1] + (union[1] - hy) * k, 1),
            round(HIPS_AT[0] + (union[2] - hx) * k, 1), round(HIPS_AT[1] + (union[3] - hy) * k, 1)]

    os.makedirs(OUT_DIR, exist_ok=True)
    for old in glob.glob(os.path.join(OUT_DIR, "*.png")):
        os.remove(old)
    w = round((union[2] - union[0]) * OUT_HEIGHT / (union[3] - union[1]))
    for p in paths:
        with Image.open(p) as im:
            small = im.convert("RGBA").crop(union).resize((w, OUT_HEIGHT), Image.LANCZOS)
        # sharpen colour only (sharpening alpha would put halos on the edges)
        rgb = small.convert("RGB").filter(ImageFilter.UnsharpMask(radius=1.1, percent=70, threshold=2))
        rgb.putalpha(small.getchannel("A"))
        rgb.save(os.path.join(OUT_DIR, os.path.basename(p)), optimize=True)
    with open(os.path.join(OUT_DIR, "Menu.json"), "w") as fh:
        json.dump({"rect": rect, "standUpFps": 12, "loopFps": 12, "seatedFps": 24}, fh, indent=2)
    with Image.open(os.path.join(OUT_DIR, "Seated_000.png")) as im:
        im.save(os.path.join(os.path.dirname(OUT_DIR), "Portrait.png"), optimize=True)
    print(f"{len(paths)} frames at {w}x{OUT_HEIGHT}, rect {rect}")


if __name__ == "__main__":
    main(sys.argv[1])
