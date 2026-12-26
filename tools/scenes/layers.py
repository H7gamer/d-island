# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.
"""Splits a photo in two, so words can go behind what is near: people, trees, mountains. Used by photos.py.
near, in photos.json: a number: what is darker than that and reaches the ground (silhouettes); "sky": all but the
sky, by its colours; "0.36 down": as a number, and all below it. A list adds the part of the photo to look in (left, top, right, bottom)."""
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

def shrink(a, size): return np.asarray(Image.fromarray(a.astype(np.float32)).resize(size, Image.BOX), np.float32)
def grow(a, size): return np.asarray(Image.fromarray(a.astype(np.float32)).resize(size, Image.BICUBIC), np.float32)

def box(a, r):
    """Mean over a square of 2r+1."""
    for axis in (0, 1):
        p = np.concatenate([np.repeat(a.take([0], axis), r + 1, axis), a, np.repeat(a.take([-1], axis), r, axis)], axis); c = np.cumsum(p, axis, dtype=np.float64)
        n = a.shape[axis]; a = ((c.take(range(2 * r + 1, 2 * r + 1 + n), axis) - c.take(range(0, n), axis)) / (2 * r + 1)).astype(np.float32)
    return a

def guided(guide, a, r, eps):
    """Lets the edge of a mask follow the edges in the photo."""
    mg, ma = box(guide, r), box(a, r); k = (box(guide * a, r) - mg * ma) / (box(guide * guide, r) - mg * mg + eps); b = ma - k * mg
    return box(k, r) * guide + box(b, r)

def reaches(mask, edge):
    """The parts of a mask that touch the bottom (or the top) of the picture."""
    h, w = mask.shape; im = Image.new('L', (w, h + 2), 0); im.paste(Image.fromarray(mask.astype(np.uint8) * 255), (0, 1)); y = h + 1 if edge == 'bottom' else 0
    ImageDraw.Draw(im).line((0, y, w, y), fill=255); ImageDraw.floodfill(im, (0, y), 128); return np.asarray(im)[1:-1] == 128

def centres(px, k, seed=3):
    c = px[np.random.default_rng(seed).choice(len(px), k, replace=False)]
    for _ in range(12):
        n = ((px[:, None] - c[None]) ** 2).sum(2).argmin(1); c = np.stack([px[n == i].mean(0) if (n == i).any() else c[i] for i in range(k)])
    return c

def mask(a, how):
    """How much of each pixel is near, 0 to 1."""
    part = None
    if isinstance(how, list): how, *part = how
    land = how == 'sky' or str(how).endswith(' down')  # land: whatever is below its edge is near too
    if str(how).endswith(' down'): how = float(how.split()[0])
    H, W = a.shape[:2]; size = (480, 270); s = np.stack([shrink(a[..., k], size) for k in range(3)], 2); light = a @ np.float32([.3, .59, .11]); small = shrink(light, size)
    if how == 'sky':
        y = np.linspace(0, 1, 270)[:, None]; rough = np.abs(small - box(small, 3)); rough = box(rough, 3) * 5
        f = np.dstack([s * 1.0, rough]); up, down = f[:30].reshape(-1, 4), f[-40:].reshape(-1, 4); cu, cd = centres(up, 6), centres(down, 8)
        d = lambda c: np.sqrt(((f[:, :, None] - c[None, None]) ** 2).sum(3)).min(2)
        near = ~reaches(box((d(cu) - d(cd) + (y - .5) * .12), 1) < 0, 'top')
    else: near = small < how
    near = reaches(near, 'bottom')
    if land: near = np.maximum.accumulate(near & np.roll(near, -3, 0), 0) | near
    if part: keep = np.zeros_like(near); keep[int(part[1] * 270):int(part[3] * 270) + 1, int(part[0] * 480):int(part[2] * 480)] = True; near &= keep
    m = grow(near.astype(np.float32), (W, H)); m = guided(light, m, 6, 2e-4); return np.clip((m - .25) / .5, 0, 1)

def behind(a, m):
    """The photo without what is near: the hole is filled from around it, soft like the sky it mostly was."""
    known = 1 - np.clip(box(m, 2) * 6, 0, 1); layers = [(a * known[..., None], known)]
    while min(layers[-1][1].shape) > 4: c, k = layers[-1]; size = (k.shape[1] // 2, k.shape[0] // 2); layers.append((np.stack([shrink(c[..., i], size) for i in range(3)], 2), shrink(k, size)))
    fill = layers[-1][0] / np.maximum(layers[-1][1], 1e-4)[..., None]
    for c, k in reversed(layers[:-1]):
        up = np.stack([grow(fill[..., i], (k.shape[1], k.shape[0])) for i in range(3)], 2); w = np.clip(k, 0, 1)[..., None]; fill = np.where(w > .02, c / np.maximum(k, 1e-4)[..., None], up) * w + up * (1 - w)
    return np.clip(fill, 0, 1)
