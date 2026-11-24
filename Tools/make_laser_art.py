"""Paints the eye laser's beam texture for the training arena special (key 3).

  Assets/Art/FX/LaserBeam.png  (64 x 128): a horizontal band, brightest along its middle row and falling off
                               smoothly to clear at the top and bottom. Uniform along its length, so the game
                               stretches it into a beam of any length. Pale (white) so Unity's tint gives the colour.
  Assets/Art/FX/LaserRing.png  (128 x 128): a bright soft ring, for the shockwave where the beam strikes the floor.

Run:  python Tools/make_laser_art.py
"""
import os

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "Art", "FX", "LaserBeam.png")
RING = os.path.join(ROOT, "Assets", "Art", "FX", "LaserRing.png")
W, H = 64, 128


def main():
    v = np.abs(np.linspace(-1, 1, H))[:, None] * np.ones((1, W))
    core = np.exp(-(v / 0.18) ** 2)                    # hot centre
    halo = np.exp(-(v / 0.55) ** 2) * 0.55             # soft glow around it
    alpha = np.clip(core + halo, 0, 1) * np.clip((1 - v) * 4, 0, 1)   # reach exactly zero at the edges
    rgba = np.dstack([np.ones_like(alpha), np.ones_like(alpha), np.ones_like(alpha), alpha])
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    Image.fromarray((rgba * 255).astype(np.uint8)).save(OUT, optimize=True)
    print("wrote", OUT)

    n = 128
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    r = np.hypot(x - (n - 1) / 2, y - (n - 1) / 2) / ((n - 1) / 2)       # 0 centre .. 1 edge
    ring = np.exp(-((r - 0.82) / 0.07) ** 2) + 0.35 * np.exp(-((r - 0.82) / 0.2) ** 2)
    ring = np.clip(ring, 0, 1) * np.clip((1 - r) * 8, 0, 1)
    Image.fromarray((np.dstack([np.ones_like(ring)] * 3 + [ring]) * 255).astype(np.uint8)).save(RING, optimize=True)
    print("wrote", RING)


if __name__ == "__main__":
    main()
