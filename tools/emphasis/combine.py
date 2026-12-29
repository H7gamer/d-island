# D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
# Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
"""Turns the word choices people shared (Settings > Share my choices) into a small change of the word emphasis model.

  python combine.py <folder with the .zip files> <model.npz> <model id> <new model.npz> [people who must have chosen a line, 3]

One file per person: delete a second file from the same person first. The files come from strangers, so nothing in them is trusted:
odd ones are left out, and a line counts only if enough people chose words in it and most of them agree. The new model is written
only if it does clearly better on songs it didn't learn from. Files made with another version of the model can't be used."""
import base64, collections, glob, json, math, os, sys, zipfile
import numpy as np

SEEN, ANSWERS, ON_PURPOSE, SOFT = 256, 4, 2, .4
MOST_BYTES, MOST_LINES = 200_000_000, 20_000


def read(path, model):
    """{(song, line): (words, picked, scores, seen, same)}; raises ValueError if the file isn't what it should be."""
    def need(good, what):
        if not good: raise ValueError(what)
    whole = lambda v, low, high: type(v) is int and low <= v <= high
    with zipfile.ZipFile(path) as z:
        need(z.namelist() == ['choices.json'], 'holds something else')
        with z.open('choices.json') as f: text = f.read(MOST_BYTES + 1)
    need(len(text) <= MOST_BYTES, 'too large')
    d = json.loads(text)
    need(isinstance(d, dict) and d.get('Format') == 1, 'unknown format')
    need(d.get('Model') == model, f"made with another model ({str(d.get('Model'))[:12]!r})")
    lines = {}
    for song in d['Songs']:
        key = song['Song']
        need(isinstance(key, str) and len(key) == 32 and all(c in '0123456789ABCDEF' for c in key), 'odd song')
        for l in song['Lines']:
            n, picked = l['Count'], l['Picked']
            need(whole(l['Line'], 0, 5000) and whole(l['Same'], 0, l['Line']) and whole(n, 2, 100), 'odd line')
            need(isinstance(picked, list) and 0 < len(set(picked)) == len(picked) < n and all(whole(p, 0, n - 1) for p in picked), 'odd choice')
            scores = np.array(l['Scores'], 'f8'); seen = np.frombuffer(base64.b64decode(l['Seen'], validate=True), '<f2').astype('f8')
            need(scores.shape == (n * ANSWERS,) and seen.shape == (n * SEEN,), 'odd size')
            need(np.isfinite(scores).all() and np.isfinite(seen).all() and abs(scores).max() < 1000 and abs(seen).max() < 1000, 'odd numbers')
            need((key, l['Line']) not in lines and len(lines) < MOST_LINES, 'a line twice, or too many')
            lines[key, l['Line']] = n, picked, scores.reshape(n, ANSWERS)[:, ON_PURPOSE], seen.reshape(n, SEEN), l['Same']
    return lines


def agree(people, least):
    """Lines that enough people chose words in, with the words that more than half of them chose."""
    by = collections.defaultdict(list)
    for lines in people:
        for key, line in lines.items(): by[key].append(line)
    rows = []
    for (song, _), all_ in sorted(by.items()):
        n = collections.Counter(l[0] for l in all_).most_common(1)[0][0]; all_ = [l for l in all_ if l[0] == n]
        if len(all_) < least: continue
        votes = np.zeros(n)
        for l in all_: votes[l[1]] += 1
        picked = np.flatnonzero(votes > len(all_) / 2)
        # The middle of what everybody's PC worked out, so one odd file can't pull it away.
        if len(picked): rows.append((np.median([l[2] for l in all_], 0), np.median([l[3] for l in all_], 0), picked, song))
    return rows


def fit(rows, hold):
    most = max(len(r[0]) for r in rows); q0 = np.full((len(rows), most), -1e9); x = np.zeros((len(rows), most, SEEN)); y = np.zeros((len(rows), most), bool)
    for i, (s, f, p, _) in enumerate(rows): q0[i, :len(s)] = s; x[i, :len(s)] = f; y[i, p] = True
    flat = x.reshape(-1, SEEN); step = 1 / ((x ** 2).sum(2).max(1).mean() / SOFT ** 2 + 2 * hold); w = ahead = np.zeros(SEEN); pace = 1
    for _ in range(200):
        q = (q0 + (flat @ ahead).reshape(y.shape)) / SOFT; q = np.exp(q - q.max(1, keepdims=True)); right = q * y
        pull = (q / q.sum(1, keepdims=True) - right / np.maximum(right.sum(1, keepdims=True), 1e-300)) / SOFT / len(rows)
        moved = ahead - step * (flat.T @ pull.ravel() + 2 * hold * ahead); after = (1 + math.sqrt(1 + 4 * pace ** 2)) / 2
        ahead = moved + (pace - 1) / after * (moved - w); w, pace = moved, after
    return w


def hit(row, w): return int((row[0] + row[1] @ w).argmax() in row[2])


def tried(rows, holds):
    """Right or not for every line, by a change that never saw the line's song."""
    names = sorted({r[3] for r in rows}); fold = {s: i % 5 for i, s in enumerate(names)}; got = [0] * len(rows)
    for k in range(5):
        learn = [r for r in rows if fold[r[3]] != k]; test = [i for i, r in enumerate(rows) if fold[r[3]] == k]
        if not learn or not test: continue
        w = fit(learn, holds[0] if len(holds) == 1 else best(learn, holds))
        for i in test: got[i] = hit(rows[i], w)
    return got


def best(rows, holds): return max(holds, key=lambda h: sum(tried(rows, [h])))


def main(folder, model, name, out, least=3):
    people = []
    for path in sorted(glob.glob(os.path.join(folder, '*.zip'))):
        try: people.append(read(path, name)); print(f'{len(people[-1]):6} lines  {os.path.basename(path)}')
        except Exception as e: print(f'left out     {os.path.basename(path)}: {type(e).__name__}: {str(e)[:100]}')
    rows = agree(people, int(least)); songs = len({r[3] for r in rows})
    print(f'{len(rows)} lines of {songs} songs that at least {least} people chose words in and agree on')
    if len(rows) < 200 or songs < 10: return print('Too few to learn from: 200 lines of 10 songs are needed. Nothing written.')
    holds = (.25, .05, .01, .002); before = [hit(r, np.zeros(SEEN)) for r in rows]; after = tried(rows, holds)
    won = sum(b > a for a, b in zip(before, after)); lost = sum(b < a for a, b in zip(before, after))
    print(f'on songs it did not learn from: {sum(before)} -> {sum(after)} of {len(rows)} right ({won} won, {lost} lost)')
    if won - lost <= 2.3 * math.sqrt(max(won + lost, 1)): return print('Not clearly better. Nothing written.')
    z = dict(np.load(model)); o = z['o.weight'].astype('f8'); o[ON_PURPOSE] += fit(rows, best(rows, holds)); z['o.weight'] = o.astype('f2')
    np.savez_compressed(out, **z); print('Written:', out)


if __name__ == '__main__': main(*sys.argv[1:])
