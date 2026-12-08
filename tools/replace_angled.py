# Blood Flow 0.14.33: the angled drop impacts (A, ImpactAtlas.png cells 32-63) from a sheet of directional drops (sheet16, the same art
# as the small slashes since 0.14.32): heavy end at v 0.22, tail up. 16 cells + their mirror images = 32. Round impacts (0-31) untouched.
# usage: python tools/replace_angled.py "Sourceart/Generated sheets/sheet16_small_slashes.jfif" 4 4
import sys, os, numpy as np
from PIL import Image
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
src, rows, cols = sys.argv[1], int(sys.argv[2]), int(sys.argv[3])
code = open(os.path.join(ROOT, 'tools', 'make_impact_atlas.py'), encoding='utf-8').read()
code = code[code.index('CELL, GRID'):code.index('rnd = [')]     # CELL/GRID, load, cuts, cells, place
src_dir = os.path.dirname(src)
exec(code)
sheet_name = os.path.basename(src); src = src_dir
d = load(sheet_name)
d[d < 0.06] = 0                                                  # paper grain
from scipy import ndimage as nd
SKIP = [int(v) for v in os.environ.get('SKIP', '0,5,8,10').split(',') if v.strip()]   # sheet16: rows of separate dots, no slash
def place2(c):
    m = c > 0.5
    lab, n = nd.label(m)
    areas = nd.sum(m, lab, range(1, n + 1))
    big = int(np.argmax(areas)) + 1
    hy, hx = nd.center_of_mass(lab == big)
    r = np.sqrt(areas[big - 1] / np.pi)
    ys, xs = np.nonzero(c > 0.06)
    up = max(hy - np.percentile(ys, 0.5), 8)
    # the heavy drop ~0.09 of the cell across its radius (as the old angled sheet); the tail must fit in the 0.74 above the hit
    s_ = min(CELL * 0.09 / max(r, 2), CELL * 0.74 / up)
    img = Image.fromarray(c).resize((max(1, int(c.shape[1] * s_)), max(1, int(c.shape[0] * s_))), Image.LANCZOS)
    a = np.asarray(img).astype(np.float32)
    cv = np.zeros((CELL, CELL), np.float32)
    oy, ox = int(round(CELL * 0.78 - hy * s_)), int(round(CELL * 0.5 - hx * s_))
    y0, x0 = max(0, oy), max(0, ox); y1, x1 = min(CELL, oy + a.shape[0]), min(CELL, ox + a.shape[1])
    cv[y0:y1, x0:x1] = a[y0 - oy:y1 - oy, x0 - ox:x1 - ox]
    e = np.minimum(np.arange(CELL), np.arange(CELL)[::-1]); f = np.clip((e - 4) / 20.0, 0, 1)
    print(f"  head r {r:.0f} px, scale {s_:.2f}")
    return np.clip(cv * np.outer(f, f), 0, 1)
src_cells = [c for i, c in enumerate(cells(d, rows, cols)) if i not in SKIP]
ang = [place2(c) for c in src_cells]
ang = ang + [np.fliplr(a) for a in ang]
while len(ang) < 32: ang = ang + ang
ang = ang[:32]
p = os.path.join(ROOT, 'unity', 'BloodFlowAssets', 'Assets', 'Textures', 'ImpactAtlas.png')
A = np.asarray(Image.open(p)).astype(np.float32)[..., 0] / 255
for k, cv in enumerate(ang):
    i = 32 + k; tr, tc = i // 8, i % 8
    py = (GRID - 1 - tr) * CELL; px = tc * CELL
    A[py:py + CELL, px:px + CELL] = cv
    print(f"cell {i}: ink {cv.mean():.3f}")
v = (A * 255 + 0.5).astype(np.uint8)
Image.fromarray(np.dstack([v, v, v, v])).save(p)
print('written', p)
