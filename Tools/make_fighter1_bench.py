"""Brings the front-left character select bench (bench 1) to life for Fighter 1.

Makes two overlays for the locker-room art, both drawn behind the fighter:
  Bench1Shadow.png  soft contact shadow under him on the seat (no floor shadow: it showed as a dark smear).
  Bench1Neon.png    crimson neon strips along the backrest's top edge and the seat's front lip,
                    with a faint light spill on the floor. Unity makes it buzz and flicker.
and Bench1Life.json with where each overlay goes (pixels of the 1024x572 art: x0, y0, x1, y1).

Run:  python Tools/make_fighter1_bench.py
Then in Unity: Rogue Protocol > Regenerate Single Scene > 03 Character Select.
"""
import json
import os

from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BENCH_DIR = os.path.join(ROOT, "Assets", "Art", "UI", "LockerBench")
K = 4                                   # overlays are drawn at 4x the art's resolution

NEON = (255, 40, 72)
CORE = (255, 205, 215)
# Traced on the painted bench (pixels of the 1024x572 art).
BACKREST_TOP = [(141, 353.5), (235, 351.5), (239, 353)]
SEAT_FRONT = [(163, 428), (211, 428), (222, 436), (239, 446), (315, 416)]
NEON_RECT = (110, 330, 335, 470)
SHADOW_RECT = (190, 400, 345, 520)


def canvas(rect):
    x0, y0, x1, y1 = rect
    return Image.new("RGBA", ((x1 - x0) * K, (y1 - y0) * K), (0, 0, 0, 0))


def to_px(rect, pts):
    return [((x - rect[0]) * K, (y - rect[1]) * K) for x, y in pts]


def make_neon():
    rect = NEON_RECT
    glow = canvas(rect)
    d = ImageDraw.Draw(glow)
    for line in (BACKREST_TOP, SEAT_FRONT):
        d.line(to_px(rect, line), fill=NEON + (255,), width=4 * K, joint="curve")
    glow = glow.filter(ImageFilter.GaussianBlur(3 * K))
    tube = canvas(rect)
    d = ImageDraw.Draw(tube)
    for line in (BACKREST_TOP, SEAT_FRONT):
        d.line(to_px(rect, line), fill=NEON + (255,), width=int(2.0 * K), joint="curve")
        d.line(to_px(rect, line), fill=CORE + (255,), width=int(0.8 * K), joint="curve")
    tube = tube.filter(ImageFilter.GaussianBlur(0.4 * K))
    out = Image.alpha_composite(glow, glow)      # tripled for a stronger halo
    out = Image.alpha_composite(out, glow)
    # soft light the seat-front strip throws onto the seat cushion
    wash = canvas(rect)
    ImageDraw.Draw(wash).polygon(to_px(rect, [(165, 426), (300, 414), (312, 418), (239, 444), (220, 434), (165, 430)]),
                                 fill=NEON + (34,))
    out.alpha_composite(wash.filter(ImageFilter.GaussianBlur(3 * K)))
    out.alpha_composite(tube)
    return out


def make_shadow():
    rect = SHADOW_RECT
    im = canvas(rect)
    d = ImageDraw.Draw(im)
    # on the seat: under his hips and thighs, following the seat's slant
    d.polygon(to_px(rect, [(239, 414), (265, 407), (293, 401), (301, 408), (275, 421), (243, 424)]),
              fill=(0, 0, 0, 190))
    im = im.filter(ImageFilter.GaussianBlur(2.5 * K))
    return im


def main():
    os.makedirs(BENCH_DIR, exist_ok=True)
    make_neon().save(os.path.join(BENCH_DIR, "Bench1Neon.png"))
    make_shadow().save(os.path.join(BENCH_DIR, "Bench1Shadow.png"))
    with open(os.path.join(BENCH_DIR, "Bench1Life.json"), "w") as f:
        json.dump({"neon": list(NEON_RECT), "shadow": list(SHADOW_RECT)}, f, indent=2)
    print("bench 1 overlays written to", BENCH_DIR)


if __name__ == "__main__":
    main()
