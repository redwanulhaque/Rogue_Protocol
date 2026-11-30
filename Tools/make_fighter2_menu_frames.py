"""Turns the raw renders from Tools/fighter2_menu_frames.py into LANKYLEGS' character select frames.

As Tools/make_fighter1_menu_frames.py (SENTRY's), but every frame is mirrored: he sits on the front-right bench,
facing into the room. Crops every frame (Seated, StandUp, SitDown, Idle) to one shared box so they line up, and works
out where that box goes on the locker-room art so the first seated frame has his hips on the bench's seat. Writes
Assets/Art/Characters/Fighter2/MenuFrames/*.png, Menu.json ({"rect": [x0, y0, x1, y1] in pixels of the 1024x572 art,
fps}) and Fighter2/Portrait.png (the first seated frame).

Run:  python Tools/make_fighter2_menu_frames.py <raw_dir>
"""
import glob
import json
import os
import sys

from PIL import Image, ImageFilter, ImageOps

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "Fighter2", "MenuFrames")
HIPS_AT = (800.0, 410.0)  # on the front-right bench's seat, toward the middle of the room (pixels of the 1024x572 art)
ART_PX_PER_M = 141.0      # the same scale as SENTRY on the front-left bench
OUT_HEIGHT = 640
PAD = 12


def main(raw_dir):
    paths = []
    for group in ("Seated", "StandUp", "SitDown", "Idle"):
        paths += sorted(glob.glob(os.path.join(raw_dir, group + "_*.png")))

    def load(p):
        with Image.open(p) as im:
            return ImageOps.mirror(im.convert("RGBA"))

    boxes = {}
    for p in paths:
        boxes[p] = load(p).getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox()
    union = (min(b[0] for b in boxes.values()) - PAD, min(b[1] for b in boxes.values()) - PAD,
             max(b[2] for b in boxes.values()) + PAD, max(b[3] for b in boxes.values()) + 4)

    with open(os.path.join(raw_dir, "anchors.json")) as fh:
        anchors = json.load(fh)
    hx, hy = anchors["size"] - anchors["hips"][0], anchors["hips"][1]     # mirrored
    k = ART_PX_PER_M / anchors["pxPerMetre"]
    rect = [round(HIPS_AT[0] + (union[0] - hx) * k, 1), round(HIPS_AT[1] + (union[1] - hy) * k, 1),
            round(HIPS_AT[0] + (union[2] - hx) * k, 1), round(HIPS_AT[1] + (union[3] - hy) * k, 1)]

    os.makedirs(OUT_DIR, exist_ok=True)
    names = {os.path.basename(p) for p in paths}
    for old in glob.glob(os.path.join(OUT_DIR, "*.png")):
        if os.path.basename(old) not in names:
            os.remove(old)
            if os.path.exists(old + ".meta"):
                os.remove(old + ".meta")
    w = round((union[2] - union[0]) * OUT_HEIGHT / (union[3] - union[1]))
    for p in paths:
        small = load(p).crop(union).resize((w, OUT_HEIGHT), Image.LANCZOS)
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
