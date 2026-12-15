"""Puts the fighters rendered by Tools/victory_group.py into the throne room (stage 8's art, without characters):
the picture behind the victory title card, Stage_8_GENERAL/VictoryGroup.png.

Usage: python Tools/make_victory_group.py <raw_dir> [out.png]
"""
import json
import os
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STAGE = os.path.join(ROOT, "Assets", "Art", "Campaign", "Stages", "Stage_8_GENERAL")
raw = sys.argv[1]
out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(STAGE, "VictoryGroup.png")
W, H = 1920, 1080
K = W / 1344                                    # the layout below is in the first picture's pixels (1344 x 756)

# Name: where its anchor goes (feet, or hips when sitting or lying), pixels per metre, floor shadow (dx, dy, width, height).
LAYOUT = [("SENTRY", (676, 386), 124, None),
          ("CAESAR", (268, 622), 196, (-10, 26, 330, 46)),
          ("SOUL", (838, 628), 212, (22, 6, 210, 34)),
          ("AQUASTAR", (482, 655), 214, (0, 4, 170, 30)),
          ("LANKYLEGS", (1090, 662), 292, (0, 6, 230, 38))]

room = Image.open(os.path.join(STAGE, "Stage8_GENERAL.png")).convert("RGB")
room = room.crop((240, 0, 240 + 835, 470)).resize((W, H), Image.LANCZOS)
room = room.filter(ImageFilter.UnsharpMask(2.2, 60, 2))
img = room.convert("RGBA")

for name, (x, y), scale, shadow in LAYOUT:
    info = json.load(open(os.path.join(raw, name + ".json")))
    art = Image.open(os.path.join(raw, name + ".png")).convert("RGBa")       # premultiplied: clean edges when resized
    k = scale * K / info["pxPerMetre"]
    art = art.resize((round(art.width * k), round(art.height * k)), Image.LANCZOS).convert("RGBA")
    px, py = round(x * K - info["anchor"][0] * k), round(y * K - info["anchor"][1] * k)
    if shadow:
        dx, dy, sw, sh = (v * K for v in shadow)
        cx, cy = x * K + dx, y * K + dy
        # A faint reflection in the wet floor, fading with distance.
        box = art.getbbox()
        mirror = art.crop(box).transpose(Image.FLIP_TOP_BOTTOM).filter(ImageFilter.GaussianBlur(5))
        fade = Image.new("L", mirror.size)
        draw = ImageDraw.Draw(fade)
        reach = 0.35 * mirror.height
        for row in range(int(reach)):
            draw.line((0, row, mirror.width, row), fill=int(70 * (1 - row / reach)))
        mirror.putalpha(ImageChops.multiply(mirror.getchannel("A"), fade))
        img.alpha_composite(mirror, (max(0, px + box[0]), py + box[3] - round(8 * K)))
        layer = Image.new("L", (W, H))
        ImageDraw.Draw(layer).ellipse((cx - sw / 2, cy - sh / 2, cx + sw / 2, cy + sh / 2), fill=215)
        img.paste((2, 5, 10, 255), (0, 0), layer.filter(ImageFilter.GaussianBlur(9 * K)))
    else:
        # On the throne: the seat darkens around him.
        dark = Image.new("L", (W, H))
        dark.paste(art.getchannel("A").point(lambda v: v * 150 // 255), (px + 4, py + 10))
        img.paste((2, 5, 10, 255), (0, 0), dark.filter(ImageFilter.GaussianBlur(9)))
    full = Image.new("RGBA", (W, H))
    full.paste(art, (px, py))
    img = Image.alpha_composite(img, full)

img.convert("RGB").save(out)
print("wrote", out)
