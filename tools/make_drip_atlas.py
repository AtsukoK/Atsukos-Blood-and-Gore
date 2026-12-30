import sys, os, numpy as np
from PIL import Image
from scipy import ndimage

out, prev = sys.argv[1], sys.argv[2]
sheets = [(sys.argv[i], int(sys.argv[i + 1]), int(sys.argv[i + 2]), sys.argv[i + 3]) for i in range(3, len(sys.argv), 4)]
CELL, GX, GY = 512, 8, 8

def load(src):
    return np.asarray(Image.open(src).convert('L')).astype(np.float32)

def ink_of(g):
    h, w = g.shape
    Y, X = np.mgrid[0:h, 0:w]; Y = Y / h - 0.5; X = X / w - 0.5
    bright = g > np.percentile(g, 55)
    M = np.stack([np.ones_like(X), X, Y, X * X, Y * Y, X * Y], -1)
    coef, *_ = np.linalg.lstsq(M[bright], g[bright], rcond=None)
    bg = M @ coef
    ink = float(np.percentile(g, 0.5))
    return np.clip((bg - 10 - g) / np.maximum(bg - 10 - ink, 1), 0, 1)

def cuts(sums, size, n, search):
    cs = [0]
    for k in range(1, n):
        c = int(size * k / n); r = int(size / n * search)
        cs.append(min((sums[i], i) for i in range(c - r, c + r))[1])
    cs.append(size)
    return cs

def all_cells():
    for src, cols, rows, kind in sheets:
        G = load(src)
        Dg = np.clip((np.percentile(G, 60) - 8 - G) / 120, 0, 1)
        ys = cuts(Dg.sum(axis=1), G.shape[0], rows, 0.15)
        xs = cuts(Dg.sum(axis=0), G.shape[1], cols, 0.15)
        if kind in ('floor', 'burst'):
            C = np.asarray(Image.open(src).convert('RGB')).astype(np.float32)
            chroma = C[..., 0] - (C[..., 1] + C[..., 2]) / 2
            red = np.maximum(np.clip((chroma - 6) / 14, 0, 1), np.clip((115 - G) / 50, 0, 1))
        for r in range(rows):
            for cidx in range(cols):
                c = ink_of(G[ys[r]:ys[r + 1], xs[cidx]:xs[cidx + 1]])
                if kind in ('floor', 'burst'): c = c * red[ys[r]:ys[r + 1], xs[cidx]:xs[cidx + 1]]
                yield c, kind, ANGLES.get(os.path.splitext(os.path.basename(src))[0], [None] * (rows * cols))[r * cols + cidx]

ANGLES = {
    'sheet11_floor_impacts':   [0, 0, 0, 0, 0, 0, 0, 0],
    'sheet12_floor_impacts_b': [0, 35, 0, 35, 40, 0, 40, 35],
    'sheet13_floor_impacts_c': [0, 45, -15, 35, 40, 0, -40, 35],
}

def turn(c, ang):
    big = np.zeros((int(c.shape[0] * 1.6), int(c.shape[1] * 1.6)), np.float32)
    oy, ox = (big.shape[0] - c.shape[0]) // 2, (big.shape[1] - c.shape[1]) // 2
    big[oy:oy + c.shape[0], ox:ox + c.shape[1]] = c
    return np.clip(np.asarray(Image.fromarray(big).rotate(ang, resample=Image.BICUBIC)).astype(np.float32), 0, 1)

def body_of(c, thr=0.45):
    solid = c > thr
    for k in (23, 13, 7):
        b = ndimage.binary_opening(solid, structure=np.ones((k, k)))
        if b.sum() >= 150: break
    if b.sum() < 50: b = solid
    lab, n = ndimage.label(b)
    if n > 1:
        sizes = ndimage.sum(b, lab, range(1, n + 1)); b = lab == (int(np.argmax(sizes)) + 1)
    return b

def orient(c):
    b = body_of(c)
    Y, X = np.mgrid[0:c.shape[0], 0:c.shape[1]]
    by, bx = Y[b].mean(), X[b].mean()
    rest = c * (~ndimage.binary_dilation(b, iterations=6))
    w = rest.sum()
    if w < 1: return c, 0.0
    ty, tx = (Y * rest).sum() / w, (X * rest).sum() / w
    ang = np.degrees(np.arctan2(tx - bx, -(ty - by)))
    if abs(ang) < 6: return c, ang
    return turn(c, ang), ang

