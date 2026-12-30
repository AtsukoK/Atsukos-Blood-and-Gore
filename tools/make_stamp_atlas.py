import sys, os, numpy as np
from PIL import Image
from scipy import ndimage as nd

src, out, prev = sys.argv[1], sys.argv[2], sys.argv[3]
CELL, GRID = 512, 8

def load(name):
    g = np.asarray(Image.open(os.path.join(src, name)).convert('L')).astype(np.float32)
    bg = float(np.median(g))
    ink = float(np.percentile(g, 1))
    d = np.clip((bg - 6 - g) / max(bg - 6 - ink, 1), 0, 1)
    return d

def gutters(d, n=4, search=0.06):
    H, W = d.shape
    def best(line_sums, size):
        cuts = [0]
        for k in range(1, n):
            c = int(size * k / n); r = int(size * search)
            cuts.append(min((line_sums[i], i) for i in range(c - r, c + r))[1])
        cuts.append(size)
        return cuts
    return best(d.sum(axis=1), H), best(d.sum(axis=0), W)

def cells(d):
    ys, xs = gutters(d)
    for r in range(4):
        for c in range(4):
            yield d[ys[r]:ys[r + 1], xs[c]:xs[c + 1]].copy()

def drop_coins(c):
    lab, n = nd.label(c > 0.08)
    if n == 0: return c
    mx = nd.maximum(c, lab, range(1, n + 1))
    mean = nd.mean(c, lab, range(1, n + 1))
    kill = [i + 1 for i in range(n) if mean[i] < 0.8]
    c[np.isin(lab, kill)] = 0
    grey = nd.binary_opening((c > 0.3) & (c < 0.85), iterations=3)
    c[nd.binary_dilation(grey, iterations=4) & (c < 0.97)] = 0
    c[nd.binary_dilation(grey, iterations=4)] = 0
    return c

def place(c, turn):
    ys, xs = np.mgrid[0:c.shape[0], 0:c.shape[1]]
    core = c > 0.85
    if core.sum() < 30: core = c > 0.5
    w = c * core
    cy, cx = (ys * w).sum() / w.sum(), (xs * w).sum() / w.sum()
    ang = 0.0
    if turn:
        thin = c * (c < 0.7)
        if thin.sum() > 50:
            ty, tx = (ys * thin).sum() / thin.sum(), (xs * thin).sum() / thin.sum()
            vy, vx = ty - cy, tx - cx
            if np.hypot(vx, vy) > 4:
                ang = np.degrees(np.arctan2(vx, -vy))
    H, W = c.shape; P = int(np.hypot(H, W)) + 4
    big = np.zeros((P, P), np.float32)
    oy, ox = int(P / 2 - cy), int(P / 2 - cx)
    y0, x0 = max(0, oy), max(0, ox)
    big[y0:min(P, oy + H), x0:min(P, ox + W)] = c[y0 - oy:min(P, oy + H) - oy, x0 - ox:min(P, ox + W) - ox]
    if ang != 0.0:
        big = np.asarray(Image.fromarray(big).rotate(ang, resample=Image.BICUBIC))
    yy, xx = np.nonzero(big > 0.05)
    reach = np.percentile(np.hypot(yy - P / 2, xx - P / 2), 99.7) if len(yy) else P / 2
    s = (CELL * 0.46) / max(reach, 8)
    img = Image.fromarray(big).resize((max(1, int(P * s)), max(1, int(P * s))), Image.LANCZOS)
    a = np.asarray(img).astype(np.float32)
    cellv = np.zeros((CELL, CELL), np.float32)
    S = a.shape[0]; o = (CELL - S) // 2
    if o >= 0: cellv[o:o + S, o:o + S] = a
    else: cellv[:] = a[-o:-o + CELL, -o:-o + CELL]
    e = np.minimum(np.minimum(np.arange(CELL), np.arange(CELL)[::-1]), 10000)
    f = np.clip((e - 6) / 24.0, 0, 1)
    cellv *= np.outer(f, f)
    return np.clip(cellv, 0, 1), ang

groups = []
groups.append([place(c, True) for c in cells(load('sheet6_large_wall_splats.jfif'))])
groups.append([place(c, False) for c in cells(load('sheet3_medium_splats.jfif'))])
groups.append([place(drop_coins(c), False) for c in cells(load('sheet4_drop_clusters.jfif'))])
s1 = [place(c, True) for c in cells(load('sheet1_directional_spray.jfif'))]
s2 = [place(c, False) for c in cells(load('sheet2b_fine_spray.jfif'))]
s1 = sorted(s1, key=lambda t: -t[0].sum())[:8]; s2 = sorted(s2, key=lambda t: -t[0].sum())[:8]
groups.append(s1 + s2)

A = np.zeros((GRID * CELL, GRID * CELL), np.float32)
for g, cl in enumerate(groups):
    for i, (cv, ang) in enumerate(cl):
        tr = g * 2 + i // 8; tc = i % 8
        py = (GRID - 1 - tr) * CELL; px = tc * CELL
        A[py:py + CELL, px:px + CELL] = cv
        print(f"group {g} cell {i}: turned {ang:6.1f} deg, ink {cv.mean():.3f}")

t = np.clip((A - 0.22) / (0.55 - 0.22), 0, 1)
A = t * t * (3 - 2 * t)
shade = 0.80 - 0.12 * A
rgb = np.stack([0.5 * shade, 0.03 * shade, 0.02 * shade], -1)
img = np.dstack([rgb, A[..., None]])
Image.fromarray((np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)).save(out)

pv = Image.fromarray((255 - A * 230).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS)
pv.save(prev)
print("written", out)
