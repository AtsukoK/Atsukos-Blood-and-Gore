# Makes the splat atlas from BOTH Gemini sheets (2026-12-04): Assets/Textures/SplatAtlas.png (8 x 8 cells of 256 px, a signed
# distance field: 0.5 = the edge, 1 px = 1/128 of the value), Assets/Shaders/SplatCells.cginc (SPLAT_GRID + per cell size) and
# Assets/BloodShared/SplatCells.cs (which cells are which kind + their sizes; used by the plugin and the Unity preview).
# Kinds: round (crowned drop, main blob radius 0.22 cell), blob (irregular / several blobs), slash (pointing +v, head at v 0.2,
# size = head half width), burst (radial star, size = main blob radius), mist (fine spray, fitted to 0.45 cell, size 0).
# usage: python make_splat_atlas2.py <SourceArt dir> <Assets dir> <debug png>
import sys, math, numpy as np
from PIL import Image
from scipy import ndimage as nd
src_dir, assets, dbg = sys.argv[1:4]
CELL, GRID, SS = 256, 8, 4

def load(path, thr):
    im = np.asarray(Image.open(path).convert('RGB')).astype(np.float32) / 255
    ink = im.mean(axis=2) < thr
    lab, n = nd.label(ink)
    cents = nd.center_of_mass(ink, lab, range(1, n + 1))
    sizes = nd.sum(ink, lab, range(1, n + 1))
    comps = [(i + 1, np.array(cents[i]), sizes[i]) for i in range(n)]
    return ink, lab, comps

def in_box(c, b): return b[0] <= c[1] <= b[2] and b[1] <= c[0] <= b[3]

def render(mask, cx, cy, scale, angle, ox, oy):
    N = CELL * SS
    ys, xs = np.mgrid[0:N, 0:N].astype(np.float32)
    u = (xs + 0.5) / N - ox; v = 1 - (ys + 0.5) / N - oy
    ca, sa = math.cos(angle), math.sin(angle)
    sx = cx + (u * ca - v * sa) / scale
    sy = cy - (u * sa + v * ca) / scale
    soft = nd.gaussian_filter(mask.astype(np.float32), 0.8)
    return nd.map_coordinates(soft, [sy, sx], order=3, mode='constant', cval=0) > 0.5

def sdf(m):
    d = (nd.distance_transform_edt(~m) - nd.distance_transform_edt(m)) / SS
    return d.reshape(CELL, SS, CELL, SS).mean(axis=(1, 3))

cells = []   # (kind, mask, size)

def centred(sheet, box, kind, fit, use_pixels=False):
    ink, lab, comps = sheet
    if use_pixels:
        m = np.zeros_like(ink); x0, y0, x1, y1 = box; m[y0:y1, x0:x1] = ink[y0:y1, x0:x1]
        main = None
    else:
        labs = [l for l, c, a in comps if in_box(c, box) and a >= 3]
        m = np.isin(lab, labs)
        main = max([(a, l, c) for l, c, a in comps if l in labs])
    ys, xs = np.where(m)
    if main is not None: cy, cx = main[2]
    else: cx, cy = xs.mean(), ys.mean()
    reach = np.percentile(np.hypot(xs - cx, ys - cy), 98)
    if kind == 'round':
        r = math.sqrt(main[0] / math.pi)
        scale = min(0.22 / r, 0.47 / reach)
    else:
        scale = fit / reach
    size = 0.0 if main is None else math.sqrt(main[0] / math.pi) * scale
    cells.append((kind, render(m, cx, cy, scale, 0, 0.5, 0.5), size))

def slash(sheet, head, tip, near=45):
    ink, lab, comps = sheet
    (hx, hy), (tx, ty) = head, tip
    dx, dy = tx - hx, -(ty - hy); L = math.hypot(dx, dy)
    ang = math.atan2(dx, dy); ux, uy = dx / L, dy / L
    labs = []
    for l, c, a in comps:
        px, py = c[1] - hx, -(c[0] - hy)
        t = px * ux + py * uy; d = abs(-px * uy + py * ux)
        if -60 < t < L + 40 and d < near: labs.append(l)
    m = np.isin(lab, labs)
    cell = render(m, hx, hy, 0.72 / L, -ang, 0.5, 0.2)
    head_w = -sdf(cell)[int(0.8 * CELL) - 25:int(0.8 * CELL) + 25, 100:156].min() / CELL
    cells.append(('slash', cell, head_w))

