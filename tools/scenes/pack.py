# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
"""Makes a picture pack for music mode (Services/PicturePack.cs) from a list of photos. Needs Pillow and numpy.
py tools/scenes/pack.py --fetch <list.json> <folder> [site] [connections]   gets the photos, outside the project; goes on where it stopped
py tools/scenes/pack.py <list.json> <folder> <pack.zip>                     cuts and tones them like the built-in ones
list.json: [{id, url (or several to try), words, sure: how many of them were checked by eye, scene, by, page, licence, still: true if its motion map is wrong}]. CC0 and public domain only: check every photo's own page or directory."""
import base64, io, json, os, sys, time, zipfile
os.environ.setdefault('OPENBLAS_NUM_THREADS', '1')  # before numpy: its threads reserve some 400 MB in each process
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image
import automap, photos

def fetch(todo, folder, connections):
    import threading, queue, urllib.error, urllib.parse, urllib.request
    os.makedirs(folder, exist_ok=True); q = queue.Queue(); refused = [0]; done = [0]
    for p in todo:
        if not os.path.exists(os.path.join(folder, p['id'] + '.img')): q.put(p)
    print(q.qsize(), 'to get', flush=True)
    def work():
        while refused[0] < 8:
            try: p = q.get_nowait()
            except queue.Empty: return
            for url in p['url'] if isinstance(p['url'], list) else [p['url']]:
                try:
                    r = urllib.request.Request(urllib.parse.quote(url, safe=':/%?=&,()!~+@'), headers={'User-Agent': 'image-finder/1.0'})
                    with urllib.request.urlopen(r, timeout=90) as a: data = a.read(60 << 20)
                    im = Image.open(io.BytesIO(data)); im.draft('RGB', (1920, 1080)); im = im.convert('RGB')
                    if im.width < 1600: continue
                    k = max(1920 / im.width, 1080 / im.height)
                    if k < .95: im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
                    path = os.path.join(folder, p['id'] + '.img'); im.save(path + '.new', 'JPEG', quality=93); os.replace(path + '.new', path); done[0] += 1; break
                except urllib.error.HTTPError as e:
                    if e.code == 403 and p['id'][0] == 'a': continue  # NASA's way of saying it isn't there
                    if e.code in (403, 429, 503):
                        refused[0] += 1; wait = e.headers.get('Retry-After') or '60'; print(p['id'], e.code, 'waiting', wait, flush=True); time.sleep(max(30, int(wait) if wait.isdigit() else 60)); q.put(p); break
                except Exception as e: print(p['id'], str(e)[:80], flush=True)
            else: print(p['id'], 'not found or too small', flush=True)
            if done[0] % 50 == 0: print(done[0], flush=True)
            time.sleep(.5)
    threads = [threading.Thread(target=work) for _ in range(connections)]; [t.start() for t in threads]; [t.join() for t in threads]
    print('finished' if refused[0] < 8 else 'the site refuses; stopped', flush=True)

def side(image):
    """Where words have room: the calmest and darkest of three places."""
    g = np.asarray(image.convert('L').resize((160, 90)), np.float32) / 255
    edge = np.abs(np.diff(g, axis=0, prepend=g[:1])) + np.abs(np.diff(g, axis=1, prepend=g[:, :1]))
    left, middle, right = (edge[8:62, x:x + 80].mean() + .05 * g[8:62, x:x + 80].mean() for x in (4, 40, 76))
    return 'l' if left < min(right, middle * .86) else 'r' if right < middle * .86 else 'c'

def make(job):
    path, to, words = job; moves = os.path.join(os.path.dirname(to), f'maps{automap.VERSION}', os.path.basename(to))
    try:
        if not os.path.exists(to): photos.save(photos.picture(path), to, quality=62, method=4)
        image = Image.open(to).convert('RGB')
        if not os.path.exists(moves) and not os.path.exists(moves + '.none'):
            m = automap.guess(image, words)
            if m: photos.save(m, moves, quality=60, method=6)
            else: open(moves + '.none', 'w').close()
        return side(image), base64.b64encode(np.asarray(image.resize((4, 3), Image.BOX)).tobytes()).decode()  # and its look, to tell photos of one place apart
    except Exception as e: print(path, str(e)[:80], flush=True)

def build(todo, folder, pack):
    done = os.path.join(folder, 'webp'); maps = os.path.join(done, f'maps{automap.VERSION}'); os.makedirs(maps, exist_ok=True)
    todo = [p for p in todo if os.path.exists(os.path.join(folder, p['id'] + '.img'))]
    with ProcessPoolExecutor(min(4, os.cpu_count() or 1)) as pool: sides = list(pool.map(make, [(os.path.join(folder, p['id'] + '.img'), os.path.join(done, p['id'] + '.webp'), p['words']) for p in todo], chunksize=8))
    index = []
    with zipfile.ZipFile(pack + '.new', 'w', zipfile.ZIP_STORED) as z:  # stored: the pictures are packed already, and read straight from here
        for p, s in zip(todo, sides):
            if not s: continue
            name = p['id'] + '.webp'; z.write(os.path.join(done, name), name)
            index.append(dict(f=name, w=p['words'], s=p['scene'], r=s[0], by=p['by'], page=p['page'], licence=p['licence'], n=p.get('sure', 1), k=s[1], **{'a': p['animal']} if p.get('animal') else {}))
            if os.path.exists(os.path.join(maps, name)) and not p.get('still'): index[-1]['m'] = p['id'] + '_move.webp'; z.write(os.path.join(maps, name), index[-1]['m'])
        z.writestr('index.json', json.dumps(index, ensure_ascii=False), zipfile.ZIP_DEFLATED)
        z.writestr('CREDITS.txt', 'The photos in this pack are free of rights (CC0 or public domain). They were cropped and toned.\r\nThank you to everyone who gave them away:\r\n\r\n'
                   + ''.join(f"{p['f']}  {p['by'] or 'unnamed'}, {p['licence']}, {p['page']}\r\n" for p in index), zipfile.ZIP_DEFLATED)
    os.replace(pack + '.new', pack); print(len(index), 'photos,', sum('m' in p for p in index), 'with something that moves,', os.path.getsize(pack) >> 20, 'MB')

if __name__ == '__main__':
    a = sys.argv[1:]
    if a[0] == '--fetch':
        todo = json.load(open(a[1], encoding='utf-8')); site = a[3] if len(a) > 3 else ''
        fetch([p for p in todo if p['id'].startswith(site)], a[2], int(a[4]) if len(a) > 4 else 1)
    else: build(json.load(open(a[0], encoding='utf-8')), a[1], a[2])
