# Makes Assets/Textures/SplatAtlas.png (4x4 cells of 256 px, a signed distance field: 0.5 = the edge, darker = outside,
# 1 px = 1/128 of the value) and Assets/Shaders/SplatCells.cginc from the Gemini black-on-white sheet.
# Cells 0-4 round splats (main blob centred, its radius 0.22 cell), 5-8 slashes (pointing +v, the head at v = 0.2,
# head half width written to the cginc), 9-13 mist patches (centred, fit 0.9 cell).
import sys, math, numpy as np
from PIL import Image
from scipy import ndimage as nd
src, outPng, outInc, dbg = sys.argv[1:5]
CELL, GRID = 256, 4
SS = 4   # the shapes are drawn and measured 4x finer, then averaged down: smooth edges, no pixel steps
im = np.asarray(Image.open(src).convert('L')).astype(np.float32) / 255
ink = im < 0.5
H, W = ink.shape
lab, n = nd.label(ink)
cents = nd.center_of_mass(ink, lab, range(1, n + 1))
sizes = nd.sum(ink, lab, range(1, n + 1))
comps = [(i + 1, np.array(cents[i]), sizes[i]) for i in range(n)]   # (label, (y, x), area)

def in_box(c, x0, y0, x1, y1): return x0 <= c[1] <= x1 and y0 <= c[0] <= y1

# hand-read from the sheet (pixel boxes / head + tip points)
rounds = [(53, 78, 218, 245), (308, 95, 454, 226), (549, 119, 622, 193), (688, 94, 796, 217), (890, 80, 1096, 227)]
slashes = [((350, 455), (578, 327)), ((600, 465), (858, 295)), ((865, 470), (1112, 295)), ((1130, 465), (1335, 305))]
mists = [(43, 572, 260, 760), (290, 572, 505, 760), (565, 572, 830, 760), (845, 540, 1085, 760), (1100, 540, 1360, 760)]

def mask_of(labels):
    return np.isin(lab, labels)

def render(mask, cx, cy, scale, angle, ox, oy):
    # cell pixel (u, v) <- source: src = c + R(angle) * ((u - ox, v - oy) / scale); v grows downward in the png = +v up in the shader
    N = CELL * SS
    ys, xs = np.mgrid[0:N, 0:N].astype(np.float32)
    u = (xs + 0.5) / N - ox; v = 1 - (ys + 0.5) / N - oy
    ca, sa = math.cos(angle), math.sin(angle)
    sx = cx + (u * ca - v * sa) / scale
    sy = cy - (u * sa + v * ca) / scale
    # a soft source (blurred ~0.8 source px) sampled smoothly, so small shapes blown up do not come out blocky
    soft = nd.gaussian_filter(mask.astype(np.float32), 0.8)
    m = nd.map_coordinates(soft, [sy, sx], order=3, mode='constant', cval=0)
    return m > 0.5

def sdf_fine(m):
    inside = nd.distance_transform_edt(m)
    outside = nd.distance_transform_edt(~m)
    return outside - inside      # fine px, negative inside

def sdf(m):
    # cell px: measured on the fine mask, block-averaged down
    d = sdf_fine(m) / SS
    return d.reshape(CELL, SS, CELL, SS).mean(axis=(1, 3))

cells, info = [], []
for (x0, y0, x1, y1) in rounds:
    labs = [l for l, c, a in comps if in_box(c, x0, y0, x1, y1)]
    big = max([(a, l, c) for l, c, a in comps if l in labs])
    a, l, c = big
    r = math.sqrt(a / math.pi)
    # two touching blobs count as one shape: centre on all ink of the big ones
    m = mask_of(labs)
    cells.append(render(m, c[1], c[0], 0.22 / r, 0, 0.5, 0.5)); info.append(0.22)
for (hx, hy), (tx, ty) in slashes:
    dx, dy = tx - hx, -(ty - hy); L = math.hypot(dx, dy)
    ang = math.atan2(dx, dy)     # from +v (up) to the slash direction
    ux, uy = dx / L, dy / L
    labs = []
    for l, c, a in comps:
        px, py = c[1] - hx, -(c[0] - hy)
        t = px * ux + py * uy; d = abs(-px * uy + py * ux)
        if -60 < t < L + 40 and d < 45: labs.append(l)
    m = mask_of(labs)
    scale = 0.72 / L
    cell = render(m, hx, hy, scale, -ang, 0.5, 0.2)
    head = sdf(cell)[int((1 - 0.2) * CELL) - 25:int((1 - 0.2) * CELL) + 25, 100:156].min()
    cells.append(cell); info.append(-head / CELL)
for (x0, y0, x1, y1) in mists:
    m = np.zeros_like(ink); m[y0:y1, x0:x1] = ink[y0:y1, x0:x1]
    ys, xs = np.where(m)
    cx, cy = xs.mean(), ys.mean()
    reach = np.percentile(np.hypot(xs - cx, ys - cy), 97)
    cells.append(render(m, cx, cy, 0.45 / reach, 0, 0.5, 0.5)); info.append(0)

atlas = np.zeros((CELL * GRID, CELL * GRID), np.float32)
for i, c in enumerate(cells):
    gx, gy = i % GRID, i // GRID
    d = sdf(c)
    atlas[(GRID - 1 - gy) * CELL:(GRID - gy) * CELL, gx * CELL:(gx + 1) * CELL] = np.clip(0.5 - d / 128, 0, 1)
Image.fromarray((atlas * 255 + 0.5).astype(np.uint8)).save(outPng)
Image.fromarray(((atlas > 0.5) * 255).astype(np.uint8)).save(dbg)
with open(outInc, 'w') as f:
    f.write('// made by tools/make_splat_atlas.py: per cell, round = main blob radius, slash = head half width (cell units)\n')
    f.write('static const float SplatCellSize[16] = { ' + ', '.join('%.4f' % v for v in info + [0] * (16 - len(info))) + ' };\n')
print('cells', len(cells), 'info', ['%.3f' % v for v in info])
