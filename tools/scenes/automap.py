# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
"""Works out what moves in a photo, for the picture packs, where there are too many to describe by hand (motion.py).
What the photo shows says what to look for (the sea: water), the photo where. Rather nothing than something wrong: the
mist moves in every photo anyway, but a bending house looks broken.
py tools/scenes/automap.py    compares it with the maps made by hand"""
import json, os, sys
import numpy as np
from PIL import Image
import layers
W, H = 192, 108; VERSION = 2  # one more when it finds something else: pack.py then makes the maps again
WATER = set('sea ocean wave beach island river lake water boat ship'.split())
DRY = set('desert sand road street car bed home house window crying tear love kiss airplane train field'.split())  # a road or a person before the water would ripple too
WHOLE = set('flower rose butterfly bird wing airplane moon balloon rainbow heart kiss flight'.split())  # what stands in the sky here must keep its shape
PLANTS = set('flower rose sunflower spring garden field summer autumn leaf tree forest butterfly wind'.split())
FLAMES = set('fire flame candle'.split())
INSIDE = set('window sleep bed home music song party dance candle heart kiss love lantern umbrella car train'.split())
STARS = set('night star moon darkness lightning'.split())

def guess(image, words):
    """image: the finished photo. Returns red: drifts, green: ripples, blue: sways or flickers; None if nothing does."""
    words = set(words); im = image.convert('RGB'); a = np.asarray(im.resize((480, 270), Image.BOX), np.float32) / 255; light = a @ np.float32([.3, .59, .11])
    gx = np.abs(np.diff(light, axis=1, append=light[:, -1:])); gy = np.abs(np.diff(light, axis=0, append=light[-1:])); rough = layers.box(gx + gy, 5); y = np.mgrid[0:270, 0:480][0] / 270.
    out = np.zeros((3, 270, 480), np.float32); sky = np.zeros((270, 480), bool); r, g, b = a[..., 0], a[..., 1], a[..., 2]
    if not words & FLAMES and not words & WHOLE and 'rain' not in words and not (words & INSIDE and not words & (WATER | PLANTS | {'sky', 'cloud'})):
        near = layers.mask(np.asarray(im.resize((960, 540)), np.float32) / 255, 'sky'); near = layers.shrink(near, (480, 270)); sky = near < .3; share = sky.mean()
        if share > .08 and sky[:20].mean() > .6:
            other = ~sky; plain = rough[sky].mean(); brighter = light[sky].mean() - (light[other].mean() if other.any() else 0)
            full = ((a.max(2) - a.min(2)) / (a.max(2) + .05))[sky].mean(); leaves = words & PLANTS and full > .4 and (r - b)[sky].mean() > .1  # autumn leaves close up, not a sky
            if not leaves and plain < .035 and (brighter > .06 or (b - r)[sky].mean() > .08) and sky[:, 200:280].any():
                clouds = light[sky].std() > .035 # an empty sky has nothing to drift
                if clouds and not (words & STARS and light[sky].mean() < .22): out[0] = np.clip(1 - 6 * layers.box(near, 5), 0, 1)
            else: sky[:] = False
        else: sky[:] = False
    if words & WATER and not words & DRY:
        wide = layers.box(gy, 6) / (layers.box(gx, 6) + .002) # waves far away lie flat: more changes from top to bottom than from left to right
        green = (g > r * 1.02) & (g > b * 1.12); ok = (wide > 1.25) & ~sky & ~green & (y > .3) & (light > .02)
        ok = layers.box(ok.astype(np.float32), 5) > .55; rows = ok.mean(1)
        good = np.where(rows > .45)[0]
        if len(good) > 25:
            top = good[0]
            while top < 260 and rows[top:top + 12].mean() < .5: top += 1
            m = ok & (y * 270 >= top); m = layers.reaches(m, 'bottom') if m[-6:].mean() > .3 else m
            if m.mean() > .1: out[1] = np.clip((layers.box(m.astype(np.float32), 6) - .35) * 2.2, 0, 1) * np.clip((y * 270 - top) / 12, 0, 1)
    if words & FLAMES:
        m = (light > .55) & (r > b * 1.25); m = layers.box(m.astype(np.float32), 4)
        if .002 < (m > .4).mean() < .22: out[2] = np.clip(layers.box(m, 6) * 2.2, 0, 1)
    elif words & PLANTS and not words & {'road', 'street'}:
        high = a.max(2); full = (high - a.min(2)) / (high + .05); plant = ((g > r * .92) & (g > b * 1.12) & (full > .16)) | ((full > .35) & (high > .25) & (r > b * 1.1) & bool(words & {'flower', 'rose', 'sunflower', 'autumn', 'leaf', 'spring', 'garden'}))
        m = layers.box((plant & ~sky & (rough > .008)).astype(np.float32), 5)
        if (m > .5).mean() > .15: out[2] = np.clip((m - .3) * 2, 0, 1) * (1 - np.clip(out[1], 0, 1))
    out[0] *= 1 - out[2]
    if out.max((1, 2)).max() < .3: return None
    small = np.stack([np.clip(layers.shrink(layers.box(c, 3), (W, H)), 0, 1) for c in out], 2)
    return Image.fromarray((small * 255 + .5).astype(np.uint8))

