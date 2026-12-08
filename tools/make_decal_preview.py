# Blood Flow: big labelled preview of every splat picture in the 4 atlases, with what uses each group.
# Run again after any atlas rebuild. Writes Preview/<n>_*.png into the project folder.
# usage: python tools/make_decal_preview.py
import os, re, numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TEX = os.path.join(ROOT, 'unity', 'BloodFlowAssets', 'Assets', 'Textures')
OUT = os.path.join(ROOT, 'Preview')
_cs = open(os.path.join(TEX, '..', 'BloodShared', 'SplatCells.cs'), encoding='utf-8').read()
SLASH = [int(v) for v in re.search(r'int\[\] Slash = \{([^}]*)\}', _cs).group(1).split(',')]
os.makedirs(OUT, exist_ok=True)

F = 'C:/Windows/Fonts/'
def font(sz, bold=False): return ImageFont.truetype(F + ('arialbd.ttf' if bold else 'arial.ttf'), sz)
fT, fH, fB, fS, fL = font(54, True), font(38, True), font(26), font(22), font(24, True)

SHOW = 440          # shown size of one cell (px)
COLS = 8
PAD = 16
LABEL = 34
BG = np.array([196, 193, 186], np.float32)         # concrete grey
RED = np.array([92, 6, 6], np.float32)              # blood
LATE = np.array([235, 120, 20], np.float32)         # drip reveal: late parts

DARK = (30, 30, 30)
SUB = (90, 90, 90)
HIT = (0, 170, 220)

def load(name):
    im = Image.open(os.path.join(TEX, name))
    return np.asarray(im).astype(np.float32) / 255

def cell(a, idx, grid=8):
    """cell idx (rows counted from the bottom, as the shaders read them)"""
    n = a.shape[0] // grid
    tr, tc = idx // grid, idx % grid
    y = (grid - 1 - tr) * n
    return a[y:y + n, tc * n:(tc + 1) * n]

def tint(alpha, reveal=None):
    al = np.clip(alpha, 0, 1)[..., None]
    col = RED if reveal is None else RED + (LATE - RED) * np.clip(reveal, 0, 1)[..., None] * (alpha[..., None] > 0.02)
    rgb = BG * (1 - al) + col * al
    return Image.fromarray(rgb.astype(np.uint8)).resize((SHOW, SHOW), Image.LANCZOS)

def wrap(draw, text, f, width):
    lines = []
    for para in text.split('\n'):
        words, line = para.split(' '), ''
        for w in words:
            t = (line + ' ' + w).strip()
            if draw.textlength(t, font=f) > width and line:
                lines.append(line); line = w
            else:
                line = t
        lines.append(line)
    return lines

def sheet(fname, title, intro, sections):
    """sections: [(heading, usage text, [(label, PIL image, hitV or None, note)])]"""
    if os.environ.get("ONLY") and os.environ["ONLY"] not in fname: return
    W = PAD + COLS * (SHOW + PAD)
    tmp = ImageDraw.Draw(Image.new('RGB', (10, 10)))
    blocks, H = [], PAD
    intro_l = wrap(tmp, intro, fB, W - 2 * PAD)
    H += 70 + len(intro_l) * 32 + 20
    for head, use, cells in sections:
        ul = wrap(tmp, use, fB, W - 2 * PAD)
        rows = (len(cells) + COLS - 1) // COLS
        h = 56 + len(ul) * 32 + 12 + rows * (SHOW + LABEL + PAD) + 24
        blocks.append((head, ul, cells, h)); H += h
    img = Image.new('RGB', (W, H), (238, 236, 232))
    d = ImageDraw.Draw(img)
    y = PAD
    d.text((PAD, y), title, font=fT, fill=DARK); y += 70
    for l in intro_l: d.text((PAD, y), l, font=fB, fill=SUB); y += 32
    y += 20
    for head, ul, cells, h in blocks:
        d.line((PAD, y, W - PAD, y), fill=(160, 160, 160), width=3); y += 10
        d.text((PAD, y), head, font=fH, fill=(120, 10, 10)); y += 46
        for l in ul: d.text((PAD, y), l, font=fB, fill=DARK); y += 32
        y += 12
        for i, (lab, im, hv, note) in enumerate(cells):
            r, c = i // COLS, i % COLS
            x0 = PAD + c * (SHOW + PAD); y0 = y + r * (SHOW + LABEL + PAD)
            img.paste(im, (x0, y0 + LABEL))
            d.rectangle((x0, y0 + LABEL, x0 + SHOW - 1, y0 + LABEL + SHOW - 1), outline=(150, 150, 150))
            d.text((x0 + 4, y0 + 4), lab, font=fL, fill=DARK)
            if note: d.text((x0 + SHOW - 4 - d.textlength(note, font=fS), y0 + 6), note, font=fS, fill=SUB)
            # +v (the way the blood flew / up the wall) arrow, top right of the picture
            ax, ay = x0 + SHOW - 22, y0 + LABEL + 12
            d.line((ax, ay + 34, ax, ay), fill=(60, 60, 200), width=4)
            d.polygon([(ax - 8, ay + 10), (ax + 8, ay + 10), (ax, ay - 2)], fill=(60, 60, 200))
            if hv is not None:   # where the blood hit (the spreading starts here)
                hx, hy = x0 + SHOW // 2, y0 + LABEL + int((1 - hv) * SHOW)
                d.line((hx - 16, hy, hx + 16, hy), fill=HIT, width=4); d.line((hx, hy - 16, hx, hy + 16), fill=HIT, width=4)
        rows = (len(cells) + COLS - 1) // COLS
        y += rows * (SHOW + LABEL + PAD) + 24
    p = os.path.join(OUT, fname)
    try: img.save(p, optimize=True)
    except OSError:   # open in a viewer
        p = p[:-4] + '_new.png'; img.save(p, optimize=True)
    print('written', p, img.size)

