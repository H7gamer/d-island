// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// The Collage style: a large table of cut paper. Every line is a poster on it, printed faintly at first and inked as it is sung, and the
// camera flies from one to the next, or the next one comes through a hole, a tear, or is laid on top. Breaks look at the table from above, at
// photos of what the song is about. Where everything is follows from the position alone.

/** Colours of paper: the table, light, dark, and those that posters and scraps are cut from. */
const Papers = [
  { mood: [.2, .9], table: '#c9452c', light: '#f8efdc', dark: '#1f1b2b', cut: ['#e4572e', '#f3a712', '#2b7f79', '#31407b', '#f0b3a4', '#a3c17f'] },
  { mood: [.5, .6], table: '#d99a1c', light: '#fbf1db', dark: '#211a24', cut: ['#c8321f', '#1d4e89', '#eeb02e', '#0f7173', '#f0b7c4', '#6b2d5c'] },
  { mood: [-.15, .3], table: '#1f5c4a', light: '#f7f0dd', dark: '#12241f', cut: ['#f2c14e', '#f07a4f', '#2f7d5c', '#7fb069', '#a83e63', '#f6d3c4'] },
  { mood: [.45, .5], table: '#5fb0c4', light: '#fdf4e1', dark: '#17233c', cut: ['#e2423f', '#ffb81c', '#1d3557', '#3f7ea6', '#f3a5b5', '#2a9079'] },
  { mood: [-.3, .65], table: '#45307c', light: '#fbf0e0', dark: '#1c1433', cut: ['#ff7058', '#ffcf3f', '#5b3f9e', '#37b3a0', '#f29bbf', '#2d5cc0'] },
  { mood: [.8, .3], table: '#8ccbdc', light: '#fff2da', dark: '#272a52', cut: ['#f39fc3', '#f8d458', '#b7a0e4', '#7ec6dd', '#e8705f', '#6fb795'] },
  ...['#d8442f', '#e0a81e', '#3f7f8c'].map(one => ({ mood: [-.7, .5], table: '#7d7f7b', light: '#efede6', dark: '#141414', cut: [one, '#b9bab4', '#5a5c59', '#d5d4cc', '#8e908b', '#33342f'], copied: true })), // photocopies and a single colour
  { mood: [.7, .35], table: '#dc7590', light: '#fdf2e4', dark: '#2a1526', cut: ['#bd1f33', '#fbbb1d', '#2f3e8f', '#3c7f4b', '#f0a0b3', '#6d4a94'] },
];
const lum = c => { const [r, g, b] = rgbOf(c).map(x => x <= .04045 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4); return .2126 * r + .7152 * g + .0722 * b; };
const contrast = (a, b) => { const x = lum(a), y = lum(b); return (Math.max(x, y) + .05) / (Math.min(x, y) + .05); };
const blend = (a, b, k) => '#' + between(rgbOf(a), rgbOf(b), k).map(x => Math.round(clamp(x) * 255).toString(16).padStart(2, '0')).join('');
const hueOf = c => { const [r, g, b] = rgbOf(c), m = Math.max(r, g, b), d = m - Math.min(r, g, b); return d < .08 ? null : (m === r ? (g - b) / d + 6 : m === g ? (b - r) / d + 2 : (r - g) / d + 4) % 6 * 60; };

// ---- shapes of cut paper, about 1 in radius
const polar = (n, f) => Array.from({ length: n }, (_, i) => { const a = i / n * TAU - Math.PI / 2, r = f(i, a); return [Math.cos(a) * r, Math.sin(a) * r]; });
const Cuts = {
  star: r => polar(10, i => i % 2 ? .48 : 1.02 + .08 * r()), burst: r => polar(36, i => i % 2 ? .76 : .98 + .1 * r()), disc: r => polar(22, () => .97 + .05 * r()), flower: () => polar(60, (i, a) => .76 + .24 * Math.cos(a * 6)),
  heart: () => Array.from({ length: 40 }, (_, i) => { const a = i / 40 * TAU; return [Math.sin(a) ** 3, -(13 * Math.cos(a) - 5 * Math.cos(2 * a) - 2 * Math.cos(3 * a) - Math.cos(4 * a)) / 16 + .1]; }),
  drop: () => Array.from({ length: 30 }, (_, i) => { const a = i / 30 * TAU; return [Math.sin(a) * Math.sin(a / 2) ** 1.4 * .75, -Math.cos(a)]; }),
  leaf: r => [...Array.from({ length: 9 }, (_, i) => [Math.sin(i / 8 * Math.PI) * (.34 + (i % 2 ? .16 : 0)), -1 + i / 4]), ...Array.from({ length: 8 }, (_, i) => [-Math.sin((7 - i) / 8 * Math.PI) * (.34 + (i % 2 ? .16 : 0)), .75 - i / 4])],
  bolt: () => [[.15, -1], [-.5, .12], [-.06, .1], [-.22, 1], [.52, -.2], [.08, -.18], [.42, -1]], moon: () => [...Array.from({ length: 16 }, (_, i) => { const a = -1.9 + i / 15 * 3.8; return [-Math.cos(a) * .95, Math.sin(a) * .95]; }), ...Array.from({ length: 14 }, (_, i) => { const a = 1.55 - i / 13 * 3.1; return [-Math.cos(a) * .72 + .36, Math.sin(a) * .8]; })],
  scrap: r => polar(6, () => .7 + .4 * r()), strip: r => [[-1, -.2 - .06 * r()], [1, -.22 + .08 * r()], [.97, .2], [-.96, .24]], bird: () => [[-1, -.25], [-.45, -.3], [-.1, -.95], [.12, -.3], [.55, -.32], [.72, -.5], [1.02, -.28], [.74, -.16], [.5, .22], [.02, .34], [-.4, .1]],
};
/** Lays a piece of paper down: a hard little shadow, then the paper, then the light on its cut edge. */
function lay(g, points, color, much = 1) {
  const path = (dx, dy) => { g.beginPath(); points.forEach(([x, y], i) => g[i ? 'lineTo' : 'moveTo'](x + dx, y + dy)); g.closePath(); }, u = innerHeight / 1000;
  g.fillStyle = '#0a0612'; for (const [d, a] of [[8, .1], [5, .14], [2.4, .2]]) { g.globalAlpha = a; path(d * .55 * u * much, d * u * much); g.fill(); } g.globalAlpha = 1; path(0, 0); g.fillStyle = color; g.fill(); g.strokeStyle = '#ffffff38'; g.lineWidth = 1.6 * u; g.stroke();
}
const placed = (points, x, y, size, turn = 0, wide = 1) => { const c = Math.cos(turn), s = Math.sin(turn); return points.map(([a, b]) => [x + (a * wide * c - b * s) * size, y + (a * wide * s + b * c) * size]); };
/** A torn line from one point to another. */
const torn = (x1, y1, x2, y2, r, rough) => { const n = 34, dx = x2 - x1, dy = y2 - y1, l = Math.hypot(dx, dy); let off = 0; return Array.from({ length: n + 1 }, (_, i) => { off = off * .72 + (r() - .5) * rough; const k = i % n ? off + (r() - .5) * rough * .5 : 0; return [x1 + dx * i / n - dy / l * k, y1 + dy * i / n + dx / l * k]; }); };
let fibres = null;
/** What makes it paper: fine grain, a few fibres and soft creases. Drawn last, over everything on a sheet. */
function grain(g, x, y, w, h, r, much = 1, only) {
  if (only) { const c = document.createElement('canvas'); c.width = g.canvas.width; c.height = g.canvas.height; const q = c.getContext('2d', { willReadFrequently: true }); q.drawImage(g.canvas, 0, 0); grain(g, x, y, w, h, r, much); g.save(); g.setTransform(1, 0, 0, 1, 0, 0); g.globalCompositeOperation = 'destination-in'; g.drawImage(c, 0, 0); g.restore(); c.width = c.height = 1; return; } // only where paper is already
  if (!fibres) { fibres = document.createElement('canvas'); fibres.width = fibres.height = 256; const c = fibres.getContext('2d', { willReadFrequently: true }), d = c.createImageData(256, 256), q = random(77); for (let i = 0; i < d.data.length; i += 4) { const v = 128 + (q() - .5) * 62 + (q() - .5) * 40; d.data[i] = d.data[i + 1] = d.data[i + 2] = v; d.data[i + 3] = 255; } c.putImageData(d, 0, 0); c.lineWidth = .7; for (let i = 0; i < 70; i++) { c.strokeStyle = i % 2 ? '#ffffff30' : '#00000028'; const a = q() * 256, b = q() * 256, k = q() * 6.3; c.beginPath(); c.moveTo(a, b); c.quadraticCurveTo(a + Math.cos(k) * 9, b + Math.sin(k) * 9, a + Math.cos(k + .8) * 18, b + Math.sin(k + .8) * 18); c.stroke(); } }
  g.save(); g.globalCompositeOperation = 'soft-light'; g.globalAlpha = .5 * much; g.fillStyle = g.createPattern(fibres, 'repeat'); g.fillRect(x, y, w, h);
  for (let i = 0; i < 4; i++) { const a = r() * Math.PI, cx = x + w * r(), cy = y + h * r(), l = h * .12, f = g.createLinearGradient(cx - Math.sin(a) * l, cy + Math.cos(a) * l, cx + Math.sin(a) * l, cy - Math.cos(a) * l); f.addColorStop(0, '#0000'); f.addColorStop(.48, '#0009'); f.addColorStop(.52, '#fff9'); f.addColorStop(1, '#fff0'); g.globalAlpha = .28 * much; g.fillStyle = f; g.fillRect(x, y, w, h); }
  g.restore();
}

// ---- setting type: sizes from the letters' own heights, so rows sit close in every script
const Faces = { slab: 'Slab,Paper,"Segoe UI Black","Nirmala UI"', round: 'Round,Paper,"Segoe UI Black","Nirmala UI"', broad: 'Broad,Paper,"Segoe UI Black","Nirmala UI"', press: 'Impact,Paper,"Segoe UI Black","Nirmala UI"', soft: 'Fat,Paper,Georgia,"Nirmala UI"', hand: 'Note,"Segoe Print","Nirmala UI"' };
const ruler = document.createElement('canvas').getContext('2d');
function sized(text, face) {
  const caps = latin(text) && face !== 'soft', shown = caps ? text.toLocaleUpperCase() : text; ruler.font = `${caps ? 400 : 800} 100px ${Faces[face]}`; const m = ruler.measureText(shown), core = ruler.measureText(shown.replace(/[^\p{L}\p{M}\p{N}]/gu, '') || shown);
  return { text: shown, w: m.width / 100, up: core.actualBoundingBoxAscent / 100, down: Math.max(0, core.actualBoundingBoxDescent) / 100, weight: caps ? 400 : 800, face: Faces[face] };
}
/** Puts words into rows so that they fill a box as well as they can. */
function rowsIn(words, face, box, { least = 1, most = 5, gap = .14, tall = 1 } = {}) {
  const list = words.map((w, i) => ({ ...sized(w.text, typeof face === 'function' ? face(w, i) : face), word: w, i })), n = list.length, space = face === 'broad' ? .36 : .27; let best = null; if (!n) return { rows: [], height: 0, gap };
  const tryIt = breaks => {
    const rows = []; let row = []; list.forEach((w, i) => { row.push(w); if (i === n - 1 || breaks(i)) { rows.push(row); row = []; } }); if (rows.length > most || rows.length < Math.min(least, n)) return;
    const made = rows.map(ws => { const wide = ws.reduce((a, w) => a + w.w, 0) + space * (ws.length - 1), up = Math.max(...ws.map(w => w.up)), down = Math.max(...ws.map(w => w.down)); return { ws, wide, up, down, size: Math.min(box.w / wide, box.h * tall / (up + down)) }; }), sum = made.reduce((a, q) => a + q.size * (q.up + q.down) * (1 + gap), 0), k = Math.min(1, box.h / sum); let area = 0, low = Infinity, high = 0;
    for (const q of made) { q.size *= k; area += q.wide * q.size * q.size * (q.up + q.down); low = Math.min(low, q.size); high = Math.max(high, q.size); } const score = area * (low / high) ** .35; if (!best || score > best.score) best = { score, rows: made, height: sum * k, gap };
  };
  if (n <= 10) for (let m = 0; m < 1 << n - 1; m++) tryIt(i => m >> i & 1); else for (let k = least; k <= most; k++) { const all = list.reduce((a, w) => a + w.w, 0) / k; let sum = 0; const cuts = new Set(); list.forEach((w, i) => { sum += w.w; if (sum >= all && cuts.size < k - 1) { cuts.add(i); sum = 0; } }); tryIt(i => cuts.has(i)); }
  return best;
}

