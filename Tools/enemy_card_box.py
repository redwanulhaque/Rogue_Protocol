"""Where a campaign enemy's body is in their idle frames, for their Chain of Command card.

An enemy's arena frames (Assets/Art/Campaign/Stages/Stage_N_RANK/Frames) all share one box, made big enough for every
move (a running stride, a jump, a spinning kick), so the standing body fills only part of each idle frame. The card
scales the frames so that part fills the card. Adds to the folder's Enemy.json:
  idleBox   [x0, y0, x1, y1] of the union of every Idle_NNN frame's opaque pixels, as fractions of the frame from its
            bottom-left (like Unity's pivot)
Called by Tools/make_grunt_enemy_frames.py and make_electro_enemy_frames.py; run alone on a stage's frames folder:
  python Tools/enemy_card_box.py Assets/Art/Campaign/Stages/Stage_2_SOLDIER/Frames
"""
import glob
import json
import os
import sys

from PIL import Image


def add_idle_box(frames_dir):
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
    with open(path, "w") as fh:
        json.dump(info, fh, indent=2)
    return idle_box


if __name__ == "__main__":
    print(add_idle_box(sys.argv[1]))