LEGEND = ("Blood is drawn dark red on grey. The blue arrow (top right of each picture) is the picture's +v: in game it points the way the "
          "blood was flying along the surface (on walls with drips: up the wall). A cyan cross marks where the blood hit, the point it "
          "spreads out from (no cross = the middle). Labels are the names used in BLOOD_MAP.md; the small number at the right is the "
          "cell in the atlas file (cells counted from the bottom-left, 8 per row). Sizes: every picture fills its square; in game the "
          "square is 2 x 'half' metres across, and the half sizes are given per group.")

# ---------- 1. stamp atlas (StampAtlas.png, alpha) ----------
st = load('StampAtlas.png')[..., 3]
grp = lambda g, pre: [(f'{pre}{i}', tint(cell(st, g * 16 + i)), None, f'cell {g * 16 + i}') for i in range(16)]
sheet('1_stamp_sheet_large_medium_clusters_spray.png', 'Sheet 1: StampAtlas.png (splat sheets)', LEGEND, [
    ('L0-L15  LARGE wall splats (sheet6)  -  World.StampLarge',
     'Used for: the MAIN spatter cluster behind an exit when a wall is less than 1.6 m behind (half x1.25), unless it became a wall-drip '
     'picture. The game\'s own wall blood behind a hit, replaced (60 % of them, half 0.14-0.26 m x Spatter size). Big floor blobs that come '
     'down nearly straight (head blowout straight-up drops; under-hit blobs that fell vertically), half x Big floor splat size (0.8). '
     'The spot where a head-shot head hits the floor. Also the stand-in when a wall-drip picture lands on a non-wall or a floor impact on a non-floor.', grp(0, 'L')),
    ('D0-D15  DIRECTIONAL WALL SPRAY (sheet17 since 1.0.5, in the old medium cells: 12 + 4 mirror images, tail up)  -  World.SprayDirectional',
     'Used for: spatter clusters (1.6 m and farther) that hit a surface slanted (squareness under "Spatter turns directional below this '
     'squareness", 0.85). Picked with S0-S7: 24 pictures, tail along the flight. The old medium sheet (sheet3) is gone.', grp(1, 'D')),
    ('C0-C15  DROP CLUSTERS (sheet4)  -  World.StampDrops',
     'Used for: spatter clusters that flew farther than 2.2 m (half x0.8): far walls get broken-up drops, not splats. Gush / artery stream '
     'marks (60 %). Gush drops landing square (every 2nd, 2-3.5 cm).', grp(2, 'C')),
    ('S0-S15  SPRAY: S0-S7 directional (sheet1), S8-S15 fine round spray (sheet2b)  -  World.StampSpray',
     'Used for: spatter clusters that flew 1.6-2.2 m (55 % of them). The directional ones have their tail along +v (the way it flew).', grp(3, 'S')),
])

