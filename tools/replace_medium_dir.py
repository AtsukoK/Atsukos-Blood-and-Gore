# Blood & Gore 1.0.5: directional wall spray (sheet17) into the unused medium slots of StampAtlas.png (cells 16-31).
# 12 kept pictures, turned so the tail points up (+v = the way the blood flew), + 4 mirror images = 16.
# World.Stamp's SprayDirectional picks from these 16 and S0-S7 (cells 48-55).
# usage: python tools/replace_medium_dir.py "Sourceart/Generated sheets/sheet17_directional_wall_spray.jfif" [preview.png]
import sys, os, numpy as np
from PIL import Image
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sheet = sys.argv[1]
code = open(os.path.join(ROOT, 'tools', 'make_stamp_atlas.py'), encoding='utf-8').read()
code = code[code.index('CELL, GRID'):code.index('groups = []')]      # CELL/GRID, load, gutters, cells, drop_coins, place
src = os.path.dirname(sheet)
code = code.replace('    if ang != 0.0:', '    ang += EXTRA' + chr(10) + '    if ang != 0.0:')
EXTRA = 0.0
exec(code)
FIX = {7: 32.0, 15: 45.0}     # still leaning after the automatic turn (CCW degrees)
d = load(os.path.basename(sheet))
d[d < 0.06] = 0
KEEP = [0, 4, 5, 6, 7, 8, 9, 11, 12, 13, 14, 15]     # dropped: 1 (lollipops), 2-3 (sparse dots), 10 (round crown)
all_cells = list(cells(d))
new = []
for i in KEEP:
    EXTRA = FIX.get(i, 0.0)
    cv, ang = place(all_cells[i], True)
    new.append(cv); print(f"sheet cell {i}: turned {ang:6.1f} deg")
new += [np.fliplr(new[k]) for k in (1, 4, 7, 10)]
p = os.path.join(ROOT, 'unity', 'BloodFlowAssets', 'Assets', 'Textures', 'StampAtlas.png')
img = np.asarray(Image.open(p).convert('RGBA')).astype(np.float32) / 255
img = img.copy()
for k, cv in enumerate(new):
    t = np.clip((cv - 0.22) / (0.55 - 0.22), 0, 1); A = t * t * (3 - 2 * t)      # same as make_stamp_atlas.py
    shade = 0.80 - 0.12 * A
    i = 16 + k; tr, tc = i // 8, i % 8
    py = (GRID - 1 - tr) * CELL; px = tc * CELL
    img[py:py + CELL, px:px + CELL] = np.dstack([0.5 * shade, 0.03 * shade, 0.02 * shade, A])
Image.fromarray((np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)).save(p)
print('written', p)
if len(sys.argv) > 2:
    pv = np.ones((2 * CELL, 8 * CELL), np.float32)
    for k, cv in enumerate(new):
        pv[(k // 8) * CELL:(k // 8 + 1) * CELL, (k % 8) * CELL:(k % 8 + 1) * CELL] = 1 - cv * 0.9
    Image.fromarray((pv * 255).astype(np.uint8)).resize((2048, 512), Image.LANCZOS).save(sys.argv[2])
