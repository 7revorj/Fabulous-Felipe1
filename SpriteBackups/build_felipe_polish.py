# Felipe polish: rebuilds Assets/Sprites/FabulousFelipe_Full.png with three new rows under the original nine:
#   Hit_00..01      a clean hurt frame (snapped back from the hit, eyes squeezed, stress marks) and its settle
#   Victory_00..05  the K.O.-screen pose: squash, spring up, arms-up laugh held with golden twinkles
#   Rise_00..07     the holy-light revive: lying -> face in hands -> kneeling -> first gasp -> standing ->
#                   arms up, blazing gold -> the light fading off him
# The new frames are recomposed from Felipe's own pixels (no resampling, so the pixel grid stays crisp); the light
# is drawn on top in a warm gold ramp. Every original frame keeps its name, spriteID and internalID, so the clips
# that already point at them don't change. Stray specks (< 6 px islands) are dropped from all frames.
# Usage: python build_felipe_polish.py [--dry]   (writes a preview next to the sheet with --dry)
import re, sys, uuid, random, shutil
import numpy as np
from PIL import Image
from scipy import ndimage

ROOT = '/'.join(__file__.split('/')[:-2]) + '/'
SHEET = ROOT + 'Assets/Sprites/FabulousFelipe_Full.png'
META = SHEET + '.meta'
BACKUP = ROOT + 'SpriteBackups/FabulousFelipe_Full.before-polish.png'
BACKUP_META = ROOT + 'SpriteBackups/FabulousFelipe_Full.before-polish.meta.txt'
DRY = '--dry' in sys.argv
CW, CH, PAD = 254, 208, 4
FEET = CH - PAD   # row (top-down, within a cell) the feet stand on

# Always build from the pre-polish sheet so the script is re-runnable.
import os
if not os.path.exists(BACKUP): shutil.copy(SHEET, BACKUP); shutil.copy(META, BACKUP_META)
src = np.array(Image.open(BACKUP).convert('RGBA'))
H0 = src.shape[0]
meta = open(BACKUP_META).read()
rects = {n: tuple(map(int, r)) for n, *r in re.findall(
    r'name: (\S+)\n\s+rect:\n\s+serializedVersion: 2\n\s+x: (\d+)\n\s+y: (\d+)\n\s+width: (\d+)\n\s+height: (\d+)', meta)}

def cell(name):
    x, y, w, h = rects[name]; t = H0 - y - h
    return src[t:t + h, x:x + w].copy()

def clean(f, min_px=6):
    lab, k = ndimage.label(f[..., 3] > 0); sz = np.bincount(lab.ravel())
    drop = np.isin(lab, np.nonzero(sz < min_px)[0]) & (lab > 0)
    f[drop] = 0; f[f[..., 3] == 0] = 0
    return f, int(drop.sum())

def largest_only(f):
    lab, k = ndimage.label(f[..., 3] > 0); sz = np.bincount(lab.ravel()); sz[0] = 0
    g = f.copy(); g[lab != sz.argmax()] = 0; return g

def body_box(f):
    ys, xs = np.nonzero(largest_only(f)[..., 3]); return ys.min(), ys.max(), xs.min(), xs.max()

def head_top(f):
    g = largest_only(f); ys, xs = np.nonzero(g[..., 3]); top = ys.min()
    band = xs[ys < top + 22]; return top, int(round(band.mean()))

def shift(f, dx, dy):  # dy > 0 moves up
    g = np.zeros_like(f); h, w = f.shape[:2]
    ys, xs = np.nonzero(f[..., 3]); ny, nx = ys - dy, xs + dx
    ok = (ny >= 0) & (ny < h) & (nx >= 0) & (nx < w); g[ny[ok], nx[ok]] = f[ys[ok], xs[ok]]; return g

def lean(f, px, from_row):
    """Integer row shear: rows above from_row slide sideways, up to px at the top (px < 0 leans back)."""
    g = np.zeros_like(f); top = body_box(f)[0]
    for y in range(f.shape[0]):
        d = 0 if y >= from_row else int(round(px * (from_row - y) / max(1, from_row - top)))
        g[y] = np.roll(f[y], d, axis=0)
    return g

def squash(f, sx, sy):
    """Nearest-neighbour squash/stretch about the feet; keeps the palette exact."""
    h, w = f.shape[:2]; g = np.zeros_like(f); cx = w / 2
    yy, xx = np.mgrid[0:h, 0:w]
    sy_ = FEET - (FEET - yy) / sy; sx_ = cx + (xx - cx) / sx
    iy, ix = np.round(sy_).astype(int), np.round(sx_).astype(int)
    ok = (iy >= 0) & (iy < h) & (ix >= 0) & (ix < w)
    g[ok] = f[iy[ok], ix[ok]]; return g

