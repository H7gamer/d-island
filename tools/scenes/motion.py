# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
"""What moves in a photo, for music mode: MusicMode/<scene>_<n>_move.webp. Red: drifts (clouds, mist, smoke), green: ripples
(water, reflections), blue: sways or flickers (plants, curtains, flames). Reads the finished photos, so it runs after photos.py.
py tools/scenes/motion.py [scenes]      MOVES: per photo, [kind, left, top, right, bottom, how], in parts of the photo;
how: 'sky': only what looks like the sky (so not the trees and roofs before it), a number: only what is brighter than that.
still: nothing moves there, as someone stands before the water."""
import json, os, sys
import numpy as np
from PIL import Image
import layers
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', '..', 'MusicMode'); W, H = 192, 108
sky = lambda bottom, *more: ['drift', 0, 0, 1, bottom, 'sky', *more]; water = lambda top, bottom=1, left=0, right=1: ['ripple', left, top, right, bottom]; sway = lambda top, bottom=1, left=0, right=1, *how: ['sway', left, top, right, bottom, *how]
still = lambda left, top, right, bottom: ['still', left, top, right, bottom]
MOVES = {
 'sea_0': [sky(.33), water(.36, 1, .5)], 'sea_1': [sky(.48), water(.52, .78)], 'sea_2': [sky(.6), water(.68)], 'sea_3': [water(.58)],
 'field_0': [sky(.35), sway(.1)], 'field_1': [sway(.3)], 'field_2': [sway(.5)], 'mountains_0': [sky(.75)], 'mountains_1': [sky(.6)], 'mountains_2': [sky(.65)], 'mountains_3': [sky(.4)],
 'forest_0': [['drift', .3, 0, .62, .9, .25]], 'forest_1': [['drift', 0, 0, .8, .8, .35]], 'autumn_1': [['drift', .3, .1, 1, .75, .4], sway(0, .8, 0, .35)], 'blossom_0': [sway(0)], 'blossom_1': [sway(0)],
 'snow_1': [sway(0, .6)], 'snow_2': [sky(.3), ['drift', .2, .2, .8, .55]], 'snow_3': [['drift', 0, 0, 1, .4]], 'road_0': [sky(.68)], 'road_2': [sky(.55)], 'road_3': [sky(.4)],
 'night_1': [water(.72, 1, 0, .8)], 'night_2': [water(.85)], 'rain_1': [], 'rain_3': [water(.65)],
 'city_0': [water(.62)], 'city_1': [sky(.4), water(.8)], 'city_2': [sky(.3)], 'clouds_0': [['drift', 0, .3, 1, 1]], 'clouds_1': [['drift', 0, .1, 1, 1]], 'clouds_2': [['drift', 0, .45, 1, 1]],
 'fire_0': [['sway', .38, .08, .66, .85, .45]], 'fire_1': [['sway', .3, .55, .75, .95, .35], ['drift', .2, .1, .8, .55]], 'desert_0': [sky(.4)], 'room_0': [sway(.15, .75, .08, .92, .3)], 'room_2': [sway(.1, .75, .36, .64, .25)],
 'couple_0': [sky(.6)], 'couple_1': [sky(.42), water(.44, .85)], 'couple_2': [sky(.45), water(.6)], 'couple_3': [sky(.75)], 'couple_4': [sky(.55)], 'couple_5': [sky(.8), sway(0, .6, .4)],
 'person_0': [sky(.85)], 'person_1': [sky(.5), water(.56), still(.42, .3, .6, .97)], 'person_2': [sky(.4), water(.62)], 'person_3': [sky(.42), water(.45, .75), still(.39, .3, .5, .8)], 'person_4': [sky(.6)],
 'dancers_0': [sky(.8)], 'dancers_1': [sky(.42), water(.45)], 'house_0': [sky(.65), sway(.68)], 'house_1': [water(.72, .92), still(.27, .4, .7, 1)], 'house_2': [sky(.65)], 'house_3': [sky(.55)],
 'tree_0': [sky(.7), sway(.2, .7, .05, .75)], 'tree_1': [sky(.5), sway(0, .7, .25, .8)], 'tree_2': [sky(.65), sway(.7), sway(.05, .6, .3, .68)], 'car_0': [sky(.42), ['drift', .38, .5, .75, .75, .3]],
 'train_1': [sky(.5)], 'boat_0': [sky(.75), water(.82), still(.78, .1, 1, 1)], 'ship_0': [water(.8)], 'birds_0': [sky(.9)], 'lanterns_0': [['sway', .3, .1, 1, 1, .5]], 'balloon_0': [sky(1)],
 'boat_1': [sky(.5), water(.56)], 'boat_2': [water(.55)], 'boat_3': [sky(.5), water(.56)], 'balloon_1': [], 'ship_1': [sky(.4), water(.52)], 'ship_2': [sky(.72), water(.88)], 'ship_3': [sky(.38), water(.48, .78)],
 'car_2': [sky(.3)], 'car_4': [sky(.33)], 'umbrella_2': [], 'birds_2': [sky(.4), still(.04, .04, .66, .42)], 'birds_3': [sky(.5), water(.56, .68), still(.33, .33, .72, .54)], 'sea_4': [water(.2)], 'couple_6': [sway(.64, 1, .25, .75)],
 'boat_4': [sky(.2), water(.5, .72)], 'plane_2': [sky(.34)], 'plane_3': [sky(.26)], 'birds_4': [sky(.8), still(.09, .08, .33, .36)], 'stage_2': [['drift', .1, .1, .9, .55]], 'stage_3': [['drift', .05, .05, .95, .75, .2]],
 'aurora_0': [['drift', 0, 0, 1, .6, .1], water(.8)], 'aurora_1': [['drift', 0, 0, 1, .55, .1]], 'aurora_2': [['drift', .2, 0, 1, .45, .12]], 'planet_3': [['drift', 0, 0, 1, 1]],
 'butterflies_0': [sway(0, 1, .55)], 'butterflies_1': [sway(.1)], 'butterflies_2': [sway(0)], 'plane_0': [sky(.8)], 'plane_1': [sky(.7)], 'moon_0': [['drift', 0, 0, 1, 1]], 'moon_1': [['drift', 0, 0, .7, 1], ['drift', .6, 0, 1, .4]], 'moon_3': [sway(.45)],
}