const back2front = text => /[\u0590-\u08ff\ufb1d-\ufefc]/.test(text); // Arabic, Hebrew: a row begins at the right

/** Every word on a label of its own, black or white, pasted on in a hurry. Lays out the words and returns how to draw the labels. */
function pasted(D, set, X, Y, colors) {
  const { r, P } = D, strips = []; let y = Y - set.height / 2;
  for (const q of set.rows) { const high = q.size * (q.up + q.down), pad = high * .2; let x = X - (q.wide * q.size + pad * (q.ws.length - 1) * 1.2) / 2 + (r() - .5) * D.W * .05; for (const w of D.rtl ? [...q.ws].reverse() : q.ws) { const back = colors(w), wide = w.w * q.size, turn = (r() - .5) * 7; strips.push([x - pad, y - pad, wide + 2 * pad, high + 2 * pad, back, turn]); D.word(w, x, y + q.up * q.size, q.size, 'x', D.on(back), back, turn); x += wide + q.size * .27 + pad * 1.2; } y += high * (1 + set.gap); }
  return g => { for (const [x, y, w, h, c, turn] of strips) { const e = h * .05, p = [...torn(-w / 2, -h / 2, w / 2, -h / 2, r, e), ...torn(w / 2, -h / 2, w / 2, h / 2, r, e * 2), ...torn(w / 2, h / 2, -w / 2, h / 2, r, e), ...torn(-w / 2, h / 2, -w / 2, -h / 2, r, e * 2)]; lay(g, placed(p, x + w / 2, y + h / 2, 1, turn * Math.PI / 180), c, 1.4); } };
}
/** An arrow drawn by hand. */
function arrow(g, x, y, l, turn, color) { g.save(); g.translate(x, y); g.rotate(turn); g.strokeStyle = color; g.lineWidth = l * .05; g.lineCap = g.lineJoin = 'round'; g.beginPath(); g.moveTo(0, l * .03); g.quadraticCurveTo(l * .5, -l * .06, l, 0); g.moveTo(l * .72, -l * .2); g.lineTo(l, 0); g.lineTo(l * .7, l * .23); g.stroke(); g.restore(); }