GOLD = np.array([255, 226, 140]); WHITE_GOLD = np.array([255, 248, 214]); DEEP_GOLD = np.array([226, 152, 52])

def holy(f, k, aura=True):
    """Light from above: edges facing up catch it most, the whole figure warms, a 1 px aura rings him."""
    if k <= 0: return f
    g = f.astype(float); a = f[..., 3] > 0
    empty_up = np.zeros_like(a); empty_up[1:] = ~a[:-1]; empty_up[0] = True
    empty_up2 = np.zeros_like(a); empty_up2[2:] = ~a[:-2]
    empty_side = np.zeros_like(a); empty_side[:, 1:] |= ~a[:, :-1]; empty_side[:, :-1] |= ~a[:, 1:]
    rim = a & empty_up; rim2 = a & empty_up2 & ~rim; side = a & empty_side & ~rim
    warm = a.astype(float) * 0.28 * k
    for m, s in ((rim, 0.85), (rim2, 0.45), (side, 0.4)):
        warm = np.where(m, np.maximum(warm, s * k), warm)
    g[..., :3] = g[..., :3] * (1 - warm[..., None]) + GOLD * warm[..., None]
    out = g.clip(0, 255).astype(np.uint8)
    if aura:
        ring = ndimage.binary_dilation(a, iterations=1) & ~a
        out[ring, :3] = (WHITE_GOLD if k > 0.75 else GOLD); out[ring, 3] = 255
        if k > 0.75:
            ring2 = ndimage.binary_dilation(a, iterations=2) & ~ndimage.binary_dilation(a, iterations=1)
            ring2 &= np.random.RandomState(7).rand(*a.shape) < 0.5   # broken outer shimmer
            out[ring2, :3] = DEEP_GOLD; out[ring2, 3] = 255
    return out

def sparkle(f, x, y, r, col=WHITE_GOLD, edge=DEEP_GOLD):
    """Four-point pixel star centred at (x, y), arm length r."""
    h, w = f.shape[:2]
    def put(px, py, c):
        if 0 <= px < w and 0 <= py < h: f[py, px, :3] = c; f[py, px, 3] = 255
    for i in range(-r, r + 1):
        c = col if abs(i) < r else edge
        put(x + i, y, c); put(x, y + i, c)
    if r >= 3:
        for dx, dy in ((1, 1), (-1, 1), (1, -1), (-1, -1)): put(x + dx, y + dy, edge)
    return f

def stress_marks():
    """The little pink 'ouch' dashes above Felipe's head in Hurt_03, with their offset from his head top."""
    f = cell('Hurt_03'); lab, k = ndimage.label(f[..., 3] > 0); sz = np.bincount(lab.ravel()); sz[0] = 0
    big = sz.argmax(); marks = np.zeros_like(f); marks[(lab > 0) & (lab != big)] = f[(lab > 0) & (lab != big)]
    ty, tx = head_top(f); return marks, ty, tx

def with_marks(f, dx=0, dy=0):
    marks, ty, tx = stress_marks(); hy, hx = head_top(f)
    m = shift(marks, hx - tx + dx, ty - hy + dy)
    g = f.copy(); s = m[..., 3] > 0; g[s] = m[s]; return g

def over(a, b):
    g = a.copy(); s = b[..., 3] > 0; g[s] = b[s]; return g

# ---------------------------------------------------------------------------------------------- new frames
new_rows = []

# Hit: snapped back from the blow (face and hands thrown back, a step back), ouch marks; then settling.
recoil = lean(shift(cell('Hurt_00'), -6, 0), -15, from_row=FEET - 70)
settle = lean(shift(cell('Hurt_01'), -3, 0), -6, from_row=FEET - 70)
recoil = with_marks(recoil, -6, 12)
ry0, _, _, rx1 = body_box(recoil)   # a white impact spark just ahead of his raised hands
sparkle(recoil, rx1 + 6, ry0 + 46, 5, col=np.array([255, 255, 255]), edge=np.array([255, 170, 200]))
sparkle(recoil, rx1 + 1, ry0 + 64, 2, col=np.array([255, 255, 255]), edge=np.array([255, 170, 200]))
new_rows.append(('Hit', [recoil, settle]))

