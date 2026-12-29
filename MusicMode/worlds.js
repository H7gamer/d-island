// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// The styles that play in a world of their own (Services/MontageWorlds.cs). Theatre: red seats under a blue sky, moons, a
// crowd in one colour; its chorus is an old film whose colour changes with every line; chalk and light leaks between the words. Cosmos:
// night skies and space, a constellation through the letters, words along an orbit. All of it follows from the position alone.

const World = { Theatre: true, Cosmos: true };
/** Places that use another scene's photos: silhouettes, which take any colour. */
const borrowed = (from, ...n) => n.map(i => ({ ...Photos[from][i], near: undefined, close: undefined, side: 'c', name: `${from.toLowerCase()}_${i}` }));
Photos.Crowd = borrowed('Stage', 0, 3, 2); Photos.Pair = [...borrowed('Couple', 1, 3, 4, 0), ...borrowed('Dancers', 0, 1)];

const Tones = { sky: '#0d8fb4', chorus: ['#12a86c', '#0c9bb8', '#1b37d6', '#7a1cc4'], chalk: ['#ff7a5c', '#ffb03a', '#8be04a', '#4ce0ea'] };
const rgbOf = c => [1, 3, 5].map(i => parseInt(c.slice(i, i + 2), 16) / 255), between = (a, b, k) => a.map((x, i) => x + (b[i] - x) * k);

class Worlds {
  constructor(set, near, film, box, marks) { Object.assign(this, { set, near, film, box, marks }); }
  load(song) {
    const { scenes, shots, style } = song.montage; this.song = song; this.style = World[style] ? style : null; this.shown = null; this.set.textContent = this.near.textContent = ''; this.tones = []; this.rises = []; this.chalk = []; this.film.className = '';
    for (const e of [this.film, this.box, this.marks]) e.style.visibility = 'hidden'; document.body.classList.toggle('cosmos', style === 'Cosmos'); if (this.style !== 'Theatre') return;
    // Each line of a chorus has the next colour.
    let k = -1, line = null, before = null; for (const s of shots) {
      const scene = last(scenes, s.at); if (scene.part === 'chorus') { if (before !== 'chorus') { k = 0; if (scene !== scenes[0]) this.rises.push(s.at); this.tones.push([s.at, Tones.chorus[0], true]); } else if (s.line !== line) this.tones.push([s.at, Tones.chorus[++k % 4]]); } else if (before === 'chorus' || !this.tones.length) this.tones.push([s.at, Tones.sky, true]);
      before = scene.part; line = s.line;
    }
    let free = 0; for (const s of shots) if (!song.calm && s.line >= 0 && s.at > free && s.until - s.at > .9) { const r = random(s.seed ^ 0x2f1b); if (r() < .4) { this.chalk.push({ at: s.at + .2, seed: s.seed }); free = s.at + 4; } }
  }
  /** The colour of everything at a moment, 0 to 1 each. */
  tone(t) { const T = this.tones; let i = 0; while (i + 1 < T.length && T[i + 1][0] <= t) i++; const now = rgbOf(T[i]?.[1] ?? Tones.sky); return !i || T[i][2] ? now : between(rgbOf(T[i - 1][1]), now, smooth(part(t, T[i][0], .7))); }
  /** For a photo: the one colour it's shown in, and how much. */
  duo(scene, t) { if (this.style !== 'Theatre') return null; const c = this.tone(t); return [...scene.background === 'Hall' ? c.map(x => x * .72) : c, 1]; }
  /** Where the large moon right before the camera is: words keep clear of it. -1: left, 1: right. */
  static near(scene) { return scene.background !== 'Orbs' ? 0 : random(scene.seed)() < .5 ? -1 : 1; }

