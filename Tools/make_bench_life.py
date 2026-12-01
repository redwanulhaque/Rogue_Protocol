"""Seat shadows for the character select benches, one per seated fighter.

For each bench, an overlay for the locker-room art, drawn behind the fighter:
  Bench{n}Shadow.png  soft contact shadow under the fighter on the seat (no floor shadow: it showed as a dark smear).
and Bench{n}Life.json with where it goes (pixels of the 1024x572 art: x0, y0, x1, y1).
  Bench 1 (front-left):  SENTRY
  Bench 4 (front-right): LANKYLEGS

Run:  python Tools/make_bench_life.py [bench number ...]      (no numbers: all benches)
Then in Unity: Rogue Protocol > Regenerate Single Scene > 03 Character Select.
"""
import json
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BENCH_DIR = os.path.join(ROOT, "Assets", "Art", "UI", "LockerBench")
K = 4                                   # overlays are drawn at 4x the art's resolution

# Traced on the painted benches, under each fighter's hips and thighs (pixels of the 1024x572 art).
BENCHES = {
    1: dict(                            # front-left: SENTRY
        shadow=[(239, 414), (265, 407), (293, 401), (301, 408), (275, 421), (243, 424)],
        shadow_rect=(190, 400, 345, 520),
    ),
    4: dict(                            # front-right: LANKYLEGS (hips at 800, 410, facing the middle of the room)
        shadow=[(822, 418), (800, 412), (772, 408), (764, 415), (788, 427), (818, 428)],
        shadow_rect=(720, 380, 880, 470),
    ),
}


def make_shadow(b):
    x0, y0, x1, y1 = rect = b["shadow_rect"]
    im = Image.new("RGBA", ((x1 - x0) * K, (y1 - y0) * K), (0, 0, 0, 0))
    # on the seat: under the hips and thighs, following the seat's slant
    pts = [((x - rect[0]) * K, (y - rect[1]) * K) for x, y in b["shadow"]]
    ImageDraw.Draw(im).polygon(pts, fill=(0, 0, 0, 190))
    return im.filter(ImageFilter.GaussianBlur(2.5 * K))


def write(n, out_dir=BENCH_DIR):
    b = BENCHES[n]
    os.makedirs(out_dir, exist_ok=True)
    make_shadow(b).save(os.path.join(out_dir, f"Bench{n}Shadow.png"))
    with open(os.path.join(out_dir, f"Bench{n}Life.json"), "w") as f:
        json.dump({"shadow": list(b["shadow_rect"])}, f, indent=2)
    print(f"bench {n} shadow written to", out_dir)


if __name__ == "__main__":
    for n in ([int(a) for a in sys.argv[1:]] or sorted(BENCHES)):
        write(n)
