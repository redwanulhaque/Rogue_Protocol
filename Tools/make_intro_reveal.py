"""'Lights off' versions of the painted title / year / menu for the opening animation.
Instead of erasing the text (which leaves a smudge), the letters are kept but shown unlit:
dark, desaturated, with their glow pulled back toward the surrounding fog.
Outputs (same names/rects as before, so Unity needs no changes):
  IntroTitleCover.png, IntroYearCover.png, IntroMenuCover.png, IntroBackgroundBlur.png
"""
import sys
import numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage

src, out_dir, dbg = sys.argv[1], sys.argv[2], sys.argv[3]
im = np.asarray(Image.open(src).convert("RGB")).astype(np.float32) / 255
H, W = im.shape[:2]
lum = im @ np.array([0.299, 0.587, 0.114], np.float32)
local = ndimage.gaussian_filter(lum, 8)

REGIONS = {"Title": (290, 195, 735, 305), "Year": (420, 305, 605, 338), "Menu": (415, 405, 610, 508)}
PAD = 18
# Tight boxes around each line of painted text (x0, y0, x1, y1); only shapes centred in these count as letters.
LINES = {
    "Title": [(395, 200, 632, 258), (318, 252, 697, 308)],     # ROGUE, PROTOCOL
    "Year": [(425, 306, 584, 336)],
    "Menu": [(425, 414, 600, 446), (445, 444, 580, 474), (480, 474, 545, 504)],  # START GAME, SETTINGS, EXIT
}
DARK = {"Title": 0.30, "Year": 0.22, "Menu": 0.20}   # brightness of unlit letters

off = im.copy()
alphas = {}
for name, (x0, y0, x1, y1) in REGIONS.items():
    box = (slice(y0 - PAD, y1 + PAD), slice(x0 - PAD, x1 + PAD))
    region = np.zeros((H, W), bool); region[box] = True
    # Letters: brighter than the fog around them.
    inner = np.zeros((H, W), bool); inner[y0:y1, x0:x1] = True   # text box only, not the padding
    letters = ((lum - local > 0.05) | (lum > 0.55)) & inner
    # Drop specks (windows, rain glints): keep only components big enough to be letter strokes.
    lab, n = ndimage.label(letters)
    sizes = ndimage.sum(letters, lab, range(1, n + 1))
    centers = ndimage.center_of_mass(letters, lab, range(1, n + 1))
    keep = [k + 1 for k, ((cy, cx), sz) in enumerate(zip(centers, sizes))
            if sz >= 30 and any(bx0 <= cx <= bx1 and by0 <= cy <= by1 for bx0, by0, bx1, by1 in LINES[name])]
    letters = np.isin(lab, keep)
    # Also any clearly bright pixel inside the line boxes (catches the chrome lower halves).
    for bx0, by0, bx1, by1 in LINES[name]:
        sub = (slice(by0, by1), slice(bx0, bx1))
        letters[sub] |= lum[sub] > 0.42
    letters = ndimage.binary_opening(letters) | (letters & (lum > 0.7))
    letters = ndimage.binary_fill_holes(ndimage.binary_dilation(letters, iterations=1))
    core = ndimage.gaussian_filter(letters.astype(np.float32), 1.0)
    # Glow halo: how much brighter than a wide local average, near the letters.
    near = ndimage.gaussian_filter(letters.astype(np.float32), 6) > 0.02
    base = ndimage.gaussian_filter(im, (14, 14, 0))
    halo = np.clip((lum - ndimage.gaussian_filter(lum, 14)) * 4, 0, 1) * near * region

    grey = (im @ np.array([0.299, 0.587, 0.114], np.float32))[..., None] * np.array([0.85, 0.92, 1.0])
    unlit = grey * DARK[name]
    m = np.clip(core * 1.3, 0, 1)[..., None]
    h = (halo * (1 - m[..., 0]))[..., None]
    sel = region[..., None]
    new = off * (1 - m) + unlit * m         # letters -> dark metal (build on earlier regions; they overlap)
    new = new * (1 - h) + base * h          # glow -> surrounding fog
    off = np.where(sel, new, off)
    alphas[name] = np.clip(m[..., 0] + h[..., 0], 0, 1) * region  # per patch: only its own letters

Image.fromarray((np.clip(off, 0, 1) * 255).astype(np.uint8)).save(dbg)
for name, (x0, y0, x1, y1) in REGIONS.items():
    x0, y0, x1, y1 = x0 - PAD, y0 - PAD, x1 + PAD, y1 + PAD
    a = ndimage.gaussian_filter(alphas[name], 0.8)
    patch = np.dstack([off, a])[y0:y1, x0:x1]
    Image.fromarray((np.clip(patch, 0, 1) * 255).astype(np.uint8)).save(f"{out_dir}/Intro{name}Cover.png")
    print(name, (x0, y0, x1, y1))
Image.fromarray((np.clip(off, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(9)).save(
    f"{out_dir}/IntroBackgroundBlur.png")
print("ok")