// ---- the designs. Each lays out its words and returns how to print the sheet; D: what it may use
const Designs = {
  /** Squares of simple shapes fill what the words leave free. */
  blocks(D) {
    const { W, H, r, P, words } = D, ground = r() < .5 ? P.dark : D.pick(c => lum(c) < .2), rows = Math.max(3, Math.min(5, Math.ceil(words.length * .75) + 1)), high = H / rows, set = rowsIn(words, 'broad', { w: W * .97, h: high * Math.min(rows - (words.length < 3 ? 1 : 0), words.length) }, { most: rows, gap: .42, tall: .62 }), first = Math.floor((rows - set.rows.length) * r() + .5), free = [], ink = D.on(ground); D.ground = ground;
    for (const q of set.rows) q.size = Math.min(q.size, high * .7 / (q.up + q.down)); for (let i = 0; i < rows; i++) { const q = set.rows[i - first]; if (!q) { free.push([0, i, W]); continue; } const wide = q.wide * q.size, pad = high * .16, left = (i + first) % 2 === 0, x = left ? pad : W - pad - wide; D.row(q, x, high * (i + .5) + q.size * (q.up - q.down) / 2, 'broad', ink); if (left) free.push([x + wide + pad, i, W]); else free.push([0, i, x - pad]); }
    const tiles = []; for (const [a, i, b] of free) { const side = high / 2, n = Math.max(0, Math.round((b - a) / side)); for (let k = 0; k < n; k++) for (const j of [0, 1]) tiles.push([a + (b - a) * k / n, high * i + side * j, (b - a) / n, side, Math.floor(r() * 9), Math.floor(r() * 4), r(), r()]); }
    D.moving(tiles.filter((_, k) => k % 9 === 4).slice(0, 5), (g, q) => D.tile(g, 0, 0, q[2], q[3], q[4] + 3, q[5], q[7], q[6]));
    return g => { D.fill(g, ground); for (const q of tiles) D.tile(g, ...q); };
  },
  /** Comic print: dots that grow to one side, a word with a thick shadow, tilted. */
  dots(D) {
    const { W, H, r, P, words } = D, ground = D.pick(c => lum(c) > .3) ?? P.light, one = D.pick(c => contrast(c, ground) > 1.5), two = P.light, ink = D.on(ground, words.length < 4), tilt = (r() < .5 ? -1 : 1) * (words.length < 4 ? 9 + 7 * r() : 4), angle = r() * TAU; D.ground = ground;
    const set = rowsIn(words, r() < .5 ? 'round' : 'slab', { w: W * (words.length < 4 ? .74 : .84), h: H * (words.length < 4 ? .5 : .7) }, { gap: .22, tall: .8 }); D.turn = -tilt; D.shade = [two, .075]; D.centre(set, words.length < 4 ? .5 : .5); if (contrast(two, ground) < 1.35) D.shade = [one, .075];
    return g => { D.fill(g, ground); const s = H / 21; for (let y = -2; y < 24; y++) for (let x = -2; x < 41; x++) { const X = (x + (y % 2) / 2) * s, Y = y * s, k = clamp(.5 + ((X / W - .5) * Math.cos(angle) + (Y / H - .5) * Math.sin(angle)) * .95), q = s * .56 * k; if (q < .8) continue; g.fillStyle = (x + y) % 2 ? one : two; g.globalAlpha = .9; g.beginPath(); g.arc(X, Y, q, 0, 7); g.fill(); } g.globalAlpha = 1; };
  },
  /** Wood type: full rows in black, the main word in a second colour. */
  wood(D) {
    const { W, H, r, P, words } = D, ground = P.light, ink = P.dark, lead = D.pick(c => contrast(c, ground) > 3) ?? ink, set = rowsIn(words, r() < .55 ? 'slab' : 'press', { w: W * .88, h: H * .82 }, { gap: .13, least: words.length > 2 ? 2 : 1 }); D.ground = ground; D.inks = [ink, lead]; D.centre(set, .5, ink, lead);
    const lines = set.at.map(q => q.top - set.rows[0].size * .07);
    return g => { D.fill(g, ground); g.strokeStyle = ink; g.lineWidth = H * .006; g.strokeRect(W * .025, H * .04, W * .95, H * .92); g.lineWidth = H * .002; g.strokeRect(W * .032, H * .052, W * .936, H * .896); const top = set.at[0].top, low = (H + set.height) / 2; g.fillStyle = lead; for (const y of [top - H * .035, low + H * .02]) if (y > H * .07 && y < H * .93) { for (let i = -5; i <= 5; i++) { const x = W / 2 + i * H * .045; g.beginPath(); g.moveTo(x, y - H * .009); g.lineTo(x + H * .012, y); g.lineTo(x, y + H * .009); g.lineTo(x - H * .012, y); g.fill(); } } for (let i = 0; i < 260; i++) { g.fillStyle = i % 3 ? ground : ink; g.globalAlpha = .12; g.fillRect(W * r(), H * r(), 1 + 3 * r(), 1 + 2 * r()); } g.globalAlpha = 1; };
  },
  /** A sun of paper rays, turning behind hills. */
  sun(D) {
    const { W, H, r, P, words } = D, ground = D.pick(c => lum(c) < .32), ray = blend(ground, P.dark, .22), disc = D.pick(c => lum(c) > .4 && c !== ground) ?? '#f3b53a', ink = D.on(ground), low = H * .9; D.ground = ray; D.shade = [P.dark, .045]; D.centre(rowsIn(words, 'round', { w: W * .84, h: H * .56 }, { gap: .2, tall: .62 }), .38, ink);
    D.turning(W / 2, low, Math.hypot(W / 2, low) * 1.06, 1.6, (g, R) => { g.fillStyle = ground; for (let i = 0; i < 18; i++) { const a = i / 18 * TAU; g.beginPath(); g.moveTo(R, R); g.lineTo(R + Math.cos(a) * R, R + Math.sin(a) * R); g.lineTo(R + Math.cos(a + TAU / 36) * R, R + Math.sin(a + TAU / 36) * R); g.fill(); } });
    D.top = g => { lay(g, placed(Cuts.burst(r), W / 2, low, H * .2), disc); const hills = [blend(ground, P.dark, .4), blend(ground, P.dark, .62), P.dark]; hills.forEach((c, i) => { const k = r() * 6, p = [[-W * .1, H * 1.1]]; for (let x = -4; x <= 44; x++) p.push([x / 40 * W, H * (.86 + .05 * i) - Math.sin(x * .16 + k) * H * .035 - Math.sin(x * .37 + k * 2) * H * .012]); p.push([W * 1.1, H * 1.1]); lay(g, p, c); }); };
    return g => D.fill(g, ray);
  },
  /** Fat outlined letters, every row in another colour. */
  bubble(D) {
    const { W, H, r, P, words } = D, ground = P.dark, set = rowsIn(words, 'round', { w: W * .9, h: H * .84 }, { gap: .26, least: words.length > 3 ? 2 : 1 }), light = P.cut.filter(c => contrast(c, ground) > 4.5), at = Math.floor(r() * 9), halo = D.pick(c => contrast(c, ground) > 1.6); D.ground = ground; D.outline = [ground, .1, halo, .2]; D.centre(set, .5, k => light.length ? light[(k + at) % light.length] : P.light);
    return g => { D.fill(g, blend(ground, halo, .16)); for (let i = 0; i < 16; i++) lay(g, placed(Cuts[r() < .5 ? 'disc' : 'scrap'](r), W * r(), H * r(), H * (.05 + .16 * r()), r() * 6), blend(ground, P.cut[Math.floor(r() * 6)], .3), .6); };
  },
  /** Every word on a strip of its own, pasted on in a hurry. */
  labels(D) {
    const { W, H, r, P, words } = D, ground = D.pick(() => true); D.ground = ground;
    const strips = pasted(D, rowsIn(words, r() < .5 ? 'press' : 'slab', { w: W * .74, h: H * .72 }, { gap: .62, tall: .5 }), W / 2, H / 2, w => w.i === D.lead ? D.pick(c => c !== ground && contrast(c, ground) > 1.4) ?? P.dark : r() < .25 && contrast(P.dark, ground) > 2 ? P.dark : P.light);
    return g => { D.fill(g, ground); D.litter(g, 12); strips(g); };
  },
  /** Sheets cut into waves, one behind the other. */
  waves(D) {
    const { W, H, r, P, words } = D, night = D.names.some(n => /moon|star|night|dark|sleep|dream/.test(n)) || r() < .5, sky = night ? P.dark : P.light, tone = D.pick(c => contrast(c, sky) > 1.7) ?? P.cut[3], ink = D.on(sky), disc = D.pick(c => lum(c) > .35 && c !== tone) ?? P.light, x = r() < .5 ? .16 : .84; D.ground = sky; D.centre(rowsIn(words, r() < .6 ? 'soft' : 'round', { w: W * .84, h: H * .44 }, { gap: .2, tall: .7 }), .3, ink);
    for (let k = 0; k < 4; k++) { const c = blend(sky, tone, .35 + .22 * k), n = 3 + k, s = r() * 6; D.sliding(H * (.62 + .1 * k), H * .5, (r() < .5 ? -1 : 1) * (.5 + .3 * k), g => { const p = [[-W * .2, H]]; for (let i = -6; i <= 54; i++) p.push([i / 48 * W * 1.1, H * .045 + Math.sin(i / 48 * TAU * n + s) * H * (.034 - .004 * k)]); p.push([W * 1.3, H]); lay(g, p, c, 1.6); }); }
    return g => { D.fill(g, sky); if (night) for (let i = 0; i < 26; i++) { const s = H * (.004 + .012 * r() ** 2); g.fillStyle = P.light; g.beginPath(); placed(Cuts.star(r), W * r(), H * .6 * r(), s * 1.6, r()).forEach(([a, b], k) => g[k ? 'lineTo' : 'moveTo'](a, b)); g.fill(); } lay(g, placed(Cuts[night && r() < .6 ? 'moon' : 'disc'](r), W * x, H * .64, H * .13, night ? -.4 : 0), blend(disc, sky, .12)); };
  },
  /** Rings inside rings that turn against each other, the words on a plate before them. */
  rings(D) {
    const { W, H, r, P, words } = D, ground = D.pick(() => true), a = D.pick(c => c !== ground), b = P.light, c = P.dark, n = 7; D.ground = ground; const plate = r() < .5 ? P.dark : P.light, R = H * .43; D.centre(rowsIn(words, r() < .5 ? 'broad' : 'round', { w: R * 1.62, h: R * 1.1 }, { gap: .24, tall: .6 }), .5, D.on(plate), undefined, plate);
    for (let i = 0; i < n; i++) { const q = H * (1.12 - i * .1), color = [a, b, c, ground][i % 4]; D.turning(W / 2, H / 2, q, (i % 2 ? 1 : -1) * (2 + i), (g, Q) => lay(g, placed(i % 2 ? polar(48, k => k % 2 ? .93 : 1) : Cuts.disc(r), Q, Q, Q * .95), color), .5); }
    D.top = g => lay(g, placed(Cuts.disc(r), W / 2, H / 2, R), plate, 1.6); return g => D.fill(g, ground);
  },
  /** Torn bands in different colours, a row of words on each. */
  bands(D) {
    const { W, H, r, P, words } = D, set = rowsIn(words, r() < .5 ? 'press' : 'slab', { w: W * .9, h: H * .9 }, { gap: .34, least: words.length > 2 ? 2 : 1 }), k = Math.floor(r() * 6), n = set.rows.length, extra = (H - set.height) / 2, bands = []; D.ground = P.cut[k]; let y = extra; const lean = (r() - .5) * 5; D.turn = lean;
    set.rows.forEach((q, i) => { const high = q.size * (q.up + q.down) * (1 + set.gap), color = P.cut[(k + 1 + i * 2 + (i > 2 ? 1 : 0)) % 6]; bands.push([y, color]); D.row(q, W / 2 - q.wide * q.size / 2, y + high * (set.gap / 2 / (1 + set.gap)) + q.up * q.size, 'press', D.on(color), undefined, color); y += high; });
    return g => { D.fill(g, P.cut[k]); g.save(); g.translate(W / 2, H / 2); g.rotate(lean * Math.PI / 180); g.translate(-W / 2, -H / 2); bands.push([y, P.cut[(k + 5) % 6]]); for (const [top, c] of bands) lay(g, [...torn(-W * .1, top, W * 1.1, top, r, H * .012), [W * 1.1, H * 1.3], [-W * .1, H * 1.3]], c); g.restore(); };
  },
  /** Shouted: a jagged balloon over speed lines. */
  comic(D) {
    const { W, H, r, P, words } = D, ground = D.pick(() => true), line = blend(ground, lum(ground) > .3 ? P.dark : P.light, .24), back = P.light, ink = D.pick(c => contrast(c, back) > 4) ?? P.dark, set = rowsIn(words, 'round', { w: W * .56, h: H * .47 }, { gap: .2 }); D.ground = ground; D.turn = (r() - .5) * 14; D.shade = [P.dark, .05]; D.centre(set, .5, ink, undefined, back); const s = [...Array(26)].map((_, i) => i % 2 ? .78 : 1 + .16 * r());
    D.turning(W / 2, H / 2, W * .62, 3, (g, R) => { g.fillStyle = line; for (let i = 0; i < 30; i++) { const a = (i + r() * .4) / 30 * TAU, b = a + .05 + .06 * r(); g.beginPath(); g.moveTo(R + Math.cos(a) * R * .3, R + Math.sin(a) * R * .3); g.lineTo(R + Math.cos(a) * R, R + Math.sin(a) * R); g.lineTo(R + Math.cos(b) * R, R + Math.sin(b) * R); g.fill(); } });
    D.top = g => { const p = polar(26, i => s[i]); lay(g, placed(p, W / 2, H / 2, H * .46, .1, 1.62), P.dark); lay(g, placed(p, W / 2, H / 2, H * .43, .1, 1.62), back); }; return g => D.fill(g, ground);
  },
  /** A photo of what the line sings about, printed in two inks and torn off beside the words. */
  photo(D) {
    const { W, H, r, P, words } = D, side = D.photo.side === 'l' ? 1 : D.photo.side === 'r' ? -1 : r() < .5 ? 1 : -1, back = r() < .55 ? P.light : D.pick(() => true), ink = D.on(back), cutAt = W * (side > 0 ? .53 : .47), box = { w: W * .43, h: H * .74 }; D.ground = back; D.frame = [W * .58, H * 1.1, 0]; D.centre(rowsIn(words, r() < .5 ? 'slab' : 'press', box, { gap: .17, tall: .6 }), .5, ink, D.pick(c => contrast(c, back) > 3.2) ?? ink, back, side > 0 ? .265 : .735);
    return (g, image) => { D.print(g, image, side > 0 ? cutAt - W * .06 : -W * .05, -H * .05, W * .58, H * 1.1); const p = torn(cutAt, -H * .06, cutAt - side * W * .02, H * 1.06, r, W * .012), out = side > 0 ? -W * .1 : W * 1.1; lay(g, [...p.map(([x, y]) => [x + side * W * .012, y]), [out, H * 1.1], [out, -H * .1]], '#fffaf0'); lay(g, [...p, [out, H * 1.1], [out, -H * .1]], back, .4); D.litter(g, 4, side > 0 ? [0, .5] : [.5, 1]); D.strip(g, cutAt, H * .1, r); D.strip(g, cutAt, H * .9, r); };
  },
  /** The whole sheet is the photo, the words large across it. */
  billboard(D) {
    const { W, H, r, P, words } = D; D.ground = P.dark; D.shade = [P.dark, .05]; D.dim = .42; D.frame = [W * 1.1, H * 1.1, .42]; D.centre(rowsIn(words, r() < .5 ? 'press' : 'round', { w: W * .86, h: H * .66 }, { gap: .18, tall: .7 }), .5, P.light, D.pick(c => contrast(c, P.dark) > 7 && lum(c) > .4) ?? P.light);
    return (g, image) => { D.print(g, image, -W * .05, -H * .05, W * 1.1, H * 1.1); D.strip(g, W * .06, H * .05, r); D.strip(g, W * .94, H * .95, r); };
  },
  /** A strip of negatives: a few words in each picture, and the strip moves on as they are sung. */
  negatives(D) {
    const { W, H, r, P, words } = D, high = H * .56, wide = H * .86, step = wide + H * .045, groups = [], n0 = Math.floor(r() * 20) + 2, seeds = r() * 1e6; D.ground = P.dark; let long = 99;
    words.forEach((w, i) => { if (long + w.text.length > 13 || groups.at(-1)?.length > 2) { groups.push([]); long = 0; } groups.at(-1).push(i); long += w.text.length; }); const n = groups.length;
    groups.forEach((list, k) => { const set = rowsIn(list.map(i => words[i]), 'hand', { w: wide * .8, h: high * .58 }, { gap: .3, most: 3, tall: .55 }), mid = W / 2 + k * step; for (const q of set.rows) for (const w of q.ws) w.i += list[0]; D.centre(set, .47, P.dark, D.pick(c => contrast(c, '#f4f3ee') > 3.4) ?? P.dark, '#f4f3ee', mid / W); });
    const [strip, s] = D.moved(-1.5 * step + W / 2, H * .5 - high * .72, (n + 2) * step, high * 1.44, t => { let at = 0; for (let k = 1; k < n; k++) { const to = words[groups[k][0]].at - .08, room = to - words[groups[k][0] - 1].at; at += smooth(part(t, to - clamp(room, .12, .5), clamp(room, .12, .5))); } return -at * step; }); D.frame = [wide, high, 0];
    const film = (g, x, y, count, pictures) => { const q = random(seeds); g.fillStyle = '#0b0b0b'; g.fillRect(x, y - high * .22, count * step, high * 1.44); g.fillStyle = '#26262a'; for (let i = 0; i < count * 8; i++) for (const b of [-.17, 1.1]) { g.beginPath(); g.roundRect(x + (i + .3) * step / 8, y + b * high, step * .055, high * .065, high * .015); g.fill(); } g.fillStyle = '#d9d7cd'; g.font = `600 ${high * .055}px "Segoe UI",sans-serif`; for (let i = 0; i < count * 2; i++) g.fillText(`\u25b8 ${n0 + (i >> 1)}${i % 2 ? 'A' : ''}`, x + (i + .35) * step / 2, y + high * 1.075); for (let i = 0; i < count; i++) pictures(g, x + i * step + (step - wide) / 2, y, i, q); };
    return (g, image) => { D.fill(g, '#050505'); for (const y of [-.52, 1.02]) film(g, -step * (.3 + r() * .5), H * y - high * .1, 4, (g, x, y) => { g.fillStyle = '#e4e3dc'; g.fillRect(x, y, wide, high); arrow(g, x + wide * .6, y + high * (.2 + .6 * r()), wide * .2, r() < .5 ? 0 : Math.PI, P.dark); });
      film(s, 0, high * .22, n + 2, (g, x, y, i, q) => { const k = i - 1; if (image && (k < 0 || k >= n)) g.drawImage(image, x, y, wide, high); else { g.fillStyle = '#f4f3ee'; g.fillRect(x, y, wide, high); } for (let j = 0; j < 7; j++) { g.fillStyle = '#00000014'; g.fillRect(x, y + high * q(), wide * q(), 1.5); } if (k >= 0 && k < n - 1) arrow(g, x + wide * .7, y + high * .86, wide * .2, (q() - .5) * .2, P.dark); if (k >= 0 && k < n && q() < .6) { g.fillStyle = D.P.cut[0]; g.globalAlpha = .85; g.fillRect(x + wide * .06, y + high * .8, wide * .13, high * .1); g.globalAlpha = 1; } }); };
  },
  /** A wall in the street: scribbles, a poster pasted on it, the words on black and white labels. */
  wall(D) {
    const { W, H, r, P, words } = D, back = blend('#a9aaa5', P.table, P.copied ? 0 : .16), side = r() < .5 ? 1 : -1, w = W * .52, h = H * .72, turn = (r() - .5) * .09, labels = (D.ground = back, pasted(D, rowsIn(words, 'press', { w: W * .66, h: H * .6 }, { gap: .62, tall: .42 }), W * (.5 - side * .1), H * .52, q => q.i === D.lead ? D.hot ??= D.pick(c => contrast(c, back) > 1.5) ?? P.dark : r() < .6 ? P.dark : P.light)); D.frame = [w, h, 0];
    return (g, image) => { D.fill(g, back); for (let i = 0; i < 26; i++) { const x = W * r(), y = H * r(), R = H * (.1 + .3 * r()), f = g.createRadialGradient(x, y, 0, x, y, R); f.addColorStop(0, i % 2 ? '#ffffff20' : '#00000020'); f.addColorStop(1, '#0000'); g.fillStyle = f; g.fillRect(x - R, y - R, 2 * R, 2 * R); }
      g.lineCap = 'round'; for (let i = 0; i < 9; i++) { let x = W * r(), y = H * r(), a = r() * 6; g.strokeStyle = i % 3 ? '#1b1b1bb0' : P.cut[0]; g.lineWidth = H * (.003 + .005 * r()); g.beginPath(); g.moveTo(x, y); for (let k = 0; k < 7; k++) { a += (r() - .3) * 2.4; const l = H * (.05 + .07 * r()); g.quadraticCurveTo(x + Math.cos(a) * l, y + Math.sin(a) * l, x += Math.cos(a + .8) * l * 1.2, y += Math.sin(a + .8) * l); } g.stroke(); }
      for (const [dx, dy, t, c] of [[-.05, .05, -.05, P.light], [0, 0, 0, P.light]]) { g.save(); g.translate(W * (.5 + side * .2) + W * dx * side, H * (.5 + dy)); g.rotate(turn + t); lay(g, [...torn(-w * .53, -h * .54, w * .53, -h * .54, r, H * .006), ...torn(w * .53, h * .54, -w * .53, h * .54, r, H * .014)], c); if (!dx) D.print(g, image, -w / 2, -h / 2, w, h); g.restore(); } labels(g); };
  },
  /** A grey copy of the photo with a few fields in colour, the words on labels. */
  patches(D) {
    const { W, H, r, P, words } = D; D.ground = P.light; const labels = pasted(D, rowsIn(words, r() < .5 ? 'press' : 'slab', { w: W * .74, h: H * .62 }, { gap: .62, tall: .44 }), W * .5, H * .54, q => q.i === D.lead || r() < .4 ? P.light : P.dark), hot = P.cut.filter(c => lum(c) > .12); D.frame = [W * 1.1, H * 1.1, 0, P.light, Array.from({ length: 4 }, (_, i) => { const x = .06 + .22 * i + .06 * r(), y = r() < .5 ? .07 + .1 * r() : .56 + .12 * r(); return [x, y, x + .1 + .1 * r(), y + .17 + .16 * r(), P.copied ? P.cut[0] : hot[Math.floor(r() * hot.length)] ?? P.cut[0]]; })];
    return (g, image) => { D.print(g, image, -W * .05, -H * .05, W * 1.1, H * 1.1); g.strokeStyle = P.dark; g.lineWidth = H * .0025; for (let i = 0; i < 4; i++) { const x = W * r(), y = H * r(); g.beginPath(); g.moveTo(x - H * .03, y); g.lineTo(x + H * .03, y); g.moveTo(x, y - H * .03); g.lineTo(x, y + H * .03); g.stroke(); } labels(g); D.strip(g, W * .05, H * .06, r); };
  },
  /** A kaleidoscope: slices of the photo in a ring that turns, the words on labels in the middle. */
  kaleidoscope(D) {
    const { W, H, r, P, words } = D, back = blend(P.light, P.cut[1], .35), R = H * .74, n = 12; D.ground = back; D.frame = [R, R, 0]; const [, s] = D.spun(W / 2, H / 2, R, 5 * (r() < .5 ? 1 : -1), .7); D.top = pasted(D, rowsIn(words, 'broad', { w: W * .5, h: H * .46 }, { gap: .62, tall: .5 }), W / 2, H / 2, q => q.i === D.lead ? P.light : r() < .7 ? P.dark : P.light);
    return (g, image) => { D.fill(g, back); if (!image) return; for (let i = 0; i < n; i++) { const a = Math.PI / n; s.save(); s.translate(R, R); s.rotate(i * 2 * a); if (i % 2) s.scale(1, -1); s.beginPath(); s.moveTo(R * .2, 0); s.lineTo(R * .92 * Math.cos(a * .86), -R * .92 * Math.sin(a * .86)); s.lineTo(R * .98, 0); s.lineTo(R * .92 * Math.cos(a * .86), R * .92 * Math.sin(a * .86)); s.closePath(); s.save(); s.shadowColor = '#0008'; s.shadowBlur = H * .012; s.fillStyle = P.light; s.fill(); s.restore(); s.clip(); s.drawImage(image, 0, -R * .5, R, R); s.restore(); } };
  },
  /** A page of a comic: its panels open as their words are sung, in balloons, captions and one large line. */
  panels(D) {
    const { W, H, r, P, words } = D, gutter = D.pick(c => lum(c) < .3) ?? P.dark, paper = blend(P.light, '#c9ad82', .3), ink = P.dark, hot = D.pick(c => contrast(c, paper) > 3) ?? ink, note = P.cut.filter(c => lum(c) > .42 && c !== hot)[0] ?? P.light, groups = [], rows = [], m = H * .035, gap = H * .022; D.ground = gutter; let long = 99;
    words.forEach((w, i) => { const g = groups.at(-1); if (long + w.text.length > 14 || g?.length > 2 || i === D.lead && g?.length > 1) { groups.push([]); long = 0; } groups.at(-1).push(i); long += w.text.length; });
    for (let k = 0; k < groups.length; k++) { const main = q => q?.includes(D.lead); if (main(groups[k])) rows.push([groups[k]]); else if (groups[k + 1] && !main(groups[k + 1])) rows.push([groups[k], groups[++k]]); else rows.push(r() < .5 ? [groups[k], null] : [null, groups[k]]); } if (rows.length === 1) rows.push([null, null]);
    const high = (H - 2 * m - gap * (rows.length - 1)) / rows.length, panels = []; let kind = Math.floor(r() * 3), before = 0; D.shaded = new Set();
    rows.forEach((row, j) => { const cut = row.length > 1 ? .38 + .24 * r() : 1; row.forEach((list, k) => { const x0 = m + (k ? (W - 2 * m) * cut + gap / 2 : 0), w = row.length > 1 ? (W - 2 * m) * (k ? 1 - cut : cut) - gap / 2 : W - 2 * m, x = D.rtl ? W - x0 - w : x0, y = m + j * (high + gap), how = !list ? 'picture' : list.includes(D.lead) ? 'large' : ['balloon', 'caption', 'burst'][kind++ % 3], at = list ? words[list[0]].at : before + .25; if (list) before = words[list.at(-1)].at; panels.push({ x, y, w, how, at, tint: how === 'large' ? paper : blend(paper, P.cut[Math.floor(r() * 6)], how === 'picture' ? .5 : .22) }); const q = panels.at(-1); if (!list) return;
      const box = { large: [.9, .74], balloon: [.62, .42], caption: [.76, .4], burst: [.6, .44] }[how], set = rowsIn(list.map(i => words[i]), how === 'large' || how === 'burst' ? 'round' : 'hand', { w: w * box[0], h: high * box[1] }, { gap: .22, most: 3, tall: .9 }), back = how === 'large' ? paper : how === 'caption' ? note : P.light; for (const u of set.rows) for (const v of u.ws) { v.i += list[0]; if (how === 'large') D.shaded.add(v.i); }
      q.wide = Math.max(...set.rows.map(u => u.wide * u.size)); q.tall = set.height; const middle = how === 'balloon' ? .44 : .5; q.middle = middle; D.centre(set, (y + high * middle) / H, how === 'large' ? hot : ink, undefined, back, (x + w / 2) / W); }); });
    D.shade = [ink, .06]; const own = panels.find(q => q.how === 'picture'); if (own) D.frame = [own.w, high, 0]; for (const q of panels) q.g = D.opened(q.x, q.y, q.w, high, q.at, panels.indexOf(q));
    return (g, image) => { D.fill(g, gutter); for (let i = 0; i < 90; i++) { g.fillStyle = i % 2 ? '#00000030' : '#ffffff20'; g.fillRect(W * r(), H * r(), 2, 2); } for (const q of panels) { g.fillStyle = blend(gutter, q.how === 'large' ? paper : P.light, .5); g.fillRect(q.x, q.y, q.w, high);
        const f = q.g, X = q.w / 2, Y = high * (q.middle ?? .5), u = H * .006; f.fillStyle = q.tint; f.fillRect(0, 0, q.w, high); if (q === own && image) f.drawImage(image, 0, 0, q.w, high); else if (q.how === 'picture') { f.fillStyle = blend(q.tint, ink, .14); for (let i = 0; i < 24; i++) { const a = i / 24 * TAU; f.beginPath(); f.moveTo(X, Y); f.lineTo(X + Math.cos(a) * W, Y + Math.sin(a) * W); f.lineTo(X + Math.cos(a + .13) * W, Y + Math.sin(a + .13) * W); f.fill(); } lay(f, placed(Cuts[['star', 'heart', 'bolt', 'flower', 'moon'][Math.floor(r() * 5)]](r), X, Y, high * .34, -.1), hot, 1.6); }
        if (q.how === 'burst') { f.fillStyle = ink; for (let i = 0; i < 26; i++) { const a = i / 26 * TAU + r() * .1, l = .62 + .1 * r(); f.beginPath(); f.moveTo(X + Math.cos(a) * X * l * 1.3, Y + Math.sin(a) * high * l); f.lineTo(X + Math.cos(a) * W, Y + Math.sin(a) * W); f.lineTo(X + Math.cos(a + .035) * W, Y + Math.sin(a + .035) * W); f.fill(); } }
        if (q.wide && q.how !== 'large') { const a = q.wide * .5 + high * .1, b = q.tall * .5 + high * .1; f.beginPath(); if (q.how === 'caption') f.rect(X - a, Y - b, 2 * a, 2 * b); else if (q.how === 'burst') placed(polar(28, i => i % 2 ? 1.18 : 1.5 + .2 * r()), X, Y, b, 0, a / b).forEach(([x, y], i) => f[i ? 'lineTo' : 'moveTo'](x, y)); else { f.roundRect(X - a, Y - b, 2 * a, 2 * b, b * .8); } f.closePath(); f.lineJoin = 'round'; f.fillStyle = q.how === 'caption' ? note : P.light; f.strokeStyle = ink; f.lineWidth = u * 1.5; if (q.how === 'balloon') { f.stroke(); f.fill(); f.beginPath(); f.moveTo(X + a * .1, Y + b - u); f.lineTo(X - a * .12, Math.min(high * .97, Y + b * 1.5)); f.lineTo(X + a * .3, Y + b - u); f.stroke(); f.fill(); } else { f.fill(); f.stroke(); } }
        if (q.how === 'large') { f.strokeStyle = ink; f.lineWidth = u * .7; for (const e of [-1, 1]) for (let i = 0; i < 7; i++) { const x = X + e * (q.w * .5 - u * (3 + i * 2.6)); f.globalAlpha = .5; f.beginPath(); f.moveTo(x, high); f.lineTo(x + u * 2, high * (.8 + .02 * i)); f.stroke(); } f.globalAlpha = 1; } f.strokeStyle = ink; f.lineWidth = u * 2; f.strokeRect(0, 0, q.w, high); } };
  },
  /** Lettering of the seventies: every word in a face of its own, some in a pill, on an oval, a cloud or under a rainbow. */
  lettering(D) {
    const { W, H, r, P, words } = D, soft = P.cut.filter(c => lum(c) > .2), sky = (soft.length ? soft : P.cut)[Math.floor(r() * (soft.length || 6))]; D.ground = sky; D.used.add(sky); const kind = ['oval', 'cloud', 'rainbow'][Math.floor(r() * 3)], night = r() < .35, plate = night ? P.dark : r() < .5 ? P.light : D.pick(c => lum(c) > .4) ?? P.light, ink = D.on(plate), faces = new Map(), pills = new Set(), hot = P.cut.filter(c => c !== sky && contrast(c, plate) > (night ? 4.5 : 3))[0] ?? ink;
    words.forEach((w, i) => { const small = [...w.text].length < 4; faces.set(i, i === D.lead ? ['round', 'slab', 'soft'][Math.floor(r() * 3)] : small ? ['soft', 'hand'][Math.floor(r() * 2)] : ['press', 'soft', 'broad', 'press'][Math.floor(r() * 4)]); if (i !== D.lead && r() < .34 && !pills.has(i - 1)) pills.add(i); });
    const across = kind === 'oval' ? [.6, .56] : [.76, .6], set = rowsIn(words, (w, i) => faces.get(i), { w: W * across[0], h: H * across[1] }, { gap: .34, most: 4, least: words.length > 3 ? 2 : 1, tall: .66 }), middle = kind === 'cloud' ? .46 : .5, boxes = []; let y = H * middle - (set.height - set.rows.at(-1).size * (set.rows.at(-1).up + set.rows.at(-1).down) * set.gap) / 2, wide = 0;
    for (const q of set.rows) { const space = (q.wide - q.ws.reduce((a, w) => a + w.w, 0)) / Math.max(1, q.ws.length - 1), h = q.size * (q.up + q.down); let x = W / 2 - q.wide * q.size / 2 + (r() - .5) * W * .03; wide = Math.max(wide, q.wide * q.size); for (const w of D.rtl ? [...q.ws].reverse() : q.ws) { const pill = pills.has(w.i), back = pill ? ink : plate, own = w.i === D.lead, turn = (r() - .5) * 4; if (pill) boxes.push([x - q.size * .13, y - h * .14, w.w * q.size + q.size * .26, h * 1.28, turn]); D.word(w, x, y + q.up * q.size, q.size, 0, own ? hot : pill ? plate : ink, back, turn, ['soft', 'hand'].includes(faces.get(w.i)) ? -9 : 0); x += (w.w + space) * q.size; } y += h * (1 + set.gap); }
    const A = Math.max(wide * .5 + H * .2, H * .62), B = Math.max(set.height * .5 + H * .17, H * .34), bloom = (x, y, R, c, d) => D.turning(x, y, R, (r() < .5 ? -1 : 1) * 9, (g, Q) => { lay(g, placed(Cuts.flower(), Q, Q, Q * .9), c); g.strokeStyle = P.dark; g.lineWidth = Q * .05; g.beginPath(); placed(Cuts.flower(), Q, Q, Q * .9).forEach(([a, b], i) => g[i ? 'lineTo' : 'moveTo'](a, b)); g.closePath(); g.stroke(); lay(g, placed(Cuts.disc(r), Q, Q, Q * .3), d, .4); }, .75); const flowers = P.cut.filter(c => c !== sky);
    for (const [x, y] of [[-1, -1], [1, -.8], [.92, 1], [-.95, .9]].filter(() => r() < .72)) bloom(W / 2 + x * Math.min(A * .94, W * .45), H * middle + y * Math.min(B * .92, H * .42), H * (.05 + .06 * r()), flowers[Math.floor(r() * flowers.length)], flowers[Math.floor(r() * flowers.length)]);
    return g => { D.fill(g, sky); const X = W / 2, Y = H * middle, round = (a, b) => polar(80, () => 1).map(([x, y]) => [X + x * a, Y + y * b]), line = (p, w) => { g.beginPath(); p.forEach(([a, b], i) => g[i ? 'lineTo' : 'moveTo'](a, b)); g.closePath(); g.lineWidth = w; g.stroke(); }; g.strokeStyle = P.dark;
      if (kind === 'rainbow') { const c = flowers, side = r() < .5 ? -1 : 1; for (let i = 0; i < 5; i++) lay(g, placed(polar(70, () => 1), X + side * W * .3, H * 1.12, H * (1.12 - i * .13)), i === 4 ? sky : c[i % c.length], .5); }
      if (kind === 'cloud') { const puff = (x, y, s, c) => { for (const [a, b, q] of [[-1.5, .3, .7], [-.7, -.15, 1], [.3, -.35, 1.2], [1.2, .1, .85], [1.9, .45, .55]]) lay(g, placed(polar(40, () => 1), x + a * s, y + b * s, q * s), c, .3); g.fillStyle = c; g.fillRect(x - 2 * s, y + s * .3, 4.3 * s, s * 3); }; for (const [x, y, s] of [[.1, .92, .13], [.5, 1.02, .15], [.9, .9, .14]]) puff(W * x, H * y, H * s, x === .5 ? P.light : blend(P.light, sky, .3)); }
      if (kind !== 'oval') lay(g, [...torn(X - A, Y - B, X + A, Y - B, r, H * .004), ...torn(X + A, Y + B, X - A, Y + B, r, H * .004)].map(([x, y]) => [x + (y - Y) * -.08, y]), plate, 1.4); else { lay(g, round(A * 1.05, B * 1.12), blend(plate, P.dark, night ? 0 : .06), 1.6); lay(g, round(A, B * 1.06), plate, .5); g.setLineDash([H * .014, H * .012]); line(round(A * 1.13, B * 1.24), H * .003); g.setLineDash([H * .05, H * .02]); line(round(A * 1.2, B * 1.33), H * .002); g.setLineDash([]); g.strokeStyle = ink; line(round(A * .965, B * 1.01), H * .002); }
      for (let i = 0; i < 9; i++) { const x = W * r(), y = H * r(), R = H * (.012 + .018 * r()); if (Math.abs(x - X) < A && Math.abs(y - Y) < B * 1.05) continue; g.fillStyle = i % 2 ? P.dark : P.light; g.beginPath(); placed(polar(8, k => k % 2 ? .22 : 1), x, y, R).forEach(([a, b], k) => g[k ? 'lineTo' : 'moveTo'](a, b)); g.fill(); }
      for (const [x, y, w, h, turn] of boxes) { g.save(); g.translate(x + w / 2, y + h / 2); g.rotate(turn * Math.PI / 180); g.fillStyle = ink; g.beginPath(); g.roundRect(-w / 2, -h / 2, w, h, h * .45); g.fill(); g.restore(); } };
  },
  /** Only the photo, for the breaks. */
  picture(D) { const { W, H, r } = D; D.ground = D.P.light; D.frame = [W * .93, H * .9, 0]; return (g, image) => { D.fill(g, D.P.light); D.print(g, image, W * .035, H * .05, W * .93, H * .9); D.strip(g, W * .04, H * .06, r); D.strip(g, W * .96, H * .06, r); }; },
  /** The title: a record half out of its sleeve. */
  record(D) {
    const { W, H, r, P, words } = D, ground = D.pick(() => true), ink = D.on(ground), label = D.pick(c => c !== ground); D.ground = ground; const set = rowsIn(words, 'slab', { w: W * .44, h: H * .5 }, { gap: .16, tall: .5 }); D.centre(set, .45, ink, undefined, ground, .28);
    if (D.artist) { const s = sized(D.artist, 'press'), size = Math.min(W * .4 / s.w, H * .055); D.word({ ...s, i: 0, word: { ...words[0], at: words[0].at + .35 } }, W * .28 - s.w * size / 2, H * .45 + set.height / 2 + H * .06 + s.up * size, size, 'press', ink, ground); }
    D.top = g => lay(g, placed([[-1, -1], [1, -.98], [.99, 1], [-1, .99]], W * .97, H * .5, H * .4, .03), label); D.turning(W * .73, H * .5, H * .4, 70, (g, R) => { lay(g, placed(polar(40, () => .96), R, R, R), '#191619'); g.strokeStyle = '#3a3438'; g.lineWidth = R * .022; for (let k = 0; k < 6; k++) { g.beginPath(); placed(polar(40, () => 1), R, R, R * (.88 - k * .085)).forEach(([x, y], i) => g[i ? 'lineTo' : 'moveTo'](x, y)); g.closePath(); g.stroke(); } lay(g, placed(Cuts.disc(r), R, R, R * .34), label, .5); g.fillStyle = P.light; g.fillRect(R * .74, R * .93, R * .12, R * .07); g.beginPath(); g.arc(R, R, R * .05, 0, 7); g.fill(); }, 1);
    return g => { D.fill(g, ground); D.litter(g, 7, [.02, .5]); };
  },
};
/** Small things of cut paper on the table. */
function scrap(g, S, r, P) {
  const names = ['star', 'burst', 'flower', 'heart', 'leaf', 'bolt', 'moon', 'bird', 'drop', 'strip', 'note', 'disc', 'tape', 'eyeglass'], name = names[Math.floor(r() * names.length)], c = P.cut[Math.floor(r() * 6)], d = P.cut[Math.floor(r() * 6)], m = S / 2, R = S * .43;
  if (name === 'note') { lay(g, [[m - R * .12, m - R * .9], [m + R * .75, m - R * .7], [m + R * .75, m - R * .34], [m + R * .06, m - R * .5], [m + R * .06, m + R * .5], [m - R * .12, m + R * .5]], c); lay(g, placed(Cuts.disc(r), m - R * .22, m + R * .5, R * .34, 0, 1.15), c); }
  else if (name === 'tape') { lay(g, placed([[-1, -.62], [1, -.62], [1, .62], [-1, .62]], m, m, R), c); lay(g, placed([[-.8, -.42], [.8, -.42], [.8, .16], [-.8, .16]], m, m, R), P.light, .4); for (const x of [-.4, .4]) lay(g, placed(Cuts.disc(r), m + x * R, m - R * .1, R * .18), P.dark, .3); lay(g, placed([[-.5, .62], [-.4, .34], [.4, .34], [.5, .62]], m, m, R), d, .3); }
  else if (name === 'eyeglass') { for (const x of [-.48, .48]) { lay(g, placed(Cuts.disc(r), m + x * R, m, R * .46), P.dark); lay(g, placed(Cuts.disc(r), m + x * R, m, R * .34), d, .3); } lay(g, [[m - R * .12, m - R * .1], [m + R * .12, m - R * .1], [m + R * .12, m], [m - R * .12, m]], P.dark, .3); }
  else { lay(g, placed(Cuts[name](r), m, m, R), c); if (name === 'flower') lay(g, placed(Cuts.disc(r), m, m, R * .28), d, .6); if (name === 'burst') lay(g, placed(Cuts.star(r), m, m, R * .5), d, .6); if (name === 'disc') for (const k of [.72, .46, .2]) lay(g, placed(Cuts.disc(r), m, m, R * k), k === .46 ? c : d, .5); if (name === 'strip') { g.save(); g.clip(); g.fillStyle = d; for (let i = -4; i < 5; i++) { g.beginPath(); g.moveTo(m + i * R * .3, 0); g.lineTo(m + i * R * .3 + R * .15, 0); g.lineTo(m + i * R * .3 - R * .25, S); g.lineTo(m + i * R * .3 - R * .4, S); g.fill(); } g.restore(); } }
}