  build(scene) {
    this.shown = scene; this.set.textContent = this.near.textContent = ''; this.moons = []; this.rows = null; const r = random(scene.seed), W = innerWidth, H = innerHeight, image = (to, name, cls = 'thing') => { const e = new Image(); e.src = `thing_${name}.webp`; e.className = cls; to.append(e); return e; };
    const moon = (x, y, size, way, near) => { const e = image(near ? this.near : this.set, near ? 'moon_soft' : 'moon'), d = size * H * (near ? 400 / 284 : 1); e.style.width = d + 'px'; e.style.left = x * W - d / 2 + 'px'; e.style.top = y * H - d / 2 + 'px'; this.moons.push({ e, way, spin: (r() - .5) * 3, tilt: r() * 360 }); };
    if (scene.background === 'Orbs') {
      const side = r() < .5 ? 1 : 0, x = v => side ? 1 - v : v, far = [[.09, .9, .3], [.28, .93, .1], [.62, .97, .34], [.16, .13, .07]];
      moon(x(far[0][0]), far[0][1], far[0][2] * (.8 + .5 * r()), 1.2); moon(x(far[1][0] + .1 * r()), far[1][1] - .06 * r(), far[1][2], .5); if (r() < .6) moon(x(far[2][0]), far[2][1] + .06, far[2][2], .9); moon(x(.2 + .5 * r()), far[3][1] - .03, far[3][2], .3); moon(x(.98), .22 + .3 * r(), .62 + .25 * r(), 5, true);
    } else if (scene.background === 'Seats') {
      const row = (wide, top, light, n) => { const box = document.createElement('div'); box.className = 'seats'; box.style.top = top * 100 + 'vh'; for (let i = 0; i < n; i++) { const e = image(box, 'seats', ''); e.style.width = wide * 100 + 'vw'; if (i % 2) e.style.transform = 'scaleX(-1)'; } box.style.left = 50 - wide * n * 50 + 'vw'; box.style.filter = `brightness(${light})`; this.set.append(box); return box; };
      this.rows = [row(.3, .62, .62, 4), row(.5, .7, .85, 3), row(.95, .845, .7, 2)]; const glow = document.createElement('div'); glow.className = 'lamp'; this.set.append(glow); moon(.5 + (r() < .5 ? -1 : 1) * (.32 + .08 * r()), .17, .13 + .05 * r(), .3);
    }
  }
  draw(scene, t, shot, level) {
    if (!this.style) return; if (this.shown !== scene) this.build(scene); const { calm } = this.song, much = calm ? .35 : 1, age = t - scene.at;
    for (const m of this.moons) m.e.style.transform = `translate(${((age - 4) * -.16 * m.way * much).toFixed(3)}vw,${(Math.sin(t * .5 + m.tilt) * .25 * m.way * much).toFixed(3)}vh) rotate(${(m.tilt + m.spin * age * much).toFixed(2)}deg)`;
    if (this.rows) this.rows.forEach((e, i) => e.style.transform = `translate(${((age - 4) * -.1 * (i + 1) * much).toFixed(3)}vw,${(calm ? 0 : (1 - out(part(age, 0, 1.2))) * (3 + 4 * i)).toFixed(3)}vh) scale(${(1 + .004 * age * (i + 1) * much).toFixed(4)})`);
    if (this.style !== 'Theatre') return;
    // The chorus is an old film: a frame that jumps a little, and light that leaks in.
    const film = scene.part === 'chorus', f = this.film; f.style.visibility = film ? 'visible' : 'hidden';
    if (film) { const step = Math.floor(t * 12), r = random(step * 7919 + 5), jump = calm ? 0 : 1; f.firstElementChild.style.transform = `translate(${((r() - .5) * .12 * jump).toFixed(3)}vw,${((r() - .5) * .35 * jump).toFixed(3)}vh)`; [...f.querySelectorAll('.leak')].forEach((e, i) => { e.style.opacity = (Math.max(0, wave(t + i * 31, .9, 1.7, .4)) * (.75 + .5 * level)).toFixed(3); e.style.transform = `translate(${(wave(t + i * 17, .5, .8, .3) * 14).toFixed(2)}vw,${(wave(t + i * 9, .4, .7, .2) * 20).toFixed(2)}vh)`; }); }
    // Before it, colour drains from a window that grows in steps.
    const rise = calm ? undefined : this.rises.find(o => o > t && o - t < 2), b = this.box; b.style.visibility = rise ? 'visible' : 'hidden';
    if (rise) { const k = Math.floor((2 - (rise - t)) / .5), p = out(part(2 - (rise - t) - k * .5, 0, .3)), s = [.5, .6, .72, .84][k], was = [0, .5, .6, .72][k], v = was + (s - was) * p; b.style.width = v * 100 + 'vw'; b.style.height = v * 100 + 'vh'; b.style.left = (1 - v) * 50 + 'vw'; b.style.top = (1 - v) * 50 + 'vh'; }
    this.scribble(t);
  }
  /** Chalk: a few quick strokes that are drawn, stay for a moment and are wiped off from where they began. */
  scribble(t) {
    const c = this.marks, now = this.chalk.find(m => t >= m.at && t < m.at + 1.15); if (!now) { c.style.visibility = 'hidden'; return; }
    const w = Math.round(innerWidth * .6), h = Math.round(innerHeight * .6), g = c.getContext('2d'), r = random(now.seed), age = t - now.at; if (c.width !== w || c.height !== h) { c.width = w; c.height = h; } g.clearRect(0, 0, w, h); c.style.visibility = 'visible';
    const one = r(), n = 60, points = []; let px = .1 + .8 * r(), py = .1 + .5 * r(); const size = .14 + .22 * r(), turn = r() * 6.3;
    for (let i = 0; i <= n; i++) { const u = i / n; let x, y; if (one < .35) { const z = u * 5, k = z % 1; x = (u - .5) * 1.6; y = (Math.floor(z) % 2 ? 1 - k : k) - .5; } else if (one < .6) { x = Math.cos(turn + u * 11) * (.2 + u * .5); y = Math.sin(turn + u * 11) * (.2 + u * .5); } else if (one < .82) { x = (u - .5) * 2.6; y = -x * 1.1 + Math.sin(u * 9) * .05; } else { x = (u - .5) * 1.9; y = Math.sin(u * 15) * .32; } points.push([(px + x * size * .56) * w, (py + y * size) * h]); }
    const from = Math.floor(n * smooth(part(age, .75, .4))), to = Math.floor(n * out(part(age, 0, .5))); g.strokeStyle = Tones.chalk[Math.floor(r() * 4)]; g.lineCap = 'round';
    for (let k = 0; k < 9; k++) { const ox = (r() - .5) * h * .016, oy = (r() - .5) * h * .016; g.globalAlpha = .25 + .4 * r(); g.lineWidth = h * (.0015 + .003 * r()); g.setLineDash([h * (.01 + .05 * r()), h * .012 * r()]); g.beginPath(); for (let i = from; i <= to; i++) { const [x, y] = points[i]; g[i === from ? 'moveTo' : 'lineTo'](x + ox + (r() - .5) * 1.5, y + oy + (r() - .5) * 1.5); } g.stroke(); }
  }
}