# ---------- 2. impact atlas (ImpactAtlas.png) ----------
im = load('ImpactAtlas.png')[..., 0]
sheet('2_impact_sheet_round_angled.png', 'Sheet 2: ImpactAtlas.png (single drops landing)', LEGEND, [
    ('R0-R31  ROUND impacts (sheet7)  -  World.ImpactRound',
     'One flying drop that lands nearly square (angle to the surface > ~55 deg) and is big enough to see (1 cm or more, or a main drop). '
     'Half = drop size x 1.9-2.6 (main x 2.6-3.4), smaller after a long flight. These come from: the entry squirt, the all-round drops, the '
     '30-60 drops of every exit spray, the head-blowout fountain + head spray, the exit jet, splash satellites, and floor-bound blobs that hit a wall first.',
     [(f'R{i}', tint(cell(im, i)), None, f'cell {i}') for i in range(32)]),
    ('A0-A31  ANGLED impacts (sheet16 since 0.14.33: 12 slashes + mirror images, drawn x1.3 "Angled drop size")  -  World.ImpactAngled',
     'The same drops when they come in at an angle: heavy end where it hit (cross, v 0.22), tail and thrown drops along +v. '
     'Also glancing gush drops (2.5-4.5 cm).',
     [(f'A{i}', tint(cell(im, 32 + i)), 0.22, f'cell {32 + i}') for i in range(32)]),
])

# ---------- 3. drip atlas (DripAtlas.png: R ink, G reveal) ----------
dr = load('DripAtlas.png')
DripHitV = [0.684, 0.798, 0.692, 0.711, 0.719, 0.816, 0.685, 0.669, 0.66, 0.766, 0.673, 0.763, 0.563, 0.66, 0.749, 0.729, 0.582, 0.591, 0.581, 0.553, 0.581, 0.669, 0.651, 0.613]
FloorHitV = [0.272, 0.267, 0.309, 0.279, 0.287, 0.304, 0.339, 0.317, 0.155, 0.17, 0.197, 0.307, 0.221, 0.189, 0.239, 0.366, 0.181, 0.269, 0.243, 0.289, 0.315, 0.204, 0.428, 0.389]
ANG = {11: [0] * 8, 12: [0, 35, 0, 35, 40, 0, 40, 35], 13: [0, 45, -15, 35, 40, 0, -40, 35]}
def dcell(i, rev=True):
    c = cell(dr, i)
    return tint(c[..., 0], c[..., 1] if rev else None)
floors = []
for j in range(24):
    sh = 11 + j // 8
    a = ANG[sh][j % 8]
    floors.append((f'F{j}', dcell(24 + j, False), FloorHitV[j], f'sh{sh} {a:+d}deg  cell {24 + j}'))
sheet('3_drip_sheet_wall_drips_floor_impacts_blast.png', 'Sheet 3: DripAtlas.png (wall drips, floor impacts, explosion bursts)', LEGEND + (
    ' On this sheet the wall-drip colours show WHEN each part appears: dark red = with the splash, orange = the drip tips that run down last.'), [
    ('W0-W23  WALL SPLATS WITH PAINTED DRIPS: W0-W15 (sheet9), W16-W23 big bursts (sheet10)  -  World.WallDrips',
     'Walls only (steep faces). Used for: the MAIN spatter cluster on a wall close behind, at the chance "Wall splats with painted drips" '
     '(yours: 0.5), half = cluster x1.35 (0.1-0.7 m); EVERY lower-wall cluster ("Spatter on the lower wall behind hits", wall close behind); '
     'floor-bound big blobs that hit a wall first (7-12 cm, then a big splat at the wall\'s foot). Up = up the wall; the drips run down at the wall run speed. No extra runs are added.',
     [(f'W{i}', dcell(i), DripHitV[i], f'cell {i}') for i in range(24)]),
    ('F0-F23  FLOOR IMPACTS: F0-F7 (sheet11), F8-F15 (sheet12), F16-F23 (sheet13)  -  World.FloorHeavy',
     'Floors only. Heavy pool where the blob hit (cross), spines thrown along +v = the way it was going. Used for: the MAIN spatter cluster '
     'landing on a floor less than 1.6 m behind; big floor blobs still moving sideways when they land: "Big splat under every hit" and "Big floor '
     'splats behind hits in the open" (half x1.15 x Big floor splat size 0.8). "Floor impact pictures" off = Large sheet instead. The angle '
     'after the sheet name is how much make_drip_atlas.py turned the cell (ANGLES table).', floors),
    ('B0-B7  EXPLOSION BURSTS (sheet14 B0-B3, sheet15 B4-B7)  -  World.BlastBurst',
     'Only from explosion kills ("Explosion kills tear bodies open" + "Explosion blood splats" 1): one under the body (half 0.9-1.3 m), '
     '2-3 thrown away from the blast up to 4 m (0.8 -> 0.45 m by distance), a 0.6x one at the foot of a wall it hit. Any surface, random turn.',
     [(f'B{i}', dcell(48 + i, False), None, f'cell {48 + i}') for i in range(8)]),
])

