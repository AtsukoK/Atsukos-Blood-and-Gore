# wraps the strips of a photo rim texture round ragged holes on khaki cloth, as the game does (v = 0 at the hole edge)
import sys, numpy as np
from PIL import Image
at = np.asarray(Image.open(sys.argv[1]).convert('RGBA')).astype(np.float32) / 255
S = 220; khaki = np.array([0.42, 0.40, 0.28]); rng = np.random.default_rng(5); tiles = []
for k in range(16):
    st = at[k*64:(k+1)*64]
    yy, xx = np.mgrid[0:S, 0:S] - S/2 + 0.5
    ang = (np.arctan2(yy, xx) % (2*np.pi)) / (2*np.pi); rr = np.hypot(xx, yy)
    R = rng.uniform(22, 32); Wd = rng.uniform(55, 75)
    edge = 1.0
    for f, amp in ((1, .06), (2, .05), (3, .035), (5, .025), (9, .02), (17, .015)):
        edge = edge + amp * np.sin(ang*2*np.pi*f + rng.uniform(0, 6.3))
    d = rr - R * edge
    t = d / Wd
    v = np.clip(2 + np.clip(t, 0, 1) * 59, 0, 63).astype(int)
    u = (((ang + rng.uniform()) % 1) * 512).astype(int) % 512
    c = st[v, u]; c[..., 3] *= (t < 1.02)
    cloth = khaki * (0.9 + 0.1*rng.random((S, S, 1)))
    img = cloth * (1 - c[..., 3:]) + c[..., :3] * c[..., 3:]
    img[d < 0] = np.array([0.08, 0.01, 0.01]); tiles.append(img)
rows = [np.concatenate(tiles[r*4:(r+1)*4], 1) for r in range(4)]
Image.fromarray((np.clip(np.concatenate(rows, 0), 0, 1) * 255).astype(np.uint8)).save(sys.argv[2]); print('ok')
