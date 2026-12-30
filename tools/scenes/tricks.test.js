// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
// node tools/scenes/tricks.test.js [frames.json] : every trick of MusicMode/tricks.js over its whole time, for many cutouts. Broken numbers, jumps, things that leave the screen or never come to rest.
const fs = require('fs'), path = require('path'), vm = require('vm'), page = f => fs.readFileSync(path.join(__dirname, '../../MusicMode', f), 'utf8');
const box = { clamp: (v, a = 0, b = 1) => Math.min(b, Math.max(a, v)) }; box.smooth = p => { p = box.clamp(p); return p * p * (3 - 2 * p); }; vm.createContext(box); vm.runInContext(page('tricks.js') + '\nthis.T = Tricks; this.D = Deeds; this.F = Fits; this.S = Shows; this.SF = ShowFits; this.ownOf = ownOf;', box);
const kinds = [...fs.readFileSync(path.join(__dirname, '../../Services/SmallThings.cs'), 'utf8').split('Kinds = new[]')[1].split('}.Select')[0].matchAll(/"([a-z]+(?: [a-z]+)+)"/g)].flatMap(m => m[1].split(' ').slice(1)); let bad = 0, checks = 0; const frames = {}, fail = (...a) => { bad++; if (bad < 40) console.log(...a); };
for (const k of new Set([...kinds, 'toon'])) if (k !== 'drop' && !box.T[k] && !box.S[k]) fail('no trick for', k); // drops have their own way (drip); a guitar is one of the "music" pictures
const W = 1920, H = 1080, S = 260; let count = 0;
const deeds = [...new Set([...fs.readFileSync(path.join(__dirname, '../../Services/ThingDeeds.cs'), 'utf8').matchAll(/[";]([a-z]+):/g)].map(m => m[1]))]; for (const d of deeds) if (!box.D[d]) fail('no movement for', d);
for (const [k, f] of Object.entries(box.F)) for (const [d, n] of Object.entries(f)) if (!box.T[k]?.[n] || !box.D[d]) fail('nothing fits', k, d, n);
for (const [k, f] of Object.entries(box.SF)) for (const [d, n] of Object.entries(f)) if (!box.S[k]?.[n] || !box.D[d]) fail('nothing fits', k, d, n);
for (const [kind, set] of [...Object.entries(box.T), ...Object.entries(box.S).map(([k, s]) => ['shows:' + k, s]), ...Object.entries(box.D).map(([d, one]) => ['line:' + d, [one]])]) set.forEach((one, n) => {
  count++; const strip = []; for (let i = 0; i < 24; i++) {
    const h = box.ownOf(`p/${kind}-${i}.webp`), c = { S, W, H, way: h & 1 ? 1 : -1, lean: (h % 200) / 100 - 1, big: .8 + (h % 97) / 97 * .45, seed: h % 628 / 100, round: i % 2 === 0, sway: 0 }, until = one.need + 3; let last = null;
    for (let a = 0; a <= until; a += 1 / 60) {
      c.t = 40 + a; c.left = until - a; c.sway = Math.sin(c.t * 1.1 + c.seed) * .65; const v = { dx: 0, dy: 0, turn: 0, sx: 1, sy: 1, o: 1, light: 1, spin: 0, from: 1, crack: 0, ...one.go(a, c) }; checks++;
      if (Object.values(v).some(x => typeof x === 'string' ? /NaN|undefined|Infinity/.test(x) : !Number.isFinite(x))) { fail(kind, n, 'broken number at', a.toFixed(2), v); break; }
      if (Math.abs(v.dx) > W * .5 || Math.abs(v.dy) > H * .62 || Math.abs(v.sx) > 2.2 || Math.abs(v.sy) > 2.2 || v.light > 2 || v.light < 0) { fail(kind, n, 'too far at', a.toFixed(2), v); break; }
      const e = Math.cos(v.spin) * v.sx; if (last && v.o > .3 && last.o > .3 && (Math.hypot(v.dx - last.dx, v.dy - last.dy) > S * .75 || Math.abs(v.turn - last.turn) > 45 || Math.abs(v.sy - last.sy) > .4)) { fail(kind, n, 'jumps at', a.toFixed(2)); break; } last = v;
      const rest = a > one.need + .7 && c.left > .8; if (rest && (Math.hypot(v.dx, v.dy) > S * .45 || Math.abs(e) < .55 || v.sy < .6 || v.o < .9 || v.from < 1)) { fail(kind, n, 'not at rest at', a.toFixed(2), v); break; }
      if (!i && Math.abs(a * 60 % 6) < .5 && strip.length < 16) strip.push(v);
    }
  }
  frames[kind + '-' + n] = { at: one.at ?? '50% 50%', strip };
});
if (process.argv[2]) fs.writeFileSync(process.argv[2], JSON.stringify(frames)); console.log(`${count} tricks for ${Object.keys(box.T).length} kinds and ${deeds.length} deeds, ${checks} checks, ${bad} failed`); process.exit(bad ? 1 : 0);