/** Light ways to ink a word; the main one of a line has an effect of its own. */
const Inked = ['inked along', 'pressed on', 'slides out of a fold', 'pasted on', 'rolled on with ink'];

/** The looks and their posters, each after another kind of lyric edit, and where they feel at home: from sad (-1) to happy (1), from quiet (0) to
    lively (1). A third part: what they are about. */
const Looks = {
  posters: { at: [.05, .25], blocks: [.3, .7], dots: [.4, .85], wood: [-.1, .4], sun: [.8, .4, /sun|morning|summer|light|field/], labels: [.1, .7], waves: [-.2, .05, /sea|ocean|wave|river|lake|water|beach|moon|star|night|sky|mountain|wind|boat/], rings: [.3, .6], bands: [.2, .5], photo: [-.1, .2], billboard: [-.3, .45] },
  copies: { at: [-.75, .5], negatives: [-.6, .15, /night|dream|train|road|darkness|autumn/], wall: [-.4, .7, /city|street|house|home/], patches: [-.5, .4], kaleidoscope: [-.1, .8, /dance|party|music|star/] },
  comics: { at: [.2, 1], panels: [.1, .7], comic: [.3, 1, /fire|thunder|lightning|storm|party/] }, seventies: { at: [.8, .4], lettering: [.7, .35, /love|flower|summer|dream|heart|kiss|spring|butterfly|rainbow/], bubble: [.6, .8] },
};
const Happy = /^(sun|sunrise|morning|summer|spring|garden|flower|rose|butterfly|sunflower|rainbow|light|balloon|beach|island|dance|party|music|song|love|kiss|heart|star|dream|flight|field|bird)$/, Sad = /^(rain|umbrella|storm|thunder|lightning|tear|crying|snow|winter|ice|night|darkness|autumn|leaf|desert|dust|window|candle|sleep)$/, Lively = /^(dance|party|music|fire|flame|storm|thunder|lightning|car|city)$/;
const nearness = ([a, b], [x, y]) => Math.exp(-((a - x) ** 2 * 1.5 + (b - y) ** 2 * 3));
/** How a song feels: from what its lines name (known in every language), how fast it is sung, and its cover. Its sound isn't heard. */
function moodOf(song, shots) {
  const count = s => s.count || (song.lines[s.line]?.text ?? '').split(/\s+/).filter(Boolean).length, sung = shots.filter(s => s.line >= 0), names = sung.flatMap(s => s.names ?? []), good = names.filter(n => Happy.test(n)).length, bad = names.filter(n => Sad.test(n)).length, some = Math.min(1, (good + bad) / 4), fast = sung.length ? sung.reduce((a, s) => a + count(s), 0) / Math.max(1, sung.reduce((a, s) => a + Math.min(s.until - s.at, count(s) * .9 + .5), 0)) : 1.4;
  const hue = song.colors.plain ? null : hueOf(song.colors.hot), cover = song.colors.plain ? 0 : hue === null ? -.4 : hue < 75 || hue > 320 ? .25 : hue > 190 && hue < 280 ? -.2 : .05, lively = names.filter(n => Lively.test(n)).length / Math.max(6, names.length);
  return [clamp((good + bad ? (good - bad) / (good + bad) : 0) * .8 * some + cover + .1 * (clamp((fast - 1) / 2.4) - .4), -1, 1), clamp((fast - 1) / 2.4 + .5 * lively)];
}