def make(name):
    a = np.asarray(Image.open(os.path.join(OUT, name + '.webp')).convert('RGB').resize((480, 270), Image.BOX), np.float32) / 255; light = a @ np.float32([.3, .59, .11])
    y, x = np.mgrid[0:1:270j, 0:1:480j]; out = np.zeros((3, 270, 480), np.float32); land = None; soft = .05
    for kind, x0, y0, x1, y1, *how in MOVES[name]:
        edge = lambda v: np.clip(v / soft, 0, 1)
        m = (edge(x - x0) if x0 > 0 else 1) * (edge(x1 - x) if x1 < 1 else 1) * (edge(y - y0) if y0 > 0 else 1) * (edge(y1 - y) if y1 < 1 else 1) * np.ones((270, 480), np.float32)
        if how and how[0] == 'sky':  # away from every edge of what stands before it, or that would be bent too
            if land is None: land = layers.mask(np.asarray(Image.fromarray((a * 255).astype(np.uint8)).resize((960, 540)), np.float32) / 255, 'sky')
            m = m * np.clip(1 - 6 * layers.box(layers.shrink(land, (480, 270)), 5), 0, 1)
        elif how: m = m * np.clip((layers.box(light, 4) - how[0]) * 8, 0, 1)
        if kind == 'still': out *= 1 - m; continue
        k = ['drift', 'ripple', 'sway'].index(kind); out[k] = np.maximum(out[k], m)
    out[0] *= 1 - out[2]  # leaves sway, and don't go with the clouds
    out = np.stack([np.clip(layers.shrink(layers.box(c, 3), (W, H)), 0, 1) for c in out], 2)
    im = Image.fromarray((out * 255 + .5).astype(np.uint8)); path = os.path.join(OUT, name + '_move.webp'); im.save(path + '.new', 'WEBP', quality=60, method=6); os.replace(path + '.new', path); return im

if __name__ == '__main__':
    names = [n for n in MOVES if MOVES[n] and (not sys.argv[1:] or n.split('_')[0] in [s.lower() for s in sys.argv[1:]])]
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(3) as pool: list(pool.map(make, names))
    print(len(names), 'maps', sum(os.path.getsize(os.path.join(OUT, n + '_move.webp')) for n in names) // 1024, 'KB')
