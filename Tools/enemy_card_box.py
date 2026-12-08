"""Where a campaign enemy's body is in their idle frames, for their Chain of Command card.

An enemy's arena frames (Assets/Art/Campaign/Stages/Stage_N_RANK/Frames) all share one box, made big enough for every
move (a running stride, a jump, a spinning kick), so the standing body fills only part of each idle frame. The card
scales the frames so that part fills the card. Adds to the folder's Enemy.json:
  idleBox     [x0, y0, x1, y1] of the union of every Idle_NNN frame's opaque pixels, as fractions of the frame from its
              bottom-left (like Unity's pivot)
  cardCentre  only with centre_on_body: the x (a fraction) of the body itself, hips and legs, so the card centres the
              body rather than the whole outline (ELECTRO: both wings spread to one side; their tips get trimmed)
Called by Tools/make_grunt_enemy_frames.py and make_electro_enemy_frames.py; run alone on a stage's frames folder:
  python Tools/enemy_card_box.py Assets/Art/Campaign/Stages/Stage_2_SOLDIER/Frames [--centre-on-body]
"""
import glob
import json
import os
import sys

from PIL import Image


def body_centre(frames_dir, idle_box):
    """x (a fraction of the frame) of the middle of the hips and legs in Idle_000: the rows from the feet up to 55% of
    the body's height, which leave out wings and raised arms."""
    with Image.open(os.path.join(frames_dir, "Idle_000.png")) as im:
        alpha = im.getchannel("A")
        w, h = im.size
    y_feet = int((1 - idle_box[1]) * h)
    y_hips = int((1 - (idle_box[1] + 0.55 * (idle_box[3] - idle_box[1]))) * h)
    xs = [x for y in range(y_hips, y_feet) for x in range(w) if alpha.getpixel((x, y)) > 128]
    return round(sum(xs) / len(xs) / w, 4) if xs else None


def add_idle_box(frames_dir, centre_on_body=False):
    box, size = None, None
    for p in sorted(glob.glob(os.path.join(frames_dir, "Idle_*.png"))):
        with Image.open(p) as im:
            size = im.size
            b = im.getchannel("A").point(lambda v: 255 if v > 24 else 0).getbbox()
        if b:
            box = b if box is None else (min(box[0], b[0]), min(box[1], b[1]), max(box[2], b[2]), max(box[3], b[3]))
    if box is None:
        return None
    w, h = size
    idle_box = [round(box[0] / w, 4), round(1 - box[3] / h, 4), round(box[2] / w, 4), round(1 - box[1] / h, 4)]
    path = os.path.join(frames_dir, "Enemy.json")
    with open(path) as fh:
        info = json.load(fh)
    info["idleBox"] = idle_box
    centre = body_centre(frames_dir, idle_box) if centre_on_body else None
    if centre is not None:
        info["cardCentre"] = centre
    else:
        info.pop("cardCentre", None)
    with open(path, "w") as fh:
        json.dump(info, fh, indent=2)
    return idle_box


if __name__ == "__main__":
    print(add_idle_box(sys.argv[1], centre_on_body="--centre-on-body" in sys.argv[2:]))
