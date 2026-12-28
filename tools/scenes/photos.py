# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
"""Makes music mode's pictures from whole photos: MusicMode/<scene>_<n>.webp and photos.js. Needs Pillow and numpy.
py tools/scenes/photos.py --fetch <folder>   gets the photos from Wikimedia Commons (all CC0 or public domain) and NASA (url) into a folder outside the project
py tools/scenes/photos.py <folder> [scenes]  cuts them to 16:9 and gives them one look
py tools/scenes/photos.py --table           only writes photos.js again
photos.json: per scene, each photo's file, author and page; at: the middle of the cut (parts of the width and height);
size: how much of the largest possible cut; side: where words have room (l, c, r); light: brightness, 1 as it is;
near: what stands in front of the words (layers.py); close: what passes right before the camera (CLOSE)."""
import json, os, sys
import numpy as np
from PIL import Image, ImageFilter
import layers, motion

HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', '..', 'MusicMode')
TABLE = json.load(open(os.path.join(HERE, 'photos.json'), encoding='utf-8'))

def fetch(folder):
    """One at a time and slowly, as Commons asks for."""
    import time, urllib.parse, urllib.request
    os.makedirs(folder, exist_ok=True)
    for p in (p for photos in TABLE.values() for p in photos):
        path = os.path.join(folder, p['name'] + '.img')
        if os.path.exists(path): continue
        url = p.get('url') or 'https://commons.wikimedia.org/wiki/Special:FilePath/' + urllib.parse.quote(p['file']) + '?width=1920'
        with urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': 'image-finder/1.0'}), timeout=60) as r: data = r.read()
        open(path, 'wb').write(data); print(p['name'], len(data) // 1024, 'KB', flush=True); time.sleep(2)

def picture(path, at=(.5, .5), size=1, light=1, **_):
    im = Image.open(path).convert('RGB'); w, h = im.size; cw = min(w, h * 16 / 9) * size; ch = cw * 9 / 16
    x = min(max(at[0] * w - cw / 2, 0), w - cw); y = min(max(at[1] * h - ch / 2, 0), h - ch)
    a = np.asarray(im.resize((1920, 1080), Image.LANCZOS, (x, y, x + cw, y + ch)), np.float32) / 255
    a = np.clip(a * light, 0, 1); grey = a.mean(2, keepdims=True); a = grey + (a - grey) * .92       # a little less colour,
    a = a * (1 - .12 * np.clip(a - .6, 0, 1)) + .012 * np.array([.5, .6, 1.])                        # softer highlights, shadows never quite black
    y, x = np.mgrid[-1:1:1080j, -1:1:1920j]; a *= (1 - .16 * np.clip(x * x + y * y - .5, 0, 1.5))[..., None]
    a += np.random.default_rng(7).normal(0, .003, (1080, 1920, 1))                                    # no bands in the skies
    return Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8))

def save(image, to, **how): image.save(to + '.new', 'WEBP', **how); os.replace(to + '.new', to)  # whole or not at all

def make(job):
    """The photo; if something in it is near, also that thing's shape and what the photo would be without it.
    Returns how much is near in each of 32 x 18 fields, 0 to 9, so the page can place the words."""
    source, to, p = job; image = picture(source, **{k: p[k] for k in ('at', 'size', 'light') if k in p}); save(image, to + '.webp', quality=62, method=3)
    if 'near' not in p: return ''
    a = np.asarray(image, np.float32) / 255; m = layers.mask(a, p['near']); shape = Image.fromarray((m * 255 + .5).astype(np.uint8)); alpha = Image.merge('LA', (Image.new('L', shape.size), shape)).convert('RGBA')
    save(alpha, to + '_near.webp', quality=1, alpha_quality=60, method=4)
    small = (480, 270); b = layers.behind(np.stack([layers.shrink(a[..., i], small) for i in range(3)], 2), layers.shrink(m, small)); save(Image.fromarray((b * 255 + .5).astype(np.uint8)), to + '_fill.webp', quality=70)
    return ''.join(str(int(v * 9 + .5)) for v in np.clip(layers.shrink(m, (32, 18)), 0, 1).ravel())

