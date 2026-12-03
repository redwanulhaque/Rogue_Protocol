"""Campaign art: the enemy silhouettes (from Tools/campaign_silhouettes.py) and the rank insignia.

  Assets/Art/Campaign/Silhouette_<RANK>.png   black silhouette, cropped, facing left, feet at the bottom
  Assets/Art/Campaign/Insignia_<RANK>.png     white (Unity tints it): chevrons for SOLDIER / CORPORAL / SERGEANT,
                                              bars for LIEUTENANT / CAPTAIN, stars for COMMANDER / GENERAL,
                                              a plain dot for GRUNT

The silhouettes are placeholders: an enemy's own art goes in Assets/Art/Enemies/<RANK>/Portrait.png (facing left,
feet at the bottom) and the scene generator uses it instead.
Run:  python Tools/make_campaign_art.py <silhouette_render_dir>
"""
import math
import os
import sys

from PIL import Image, ImageDraw, ImageOps

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "Art", "Campaign")
# Order and insignia match Assets/Scripts/Core/CampaignRoster.cs.
RANKS = [("GRUNT", "dot", 1), ("SOLDIER", "chevron", 1), ("CORPORAL", "chevron", 2), ("SERGEANT", "chevron", 3),
         ("LIEUTENANT", "bar", 1), ("CAPTAIN", "bar", 2), ("COMMANDER", "star", 1), ("GENERAL", "star", 3)]
SILHOUETTE_HEIGHT = 720
SS = 4           # insignia drawn at 4x, then scaled down (smooth edges)


def silhouette(raw_dir, rank):
    with Image.open(os.path.join(raw_dir, f"Silhouette_{rank}.png")) as im:
        im = ImageOps.mirror(im.convert("RGBA"))
    a = im.getchannel("A")
    box = a.point(lambda v: 255 if v > 8 else 0).getbbox()
    im = im.crop((box[0] - 8, box[1] - 8, box[2] + 8, box[3]))
    k = SILHOUETTE_HEIGHT / im.height
    im = im.resize((round(im.width * k), SILHOUETTE_HEIGHT), Image.LANCZOS)
    black = Image.new("RGBA", im.size, (0, 0, 0, 255))
    black.putalpha(im.getchannel("A"))
    black.save(os.path.join(OUT, f"Silhouette_{rank}.png"), optimize=True)


def insignia(rank, kind, count):
    w, h = 160 * SS, 120 * SS
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    white = (255, 255, 255, 255)
    if kind == "dot":
        r = 16 * SS
        d.ellipse([w / 2 - r, h / 2 - r, w / 2 + r, h / 2 + r], fill=white)
    elif kind == "chevron":
        # Stacked chevrons pointing up, like sleeve stripes.
        gap, thick, span, rise = 26 * SS, 13 * SS, 60 * SS, 30 * SS
        top = h / 2 - (count - 1) * gap / 2 - rise / 2
        for i in range(count):
            y = top + i * gap
            d.line([(w / 2 - span, y + rise), (w / 2, y), (w / 2 + span, y + rise)], fill=white, width=thick, joint="curve")
    elif kind == "bar":
        bw, bh, gap = 30 * SS, 76 * SS, 18 * SS
        x0 = w / 2 - (count * bw + (count - 1) * gap) / 2
        for i in range(count):
            x = x0 + i * (bw + gap)
            d.rounded_rectangle([x, h / 2 - bh / 2, x + bw, h / 2 + bh / 2], radius=4 * SS, fill=white)
    elif kind == "star":
        r_out, r_in = (23 if count > 1 else 44) * SS, (9 if count > 1 else 18) * SS
        step = 2.15 * r_out
        x0 = w / 2 - (count - 1) * step / 2
        for i in range(count):
            cx, cy = x0 + i * step, h / 2
            pts = []
            for k in range(10):
                r = r_out if k % 2 == 0 else r_in
                ang = -math.pi / 2 + k * math.pi / 5
                pts.append((cx + r * math.cos(ang), cy + r * math.sin(ang)))
            d.polygon(pts, fill=white)
    img = img.resize((w // SS, h // SS), Image.LANCZOS)
    img.save(os.path.join(OUT, f"Insignia_{rank}.png"), optimize=True)


def main(raw_dir):
    os.makedirs(OUT, exist_ok=True)
    for rank, kind, count in RANKS:
        silhouette(raw_dir, rank)
        insignia(rank, kind, count)
    print(f"wrote {len(RANKS)} silhouettes and insignia to {OUT}")


if __name__ == "__main__":
    main(sys.argv[1])
