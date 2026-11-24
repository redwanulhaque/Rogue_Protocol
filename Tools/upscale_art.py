"""
2x upscale for UI art: Lanczos resample + gentle unsharp mask (colour only; alpha is just resampled).
Not AI upscaling - it can't invent detail - but it is noticeably crisper than letting the GPU
stretch a 1024-wide image bilinearly to 1920+, and the edges of the neon/letters stay clean.

Usage: python Tools/upscale_art.py <in.png> <out.png> [scale=2]

The intro uses this on IntroBackground and on everything drawn on top of it that must match
its sharpness (IntroReveal/*Cover.png, FX/NeonSignOff.png). Source at 1024x572 is kept in
SourceArt/Backgrounds/IntroBackground_1024.png; re-run the reveal/neon tools on that, then upscale.

Character select uses it on UI/CharacterSelectLockerRoom.png (source kept at
SourceArt/Backgrounds/CharacterSelectLockerRoom_1024.png). Everything placed on it uses 1024x572 pixel
coordinates as fractions, so the upscale moves nothing.
"""
import sys
from PIL import Image, ImageFilter

src, dst = sys.argv[1], sys.argv[2]
scale = int(sys.argv[3]) if len(sys.argv) > 3 else 2

im = Image.open(src)
mode = im.mode
im = im.convert("RGBA")
size = (im.width * scale, im.height * scale)
rgb = im.convert("RGB").resize(size, Image.LANCZOS)
rgb = rgb.filter(ImageFilter.UnsharpMask(radius=1.6, percent=70, threshold=2))
alpha = im.getchannel("A").resize(size, Image.LANCZOS)
out = rgb.convert("RGBA")
out.putalpha(alpha)
if mode != "RGBA" and alpha.getextrema() == (255, 255):
    out = out.convert("RGB")
out.save(dst)
print(f"{src} {im.size} -> {dst} {out.size}")