class Collage {
  constructor(root) { this.root = root; this.top = add(root, 'top'); this.items = []; this.built = new Map(); }
  clear() { for (const i of [...this.built.keys()]) this.drop(i); }
  load(song) {
    this.clear(); this.song = song; this.items = []; if (song.style !== 'Collage') { document.body.classList.remove('collage'); return; } document.body.classList.add('collage');
    const { shots, scenes } = song.montage, hue = song.colors.plain ? null : hueOf(song.colors.hot), first = random((shots[0]?.seed ?? 1) ^ 0x71c), away = c => { const d = Math.abs((hueOf(c) ?? 0) - hue); return Math.min(d, 360 - d); };
    const mood_ = moodOf(song, shots), colored = Papers.filter(p => !p.copied), copied = Papers.filter(p => p.copied), felt = list => list.map(p => [nearness(p.mood, mood_) + .25 * first(), p]).sort((a, b) => b[0] - a[0])[0][1];
    this.P = song.colors.plain ? felt(Papers) : hue === null ? felt(copied) : mood_[0] < -.5 ? copied.sort((a, b) => away(a.cut[0]) - away(b.cut[0]))[0] : felt(colored.sort((a, b) => away(a.table) - away(b.table)).slice(0, 2)); // the cover's colours lead; without one, or for a sad song, the mood does
    this.root.style.backgroundColor = this.P.table; // one of the two nearest to the cover
    const known = new Map(), recent = [], turns = {}, mood = this.mood = moodOf(song, shots), spots = [], light = Inked.map(n => Effects.find(E => E.name === n)); let pictured = '', x = 0, y = 0, way = first() * TAU;
    for (const shot of shots) {
      const r = random(shot.seed ^ 0x3c1), line = song.lines[shot.line], n = this.items.length, before = this.items[n - 1], scene = last(scenes, shot.at + .01), photo = pictures.files?.get(scene), has = photo && pictures.images[photo.file] ? photo : null, words = shot.layout === 'Title' ? `${song.title}`.replace(/\s*[([].*?[)\]]/g, '').split(/\s+/).filter(Boolean).slice(0, 9).map(text => ({ text, at: shot.at + .25, whole: true })) : shot.line >= 0 ? wordsOf(shot) : [];
      if (shot.line >= 0 && !words.length || n && !this.items[n - 1].rest && shot.layout !== 'Title' && !words.length && shot.until - shot.at < 2.6) continue; const rest = shot.layout === 'Empty' || !words.length, key = `${line?.text}/${shot.from}`, names = shot.names ?? [];
      let design = shot.layout === 'Title' && words.length ? 'record' : rest ? 'picture' : known.get(key); if (rest && (!has || pictured === photo.file)) design = ['sun', 'blocks', 'waves'].filter(d => d !== before?.design)[Math.floor(r() * 2)]; if (rest && design === 'picture') pictured = photo.file; // the same photo twice running would look stuck
      if (!design) { // by the song's mood, moved a little by this line's; the looks take turns in proportion, and no poster comes again soon
        const count = words.length, timed = !words[0].whole && (words.at(-1).at - words[0].at) / count > .24, few = { rings: 4, comic: 5, kaleidoscope: 5, dots: 7, billboard: 7, patches: 7, wall: 8, labels: 8, lettering: 8 }, many = { bands: 2, wood: 2, blocks: 2, lettering: 2, panels: 3, negatives: 3 };
        const fits = d => d !== 'at' && count <= (few[d] ?? 99) && count >= (many[d] ?? 1) && (has || !['photo', 'billboard', 'wall', 'patches', 'kaleidoscope'].includes(d)) && (timed || d !== 'negatives') && !recent.slice(-2).includes(d), own = names.reduce((a, n) => a + (Happy.test(n) ? 1 : Sad.test(n) ? -1 : 0), 0) / Math.max(1, names.length), here = [clamp(mood[0] * .75 + own * .35, -1, 1), clamp(mood[1] * .75 + .25 * soul.strength(shot.at) + .1 * (soul.strength(shot.at) - .5))];
        for (const [k, v] of Object.entries(Looks)) turns[k] = (turns[k] ?? 0) + nearness(v.at, here) ** 1.4; const sorted = Object.keys(Looks).map(k => [turns[k] + .25 * r(), k]).sort((a, b) => b[0] - a[0]).map(v => v[1]), look = sorted.find(k => Object.keys(Looks[k]).some(fits)) ?? 'posters'; turns[look] -= Object.values(Looks).reduce((a, v) => a + nearness(v.at, here) ** 1.4, 0);
        design = Object.entries(Looks[look]).filter(([d]) => fits(d)).map(([d, v]) => { const ago = recent.lastIndexOf(d); return [nearness(v, here) + (v[2] && names.some(n => v[2].test(n)) ? .8 : 0) + .3 * r() - (ago < 0 ? 0 : Math.max(0, 1.6 - .25 * (recent.length - 1 - ago))), d]; }).sort((a, b) => b[0] - a[0])[0]?.[1] ?? 'labels'; known.set(key, design);
      }
      if (!rest) recent.push(design);
      const start = words[0]?.at ?? shot.at, land = n === 0 ? -1 : rest ? shot.at + 1.2 : start + .06, done = before ? before.rest ? shot.at - .1 : Math.min((syllables(before.words.at(-1))?.at(-1).at ?? before.words.at(-1).at) + .35, shot.at) : 0, leave = n === 0 ? -1 : Math.max(before.land, rest ? shot.at - .15 : Math.max(land - (before.rest ? 1.5 : 1.05), Math.min(done, land - .42)));
      const quick = land - leave < .5, how = n === 0 ? 'none' : song.calm ? 'fade' : rest || before.rest ? 'fly' : { Through: 'hole', Cut: 'rip', Punch: 'laid' }[shot.enter] ?? 'fly', on = how !== 'fly' && how !== 'none'; let turn = before?.turn ?? 0;
      if (how === 'fly') { // to a free place on the table, not far
        for (let k = 0; k < 24; k++) { const a = way + (r() - .5) * (1.4 + k * .25), far = (quick ? 1.2 : 1.35 + .45 * r()) + k * .05, X = x + Math.cos(a) * far, Y = y + Math.sin(a) * far * 1.12; if (k < 23 && spots.slice(-14).some(([u, v]) => Math.abs(u - X) < 1.14 && Math.abs(v - Y) < 1.18)) continue; way = a; x = X; y = Y; break; } turn = (r() - .5) * 34;
      }
      if (!on) spots.push([x, y]);
      this.items.push({ n, shot, words, rest, design, photo: has, scene, names, x, y, turn, leave, land, how, on, start, light: light[Math.floor(r() * light.length)], until: shot.until });
    }
  }

