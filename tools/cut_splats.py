# Cuts the Gemini black-on-white splat sheet into shapes: blobs per row band (big ones), small droplets joined to the nearest big one.
import sys, numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd
src, dbg = sys.argv[1], sys.argv[2]
im = np.asarray(Image.open(src).convert('L')).astype(np.float32) / 255
ink = im < 0.5
bands = {'round': (70, 250, 6), 'slash': (300, 500, 3), 'mist': (565, 765, 22)}
out = Image.open(src).convert('RGB'); d = ImageDraw.Draw(out)
shapes = []
for name, (y0, y1, grow) in bands.items():
    m = np.zeros_like(ink); m[y0:y1] = ink[y0:y1]
    lab, n = nd.label(nd.binary_dilation(m, iterations=grow))
    sizes = nd.sum(m, lab, range(1, n + 1))
    big = [i + 1 for i in range(n) if sizes[i] > (900 if name != 'mist' else 3000)]
    cents = {i: np.array(nd.center_of_mass(m, lab, i)) for i in range(1, n + 1)}
    owner = {}
    for i in range(1, n + 1):
        if i in big: owner[i] = i; continue
        if sizes[i] == 0: continue
        owner[i] = min(big, key=lambda b: np.linalg.norm(cents[i] - cents[b]))
    for b in big:
        ids = [i for i, o in owner.items() if o == b]
        sel = np.isin(lab, ids) & m
        ys, xs = np.where(sel)
        d.rectangle([xs.min(), ys.min(), xs.max(), ys.max()], outline=(255, 0, 0))
        print(name, xs.min(), ys.min(), xs.max(), ys.max(), int(sel.sum()))
out.save(dbg)
