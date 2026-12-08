# Blood Flow 0.14.6: the impact atlas (Assets/Textures/ImpactAtlas.png) - what a falling drop leaves when it lands.
# 8 x 8 cells of 512 px (4096 x 4096), rows counted from the BOTTOM (Unity's v):
#   rows 0-3 (cells 0-31):  straight-down impacts (sheet7, round with spines + satellites), the 32 cleanest of 36
#   rows 4-7 (cells 32-63): angled impacts (sheet8), heavy end (where the drop hit) at v = 0.22 in the cell, tail and thrown drops +v
# Only drawn by this mod's own stamp shader (Shaders/BloodStamp.shader), so nothing is hardened: every channel = how much blood
# there is (raw thickness 0..1, linear); the shader makes the edge and the colour. Thin patches inside the stains stay thin.
# Usage: python make_impact_atlas.py <Generated sheets dir> <out png> <preview png>
import sys, os, numpy as np
from PIL import Image

src, out, prev = sys.argv[1], sys.argv[2], sys.argv[3]
CELL, GRID = 512, 8

def load(name):
    g = np.asarray(Image.open(os.path.join(src, name)).convert('L')).astype(np.float32)
    bg = float(np.percentile(g, 60))
    ink = float(np.percentile(g, 0.5))
    return np.clip((bg - 8 - g) / max(bg - 8 - ink, 1), 0, 1)

def cuts(sums, size, n, search):
    cs = [0]
    for k in range(1, n):
        c = int(size * k / n); r = int(size / n * search)
        cs.append(min((sums[i], i) for i in range(c - r, c + r))[1])
    cs.append(size)
    return cs

def cells(d, rows, cols):
    ys = cuts(d.sum(axis=1), d.shape[0], rows, 0.3)
    xs = cuts(d.sum(axis=0), d.shape[1], cols, 0.3)
    for r in range(rows):
        for c in range(cols):
            cell = d[ys[r]:ys[r + 1], xs[c]:xs[c + 1]].copy()
            # cut off ink that belongs to a neighbour: keep the 6 px border clean
            cell[:6] = 0; cell[-6:] = 0; cell[:, :6] = 0; cell[:, -6:] = 0
            yield cell

def place(c, fill):
    ys, xs = np.mgrid[0:c.shape[0], 0:c.shape[1]]
    core = c > 0.8
    if core.sum() < 30: core = c > 0.5
    # the heavy end: for angled stains the biggest solid blob (the lower bulb), not the whole streak
    w = c * core * (ys > np.percentile(ys[core], 40) if fill == 'angled' else 1)
    cy, cx = (ys * w).sum() / w.sum(), (xs * w).sum() / w.sum()
    yy, xx = np.nonzero(c > 0.06)
    if fill == 'angled':
        # the hit point (heavy end) sits low in the cell, at v = 0.22 (ANGLED_HIT in BloodStamp.shader / World.cs): the tail fills the rest
        up = max(cy - yy.min(), 8); down = max(yy.max() - cy, 8); side = max(np.abs(xx - cx).max(), 8)
        s = min(CELL * 0.74 / up, CELL * 0.2 / down, CELL * 0.46 / side)
        ty, tx = CELL * 0.78, CELL * 0.5
    else:
        reach = np.percentile(np.hypot(yy - cy, xx - cx), 99.8)
        core_r = np.sqrt(core.sum() / np.pi)
        s = min(CELL * 0.47 / max(reach, 8), CELL * 0.2 / max(core_r, 4))
        ty, tx = CELL * 0.5, CELL * 0.5
    img = Image.fromarray(c).resize((max(1, int(c.shape[1] * s)), max(1, int(c.shape[0] * s))), Image.LANCZOS)
    a = np.asarray(img).astype(np.float32)
    cellv = np.zeros((CELL, CELL), np.float32)
    oy, ox = int(round(ty - cy * s)), int(round(tx - cx * s))
    y0, x0 = max(0, oy), max(0, ox); y1, x1 = min(CELL, oy + a.shape[0]), min(CELL, ox + a.shape[1])
    cellv[y0:y1, x0:x1] = a[y0 - oy:y1 - oy, x0 - ox:x1 - ox]
    e = np.minimum(np.arange(CELL), np.arange(CELL)[::-1])
    f = np.clip((e - 4) / 20.0, 0, 1)
    cellv *= np.outer(f, f)
    return np.clip(cellv, 0, 1)

rnd = [place(c, 'round') for c in cells(load('sheet7_impact_round.jpg'), 6, 6)]
# the 4 with the least blood out (the odd small ones) go
rnd = sorted(rnd, key=lambda a: -a.sum())[:32]
ang = [place(c, 'angled') for c in cells(load('sheet8_impact_angled.jpg'), 4, 8)][:32]

A = np.zeros((GRID * CELL, GRID * CELL), np.float32)
for i, cv in enumerate(rnd + ang):
    tr = i // 8; tc = i % 8
    py = (GRID - 1 - tr) * CELL; px = tc * CELL
    A[py:py + CELL, px:px + CELL] = cv
    print(f"cell {i:2d} ({'round' if i < 32 else 'angled'}): ink {cv.mean():.3f}, solid {np.mean(cv > 0.5):.3f}")
v = (A * 255 + 0.5).astype(np.uint8)
Image.fromarray(np.dstack([v, v, v, v])).save(out)
Image.fromarray((255 - A * 230).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS).save(prev)
print("written", out)