// ---- how their words look
Object.assign(Layouts, {
  /** One large word, uncovered along its letters as it is sung, the others in small handwriting below. Works for joined scripts too, as nothing is torn apart. */
  Reveal(el, shot, words, r) {
    const W = innerWidth, H = innerHeight, scene = last(song.montage.scenes, shot.at), film = scene.part === 'chorus', moon = Worlds.near(scene), left = (film ? .19 : .07) + (moon < 0 ? .18 : 0), right = (film ? .9 : .93) - (moon > 0 ? .18 : 0), middle = (left + right) / 2, wide = right - left, rtl = /[\u0590-\u08FF]/.test(words.map(w => w.text).join('')), hidden = rtl ? 'to left' : 'to right';
    if (words[0]?.whole && words.length > 5) { // a line without times: in rows, one after the other
      const rows = [], n = Math.ceil(words.length / Math.min(3, Math.ceil(words.length / 4))); for (let i = 0; i < words.length; i += n) rows.push(words.slice(i, i + n).map(w => w.text).join(' '));
      const made = rows.map(text => { const e = add(el, 'w show', text); return { e, s: fit(e, W * wide * .95, H * .24) }; }); let y = H * .42 - made.reduce((a, m) => a + m.s.height, 0) / 2; for (const m of made) { put(m.e, W * middle - m.s.width / 2, y); y += m.s.height; }
      return t => made.forEach((m, i) => uncover(m.e, part(t, shot.at + i * .3, .7), hidden));
    }
    const low = scene.background === 'Seats', stagger = !low && words.length >= 2 && r() < (scene.background === 'Orbs' ? .55 : .2), head = words[0].text.length <= 3 && words.length > 1 ? 2 : 1, groups = stagger ? words.map(w => [w]) : [words.slice(0, head), ...words.length > head ? [words.slice(head)] : []];
    const own = r() < .25; const list = groups.map((group, i) => { // now and then uncovered along its letters, else with an effect of its own
      const small = !stagger && i > 0, e = add(el, small ? 'w note' : 'w show', undefined), parts = group.map((w, k) => { if (k) add(e, 'l', '\u00a0', 'span'); return [w, w.el = add(e, 'l', w.text, 'span')]; });
      const s = stagger ? fit(e, W * wide * .56, H * Math.min(.3, .66 / words.length)) : small ? fit(e, W * wide * .62, H * .13) : fit(e, W * wide * .86, H * (low ? .34 : .44)); return { e, s, parts, small };
    });
    if (stagger) { const way = r() < .5 ? 0 : 1, room = H * .78 / list.length; list.forEach(({ e, s }, i) => put(e, (i + way) % 2 ? W * right - s.width : W * left, H * .1 + room * i + (room - s.height) / 2)); }
    else { const all = list[0].s.height + (list[1]?.s.height ?? 0) * .85, y = H * (low ? .31 : .46) - all / 2; put(list[0].e, W * middle - list[0].s.width / 2, y); if (list[1]) put(list[1].e, W * middle - list[1].s.width / 2 + (r() - .5) * W * .06, y + list[0].s.height * (/[gjpqy]/.test(list[0].e.textContent) ? 1.04 : .93)); } // below the tails of a g or p
    if (!own && acting) for (const { parts, small } of list) if (!small) for (const [w, e] of parts) sing(e, w, true);
    const lean = !stagger && !song.calm && r() < .3 ? (r() - .5) * 9 : 0, grows = r() < .5 ? 1 : -1;
    return t => {
      for (const { parts, small } of list) if (small || own) for (const [w, e] of parts) { const next = words[words.indexOf(w) + 1]?.at ?? w.end ?? shot.until, length = clamp((next - w.at) * .7, .16, small ? .4 : .6); uncover(e, sung(t, w, shot, length), hidden); }
      const p = part(t, shot.at, 6); el.style.transform = `scale(${(grows > 0 ? 1 + .06 * p : 1.05 - .05 * p).toFixed(4)}) rotate(${(lean * (.7 + .3 * p)).toFixed(3)}deg)`;
    };
  },
  /** The main word, letter by letter out of the dark, and a constellation that joins its letters. */
  Stars(el, shot, words, r) {
    if (words[0]?.whole && words.length > 5) return Layouts.Drift(el, shot, words, r); const W = innerWidth, H = innerHeight, scene = last(song.montage.scenes, shot.at), lead = clamp(shot.lead - shot.from, 0, words.length - 1), side = pictures.side(scene) ?? 'c', plain = words.every(w => latin(w.text));
    const main = add(el, 'w wide', words[lead].text), s = fit(main, W * (side === 'c' ? .62 : .46), H * (plain ? .26 : .34)), x = { l: W * .08, c: (W - s.width) / 2, r: W * .92 - s.width }[side], y = H * (.3 + .14 * r()) - s.height / 2; put(main, x, y); const list = { length: [...words[lead].text].length }; sing(main, words[lead], true);
    const rows = [[words.slice(0, lead), -1], [words.slice(lead + 1), 1]].filter(([g]) => g.length).map(([g, d]) => { const e = add(el, 'w wide fine', g.map(w => w.text).join(' ')), q = fit(e, Math.max(s.width, W * .34), H * (plain ? .06 : .085)); e.textContent = ''; const parts = g.map((w, i) => { if (i) add(e, 'l', '\u00a0', 'span'); return [w, w.el = add(e, 'l', w.text, 'span')]; }); put(e, clamp(x + (s.width - q.width) / 2, W * .04, W * .96 - q.width), d < 0 ? y - q.height * 1.15 : y + s.height * (plain ? 1.12 : 1.02)); return parts; }).flat();
    const c = add(el, 'stars', undefined, 'canvas'), g = c.getContext('2d'), k = .6; c.width = Math.round(W * k); c.height = Math.round(H * k); el.prepend(c);
    // One star near every letter, by turns above and below, and a few that lead away.
    const n = clamp(list.length, 5, 9), stars = [[x - W * (.05 + .05 * r()), y + s.height * (r() - .2)]]; for (let i = 0; i < n; i++) stars.push([x + s.width * (i + .2 + .6 * r()) / n, y + (i % 2 ? s.height * (1 + .1 * r()) : -s.height * (.02 + .16 * r()))]); stars.push([x + s.width + W * (.03 + .04 * r()), y + s.height * (.2 + .5 * r())], [x + s.width + W * (.09 + .06 * r()), y - s.height * (.3 + .5 * r())]);
    const big = stars.map(() => .5 + r() ** 2), at = words[lead].at, length = clamp((shot.until - at) * .5, .5, 1.6);
    return t => {
      for (const [w, e] of rows) { const p = smooth(sung(t, w, shot)); e.style.opacity = p * .95; }
      el.style.transform = `scale(${(1 + .05 * part(t, shot.at, 7)).toFixed(4)})`; if (!window.frozen && Math.abs(t - c.at) < .03) return; c.at = t; // 30 times a second, like the air
      g.clearRect(0, 0, c.width, c.height); g.globalCompositeOperation = 'lighter'; const far = part(t, at - .05, length) * (stars.length - 1); g.strokeStyle = '#cfe2ff'; g.lineWidth = Math.max(1, H * .0012 * k); g.globalAlpha = .55; g.beginPath(); g.moveTo(stars[0][0] * k, stars[0][1] * k);
      for (let i = 1; i <= Math.ceil(far); i++) { const q = Math.min(1, far - i + 1), a = stars[i - 1], b = stars[i]; g.lineTo((a[0] + (b[0] - a[0]) * q) * k, (a[1] + (b[1] - a[1]) * q) * k); } if (far > 0) g.stroke();
      const spot = air.spot('#a9c8ff'); stars.forEach((p, i) => { const on = smooth(clamp(far - i + 1)); if (!on || t < at - .05) return; const d = H * .03 * k * big[i] * (.85 + .25 * Math.sin(t * 3 + i * 2)) * on * (1 + .8 * (1 - on)); g.globalAlpha = on; g.drawImage(spot, p[0] * k - d, p[1] * k - d, d * 2, d * 2); });
    };
  },
  /** The words along the path of a small planet that goes ahead of them. */
  Orbit(el, shot, words, r) {
    const W = innerWidth, H = innerHeight, ns = 'http://www.w3.org/2000/svg', make = (to, tag, at) => { const e = document.createElementNS(ns, tag); for (const [k, v] of Object.entries(at)) e.setAttribute(k, v); to.append(e); return e; }, plain = words.every(w => latin(w.text)), up = r() < .7, R = W * (.62 + .2 * r()), cy = up ? H * .42 + R : H * .5 - R, wide = .74 * W / 2 / R; // half the arc the words may take
    const svg = make(el, 'svg', { class: 'stars', viewBox: `0 0 ${W} ${H}` }), id = 'o' + shot.seed + (el.isConnected ? '' : 'm'), a0 = up ? -Math.PI / 2 - .9 : Math.PI / 2 + .9, spin = make(svg, 'g', {}), spot = a => [W / 2 + R * Math.cos(a), cy + R * Math.sin(a)], [sx, sy] = spot(a0), [ex, ey] = spot(up ? a0 + 1.8 : a0 - 1.8);
    const track = make(spin, 'path', { id, d: `M${sx} ${sy}A${R} ${R} 0 0 ${up ? 1 : 0} ${ex} ${ey}`, class: 'track' }), whole = track.getTotalLength(); make(spin, 'path', { d: `M${W / 2 - R * 1.16} ${cy}a${R * 1.16} ${R * 1.16} 0 1 1 ${R * 2.32} 0a${R * 1.16} ${R * 1.16} 0 1 1 ${-R * 2.32} 0`, class: 'track faint' });
    const text = make(spin, 'text', { class: 'arc' + (plain ? '' : ' joined') }), along = make(text, 'textPath', { href: '#' + id, startOffset: '50%', 'text-anchor': 'middle' }), spans = words.map((w, i) => { const e = make(along, 'tspan', {}); e.textContent = (i ? ' ' : '') + w.text; return e; }); text.style.fontSize = '100px'; const size = Math.min(100 * wide * 2 * R / Math.max(1, along.getComputedTextLength()), H * (plain ? .17 : .16)); text.style.fontSize = size + 'px'; text.setAttribute('dy', -size * .22);
    const total = along.getComputedTextLength(), ends = []; let sum = 0; for (const e of spans) { sum += e.getComputedTextLength(); ends.push((sum - total / 2) / R); }
    // These words are no elements of the page, so they say themselves where they are; what comes to them turns with them.
    const beside = el.host = add(el, 'keep'); beside.style.transformOrigin = `${W / 2}px ${cy}px`; words.forEach((w, i) => { const b = i ? ends[i - 1] : -total / 2 / R, m = (b + ends[i]) / 2, long = (ends[i] - b) * R - size * .2, tilt = Math.abs(m), [x, y] = [W / 2 + (R + (up ? 1 : -1) * size * .55) * Math.sin(m), cy + (up ? -1 : 1) * (R + (up ? 1 : -1) * size * .55) * Math.cos(m)], w1 = long * Math.cos(tilt) + size * .8 * Math.sin(tilt), h1 = long * Math.sin(tilt) + size * .8 * Math.cos(tilt); w.box = { x: x - w1 / 2, y: y - h1 / 2, w: w1, h: h1, tall: size * .8 }; });
    const planet = make(svg, 'circle', { r: H * .013, class: 'planet' }), halo = make(svg, 'circle', { r: H * .035, class: 'halo' });
    return t => {
      let a = -total / 2 / R - .06; words.forEach((w, i) => { const p = smooth(sung(t, w, shot)); spans[i].style.opacity = p; const next = words[i + 1]?.at ?? w.end ?? shot.until; if (t >= w.at) a = (i ? ends[i - 1] : -total / 2 / R) + (ends[i] - (i ? ends[i - 1] : -total / 2 / R)) * smooth(part(t, w.at, clamp((next - w.at) * .8, .2, .8))) + .035; });
      const turn = (song.calm ? 0 : 1) * (part(t, shot.at, 8) - .3) * -5, on = turn * Math.PI / 180, angle = up ? -Math.PI / 2 + a + on : Math.PI / 2 - a + on, [px, py] = spot(angle); spin.setAttribute('transform', `rotate(${turn.toFixed(3)} ${W / 2} ${cy})`); beside.style.transform = `rotate(${turn.toFixed(3)}deg)`; for (const e of [planet, halo]) { e.setAttribute('cx', px); e.setAttribute('cy', py); } track.style.strokeDashoffset = 0; el.style.transform = `scale(${(1 + .03 * part(t, shot.at, 7)).toFixed(4)})`;
    };
  },
});
/** Shows an element from where reading begins; the edge is soft, about a letter wide. */
function uncover(e, p, way) { if (p <= 0) { e.style.opacity = 0; return; } e.style.opacity = 1; const m = p >= 1 ? 'none' : `linear-gradient(${way},#000 ${(p * 125 - 25).toFixed(1)}%,#0000 ${(p * 125).toFixed(1)}%)`; if (e.mask !== m) { e.mask = m; e.style.maskImage = m; } }
