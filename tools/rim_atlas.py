# Blood & Gore 1.2.91.43: the photo rims. Unwraps the 16 holes of art/sources/rim_ref/holes_ref.png into one texture:
# 16 strips of 64 rows (strips 0-11 = rows 1, 3, 4 of the picture, 12-15 = the spiky row 2), x = turn round the hole,
# y inside a strip = from the hole's edge (row 2) out to the end of the rim (row 61); rgb = colour (sRGB), a = cover.
# The paper colour is taken back out of half-covered pixels; the pale mist round each hole is faded out.
import sys, numpy as np
from PIL import Image
src = np.asarray(Image.open(sys.argv[1]).convert('RGB')).astype(np.float32) / 255
out = sys.argv[2]
H, W, _ = src.shape
H0, W0 = H, W
# holes sit in an even 4x4 grid (cell centres); the first sheet was a little off the grid
cx = [145, 432, 720, 1008] if 'holes_ref.png' in sys.argv[1] else [int(W0 * (i + 0.5) / 4) for i in range(4)]
cy = [107, 325, 540, 755] if 'holes_ref.png' in sys.argv[1] else [int(H0 * (j + 0.5) / 4) for j in range(4)]
plain = len(sys.argv) > 3 and sys.argv[3] == 'plain'   # no spiky row: keep the picture's order
bg = np.median(src[:20, :20].reshape(-1, 3), 0)
NA, NS, RMAX, NR = 512, 64, 125.0, 256
order = [(j, i) for j in range(4) for i in range(4)] if plain else [(0, i) for i in range(4)] + [(2, i) for i in range(4)] + [(3, i) for i in range(4)] + [(1, i) for i in range(4)]
a = np.linspace(0, 2*np.pi, NA, endpoint=False)
def circ_smooth(x, k):
    ker = np.ones(k) / k; xx = np.concatenate([x[-k:], x, x[:k]])
    return np.convolve(xx, ker, 'same')[k:-k]
strips = []
for (j, i) in order:
    x0, y0 = cx[i], cy[j]
    q = 40 if not plain else 70
    win = src[y0-q:y0+q, x0-q:x0+q].sum(-1)
    yy, xx = np.nonzero(win < np.percentile(win, 6))
    x0 += xx.mean() - q; y0 += yy.mean() - q
    r = np.linspace(0, RMAX, NR)
    X = np.clip(x0 + np.cos(a)[None] * r[:, None], 0, W-1); Y = np.clip(y0 + np.sin(a)[None] * r[:, None], 0, H-1)
    c = src[Y.astype(int), X.astype(int)]
    d = np.linalg.norm(c - bg, axis=-1)
    al = np.clip((d - 0.10) / 0.30, 0, 1) ** 1.3
    c = np.clip((c - bg * (1 - al[..., None])) / np.maximum(al[..., None], 0.05), 0, 1)
    clear = al < 0.02
    run = np.zeros(NA, int); cut = np.full(NA, NR)
    for ri in range(NR):
        run = np.where(clear[ri], run + 1, 0)
        cut = np.where((run >= 8) & (cut == NR) & (ri > NR // 3), ri - 8, cut)
    al = al * (np.arange(NR)[:, None] < cut[None])
    # pale mist: low colour saturation -> faded
    mx = c.max(-1); sat = (mx - c.min(-1)) / np.maximum(mx, 1e-3)
    al = al * np.clip((sat - 0.25) / 0.25, 0, 1) ** 0.7
    # hole edge per angle: first radius out of the dark inside
    bright = c.max(-1) * (al > 0.3)
    rin = np.array([np.argmax(bright[:, k] > 0.42) if (bright[:, k] > 0.42).any() else NR // 4 for k in range(NA)], float)
    rin = circ_smooth(rin, 9)
    outer = np.array([np.nonzero(al[:, k] > 0.05)[0].max() if (al[:, k] > 0.05).any() else rin[k] + 20 for k in range(NA)], float)
    span = np.percentile(outer - rin, 90)
    st = np.zeros((NS, NA, 4), np.float32)
    for k in range(NA):
        for v in range(NS):
            t = np.clip((v - 2) / (NS - 5), 0, 1)
            rf = np.clip(rin[k] - 2 + t * (span + 2), 0, NR - 1)
            r0 = int(rf); r1 = min(r0 + 1, NR - 1); f = rf - r0
            st[v, k, :3] = c[r0, k] * (1 - f) + c[r1, k] * f
            st[v, k, 3] = al[r0, k] * (1 - f) + al[r1, k] * f
    st[:2, :, 3] = np.maximum(st[:2, :, 3], st[2, :, 3])
    st[NS-3:, :, 3] = 0
    strips.append(st)
atlas = np.concatenate(strips, 0)
Image.fromarray((np.clip(atlas, 0, 1) * 255 + 0.5).astype(np.uint8)).save(out)
print('ok', atlas.shape)