# Right before the camera, so out of focus: parts of the photos above. Photo, what is near in it, the part to take.
CLOSE = {'pine': ('pines', .09, (.58, .02, 1, 1)), 'leaves': ('couple_e', .2, (.34, 0, 1, .56)), 'flower': ('field_a', 'yellow', (.36, .28, .64, 1)), 'hands': ('crowd2', .17, (0, .45, 1, 1))}
def closest(folder):
    photos = {p['name']: p for ph in TABLE.values() for p in ph}
    for name, (photo, how, (x0, y0, x1, y1)) in CLOSE.items():
        p = photos[photo]; image = picture(os.path.join(folder, photo + '.img'), **{k: p[k] for k in ('at', 'size', 'light') if k in p}); a = np.asarray(image, np.float32) / 255
        if how == 'yellow':  # one sunflower: its petals by their colour, and its middle
            y, x = np.mgrid[0:1080, 0:1920]; m = np.clip((a[..., 0] - a[..., 2] - .22) * 8, 0, 1) * (np.hypot(x - 885, (y - 680) * .8) < 270); m = np.maximum(m, np.clip(1.5 - np.hypot(x - 885, (y - 690) * .75) / 130, 0, 1))
        else: m = layers.mask(a, how)
        y, x = np.mgrid[0:1:1080j, 0:1:1920j]; ramp = lambda v: np.clip(v / .12, 0, 1)
        m = m * (ramp(x - x0) if x0 and how != 'yellow' else 1) * (ramp(y1 - y) if y1 < 1 else 1)  # no straight edge where the part was cut
        im = image.convert('RGBA'); im.putalpha(Image.fromarray((m * 255).astype(np.uint8))); im = im.crop((int(x0 * 1920), int(y0 * 1080), int(x1 * 1920), int(y1 * 1080))); im = im.resize((round(im.width * .375), round(im.height * .375)), Image.BOX)
        a = np.asarray(im, np.float32); a = np.dstack([a[..., :3] * a[..., 3:] / 255, a[..., 3]]); r = 7; a = np.pad(a, ((0 if y0 == 0 else 24, 0 if y1 == 1 else 24), (24, 0 if x1 == 1 else 24), (0, 0)))
        for _ in range(2): a = np.dstack([layers.box(a[..., i], r) for i in range(4)])  # colour and shape blurred together
        a[..., :3] = np.where(a[..., 3:] > .5, a[..., :3] / np.maximum(a[..., 3:], .5) * 255, 0); save(Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA'), os.path.join(OUT, f'close_{name}.webp'), quality=70)

if __name__ == '__main__':
    if sys.argv[1] == '--fetch': fetch(sys.argv[2]); sys.exit()
    jobs = [] if sys.argv[1] == '--table' else [(os.path.join(sys.argv[1], p['name'] + '.img'), os.path.join(OUT, f'{scene.lower()}_{n}'), p) for scene, photos in TABLE.items() if not sys.argv[2:] or scene in sys.argv[2:] for n, p in enumerate(photos)]
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(2) as pool: nears = list(pool.map(make, jobs))
    if jobs and not sys.argv[2:]: closest(sys.argv[1])
    path = os.path.join(HERE, 'near.json'); known = json.load(open(path)) if os.path.exists(path) else {}
    known.update({j[2]['name']: n for j, n in zip(jobs, nears)}); json.dump(known, open(path, 'w', newline='\n'), indent=0)
    table = {s: [{'side': p['side'], **({'near': known[p['name']]} if 'near' in p and known.get(p['name']) else {}), **({'close': p['close']} if 'close' in p else {}), **({'move': 1} if motion.MOVES.get(f'{s.lower()}_{n}') else {})} for n, p in enumerate(ph)] for s, ph in TABLE.items()}
    with open(os.path.join(OUT, 'photos.js'), 'w', encoding='utf-8', newline='\n') as f:
        f.write("// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.\n// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.\n// Written by tools/scenes/photos.py. side: where words have room; near: how much of each of 32 x 18 fields is in\n// front of the words, 0 to 9; close: what passes right before the camera.\n'use strict';\nconst Photos = {\n" + ',\n'.join(f' {s}: {json.dumps(p)}' for s, p in table.items()) + '\n};\n')
    for s, ph in table.items():  # a scene whose files aren't there would never appear
        for n, p in enumerate(ph):
            for end in ['', *(['_near', '_fill'] if 'near' in p else []), *(['_move'] if 'move' in p else [])]: assert os.path.exists(os.path.join(OUT, f'{s.lower()}_{n}{end}.webp')), (s, n, end)
    print(len(jobs), 'pictures')
