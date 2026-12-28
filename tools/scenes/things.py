# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
"""The small things that fly through music mode's scenes, cut out of photos: MusicMode/thing_<name>.webp.
py tools/scenes/things.py --fetch <folder>, then things.py <folder>. A butterfly is one wing, used twice, and a body, so it can
beat its wings; the middle of the body is the wing's right edge. Only small things that fly past: people are never cut out."""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
import layers
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'MusicMode')
FILES = {'morpho': 'Blue Morpho. (8622043957).jpg', 'maple': 'Red maple leaf on a white background.jpg', 'fullmoon': 'Monochrome moon on dark sky (Unsplash).jpg', 'seats': 'Movie theater seats (Unsplash).jpg'}  # all CC0; by Bernard Spragg, Wilfredo Rodríguez, Matt Benson and Elijah Flores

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

def theatre(folder):
    """For the Theatre style: a moon, the same one out of focus, and rows of seats, turned red, without the black above them."""
    a = np.asarray(photo(folder, 'fullmoon'), np.float32); light = a.mean(2); ys, xs = np.nonzero(layers.box(light, 4) > 60); x, y, r = (np.percentile(xs, .1) + np.percentile(xs, 99.9)) / 2, (np.percentile(ys, .1) + np.percentile(ys, 99.9)) / 2, (np.percentile(xs, 99.9) - np.percentile(xs, .1)) / 2 - 3
    x, y, r = x - .022 * r, y + .022 * r, r * .962  # it isn't quite full: without its dark edge
    yy, xx = np.mgrid[0:a.shape[0], 0:a.shape[1]]; far = np.hypot(xx - x, yy - y); side = np.clip(1.06 - .75 * np.clip(((xx - x) * .55 + (yy - y) * .8) / r + .15, 0, 1), 0, 1.06)  # lit from the top left, so it's round
    grey = np.clip((light / 255) ** 1.25 * 265 * side * (1 - .25 * (far / r).clip(0, 1) ** 6), 0, 255); im = Image.fromarray(np.dstack([grey * .97, grey, grey * 1.02, np.clip(r - far, 0, 1) * 255]).clip(0, 255).astype(np.uint8), 'RGBA').crop((int(x - r - 2), int(y - r - 2), int(x + r + 2), int(y + r + 2)))
    save(im, 'moon', 640); wide = Image.new('RGBA', (400, 400)); wide.paste(im.resize((280, 280), Image.LANCZOS), (60, 60)); b = np.asarray(wide, np.float32); b = np.dstack([b[..., :3] * b[..., 3:] / 255, b[..., 3]])
    for _ in range(3): b = np.dstack([layers.box(b[..., i], 9) for i in range(4)])
    b[..., :3] = b[..., :3] / np.maximum(b[..., 3:], 1) * 255; save(Image.fromarray(b.clip(0, 255).astype(np.uint8), 'RGBA'), 'moon_soft', 240)
    a = np.asarray(photo(folder, 'seats'), np.float32).mean(2) / 255; a = a[:round(a.shape[1] * .667)]; h, w = a.shape; soft = layers.box(a, 2); top = np.array([np.argmax(soft[:, i] > .16) or h for i in range(w)], np.float32)
    usual = np.median(top[top < h * .4]); top = np.minimum(top, usual + h * .035); top = np.array([np.median(top[max(0, i - 14):i + 15]) for i in range(w)]); yy = np.mgrid[0:h, 0:w][0]; m = np.clip(yy - top[None] + .5, 0, 1)
    lit = np.clip(a * 1.5, 0, 1) ** .8; shine = np.clip(a * 1.5 - .5, 0, 1); red = np.dstack([.09 + lit * .8, .012 + lit * .1 + shine * .35, .03 + lit * .13 + shine * .33]); cut_ = int(usual - h * .03)
    save(Image.fromarray(np.dstack([red.clip(0, 1), m]).__mul__(255).astype(np.uint8), 'RGBA').crop((0, cut_, w, h)), 'seats', 860)

if __name__ == '__main__':
    if sys.argv[1] == '--fetch':
        import time, urllib.parse, urllib.request
        for n, f in FILES.items():
            if os.path.exists(os.path.join(sys.argv[2], n + '.img')): continue
            with urllib.request.urlopen(urllib.request.Request('https://commons.wikimedia.org/wiki/Special:FilePath/' + urllib.parse.quote(f) + '?width=1920', headers={'User-Agent': 'image-finder/1.0'}), timeout=60) as r: open(os.path.join(sys.argv[2], n + '.img'), 'wb').write(r.read())
            time.sleep(6)
    else: make(sys.argv[1]); theatre(sys.argv[1])