  // ---- building one sheet, with what lies around it
  build(i) {
    if (this.built.has(i)) return this.built.get(i); const it = this.items[i], P = this.P, song = this.song, W = innerWidth, H = innerHeight, seed = it.shot.seed ^ 0x9e3, M = .035, made = { it, around: [], moves: [], acts: [], todo: [] }; let from = random(seed), pieces = 0; const r = () => from(); this.built.set(i, made);
    // Each piece of paper is drawn in a frame of its own, with its own random numbers, so the order doesn't matter: all at once cost 100-180 ms.
    const later = (draw, own = ++pieces) => made.todo.push(() => { const before = from; from = random(seed + own * 7919); draw(); from = before; });
    const sheet = made.sheet = add(this.top, 'sheet'); sheet.style.cssText = `width:${W * (1 + 2 * M)}px;height:${H * (1 + 2 * M)}px;left:${-W * M}px;top:${-H * M}px;z-index:${i + 1}`; const text = document.createElement('div'); text.className = 'text'; text.style.cssText = `left:${W * M}px;top:${H * M}px;width:${W}px;height:${H}px`;
    const cast_ = effects.get(it.shot), late = [], paper = (w, h, k) => { const c = document.createElement('canvas'); c.width = Math.ceil(w * k); c.height = Math.ceil(h * k); const g = c.getContext('2d', { willReadFrequently: true }); g.scale(k, k); c.style.width = w + 'px'; c.style.height = h + 'px'; return [c, g]; }; // drawn by the CPU: the GPU would keep every photo
    const D = { W, H, r, P, words: it.words, names: it.names, photo: it.photo, artist: song.artist, lead: clamp((it.shot.lead ?? 0) - it.shot.from, 0, Math.max(0, it.words.length - 1)), used: new Set(), rtl: back2front(it.words.map(w => w.text).join(' ')), dim: null, turn: 0,
      pick: ok => { const list = P.cut.filter(c => !D.used.has(c) && ok(c)); if (!list.length) return P.cut.filter(ok)[0]; const c = list[Math.floor(r() * list.length)]; D.used.add(c); return c; },
      on: (back, colourful) => { const c = colourful && P.cut.filter(c => contrast(c, back) > 4.5)[0]; return c || (contrast(P.light, back) >= contrast(P.dark, back) ? P.light : P.dark); },
      fill: (g, c) => { g.fillStyle = c; g.fillRect(-W * .1, -H * .1, W * 1.2, H * 1.2); },
      centre: (set, at, ink, lead, back, mid = .5) => { set.at = []; if (!set.rows.length) return; let y = H * at - (set.height - (set.rows.at(-1).size * (set.rows.at(-1).up + set.rows.at(-1).down) * set.gap)) / 2; set.rows.forEach((q, k) => { set.at.push({ top: y }); D.row(q, W * mid - q.wide * q.size / 2, y + q.up * q.size, 0, typeof ink === 'function' ? ink(k) : ink ?? D.on(back ?? D.ground, true), lead, back); y += q.size * (q.up + q.down) * (1 + set.gap); }); },
      row: (q, x, base, _, ink, lead, back) => { const space = (q.wide - q.ws.reduce((a, w) => a + w.w, 0)) / Math.max(1, q.ws.length - 1); for (const w of D.rtl ? [...q.ws].reverse() : q.ws) { D.word(w, x, base, q.size, 0, w.i === D.lead && lead ? lead : ink, back); x += (w.w + space) * q.size; } },
      word: (w, x, base, size, _, ink, back, turn = 0, lean = 0) => late.push({ w, x, base, size, ink, back: back ?? D.ground, turn, lean }),
      /** One of the simple shapes in a square. */
      tile: (g, x, y, w, h, kind, turn, a, b) => { const c1 = P.cut[Math.floor(a * 6)], c2 = [P.light, ...P.cut.filter(c => contrast(c, c1) > 1.5)][Math.floor(b * (1 + P.cut.filter(c => contrast(c, c1) > 1.5).length))], m = Math.min(w, h); g.save(); g.beginPath(); g.rect(x, y, w + .7, h + .7); g.clip(); g.fillStyle = c1; g.fillRect(x, y, w + 1, h + 1); g.translate(x + w / 2, y + h / 2); g.rotate(turn * Math.PI / 2); g.scale(turn % 2 ? h / m : w / m, turn % 2 ? w / m : h / m); g.fillStyle = c2; g.beginPath(); const q = m / 2, k = kind % 9;
        if (k === 0) { g.moveTo(-q, q); g.arc(-q, q, m, -Math.PI / 2, 0); } else if (k === 1) { g.arc(0, q, q, Math.PI, TAU); g.arc(0, 0, q, Math.PI, TAU); } else if (k === 2) { g.moveTo(-q, -q); g.lineTo(q, q); g.lineTo(-q, q); } else if (k === 3) g.arc(0, 0, q * .66, 0, 7); else if (k === 4) for (let i = 0; i < 4; i++) g.rect(-q + i * m / 4, -q, m / 8, m); else if (k === 5) for (let i = 0; i < 9; i++) { g.moveTo(-q * .4 + (i % 3 - .5) * m * .3, 0); g.arc(-q * .3 + (i % 3 - .5) * m * .3, (Math.floor(i / 3) - 1) * m * .3, m * .075, 0, 7); } else if (k === 6) { g.moveTo(-q, -q); g.lineTo(0, 0); g.lineTo(q, -q); g.moveTo(-q, q); g.lineTo(0, 0); g.lineTo(q, q); } else if (k === 7) placed(Cuts.flower(), 0, 0, q * .86).forEach(([a, b], i) => g[i ? 'lineTo' : 'moveTo'](a, b)); else { g.arc(-q, q, m, -Math.PI / 2, 0); g.lineTo(q * .3, q); g.arc(-q, q, m * .64, 0, -Math.PI / 2, true); }
        g.fill(); g.restore(); },
      litter: (g, n, [a, b] = [0, 1]) => { for (let i = 0; i < n; i++) { const c = P.cut[Math.floor(r() * 6)], up = r() < .5; lay(g, placed(Cuts[['scrap', 'disc', 'star', 'leaf', 'scrap'][Math.floor(r() * 5)]](r), W * (a + (b - a) * r()), H * (up ? .08 * r() : 1 - .08 * r()), H * (.04 + .1 * r()), r() * 6), blend(c, D.ground, .25)); } },
      strip: (g, x, y, r) => { g.save(); g.globalAlpha = .82; g.translate(x, y); g.rotate((x < W / 2 ? -.6 : .6) + (r() - .5) * .4); g.fillStyle = '#efe2b8'; g.fillRect(-H * .075, -H * .022, H * .15, H * .044); g.fillStyle = '#ffffff40'; g.fillRect(-H * .075, -H * .022, H * .15, H * .012); g.restore(); },
      /** A photo the worker has printed (`printed` in painter.js), or plain paper without one. */
      print: (g, image, x, y, w, h) => { if (image) g.drawImage(image, x, y, w, h); else { g.fillStyle = blend(P.dark, P.table, .4); g.fillRect(x, y, w, h); } },
      turning: (x, y, R, speed, draw, k = .6, front) => { const [c, g] = paper(2 * R, 2 * R, k); c.className = 'turning'; c.style.left = x - R + W * M + 'px'; c.style.top = y - R + H * M + 'px'; later(() => draw(g, R)); made.under ??= []; (front ? made.over ??= [] : made.under).push(c); made.moves.push((t, much) => c.style.transform = `rotate(${(speed * (Math.abs(speed) > 20 ? t : Math.floor(t * 8) / 8) * much).toFixed(2)}deg)`); },
      /** Empty layers that the print fills: a wheel, and a strip that moves with the words. */
      spun: (x, y, R, speed, k) => { let made_; D.turning(x, y, R, speed, () => { }, k); made_ = made.under.at(-1); return [made_, made_.getContext('2d')]; },
      /** A panel that opens from one side shortly before its time. */
      opened: (x, y, w, h, at, n) => { const [c, g] = paper(w, h, .75), way = n % 3; c.className = 'turning'; c.style.left = x + W * M + 'px'; c.style.top = y + H * M + 'px'; (made.under ??= []).push(c); made.moves.push((t, much) => { const q = cube(part(t, (it.words[0]?.whole ? it.start - .1 + n * .12 : at - .22), .3)), v = q === 1 ? 'none' : !much ? 'none' : way === 0 ? `inset(0 ${pc(1 - q)} 0 0)` : way === 1 ? `inset(${pc(1 - q)} 0 0 0)` : `inset(0 0 ${pc(1 - q)} 0)`; if (c.now !== v) { c.now = v; c.style.clipPath = v; } if (!much) c.style.opacity = q; }); return g; },
      moved: (x, y, w, h, where) => { const [c, g] = paper(w, h, .6); c.className = 'turning'; c.style.left = x + W * M + 'px'; c.style.top = y + H * M + 'px'; (made.under ??= []).push(c); made.moves.push(t => c.style.transform = text.style.transform = `translate(${where(t).toFixed(1)}px)`); return [c, g]; },
      sliding: (y, h, speed, draw) => { const [c, g] = paper(W * 1.12, h, .6); c.className = 'turning'; c.style.left = -W * .02 + 'px'; c.style.top = y + H * M + 'px'; later(() => draw(g)); (made.under ??= []).push(c); made.moves.push((t, much) => c.style.transform = `translate(${(Math.sin(t * .5 * speed) * 1.6 * much).toFixed(3)}vw,${(Math.sin(t * .9 + y) * .5 * much).toFixed(3)}vh)`); },
      /** Tiles that turn over now and then. */
      moving: (list, draw) => { for (const [n, q] of list.entries()) { const [c, g] = paper(q[2], q[3], .75); c.className = 'turning'; c.style.left = q[0] + W * M + 'px'; c.style.top = q[1] + H * M + 'px'; later(() => draw(g, q)); (made.over ??= []).push(c); made.moves.push((t, much) => { const u = (t - it.start + n * .7 + 40) / 2.4, p = smooth(clamp(u % 1 * 4)), k = Math.floor(u) % 2 ? 1 - p : p; c.style.transform = `scaleX(${(much ? k : 0).toFixed(3)})`; }); } },
    };
    const print = Designs[it.design](D), size = [W * (1 + 2 * M), H * (1 + 2 * M)], [base, g] = paper(...size, .75); g.translate(W * M, H * M); sheet.append(base, ...made.under ?? []);
    const parts = D.top && (made.under || made.over), [front, f] = parts ? paper(...size, .75) : [], finish = image => {
      later(() => { print(g, image); image?.close(); sheet.style.backgroundColor = ''; if (!parts) D.top?.(g); grain(g, -W * M, -H * M, ...size, r); }, 901);
      if (parts) later(() => { f.translate(W * M, H * M); D.top(f); grain(f, -W * M, -H * M, ...size, r, .7, true); }, 902);
    }; if (front) sheet.append(front);
    sheet.append(...made.over ?? [], text); const file = D.frame && pictures.images[it.photo.file], [w, h, dark, plain, patches] = D.frame ?? [];
    made.done = !file ? Promise.resolve(finish()) : pictures.ask({ print: true, blob: file, width: Math.round(w * .75), height: Math.round(h * .75), cell: H * .75 / 118, side: it.photo.side, ink: P.dark, paper: plain ?? blend(P.light, P.cut[it.shot.seed % 6], .5), dark, patches })
      .then(a => { if (a.error) throw a.error; if (this.built.get(i) === made) finish(a.layer); else a.layer.close(); }).catch(e => { send('error', `${it.photo.file}: ${e}`); if (this.built.get(i) === made) finish(); });
    sheet.style.backgroundColor = late[0]?.back ?? D.ground ?? P.light; // until its photo is printed: after a jump the words lay on the bare table
    // The words: a faint print, and the ink on top of it.
    if (D.turn) text.style.transform = `rotate(${D.turn}deg)`;
    for (const { w, x, base: y, size: s, ink, back, turn, lean } of late) {
      const e = document.createElement('div'); e.className = 'ink'; e.style.cssText = `font:${w.weight} ${s}px/1 ${w.face};left:${x}px`; if (turn) e.style.rotate = turn + 'deg'; if (lean) e.style.transform = `skewX(${lean}deg)`; ruler.font = `${w.weight} 100px ${w.face}`; const m = ruler.measureText('x'); e.style.top = y - s * (.5 + (m.fontBoundingBoxAscent - m.fontBoundingBoxDescent) / 200) + 'px'; e.dir = 'auto';
      const ghost = add(e, 'ghost', w.text), lit = add(e, 'lit', w.text); ghost.style.color = D.dim ? P.light : blend(back, ink, contrast(ink, back) > 7 ? .2 : .27); if (D.dim) ghost.style.opacity = D.dim; lit.style.color = ink; lit.style.textShadow = 'none';
      if (D.shade && (!D.shaded || D.shaded.has(w.i))) lit.style.textShadow = Array.from({ length: 6 }, (_, k) => `${((k + 1) * D.shade[1] / 6 * .8).toFixed(4)}em ${((k + 1) * D.shade[1] / 6).toFixed(4)}em 0 ${D.shade[0]}`).join(); if (D.outline) { const [a, b, c, d] = D.outline; ghost.style.cssText += `;-webkit-text-stroke:${d}em ${c};paint-order:stroke fill;color:${blend(a, ink, .16)}`; lit.style.cssText += `;-webkit-text-stroke:${b}em ${a};paint-order:stroke fill`; }
      text.append(e); if (w.word.at !== undefined) w.word.el = e; const word = w.word, main = w.i === D.lead && it.words.length > 0 && cast_, E = main ? cast_.E : it.light ?? Plain, words = it.words, next = words[w.i + 1]?.at ?? word.end ?? it.until, at = word.whole ? it.start + .07 * w.i : word.at, others = P.cut.filter(c => c !== ink && contrast(c, back) > 1.8), hot = others[Math.floor(r() * others.length)] ?? ink, second = others[Math.floor(r() * others.length)] ?? ink;
      made.acts.push(act(lit, { ...word, text: w.text, at, syl: undefined }, E, { dim: 0, until: it.until, length: clamp((word.whole ? 1 : next - at) * .75, .16, song.calm ? 1.9 : 1.1), head: clamp(at - it.land + .3, 0, .35), colors: { lead: ink, hot, second, paper: P.light, ink: back, line: hot }, swap: false, calm: song.calm, exit: null, seed: Math.floor(r() * 1e9), line: song.lines[it.shot.line]?.text })); if (!D.outline) made.acts.push(t => { const q = part(t, (syllables(word)?.at(-1).at ?? at) + .25, .3); if (ghost.gone !== q) { ghost.gone = q; ghost.style.opacity = (D.dim ?? 1) * (1 - q); } });
    }
    const keep = it.rest ? null : keepsakes.place(it.shot, it.words, text); if (keep) made.acts.push(keep);
    this.surround(made, r, paper, later); return made;
  }
  surround(made, r, paper, later) { // a large piece of another colour beneath, and small things beside it
    const { it } = made, W = innerWidth, H = innerHeight, P = this.P; if (it.on) return; // Handed over as finished pictures, which the compositor enlarges itself: from an ordinary canvas the browser made a layer as large as on screen, 25 MB for the large piece.
    const put = (cls, w, h, k, draw, x, y, z, turn, spin) => { const c = document.createElement('canvas'); c.width = Math.ceil(w * k); c.height = Math.ceil(h * k); c.style.cssText = `width:${w}px;height:${h}px;left:${(W - w) / 2}px;top:${(H - h) / 2}px`; c.className = cls; const to = c.getContext('bitmaprenderer'); later(() => { const o = new OffscreenCanvas(c.width, c.height), g = o.getContext('2d', { willReadFrequently: true }); g.scale(k, k); draw(g); to.transferFromImageBitmap(o.transferToImageBitmap()); }); this.top.append(c); made.around.push({ e: c, x, y, z, turn, spin }); };
    const G = W * 1.5; put('ground', G, G * .8, .28, g => { lay(g, placed(Cuts[['scrap', 'flower', 'burst', 'scrap', 'disc'][Math.floor(r() * 5)]](r), G / 2, G * .4, G * .37, 0, 1.2), P.cut[Math.floor(r() * 6)], 2); grain(g, 0, 0, G, G * .8, r, .8, true); }, (r() - .5) * .7, (r() - .5) * .8, -4, r() * 60, 0);
    for (let k = 0; k < 9; k++) { const a = (k + r() * .7) / 9 * TAU, S = H * (.17 + .3 * r() ** 1.5), far = 1 + .28 * r(), x = Math.cos(a), y = Math.sin(a), edge = Math.min(.55 / Math.max(.01, Math.abs(x)), .56 / Math.max(.01, Math.abs(y))); put('scrap', S, S, .6, g => { scrap(g, S, r, P); grain(g, 0, 0, S, S, r, 1, true); }, x * edge * far + Math.sign(x) * S / W * .5, y * edge * far + Math.sign(y) * S / H * .5, H * (.01 + .16 * r() * (k % 3 === 0)), r() * 360, k % 3 === 0 ? 30 * (r() - .5) : 0); }
  }
  drop(i) { const m = this.built.get(i); if (!m) return; for (const e of [m.sheet, ...m.around.map(a => a.e)]) { for (const c of e.tagName === 'CANVAS' ? [e] : e.querySelectorAll('canvas')) { if (e === c) c.getContext('bitmaprenderer').transferFromImageBitmap(null); c.width = c.height = 1; } e.remove(); } this.built.delete(i); }

