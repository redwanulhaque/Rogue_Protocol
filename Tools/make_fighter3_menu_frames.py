"""Turns the raw renders from Tools/fighter3_menu_frames.py into AQUASTAR's character select frames.

As Tools/make_fighter2_menu_frames.py, but she only idles (she stands on the floor in front of the back-left bench
and never sits) and the frames are not mirrored. Crops every Idle frame to one shared box so they line up, and works
out where that box goes on the locker-room art so her feet are on the floor at FEET_AT. Writes
Assets/Art/Characters/Fighter3/MenuFrames/*.png, Menu.json ({"rect": [x0, y0, x1, y1] in pixels of the 1024x572 art,
loopFps}) and Fighter3/Portrait.png (the first idle frame).

Run:  python Tools/make_fighter3_menu_frames.py <raw_dir>
"""
import glob
import json
import os
import sys

from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "Fighter3", "MenuFrames")
FEET_AT = (405.0, 426.0)  # on the floor in front of the back-left bench, at the blue arrow (pixels of the 1024x572 art)
ART_PX_PER_M = 92.0       # the back benches are drawn at about 0.65 of the front ones (SENTRY: 141)
LOOP_FPS = 15             # the idle clip is 30 fps and every second frame is rendered
OUT_HEIGHT = 640
PAD = 12


def main(raw_dir):
    paths = sorted(glob.glob(os.path.join(raw_dir, "Idle_*.png")))

    def load(p):
        with Image.open(p) as im:
            return im.convert("RGBA")

    boxes = [load(p).getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox() for p in paths]
    union = (min(b[0] for b in boxes) - PAD, min(b[1] for b in boxes) - PAD,
             max(b[2] for b in boxes) + PAD, max(b[3] for b in boxes) + 4)

    with open(os.path.join(raw_dir, "anchors.json")) as fh:
        anchors = json.load(fh)
    fx, fy = anchors["feet"]
    k = ART_PX_PER_M / anchors["pxPerMetre"]
    rect = [round(FEET_AT[0] + (union[0] - fx) * k, 1), round(FEET_AT[1] + (union[1] - fy) * k, 1),
            round(FEET_AT[0] + (union[2] - fx) * k, 1), round(FEET_AT[1] + (union[3] - fy) * k, 1)]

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
        json.dump({"rect": rect, "loopFps": LOOP_FPS}, fh, indent=2)
    with Image.open(os.path.join(OUT_DIR, "Idle_000.png")) as im:
        im.save(os.path.join(os.path.dirname(OUT_DIR), "Portrait.png"), optimize=True)
    print(f"{len(paths)} frames at {w}x{OUT_HEIGHT}, rect {rect}")


if __name__ == "__main__":
    main(sys.argv[1])