# Victory: crouch to spring, pop up, then the arms-up laugh held while twinkles come and go.
win = cell('Celebrate_02'); hy, hx = head_top(win)
def tw(f, spots):
    f = f.copy()
    for (dx, dy, r) in spots: sparkle(f, hx + dx, hy + dy, r)
    return f
new_rows.append(('Victory', [
    squash(win, 1.07, 0.9),
    shift(squash(win, 0.97, 1.04), 0, 8),
    tw(win, [(-46, 6, 4), (40, -4, 2)]),
    tw(win, [(-46, 6, 2), (40, -4, 4), (8, -14, 2)]),
    tw(shift(win, 0, 2), [(46, 30, 3), (8, -14, 4)]),
    tw(win, [(-40, 34, 3), (46, 30, 2)]),
]))

# Rise: the fall undone inside the light, ending arms up and blazing, then the light lets go of him.
lying = largest_only(cell('Die_03'))          # no swooning hearts: this is a miracle, not a faint
up = cell('Celebrate_02'); uy, ux = head_top(up)
blaze = holy(up, 1.0)
for dx, dy, r in ((-50, 4, 4), (44, -8, 3), (-10, -18, 4), (56, 40, 2), (-60, 52, 3)): sparkle(blaze, ux + dx, uy + dy, r)
fade = holy(up, 0.55)
for dx, dy, r in ((-50, 4, 2), (44, -8, 2)): sparkle(fade, ux + dx, uy + dy, r)
new_rows.append(('Rise', [
    holy(lying, 0.35, aura=False),
    holy(cell('Die_02'), 0.5, aura=False),
    holy(cell('Die_01'), 0.62),
    holy(cell('Die_00'), 0.75),
    holy(shift(cell('Idle_00'), 0, 4), 0.85),
    blaze,
    fade,
    holy(cell('Idle_00'), 0.25, aura=False),
]))

# ---------------------------------------------------------------------------------------------- assemble
COLS = 8
old_rows = H0 // CH
H = H0 + len(new_rows) * CH
sheet = np.zeros((H, COLS * CW, 4), np.uint8)
dropped = 0
for name, (x, y, w, h) in rects.items():
    f, d = clean(cell(name)); dropped += d
    t = H0 - y - h; sheet[t:t + h, x:x + w] = f      # same place from the top: only the y measured from the bottom moves
new_sprites = []
for r, (anim, frames) in enumerate(new_rows):
    top = H0 + r * CH
    for c, f in enumerate(frames):
        f, _ = clean(f)
        sheet[top:top + CH, c * CW:(c + 1) * CW] = f
        new_sprites.append((f'{anim}_{c:02d}', c * CW, H - top - CH))

out_png = (ROOT + 'SpriteBackups/felipe_polish_preview.png') if DRY else SHEET
Image.fromarray(sheet).save(out_png, optimize=True)
print(f'sheet {sheet.shape[1]}x{H}, {len(rects)} kept, {len(new_sprites)} new, {dropped} stray px dropped -> {out_png}')
if DRY: sys.exit()

# ---------------------------------------------------------------------------------------------- meta
m = meta   # the pre-polish meta: move the originals up by the added height, then add the new frames
added = H - H0
m = re.sub(r'(rect:\n\s+serializedVersion: 2\n\s+x: \d+\n\s+y: )(\d+)', lambda mm: mm.group(1) + str(int(mm.group(2)) + added), m)
rng = random.Random(1987)
entries, ids = [], []
for name, x, y in new_sprites:
    iid = rng.randint(-2**31, 2**31 - 1); ids.append((name, iid))
    entries.append(f'''    - serializedVersion: 2
      name: {name}
      rect:
        serializedVersion: 2
        x: {x}
        y: {y}
        width: {CW}
        height: {CH}
      alignment: 9
      pivot: {{x: 0.5, y: 0.01923077}}
      border: {{x: 0, y: 0, z: 0, w: 0}}
      customData:
      outline: []
      physicsShape: []
      tessellationDetail: 0
      bones: []
      spriteID: {uuid.UUID(int=rng.getrandbits(128)).hex}
      internalID: {iid}
      vertices: []
      indices:
      edges: []
      weights: []
''')
last = [mm.end() for mm in re.finditer(r'      weights: \[\]\n', m)][-1]
m = m[:last] + ''.join(entries) + m[last:]
m = m.replace('    nameFileIdTable:\n', '    nameFileIdTable:\n' + ''.join(f'      {n}: {i}\n' for n, i in ids), 1)
open(META, 'w').write(m)
print('meta updated:', ', '.join(n for n, _ in ids))