# ---------- 4. splat outlines (SplatAtlas.png, distance field; drawn where > 0.5) ----------
sp = np.asarray(Image.open(os.path.join(TEX, 'SplatAtlas.png'))).astype(np.float32) / 255
def scell(i):
    c = cell(sp, i)
    return tint(np.clip((c - 0.47) / 0.06, 0, 1))
kinds = [('ROUND drops', [0, 1, 2, 3, 4, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23], 'r'),
         ('SLASHES (head at v 0.2, tail +v)', SLASH, 'x'),
         ('BLOBS', [24, 25, 26, 27, 28, 29], 'b'),
         ('RADIAL BURSTS', [40, 41, 42, 43, 44, 45], 'u'),
         ('MIST rings', [9, 10, 11, 12, 13, 46, 47, 48, 49, 50, 51], 'm')]
secs = []
for name, ids, pre in kinds:
    use = {'r': 'Every flying drop too small for an impact picture (under 1 cm) that lands square-ish: half = drop size x 0.5. Also the fallback big floor splat when the sheets are off.',
           'x': '(sheet16 since 0.14.32) The same small drops when they land glancing or fast: stretched up to 8x along their flight (the slash points away from the wound). Gore gib marks (stretched by angle).',
           'b': 'Practically unused: only for square drops over 2 cm radius, and those get R pictures.',
           'u': 'One in the middle of every MAIN spatter cluster (half = cluster x0.22): the radial burst at its centre.',
           'm': 'Round every MAIN spatter cluster (half = cluster x0.75) and round wall-drip main clusters (x0.5): the fine mist halo.'}[pre]
    secs.append((f's{pre.upper()}  {name}  -  World.PutSplat', use, [(f's{pre.upper()}{k}', scell(c), 0.2 if pre == 'x' else None, f'cell {c}') for k, c in enumerate(ids)]))
sheet('4_splat_outlines_small_drops.png', 'Sheet 4: SplatAtlas.png (small drop outlines, own splat shader)', LEGEND + (
    ' This sheet is a distance field: the shader draws a sharp, shiny edge at the outline, so only the shape counts here.'), secs)

# ---------- 5. only the single drops in use (small + directional), one sheet ----------
sheet('5_drops_in_use_small_and_directional.png', 'Sheet 5: every single-drop picture in use now (0.14.31)', LEGEND + (
    ' Which a flying drop gets: 1 cm or bigger (or a main drop) -> R if it lands square (within ~35 deg of straight on), A at an angle. '
    'Smaller than 1 cm -> drawn by the splat shader: sR when its stretch is under 2.2, sX when it hits glancing or fast (stretch 2.2-8, '
    'tail away from the wound). Since 0.14.31 R/A also stand in for the old medium sheet (gush / stream marks, gib hits). '
    'Drop sources: entry squirt, all-round drops, the 30-60 drops of every exit spray (x7 Gore head bursts), exit jet, head fountain + head spray.'), [
    ('R0-R31  ROUND impacts (ImpactAtlas cells 0-31): drops of 1 cm+ landing square',
     'Half = drop size x1.9-2.6 (main x2.6-3.4), down to 0.35x after a ~4 m flight. Spreads out from the middle.',
     [(f'R{i}', tint(cell(im, i)), None, f'cell {i}') for i in range(32)]),
    ('A0-A31  ANGLED impacts (ImpactAtlas cells 32-63, sheet16 art, x1.3): drops of 1 cm+ landing at an angle',
     'Heavy end where it hit (cross), tail + thrown droplets along the way it flew (+v). Same sizes as R.',
     [(f'A{i}', tint(cell(im, 32 + i)), 0.22, f'cell {32 + i}') for i in range(32)]),
    ('sR  small ROUND drops (SplatAtlas, splat shader): under 1 cm, square-ish',
     'Half = drop size x0.5 (so 2.5-5 mm). Sharp shiny edge from the shader; stretched up to 1.7x along the flight when a little off square.',
     [(f'sR{k}', scell(c), None, f'cell {c}') for k, c in enumerate([0, 1, 2, 3, 4, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23])]),
    ('sX  small SLASHES (SplatAtlas): under 1 cm, glancing or fast',
     'Head (cross, v 0.2) where it hit, tail along the flight. Fast drops (over ~3.5 m/s) stretch more; 1 in 5 kept round anyway.',
     [(f'sX{k}', scell(c), 0.2, f'cell {c}') for k, c in enumerate(SLASH)]),
    ('sB  BLOBS (SplatAtlas): practically unused now',
     'Only picked for a square drop of radius over 2 cm, and those get R pictures; left: the big-floor-splat fallback when the sheets are off.',
     [(f'sB{k}', scell(c), None, f'cell {c}') for k, c in enumerate([24, 25, 26, 27, 28, 29])]),
])

