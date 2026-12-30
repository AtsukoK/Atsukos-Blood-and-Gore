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
            cell[:6] = 0; cell[-6:] = 0; cell[:, :6] = 0; cell[:, -6:] = 0
            yield cell

def place(c, fill):
    ys, xs = np.mgrid[0:c.shape[0], 0:c.shape[1]]
    core = c > 0.8
    if core.sum() < 30: core = c > 0.5
    w = c * core * (ys > np.percentile(ys[core], 40) if fill == 'angled' else 1)
    cy, cx = (ys * w).sum() / w.sum(), (xs * w).sum() / w.sum()
    yy, xx = np.nonzero(c > 0.06)
    if fill == 'angled':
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
