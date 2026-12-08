# Blood Flow 0.14.32: the small-drop slashes (sX, SplatAtlas.png) from a user sheet of directional drops (4 x 4, heavy drop at the
# bottom, tail and thrown drops going up). Writes those cells into the existing SplatAtlas.png (distance field) and updates
# SplatCells.cginc + BloodShared/SplatCells.cs (Slash list + head half widths). Other cells untouched.
# Old slash cells (5-8, 30-39) are reused, the rest go into free cells from 52 up.
# usage: python tools/replace_slashes.py "Sourceart/Generated sheets/sheet16_small_slashes.jfif" 4 4
import sys, os, re, math, numpy as np
from PIL import Image
from scipy import ndimage as nd

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
A = os.path.join(ROOT, 'unity', 'BloodFlowAssets', 'Assets')
src, rows, cols = sys.argv[1], int(sys.argv[2]), int(sys.argv[3])
CELL, GRID, SS = 256, 8, 4

g = np.asarray(Image.open(src).convert('L')).astype(np.float32)
g = nd.gaussian_filter(g, 0.7)
bg, ink = float(np.median(g)), float(np.percentile(g, 0.3))
mask_all = g < (bg + ink) / 2
H, W = g.shape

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

out = []
for r in range(rows):
    for c in range(cols):
        y0, y1 = r * H // rows, (r + 1) * H // rows
        x0, x1 = c * W // cols, (c + 1) * W // cols
        m = np.zeros_like(mask_all)
        m[y0 + 6:y1 - 6, x0 + 6:x1 - 6] = mask_all[y0 + 6:y1 - 6, x0 + 6:x1 - 6]
        lab, n = nd.label(m)
        areas = nd.sum(m, lab, range(1, n + 1))
        keep = [i + 1 for i in range(n) if areas[i] >= 4]
        m = np.isin(lab, keep)
        # the head: the biggest blob (the heavy drop where it hit)
        big = int(np.argmax(areas)) + 1
        hy, hx = nd.center_of_mass(lab == big)
        ys, xs = np.nonzero(m)
        dist = np.hypot(xs - hx, ys - hy)
        # the way it flew: from the head to the far ink (mean of the farthest 3 %)
        far = dist >= np.percentile(dist, 97)
        tx, ty = xs[far].mean(), ys[far].mean()
        dx, dy = tx - hx, -(ty - hy); L = max(math.hypot(dx, dy), 20)
        ang = math.atan2(dx, dy)
        reach = np.percentile(dist, 99.5)
        # head at v 0.2, the tail fills to ~0.93; sideways spatter must fit too
        side = np.abs(-(xs - hx) * (dy / L) + (-(ys - hy)) * (dx / L)).max() if False else 0
        scale = min(0.72 / L, 0.46 / max(reach * 0.75, 1), 0.78 / max(reach, 1))
        cell = render(m, hx, hy, scale, -ang, 0.5, 0.2)
        d = sdf(cell)
        hw = -d[int(0.8 * CELL) - 25:int(0.8 * CELL) + 25, 100:156].min() / CELL
        out.append((cell, d, max(hw, 0.012)))
        print(f'sheet cell {r * cols + c:2d}: head ({hx - x0:.0f},{hy - y0:.0f}) tail {L:.0f} px, turned {math.degrees(ang):+.0f} deg, head half width {hw:.4f}')

# where they go
cs_path = os.path.join(A, 'BloodShared', 'SplatCells.cs')
cs = open(cs_path, encoding='utf-8').read()
def arr(name):
    return [int(v) for v in re.search(r'int\[\] %s = \{([^}]*)\}' % name, cs).group(1).split(',') if v.strip()]
used = set()
for k in ('Round', 'Blob', 'Burst', 'Mist'): used |= set(arr(k))
old = arr('Slash')
free = [i for i in range(GRID * GRID) if i not in used and i not in old]
slots = (old + free)[:len(out)]
assert len(slots) == len(out), 'not enough cells'
sizes = [float(v.strip().rstrip('f')) for v in re.search(r'float\[\] Size = \{([^}]*)\}', cs).group(1).split(',')]

at_path = os.path.join(A, 'Textures', 'SplatAtlas.png')
atlas = np.asarray(Image.open(at_path)).astype(np.float32) / 255
for i in old:   # old slash cells: emptied first (the unused ones stay empty, distance field 'outside')
    gx, gy = i % GRID, i // GRID
    atlas[(GRID - 1 - gy) * CELL:(GRID - gy) * CELL, gx * CELL:(gx + 1) * CELL] = 0
    sizes[i] = 0.0
for (cell, d, hw), i in zip(out, slots):
    gx, gy = i % GRID, i // GRID
    atlas[(GRID - 1 - gy) * CELL:(GRID - gy) * CELL, gx * CELL:(gx + 1) * CELL] = np.clip(0.5 - d / 128, 0, 1)
    sizes[i] = hw
Image.fromarray((atlas * 255 + 0.5).astype(np.uint8)).save(at_path)

cs = re.sub(r'int\[\] Slash = \{[^}]*\}', 'int[] Slash = { %s }' % ', '.join(map(str, slots)), cs)
cs = re.sub(r'float\[\] Size = \{[^}]*\}', 'float[] Size = { %s }' % ', '.join('%.4ff' % v for v in sizes), cs)
open(cs_path, 'w', encoding='utf-8').write(cs)
cg_path = os.path.join(A, 'Shaders', 'SplatCells.cginc')
cg = open(cg_path, encoding='utf-8').read()
cg = re.sub(r'SplatCellSize\[\d+\] = \{[^}]*\}', 'SplatCellSize[%d] = { %s }' % (GRID * GRID, ', '.join('%.4f' % v for v in sizes)), cg)
open(cg_path, 'w', encoding='utf-8').write(cg)
print('slash cells now', slots)
