// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
// Checks music mode's word effects without a browser:  node tools/scenes/effects.test.js [montage.json …]
// At least 100 per style, no two alike, every name in Means and Calm exists, nothing broken at any moment.
// With songs (what the island sends to the player): the choosing is the same every time and repeats nothing within 6 shots.
'use strict';
const fs = require('fs'), path = require('path'), folder = path.join(__dirname, '..', '..', 'MusicMode');
const own = /^(?:const|let) (?:smooth|clamp|random|out|cube|quint|back|spring|separable|latin|add|last|part)\b.*$/;
const known = fs.readFileSync(path.join(folder, 'player.js'), 'utf8').split(/\r?\n/).filter(l => own.test(l) && !/document|\$\(/.test(l));
const source = ['effects.js', 'effects.own.js'].map(f => fs.readFileSync(path.join(folder, f), 'utf8').replace(/'use strict';/, '')).join('\n');
let M; try { M = new Function(known.join('\n') + '\n' + source + '\nreturn { Effects, Means, Calm, Plain, cast, traits, lasts, Exits, timing, clear, reads, Readable, Ranks };')(); } catch (e) { console.error('effects.js does not load:', e.message); process.exit(1); }
const { Effects, Means, Calm } = M, names = new Set(Effects.map(E => E.name)); let bad = 0; const fail = s => { bad++; console.log('FAILED', s); };
if (names.size !== Effects.length) fail('two effects have the same name');
for (const [t, list] of Object.entries(Means)) for (const n of list) if (!names.has(n)) fail(`Means: ${t}: ${n}`);
for (const n of Calm) if (!names.has(n)) fail('Calm: ' + n);
for (const [k, style] of Object.entries({ C: 'Cinematic', H: 'Hype', L: 'Clean', D: 'Dreamy', T: 'Theatre', S: 'Cosmos', P: 'Collage' })) {
  const mine = Effects.filter(E => E.styles.includes(k)), joined = mine.filter(E => !E.many && !E.chars).length;
  console.log(style.padEnd(10), mine.length, 'effects,', joined, 'of them also for joined scripts'); if (mine.length < 100) fail(style + ' has fewer than 100');
  const own = mine.filter(E => E.styles === k).length; console.log(' '.repeat(10), own, 'of its own'); if (own < 50) fail(style + ' has fewer than 50 of its own');
}
// What an effect does at a few moments, as numbers.
const Keys = ['X', 'Y', 'x', 'y', 'z', 'r', 'rx', 'ry', 'kx', 's', 'sx', 'sy', 'o', 'b'];
const seen = Effects.map(E => { const list = []; for (const i of [0, 2, 5]) for (const p of [0, .1, .3, .5, .7, .9, 1]) {
  const c = { i, n: 6, k: i / 5 * 2 - 1, a: [.2, .7, .4, .9, .1, .6][i], b: .3 + .1 * i, d: .6 - .1 * i, col: i % 3, row: i >> 1, cols: 3, rows: 2, wide: 4, lead: '#a', hot: '#b', second: '#c', ink2: '#d', beat: .5, age: p, any: Object.assign(() => 'x', { r: () => .5 }) };
  const a = E.move(p, c), b = typeof E.live === 'function' ? E.live(p * 3, c) : {};
  for (const q of [a, b]) for (const k of Keys) { const v = q[k] ?? (/^(s|sx|sy|o)$/.test(k) ? 1 : 0); if (!Number.isFinite(v)) fail(`${E.name}: ${k} is ${v} at ${p}`); list.push(v * (/^(X|Y)$/.test(k) ? .06 : /^r|kx/.test(k) ? .02 : k === 'b' ? .3 : 1)); }
  if (p === 1 && !E.idle && (a.o ?? 1) < .5) fail(E.name + ' has not arrived at the end');
  list.push([a.clip, a.mask, a.paint, a.col, a.shadow, a.ch, b.shadow, b.col].join());
} return list; });
const same = ['order', 'window', 'copies', 'glow', 'paper', 'note', 'cursor'];
for (let a = 0; a < seen.length; a++) for (let b = a + 1; b < seen.length; b++) {
  const A = Effects[a], B = Effects[b]; if (A.extra || B.extra || String(A.cut) !== String(B.cut) || same.some(k => String(A[k]) !== String(B[k]))) continue;
  let d = 0, alike = true; seen[a].forEach((v, i) => typeof v === 'string' ? alike &&= v === seen[b][i] : d += Math.abs(v - seen[b][i])); if (alike && d / 21 < .08) fail(`${A.name} and ${B.name} look alike (${(d / 21).toFixed(2)})`);
}
// Every word can be read as it is sung: at that moment each of its letters is there, sharp and in its place, and it stays so.
let late = 0; for (const E of [...Effects, M.Plain]) {
  let why = null; for (const n of [1, 4, 9]) for (const length of [.16, .5, 1.9]) for (const head of [0, .1, .35]) for (let seed = 0; seed < 3 && !why; seed++) {
    const tiles = Array.isArray(E.cut) ? E.cut : E.cut === 'halves' ? [2, 1] : E.cut === 'word' ? [1, 1] : [n, 1], count = tiles[0] * tiles[1], any = k => ((k * 37 + seed * 53 + 11) % 97) / 97;
    const units = Array.from({ length: count }, (_, i) => ({ i, n: count, k: count > 1 ? i / (count - 1) * 2 - 1 : 0, a: any(i), b: any(i + 40), d: any(i + 80), col: i % tiles[0], row: Math.floor(i / tiles[0]), cols: tiles[0], rows: tiles[1], rank: 0, wide: 4, own: 'a', beat: 0, age: 0, lead: '#fff', hot: '#f00', second: '#0f0', ink2: '#fff6', pop: '#f00', dark: '#000', paper: '#eee', any: Object.assign(() => 'b', { r: () => .5 }) }));
    for (const c of units) c.rank = M.Ranks[E.order](c.i, count, c);
    const T = M.timing(E, units, 10, length, head), need = M.reads(E, units); let before = -1;
    for (const t of [9, 9.7, 9.9, 10, 10.05, 10.12, 10.2, 10.4, 11, 13]) { const own = T.at(t); if (!(own >= before)) why = `its clock runs back at ${t}`; before = own; }
    if (T.from < 10 - Math.max(.06, head) - 1e-6) why = 'starts before its shot';
    for (const t of [10 + M.Readable + .005, 10.3, 10.7, 13]) for (const c of units) { const p = Math.min(1, Math.max(0, (T.at(t) - T.from - c.rank * T.spread) / T.time)), s = E.move(p, c); if (p < need - .05 || !M.clear(s, c, E) && p < 1) why ??= `not readable ${(t - 10).toFixed(2)} s after its time (letters ${n}, length ${length}, head ${head}, at ${p.toFixed(2)} of ${need.toFixed(2)})`; }
  }
  if (why) { late++; fail(`${E.name}: ${why}`); }
}
// Syllable by syllable: three letters in the middle of a word, with a time of their own.
let tardy = 0; for (const E of Effects.filter(E => E.cut === 'letter')) for (const head of [0, .08, .25]) for (const length of [.12, .3, .8]) {
  const all = Array.from({ length: 9 }, (_, i) => { const c = { i, n: 9, col: i, row: 0, cols: 9, rows: 1, k: i / 4 - 1, a: .3, b: .7, d: .5, wide: 5, age: 0, beat: 0, own: 'a', lead: '#fff', hot: '#fff', second: '#fff', ink2: '#fff', pop: '#fff', dark: '#000', paper: '#fff', any: Object.assign(() => 'b', { r: () => .5 }) }; c.rank = M.Ranks[E.order](i, 9, c); return c; }), its = all.slice(3, 6), low = Math.min(...its.map(c => c.rank)); for (const c of its) c.rank -= low;
  const T = M.timing(E, its, 10, length, head), need = M.reads(E, its), real = 10 + M.Readable + .001; if (its.some(c => (T.at(real) - T.from - c.rank * T.spread) / T.time < need - .002)) { tardy++; fail(`${E.name}: a syllable is late (${length} s long, ${head} s of room)`); break; }
}
console.log(late || tardy ? late + tardy + ' effects are late' : 'every effect can be read as the word is sung');
let shots = 0, named = 0, shown = 0, slow = 0;
for (const f of process.argv.slice(2)) {
  const song = JSON.parse(fs.readFileSync(f, 'utf8')), at = t => { let a = song.montage.scenes[0]; for (const s of song.montage.scenes) if (s.at <= t) a = s; return a.strength ?? .5; };
  const once = [...M.cast(song, at)], again = [...M.cast(song, at)], list = once.map(([, v]) => v.E.name); if (JSON.stringify(list) !== JSON.stringify(again.map(([, v]) => v.E.name))) fail(f + ': not the same twice');
  const texts = once.map(([s]) => song.lines[s.line].text + '/' + s.from);
  list.forEach((n, i) => { for (let k = Math.max(0, i - 6); k < i; k++) if (list[k] === n && texts[k] !== texts[i]) fail(`${path.basename(f)}: ${n} again after ${i - k}`); });
  for (const [s, { E }] of once) { shots++; const fit = (s.names ?? []).flatMap(t => Means[t] ?? []).filter(n => Effects.some(E => E.name === n && E.styles.includes({ Cinematic: 'C', Hype: 'H', Clean: 'L', Dreamy: 'D', Theatre: 'T', Cosmos: 'S', Collage: 'P' }[song.montage.style]))); if (fit.length) { named++; if (fit.includes(E.name)) shown++; } }
}
if (shots) console.log(shots, 'shots;', named, 'show a named thing,', shown, 'of them with an effect that fits it');
console.log(bad ? bad + ' failed' : `ok: ${Effects.length} effects`); process.exit(bad ? 1 : 0);