# ---- sheet 1 (black on white): the old cells ----
s1 = load(src_dir + '/gemini_splats_bw_1.png', 0.5)
for b in [(53, 78, 218, 245), (308, 95, 454, 226), (549, 119, 622, 193), (688, 94, 796, 217), (890, 80, 1096, 227)]:
    centred(s1, b, 'round', 0)
for h, t in [((350, 455), (578, 327)), ((600, 465), (858, 295)), ((865, 470), (1112, 295)), ((1130, 465), (1335, 305))]:
    slash(s1, h, t)
for b in [(43, 572, 260, 760), (290, 572, 505, 760), (565, 572, 830, 760), (845, 540, 1085, 760), (1100, 540, 1360, 760)]:
    centred(s1, b, 'mist', 0.45, True)

# ---- sheet 2 (dark red on white, 1376 x 768) ----
s2 = load(src_dir + '/gemini_splats_colour_2.png', 0.5)
for b in [(130, 26, 205, 99), (216, 23, 296, 98), (308, 14, 407, 106), (418, 12, 524, 112), (548, 15, 644, 122), (674, 12, 771, 116),
          (321, 162, 385, 226), (932, 146, 1026, 234), (24, 264, 120, 361), (236, 171, 283, 213)]:
    centred(s2, b, 'round', 0)
for b in [(787, 16, 895, 123), (919, 21, 1023, 136), (424, 146, 517, 234), (536, 148, 638, 250), (668, 134, 782, 253), (798, 145, 898, 237)]:
    centred(s2, b, 'blob', 0.42)
for h, t in [((262, 335), (365, 240)), ((270, 440), (470, 305)), ((535, 330), (660, 250)), ((525, 450), (735, 335)), ((790, 330), (885, 260)),
             ((785, 445), (915, 350)), ((1010, 330), (1110, 255)), ((970, 475), (1130, 340)), ((1185, 330), (1300, 255)), ((1165, 465), (1300, 350))]:
    slash(s2, h, t, 50)
for b in [(30, 460, 225, 600), (250, 465, 440, 600), (455, 490, 600, 580), (960, 465, 1135, 605), (25, 330, 230, 470), (770, 480, 915, 585)]:
    centred(s2, b, 'burst', 0.45)
for b in [(25, 590, 225, 745), (240, 575, 470, 750), (470, 580, 650, 730), (725, 585, 918, 745), (960, 590, 1085, 705), (1160, 490, 1330, 715)]:
    centred(s2, b, 'mist', 0.45, True)

assert len(cells) <= GRID * GRID, len(cells)
atlas = np.zeros((CELL * GRID, CELL * GRID), np.float32)
for i, (k, c, s) in enumerate(cells):
    gx, gy = i % GRID, i // GRID
    atlas[(GRID - 1 - gy) * CELL:(GRID - gy) * CELL, gx * CELL:(gx + 1) * CELL] = np.clip(0.5 - sdf(c) / 128, 0, 1)
Image.fromarray((atlas * 255 + 0.5).astype(np.uint8)).save(assets + '/Textures/SplatAtlas.png')
Image.fromarray(((atlas > 0.5) * 255).astype(np.uint8)).save(dbg)
sizes = [s for k, c, s in cells] + [0] * (GRID * GRID - len(cells))
with open(assets + '/Shaders/SplatCells.cginc', 'w') as f:
    f.write('// made by tools/make_splat_atlas2.py\n#define SPLAT_GRID %d\n' % GRID)
    f.write('static const float SplatCellSize[%d] = { %s };\n' % (GRID * GRID, ', '.join('%.4f' % v for v in sizes)))
def ids(kind): return [i for i, (k, c, s) in enumerate(cells) if k == kind]
with open(assets + '/BloodShared/SplatCells.cs', 'w') as f:
    f.write('// made by tools/make_splat_atlas2.py - do not edit\nnamespace Atsuko.BloodFlow\n{\n    public static class SplatCells\n    {\n')
    f.write('        public const int Grid = %d;\n' % GRID)
    for k in ('round', 'blob', 'slash', 'burst', 'mist'):
        f.write('        public static readonly int[] %s = { %s };\n' % (k.capitalize(), ', '.join(map(str, ids(k)))))
    f.write('        public static readonly float[] Size = { %s };\n' % ', '.join('%.4ff' % v for v in sizes))
    f.write('    }\n}\n')
print('cells', len(cells), {k: len(ids(k)) for k in ('round', 'blob', 'slash', 'burst', 'mist')})