# ---------- 0. everything in use now, one overview sheet (smaller pictures) ----------
SHOW, COLS = 300, 12
fL, fS = font(20, True), font(16)
over = [
    ('L  LARGE wall splats: main cluster close behind, game wall blood replaced, big floor drops straight down, head on the floor', [(f'L{i}', tint(cell(st, i)), None, '') for i in range(16)]),
    ('S  SPRAY: clusters that flew 1.6-2.2 m (S0-S7 directional, S8-S15 fine)', [(f'S{i}', tint(cell(st, 48 + i)), None, '') for i in range(16)]),
    ('D  DIRECTIONAL WALL SPRAY (sheet17): slanted spatter clusters, with S0-S7', [(f'D{i}', tint(cell(st, 16 + i)), None, '') for i in range(16)]),
    ('C  DROP CLUSTERS: clusters that flew over 2.2 m, gush / stream marks', [(f'C{i}', tint(cell(st, 32 + i)), None, '') for i in range(16)]),
    ('W  WALL SPLATS WITH DRIPS: main cluster on a wall at 0.5 chance, floor blobs that hit a wall first (lower-wall spray is off)', [(f'W{i}', dcell(i), DripHitV[i], '') for i in range(24)]),
    ('F  FLOOR IMPACTS: main cluster on a floor close behind, big floor blobs still going sideways (under every hit, open floor behind)', [(f'F{j}', dcell(24 + j, False), FloorHitV[j], '') for j in range(24)]),
    ('B  EXPLOSION BURSTS: explosion kills only', [(f'B{i}', dcell(48 + i, False), None, '') for i in range(8)]),
    ('R  ROUND drop impacts: drops of 1 cm+ landing square (also gush marks + gib hits since 0.14.31)', [(f'R{i}', tint(cell(im, i)), None, '') for i in range(32)]),
    ('A  ANGLED drop impacts (sheet16, x1.3): drops of 1 cm+ landing at an angle', [(f'A{i}', tint(cell(im, 32 + i)), 0.22, '') for i in range(32)]),
    ('sR  small ROUND drops: under 1 cm, square-ish (splat shader)', [(f'sR{k}', scell(c), None, '') for k, c in enumerate([0, 1, 2, 3, 4, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23])]),
    ('sX  small SLASHES (sheet16): under 1 cm, glancing or fast', [(f'sX{k}', scell(c), 0.2, '') for k, c in enumerate(SLASH)]),
    ('sU  RADIAL BURSTS: in the middle of every main cluster', [(f'sU{k}', scell(c), None, '') for k, c in enumerate([40, 41, 42, 43, 44, 45])]),
    ('sM  MIST halos: round every main cluster', [(f'sM{k}', scell(c), None, '') for k, c in enumerate([9, 10, 11, 12, 13, 46, 47, 48, 49, 50, 51])]),
]
sheet('0_everything_in_use_now.png', 'Blood Flow: every splat picture in use now (1.0.5)', LEGEND.split(' Labels are')[0] + (
    ' Not in use and left out: sB (blobs). Details per group: sheets 1-5 and BLOOD_MAP.md.'),
    [(h, '', c) for h, c in over])