  // ---- where the camera is
  pose(it, t) {
    const calm = this.song.calm; if (it.rest && !calm) { const a = t - it.shot.at, w = it.n % 2 ? 1 : -1; return { x: it.x + Math.sin(a * .22) * .22 * w, y: it.y + .12 - Math.cos(a * .2) * .16, turn: it.turn + w * (6 - a * 1.7), out: 1.75 - .28 * smooth(clamp(a / 7)), tilt: 24 - 6 * clamp(a / 7) }; }
    const p = clamp((t - it.land) / 7), w = it.shot.seed % 2 ? 1 : -1; return { x: it.x, y: it.y, turn: it.turn + (calm ? 0 : w * .5 * p), out: calm ? 1 : 1.012 - .034 * p + .035 * Math.exp(-Math.max(0, t - it.land) * 7) * (it.how === 'fly' ? 1 : 0), tilt: 0 };
  }
  camera(t, i) {
    const it = this.items[i], next = this.items[i + 1], here = this.pose(it, t); if (!next || t < next.leave || next.how !== 'fly') return { ...here, flying: 0 };
    const u = part(t, next.leave, next.land - next.leave), e = u < .42 ? 2.834 * u * u : 1 - Math.pow((1 - u) / .58, 3) * .5, to = this.pose(next, t), far = Math.hypot(to.x - here.x, to.y - here.y), hop = Math.sin(Math.PI * Math.pow(u, .85)), mix = k => here[k] + (to[k] - here[k]) * e, w = next.shot.seed % 2 ? 1 : -1;
    return { x: mix('x'), y: mix('y'), turn: mix('turn') + w * 7 * hop, out: mix('out') + hop * clamp((next.land - next.leave) / .9, .5, 1) * (.35 + .38 * far) * (it.rest || next.rest ? .5 : 1), tilt: mix('tilt') + hop * (it.rest || next.rest ? 14 : 34), flying: 1 };
  }
  at(t) { let i = 0; while (i + 1 < this.items.length && this.items[i + 1].land <= t) i++; return i; }
  /** Draws what a sheet still lacks. */
  finish(m) { while (m?.todo.length) m.todo.shift()(); }
  /** For test pictures. */
  async whole(t) { const i = this.at(t); for (let k = i - 1; k <= i + 1; k++) if (this.items[k]) { const m = this.build(k); await m.done; this.finish(m); } }