if __name__ == '__main__':
    import motion
    HERE = os.path.dirname(os.path.abspath(__file__)); names = {'sea': 'sea', 'boat': 'boat', 'ship': 'ship', 'field': 'field', 'forest': 'forest', 'autumn': 'autumn', 'blossom': 'flower', 'fire': 'fire', 'clouds': 'cloud', 'mountains': 'mountain', 'night': 'night', 'tree': 'tree', 'butterflies': 'butterfly', 'stage': 'song', 'room': 'window', 'lanterns': 'lantern', 'house': 'house', 'dancers': 'dance'}
    from concurrent.futures import ProcessPoolExecutor
    print('            wrong   missed  (parts of the photo)'); total = {}; pool = ProcessPoolExecutor(3); sheet = Image.new('RGB', (1920, 1400)); n = 0; table = json.load(open(os.path.join(HERE, 'photos.json'), encoding='utf-8'))
    jobs = [(f'{scene.lower()}_{i}', scene.lower()) for scene, ph in table.items() for i in range(len(ph))]; made = [pool.submit(guess, Image.open(os.path.join(motion.OUT, n + '.webp')).convert('RGB').resize((960, 540)), [names.get(s, s)]) for n, s in jobs]
    for (name, _), m in zip(jobs, made):
        for _ in (0,):
            image = Image.open(os.path.join(motion.OUT, name + '.webp')).convert('RGB'); m = m.result()
            hand = os.path.join(motion.OUT, name + '_move.webp'); h = np.asarray(Image.open(hand).convert('RGB').resize((W, H)), np.float32) / 255 if os.path.exists(hand) else np.zeros((H, W, 3), np.float32); mine = np.asarray(m, np.float32) / 255 if m else np.zeros((H, W, 3), np.float32)
            for k in range(3): total.setdefault(k, []).append((float(((mine[..., k] > .4) & (h[..., k] < .15)).mean()), float(((h[..., k] > .4) & (mine[..., k] < .15)).mean()), float((h[..., k] > .4).mean()), name))
            if n < 120: v = np.asarray(image.resize((W, H)), np.float32) / 255; v = Image.fromarray((np.clip(v * .6 + mine * .5, 0, 1) * 255).astype(np.uint8)).resize((158, 89)); sheet.paste(v, (n % 12 * 160, n // 12 * 92)); n += 1
    for k, what in enumerate(('drifts', 'ripples', 'sways')): t = np.array([x[:3] for x in total[k]]); print(f'{what:10} {t[:, 0].mean():6.3f}  {t[:, 1].mean():6.3f}  by hand {t[:, 2].mean():.3f}   worst wrong:', ' '.join(f'{x[3]}={x[0]:.2f}' for x in sorted(total[k], reverse=True)[:7]))
    if len(sys.argv) > 1: sheet.crop((0, 0, 1920, 92 * 11)).save(sys.argv[1], quality=88)
