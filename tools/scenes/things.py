# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.
"""The small things that fly through music mode's scenes, cut out of photos: MusicMode/thing_<name>.webp.
py tools/scenes/things.py --fetch <folder>, then things.py <folder>. A butterfly is one wing, used twice, and a body, so it can
beat its wings; the middle of the body is the wing's right edge. Only small things that fly past: people are never cut out."""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
import layers
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'MusicMode')
FILES = {'morpho': 'Blue Morpho. (8622043957).jpg', 'maple': 'Red maple leaf on a white background.jpg'}  # both CC0, by Bernard Spragg and Wilfredo Rodríguez

WING = [(846, 540), (790, 531), (730, 524), (660, 521), (590, 525), (520, 535), (450, 553), (390, 575), (330, 604), (270, 641), (220, 678), (180, 718), (150, 757), (130, 795), (120, 835), (124, 866), (150, 884), (195, 893), (197, 930), (222, 950), (285, 975), (340, 1000), (395, 1016), (430, 1035), (480, 1045), (530, 1064), (582, 1066), (592, 1095), (615, 1124), (665, 1147), (705, 1160), (740, 1172), (775, 1196), (800, 1216), (835, 1206), (870, 1226), (925, 1220), (970, 1236), (1020, 1258), (1052, 1246), (1066, 1210), (1046, 1100), (1030, 960), (1000, 870), (960, 780), (910, 690), (880, 620)]
BODY = [(830, 480), (846, 474), (862, 474), (878, 486), (884, 510), (905, 530), (922, 570), (940, 620), (962, 670), (985, 720), (993, 770), (988, 802), (972, 806), (950, 770), (925, 715), (895, 660), (868, 610), (850, 565), (832, 535), (824, 505)]
FEELERS = [[(850, 478), (843, 440), (820, 405), (785, 365), (755, 320), (735, 297), (720, 288)], [(860, 476), (868, 430), (882, 380), (900, 320), (925, 250), (942, 218)]]

def photo(folder, name): return Image.open(os.path.join(folder, name + '.img')).convert('RGB')

def cut(image, shape, soft=1.2):
    """With the colours at the edge taken from a little further in, so nothing of the old background is left."""
    a = np.asarray(image, np.float32); m = np.asarray(shape.filter(ImageFilter.GaussianBlur(soft)), np.float32) / 255; m = np.clip((m - .5) * 2, 0, 1)
    solid = (m > .98).astype(np.float32); w = layers.box(solid, 4); inside = np.stack([layers.box(a[..., i] * solid, 4) for i in range(3)], 2) / np.maximum(w, 1e-3)[..., None]
    a = np.where((solid > 0)[..., None] | (w < .01)[..., None], a, inside); return Image.fromarray(np.dstack([a, m * 255]).clip(0, 255).astype(np.uint8), 'RGBA')

def drawn(size, *shapes, lines=()):
    im = Image.new('L', (size[0] * 2, size[1] * 2)); d = ImageDraw.Draw(im)
    for s in shapes: d.polygon([(x * 2, y * 2) for x, y in s], fill=255)
    for l in lines: d.line([(x * 2, y * 2) for x, y in l], fill=255, width=7, joint='curve')
    return im.resize(size, Image.BOX)

def save(im, name, height):
    im = im.resize((round(im.width * height / im.height), height), Image.LANCZOS); path = os.path.join(OUT, f'thing_{name}.webp'); im.save(path + '.new', 'WEBP', quality=80, method=6); os.replace(path + '.new', path); print(name, im.size, os.path.getsize(path) // 1024, 'KB')

def make(folder):
    im = photo(folder, 'morpho'); top, tail = (853, 480), (978, 804); turn = np.degrees(np.arctan2(tail[0] - top[0], tail[1] - top[1])); lift = im.point(lambda v: min(255, int((v / 255) ** .85 * 255 * 1.08)))
    upright = lambda x: x.rotate(-turn, Image.BICUBIC, center=top); box = (0, 200, top[0], 1341)
    wing = upright(cut(lift, drawn(im.size, WING))).crop(box); ys = np.nonzero(np.asarray(wing)[..., 3].max(1))[0]; xs = np.nonzero(np.asarray(wing)[..., 3].max(0))[0]
    y0, y1 = ys[0] - 4, ys[-1] + 5; wide = top[0] - xs[0] + 4; save(wing.crop((wing.width - wide, y0, wing.width, y1)), 'wing', 420)
    body = upright(cut(lift, drawn(im.size, BODY, lines=FEELERS), .6)).crop((top[0] - 150, 200, top[0] + 150, 200 + y1)); save(body.crop((0, 0, 300, y1)), 'body', round(420 * y1 / (y1 - y0)))
    print('the body begins', round(y0 / (y1 - y0), 4), 'wing heights above the wing')
    im = photo(folder, 'maple'); a = np.asarray(im, np.float32) / 255; red = np.maximum(a[..., 0] - a[..., 1], 0); m = np.clip((red - .17) * 9, 0, 1)
    m = Image.fromarray((m * 255).astype(np.uint8)).crop((520, 290, 1390, 1160)); leaf = cut(im.crop((520, 290, 1390, 1160)), m.filter(ImageFilter.MedianFilter(5)), 1.5); save(leaf, 'leaf', 420)

if __name__ == '__main__':
    if sys.argv[1] == '--fetch':
        import time, urllib.parse, urllib.request
        for n, f in FILES.items():
            with urllib.request.urlopen(urllib.request.Request('https://commons.wikimedia.org/wiki/Special:FilePath/' + urllib.parse.quote(f) + '?width=1920', headers={'User-Agent': 'image-finder/1.0'}), timeout=60) as r: open(os.path.join(sys.argv[2], n + '.img'), 'wb').write(r.read())
            time.sleep(6)
    else: make(sys.argv[1])
