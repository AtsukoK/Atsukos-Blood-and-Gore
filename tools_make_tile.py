# Makes a seamless tile (RGB + height in A) from a photo: crop, cross-fade wrap on both axes, soften baked highlights, resize.
# usage: python tools_make_tile.py <in.png> <out.png> <crop x> <crop y> <crop size> <blend px> <out size>
import sys, numpy as np
from PIL import Image, ImageFilter
src, dst, cx, cy, cs, B, OS = sys.argv[1], sys.argv[2], *map(int, sys.argv[3:8])
im = np.asarray(Image.open(src).convert('RGB')).astype(np.float32) / 255
a = im[cy:cy + cs, cx:cx + cs]
S = cs - B
def wrap(a, axis):
    a = np.moveaxis(a, axis, 0)
    out = a[:S].copy()
    w = (np.arange(B) / (B - 1))[:, None, None]
    w = w * w * (3 - 2 * w)
    out[:B] = a[S:S + B] * (1 - w) + a[:B] * w
    return np.moveaxis(out, 0, axis)
t = wrap(wrap(a, 0), 1)
# soften the photo's specular hot spots (the game lights it): pull very bright, low-saturation pixels down
lum = t @ np.array([0.299, 0.587, 0.114], np.float32)
sat = t.max(-1) - t.min(-1)
hot = np.clip((lum - 0.55) / 0.25, 0, 1) * np.clip(1 - sat / 0.25, 0, 1)
t = t * (1 - hot[..., None] * 0.45)
# height: smoothed luminance, local contrast (big shapes up, crevices down)
L = Image.fromarray((np.clip(lum, 0, 1) * 255).astype(np.uint8))
def tiled_blur(img, r):
    w, h = img.size
    big = Image.new('L', (w * 3, h * 3))
    for i in range(3):
        for j in range(3): big.paste(img, (i * w, j * h))
    return big.filter(ImageFilter.GaussianBlur(r)).crop((w, h, 2 * w, 2 * h))
h1 = np.asarray(tiled_blur(L, 2)).astype(np.float32) / 255
h2 = np.asarray(tiled_blur(L, 24)).astype(np.float32) / 255
hgt = np.clip(0.5 + (h1 - h2) * 2.2, 0, 1)
rgba = np.dstack([np.clip(t, 0, 1), hgt])
out = Image.fromarray((rgba * 255).astype(np.uint8), 'RGBA').resize((OS, OS), Image.LANCZOS)
out.save(dst)
# a 2x2 check image beside it, to see the seams
chk = Image.new('RGB', (OS * 2, OS * 2))
rgb = out.convert('RGB')
for i in range(2):
    for j in range(2): chk.paste(rgb, (i * OS, j * OS))
chk.resize((OS, OS)).save(dst.replace('.png', '_check.jpg'))
print('ok', out.size)