  draw(t, level) {
    if (!this.items.length) return; const i = this.at(t), it = this.items[i], next = this.items[i + 1], W = innerWidth, H = innerHeight, c = this.camera(t, i), calm = this.song.calm;
    for (const k of [...this.built.keys()]) if (k < i - 1 || k > i + 1 || k < i && !it.rest && t > it.land + .1) this.drop(k); // each takes some 40 MB: the last one only while it can be seen, or in a break
     this.finish(this.build(i)); if (next && t > next.leave - .02) this.finish(this.build(i + 1)); // after a jump all at once, else piece by piece while nothing moves
    if (!c.flying && t > it.land + .12 && !(next && t > next.leave - .1)) for (const k of it.rest ? [i + 1, i - 1] : [i + 1]) if (this.items[k]) { const m = this.built.get(k); if (!m) this.build(k); else if (m.todo.length) m.todo.shift()(); else continue; break; }
    const far = H * 1.25, beat = calm ? 0 : level * .012; this.root.style.perspective = far + 'px'; this.top.style.transform = `translateZ(${(far * (1 - c.out + beat)).toFixed(1)}px) rotateX(${c.tilt.toFixed(3)}deg) rotateZ(${(-c.turn).toFixed(3)}deg) translate(${(-c.x * W).toFixed(1)}px,${(-c.y * H).toFixed(1)}px)`;
    const wide = c.flying || it.rest; for (const [k, m] of this.built) {
      const o = this.items[k], after = this.items[k + 1], coming = after && k === i && t >= after.leave && after.on, hidden = o.on && t < o.leave || after?.on && t >= after.land + .02 || !wide && k !== i && !(k === i + 1 && o.on), s = m.sheet.style; s.visibility = hidden ? 'hidden' : 'visible'; for (const a of m.around) { const v = wide ? 'visible' : 'hidden'; if (a.v !== v) { a.v = v; a.e.style.visibility = v; } if (wide && (!a.done || a.spin)) { a.done = true; a.e.style.transform = `translate3d(${((o.x + a.x) * W).toFixed(1)}px,${((o.y + a.y) * H).toFixed(1)}px,${a.z.toFixed(1)}px) rotate(${(a.turn + a.spin * Math.floor(t * 8) / 8).toFixed(1)}deg)`; } }
      if (hidden) { if (m.shown !== 0) { m.shown = 0; s.opacity = 0; } continue; } let move = '', clip = 'none', shown = 1;
      if (o.on && t < o.land) { const p = part(t, o.leave, o.land - o.leave); if (o.how === 'fade') shown = smooth(p); else if (o.how === 'laid') { const q = 1 - cube(p), w = o.shot.seed % 2 ? 1 : -1; move = ` translate3d(${(q * 1.25 * W * w).toFixed(1)}px,${(-q * .35 * H).toFixed(1)}px,${(Math.sin(p * Math.PI) * H * .12).toFixed(1)}px) rotate(${(q * 26 * w).toFixed(2)}deg)`; } else clip = this.hole(o, p); }
      s.transform = `translate(${(o.x * W).toFixed(1)}px,${(o.y * H).toFixed(1)}px) rotate(${o.turn.toFixed(2)}deg)${move}`; if (m.clip !== clip) { m.clip = clip; s.clipPath = clip; } if (m.shown !== shown) { m.shown = shown; s.opacity = shown; }
      if (k === i || wide || o.on) { for (const f of m.moves) f(t, calm ? 0 : 1); for (const f of m.acts) f(t, calm ? 0 : level); }
    }
    this.veils(next && next.on && t >= next.leave && ['hole', 'rip'].includes(next.how) ? next : null, t);
  }
  /** The shape through which the next sheet shows; more: how far the sheet behind it is ahead. */
  edge(o, p, more) {
    const W = innerWidth, H = innerHeight, r = random(o.shot.seed ^ 0x51), m = [W * .535, H * .535], q = clamp(p + more); if (q <= 0) return [];
    if (o.how === 'rip') { const open = fast(q) * .35 + smooth(q) * .65, wide = W * .72 * open + (more ? W * .012 : 0), lean = (o.shot.seed % 2 ? 1 : -1) * W * .16, a = torn(m[0] + lean, -H * .02, m[0] - lean, H * 1.1, r, H * .05); return [...a.map(([x, y], i) => [x - wide * (.75 + .25 * i / 34) - 1, y]), ...a.map(([x, y], i) => [x + wide * (1 - .25 * i / 34) + 1, y]).reverse()]; }
    const kind = ['star', 'heart', 'burst', 'flower', 'disc'][o.shot.seed % 5], inner = { star: .44, heart: .5, burst: .72, flower: .5, disc: .95 }[kind], size = Math.hypot(m[0], m[1]) / inner * 1.08 * (.12 * smooth(clamp(q * 4)) + .88 * Math.pow(q, 2.1)); return placed(Cuts[kind](r), m[0], m[1], size, (1 - q) * .5 * (o.shot.seed % 2 ? 1 : -1));
  }
  hole(o, p) { const e = this.edge(o, p, 0); return e.length ? `polygon(${e.map(([x, y]) => `${x.toFixed(1)}px ${y.toFixed(1)}px`).join()})` : 'polygon(0 0,0 0,0 0)'; }
  /** The torn white edge, and a sheet of another colour that opens first. Drawn on one canvas: as two more masks that change every frame they
      filled the graphics memory, and blocks of the picture, or the whole next poster, went missing for a third of a second. */
  veils(o, t) {
    const v = this.veil; if (!o) { if (v?.shown) { v.shown = false; v.style.visibility = 'hidden'; } return; } const W = innerWidth, H = innerHeight, k = .75, w = Math.ceil(W * 1.07 * k), h = Math.ceil(H * 1.07 * k), p = part(t, o.leave, o.land - o.leave), P = this.P;
    const c = this.veil ??= add(this.top, 'veil', null, 'canvas'); if (c.width !== w || c.height !== h) { c.width = w; c.height = h; } if (!c.shown || c.of !== o) { if (c.of !== o) this.top.append(c); /* after the sheets built since, or it lies beneath the old one */ c.shown = true; c.of = o; c.style.cssText = `visibility:visible;left:${-W * .035}px;top:${-H * .035}px;width:${W * 1.07}px;height:${H * 1.07}px;z-index:${o.n};transform:translate(${o.x * W}px,${o.y * H}px) rotate(${o.turn}deg)`; }
    const g = c.getContext('2d'); g.setTransform(k, 0, 0, k, 0, 0); g.clearRect(0, 0, W * 1.1, H * 1.1);
    for (const [colour, more] of [[P.cut[o.shot.seed % 6], o.how === 'rip' ? .05 : .17], [P.light, .035]]) { g.fillStyle = colour; g.beginPath(); for (const [x, y] of this.edge(o, p, more)) g.lineTo(x, y); g.fill(); }
  }
}