def vary_drips(cell, body, idx, colb):
    rng = np.random.default_rng(1000 + idx)
    Y, X = np.mgrid[0:CELL, 0:CELL]
    out = (cell > 0.06) & ~ndimage.binary_dilation(body, iterations=2) & (Y > colb[None, :] + 1)
    lab, n = ndimage.label(out, structure=np.ones((3, 3)))
    rev = np.zeros_like(cell)
    if n == 0: return cell, rev
    L = 1.0
    objs = ndimage.find_objects(lab)
    lens = [(o[0].stop - o[0].start) if o is not None else 0 for o in objs]
    L = max(max(lens), 20)
    cut_n = 0
    for k, o in enumerate(objs, start=1):
        if o is None: continue
        m = lab == k
        top, ln = o[0].start, o[0].stop - o[0].start
        wd = o[1].stop - o[1].start
        below = m & (Y > colb[None, :] + 1)
        if not below.any(): continue
        bt = int(np.nonzero(below.any(axis=1))[0].min()); bl = int(np.nonzero(below.any(axis=1))[0].max()) - bt + 1
        if bl < 12: continue
        v = rng.uniform(0.35, 1.0) ** 0.8
        delay = rng.uniform(0.0, 0.25)
        if bl > 30 and wd < 40 and bl > 2.5 * wd and rng.random() < 0.6:
            cut = bt + int(bl * rng.uniform(0.3, 0.8))
            row = np.nonzero(m[cut])[0]
            if len(row):
                gone = m & (Y > cut)
                cell[gone] = 0
                m = m & ~gone
                cx = row.mean(); w = min(max(len(row), 3), 10)
                rb = min(max(2.5, w * 0.7), 6.0)
                inten = float(cell[cut, row].max())
                disc = np.clip((rb - np.hypot(X - cx, Y - (cut + rb * 0.6))) / 1.5, 0, 1) * max(inten, 0.6)
                newp = (disc > cell)
                cell = np.maximum(cell, disc)
                m = m | (newp & (disc > 0.06))
                cut_n += 1
        below = m & (Y > colb[None, :] + 1)
        d = np.clip(Y - colb[None, :], 0, None) / L
        rev[below] = delay + d[below] / v
    mx = rev.max()
    if mx > 0: rev = np.clip(rev / mx, 0, 1)
    rev[body] = 0
    rev[cell <= 0] = 0
    print(f"    cell {idx}: {n} drip pieces, {cut_n} stopped early")
    return cell, rev

A = np.zeros((GY * CELL, GX * CELL, 2), np.float32)
hits = []
for i, (c, kind, set_ang) in enumerate(all_cells()):
    if True:
        c[:8] = 0; c[-8:] = 0; c[:, :8] = 0; c[:, -8:] = 0
        c[c < 0.06] = 0
        ang = 0.0
        if kind == 'floor':
            if set_ang is None: c, ang = orient(c)
            elif set_ang: ang = set_ang; c = turn(c, ang)
        yy, xx = np.nonzero(c > 0.06)
        y0, y1, x0, x1 = yy.min(), yy.max() + 1, xx.min(), xx.max() + 1
        c = c[y0:y1, x0:x1]
        s = min(CELL * 0.95 / c.shape[0], CELL * 0.92 / c.shape[1])
        a = np.asarray(Image.fromarray(c).resize((max(1, int(c.shape[1] * s)), max(1, int(c.shape[0] * s))), Image.LANCZOS)).astype(np.float32)
        cell = np.zeros((CELL, CELL), np.float32)
        oy = int(CELL * 0.03); ox = (CELL - a.shape[1]) // 2
        if kind == 'burst': oy = (CELL - a.shape[0]) // 2
        cell[oy:oy + a.shape[0], ox:ox + a.shape[1]] = np.clip(a, 0, 1)
        solid = cell > 0.45
        body = ndimage.binary_opening(solid, structure=np.ones((23, 23)))
        if body.sum() < 200: body = ndimage.binary_opening(solid, structure=np.ones((13, 13)))
        lab, n = ndimage.label(body)
        if n > 1:
            sizes = ndimage.sum(body, lab, range(1, n + 1)); keep = [i + 1 for i, v in enumerate(sizes) if v >= sizes.max() * 0.1]
            body = np.isin(lab, keep)
        by, bx = np.nonzero(body)
        bottom_all = by.max()
        ink_rows = np.nonzero((cell > 0.06).any(axis=1))[0]; tip = ink_rows.max()
        colb = np.full(CELL, bottom_all, np.float32)
        for x in range(CELL):
            col = np.nonzero(body[:, x])[0]
            if len(col): colb[x] = col.max()
        Y = np.arange(CELL, dtype=np.float32)[:, None]
        rev = np.clip((Y - colb[None, :]) / max(tip - bottom_all, 20), 0, 1)
        rev[body] = 0
        rev[cell < 0.02] = 0
        if kind == 'drip': cell, rev = vary_drips(cell, body, i, colb)
        if kind in ('floor', 'burst'): rev[:] = 0
        cell[cell < 0.06] = 0; rev[cell <= 0] = 0
        if kind == 'drip' and (cell > 0).any():
            _, (iy, ix) = ndimage.distance_transform_edt(cell <= 0, return_indices=True)
            rev = rev[iy, ix]
        hv = 1.0 - (by.mean() + 0.5) / CELL
        hits.append(round(float(hv), 3))
        e = np.minimum(np.arange(CELL), np.arange(CELL)[::-1]); f = np.clip((e - 3) / 10.0, 0, 1)
        cell *= np.outer(f, f)
        tr = i // GX; tc = i % GX
        py = (GY - 1 - tr) * CELL; px = tc * CELL
        A[py:py + CELL, px:px + CELL, 0] = cell
        A[py:py + CELL, px:px + CELL, 1] = rev
        print(f"cell {i:2d} ({kind}, turned {ang:+.0f} deg): ink {cell.mean():.3f}, body bottom v {1 - bottom_all / CELL:.2f}, tip v {1 - tip / CELL:.2f}, hit v {hv:.2f}")

R = (A[..., 0] * 255 + 0.5).astype(np.uint8); G = (A[..., 1] * 255 + 0.5).astype(np.uint8)
Image.fromarray(np.dstack([R, G, np.zeros_like(R), np.full_like(R, 255)])).save(out)
pv = np.dstack([255 - R * 0.6, 255 - R * (0.95 - 0.5 * A[..., 1]), 255 - R * 0.95]).astype(np.uint8)
Image.fromarray(pv).resize((2048, 2048), Image.LANCZOS).save(prev)
print("DripHitV = { " + ", ".join(f"{h}f" for h in hits) + " };")
print("written", out)
