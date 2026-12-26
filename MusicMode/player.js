// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.
'use strict';

// Plays a montage (Services/Montage.cs). Everything on screen follows from the song's position alone, so
// pausing and seeking just work, and any moment can be drawn on its own.
const $ = id => document.getElementById(id), stage = $('stage');
const drawnBack = new Scenery($('drawn')), pictures = new Pictures($('back'), $('front'), $('air'));
const send = (type, value) => window.chrome?.webview?.postMessage(JSON.stringify({ type, value }));
const Styles = ['Auto', 'Cinematic', 'Hype', 'Clean', 'Dreamy'];
const LEAD = 0.1; // words come a little early rather than late

let song = null, shown = null, level = 0;
const clock = { at: 0, stamp: performance.now(), playing: false };
const now = () => clock.playing ? clock.at + (performance.now() - clock.stamp) / 1000 : clock.at;

// ---- motion
const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
const part = (t, from, length) => clamp((t - from) / length);
const out = x => x >= 1 ? 1 : 1 - Math.pow(2, -10 * x);
const smooth = x => x * x * (3 - 2 * x);
const random = seed => () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
// Letters that may stand apart; joined scripts (Arabic, Hindi, Tamil, …) stay whole words.
const separable = text => /^[\u0000-\u058F\u2010-\u2027\u3040-\u30FF\u4E00-\u9FFF\uAC00-\uD7A3]*$/.test(text);

const latin = text => /^[\u0000-\u058F\u2010-\u2027]*$/.test(text);

// ---- building blocks
const add = (parent, cls, text, tag = 'div') => { const e = document.createElement(tag); e.className = cls; if (cls[0] === 'w') e.dir = 'auto'; if (text !== undefined) e.textContent = text; parent.append(e); return e; };
const letters = (e, text) => { e.textContent = ''; return (separable(text) ? [...text] : [text]).map(c => add(e, 'l', c === ' ' ? '\u00a0' : c, 'span')); };
/** The largest font size at which the element fits. */
const fit = (e, width, height) => {
  if (!latin(e.textContent)) { e.style.lineHeight = 1.45; e.style.letterSpacing = 0; } // room for the marks above and below, and nothing torn apart
  e.style.fontSize = '200px'; const w = e.offsetWidth || 1, h = e.offsetHeight || 1, size = 200 * Math.min(width / w, height / h);
  e.style.fontSize = size + 'px'; return { size, width: w * size / 200, height: h * size / 200 };
};
const put = (e, x, y) => { e.style.left = x + 'px'; e.style.top = y + 'px'; };

function wordsOf(shot) {
  const line = song.lines[shot.line];
  if (line?.words) return line.words.slice(shot.from, shot.from + shot.count).map(w => ({ text: w.text.trim(), at: w.at, end: w.end }));
  return (line?.text ?? '').split(/\s+/).filter(Boolean).map(text => ({ text, at: shot.at, whole: true })); // no times: all at once
}

/** A long note: the last letter goes on, along a curve, until the singer stops. Only with real word times. */
function held(main, word, shot, x, W) {
  const length = (word.end ?? 0) - word.at; if (word.whole || song.lines[shot.line]?.guessed || song.calm || length < 1.1 || length > 9 || !latin(word.text)) return null;
  const letter = [...word.text].filter(c => /\p{L}/u.test(c)).at(-1); if (!letter) return null;
  const e = add(main.parentElement, 'w hand'); e.style.cssText += `;color:${song.colors.lead};font-size:${main.style.fontSize}`; const one = add(e, 'l', letter, 'span'), step = one.offsetWidth * .8, from = x + main.offsetWidth, n = Math.min(9, Math.floor((W * .98 - from) / step)); one.remove();
  if (n < 2) { e.remove(); return null; } put(e, from, parseFloat(main.style.top)); e.style.transformOrigin = '0 50%';
  const list = Array.from({ length: n }, (_, i) => { const l = add(e, 'l', letter, 'span'); l.style.position = 'absolute'; l.style.left = i * step + 'px'; return l; });
  return t => { e.style.top = main.style.top; list.forEach((l, i) => { const p = smooth(part(t, word.at + .45 + (length - .5) * i / n, .18)), up = Math.sin((i + 1) / n * 2.6 + t * 2) * .05 * (i + 1) / n; l.style.opacity = p * (1 - .65 * i / n); l.style.transform = `translateY(${up - .012 * i}em) rotate(${(up * 60).toFixed(2)}deg) scale(${1 - .05 * i})`; }); };
}

// ---- layouts: each builds its elements and returns what to do for a moment t
const Layouts = {
  Lead(el, shot, words, r) {
    const W = innerWidth, H = innerHeight, rtl = /[\u0590-\u08FF]/.test(words.map(w => w.text).join(''));
    if (words[0]?.whole && words.length > 5) return Layouts.Line(el, shot, words, r);
    let lead = shot.lead - shot.from;
    lead = clamp(lead, 0, words.length - 1);
    const scene = last(song.montage.scenes, shot.at), side = pictures.side(scene) ?? 'lcr'[Math.floor(r() * 3)]; // beside what the photo shows
    const plain = words.every(w => latin(w.text)), way = plain && words.length > 1 ? r() : 1; // which of the ways to set them
    if (way < .22 && words.length > 2 && !song.calm) return Layouts.Trail(el, shot, words, r, lead, side);
    const across = way < .55 && words.length <= 4; // the small words written right across the big one
    const main = add(el, 'w hand', words[lead].text); main.style.color = song.colors.lead;
    // As large as there is room for it: smaller, if it would be hidden by what is near.
    const wide = W * (side === 'c' ? .66 : .43), high = H * (plain ? .5 : .66), rowsAt = [lead > 0, lead < words.length - 1]; let size;
    for (const k of [1, .82, .66]) {
      size = fit(main, wide * k, high * k); const small = across ? 0 : Math.max(size.size * .27, H * .06), x = { l: W * .08, c: (W - size.width) / 2, r: W * .92 - size.width }[side];
      const top = H * .05 + (rowsAt[0] ? small : 0), [all, most] = pictures.covered(scene, x / W, top / H, size.width / W, (size.height * .85 + (rowsAt[1] ? small : 0)) / H); if (all <= .15 && most <= .5) break;
      if (k === .66) size = fit(main, wide, high);
    }
    if (across) return Layouts.Across(el, shot, words, r, { main, size, side, scene, lead });
    const rows = [[words.slice(0, lead), -1], [words.slice(lead + 1), 1]].filter(([w]) => w.length).map(([group, side]) => {
      const row = add(el, 'w small', group.map(w => w.text).join(' ')); row.style.color = song.colors.lead;
      const s = fit(row, Math.max(size.width, W * .3), Math.max(size.size * .27, H * .06)); row.textContent = '';
      const parts = group.map((w, i) => { if (i) add(row, 'l', '\u00a0', 'span'); const e = add(row, 'l', undefined, 'span'); return [w, letters(e, w.text)]; });
      return { row, side, s, parts };
    });
    const above = rows.find(x => x.side < 0)?.s.height ?? 0, below = rows.find(x => x.side > 0)?.s.height ?? 0;
    const x = { l: W * .08, c: (W - size.width) / 2, r: W * .92 - size.width }[side], usual = clamp(H * .4 - (size.height + above + below) / 2, H * .06, H) + above;
    // Behind what is near, as low as it can be read: never much of the word, or of any letter, and nothing of the small words.
    let y = null; for (let at = usual + H * .16; at >= H * .05 + above; at -= H * .02) { const [all, most] = pictures.covered(scene, x / W, (at + size.height * .1) / H, size.width / W, size.height * .8 / H), [low] = below ? pictures.covered(scene, x / W, (at + size.height) / H, size.width / W, below / H) : [0]; if (all <= .2 && most <= .55 && low <= .04) { y = at; break; } }
    const behind = y !== null && pictures.covered(scene, x / W, y / H, size.width / W, (size.height + below) / H)[1] > 0; if (!behind) y = usual; el.behind = behind;
    put(main, x, y); for (const { row, side, s } of rows) put(row, rtl ? x + size.width - s.width : x + size.size * .02, side < 0 ? y - s.height * .9 : y + size.height * .96);
    if (plain && !behind && !song.calm && size.size > H * .3) { const ghost = add(el, 'w hand echo', words[lead].text); ghost.style.cssText += `;color:${song.colors.lead};font-size:${size.size * 2.1}px`; put(ghost, x - size.width * .5, y - size.height * .55); el.prepend(ghost); el.ghost = ghost; }
    const tail = held(main, words[lead], shot, x, W);
    const tilt = letters(main, words[lead].text).map(e => ({ e, y: (r() - .5) * .05, turn: (r() - .5) * 3 })); // written by hand, so never quite in line
    const write = (list, w, t, blur) => {
      const next = w.end ?? words[words.indexOf(w) + 1]?.at ?? shot.until, step = Math.min(.09, clamp(next - w.at, .15, 1.2) * .6 / list.length);
      list.forEach((item, i) => {
        const e = item.e ?? item, p = smooth(part(t, w.at + i * step, song.calm ? .5 : .28));
        e.style.opacity = p; e.style.filter = blur && p > .1 && p < .9 ? `blur(${[4, 8, 16][Math.floor((1 - p) * 3)]}px)` : 'none'; // three sizes only: the browser keeps the memory of each
        if (item.e) e.style.transform = `translateY(${item.y + (1 - p) * .06}em) rotate(${item.turn}deg)`;
      });
    };
    return t => {
      write(tilt, words[lead], t, true); tail?.(t); if (el.ghost) { const p = smooth(part(t, words[lead].at, .6)); el.ghost.style.opacity = .07 * p; el.ghost.style.transform = `translateX(${(-2 * part(t, shot.at, 6)).toFixed(3)}vw)`; }
      for (const { parts } of rows) for (const [w, list] of parts) write(list, w, t, false);
      el.style.transform = `scale(${1 + .035 * part(t, shot.at, 6)})`;
    };
  },
  Across(el, shot, words, r, { main, size, side, scene, lead }) { // capitals as large as they get, the rest written across them
    const W = innerWidth, H = innerHeight, x = { l: W * .08, c: (W - size.width) / 2, r: W * .92 - size.width }[side], big = words[lead], groups = [[words.slice(0, lead), .12], [words.slice(lead + 1), .62]].filter(([g]) => g.length);
    let y = null; for (let at = H * .3; at >= H * .05; at -= H * .02) { const [all, most] = pictures.covered(scene, x / W, at / H, size.width / W, size.height * .85 / H); if (all <= .15 && most <= .5) { y = at; break; } }
    el.behind = y !== null && pictures.covered(scene, x / W, y / H, size.width / W, size.height / H)[1] > 0; y ??= H * .4 - size.height / 2; put(main, x, y);
    const capitals = letters(main, big.text), rows = groups.map(([group, down]) => {
      const e = add(el, 'w script', group.map(w => w.text).join(' ')), s = fit(e, Math.max(size.width * .8, W * .22), Math.max(size.height * .3, H * .08)); e.textContent = '';
      put(e, x + (size.width - s.width) * (down < .5 ? .1 : .85), y + size.height * down); e.style.transform = 'rotate(-5deg)';
      return group.map((w, i) => { if (i) add(e, 'l', '\u00a0', 'span'); const s = add(e, 'l', w.text, 'span'); return [w, s]; });
    }).flat();
    return t => {
      const p = out(part(t, big.at, song.calm ? .8 : .5)); capitals.forEach((e, i) => { e.style.opacity = smooth(part(t, big.at + i * .02, .16)); e.style.transform = `translateY(${((1 - p) * (i % 2 ? .3 : -.3)).toFixed(3)}em)`; });
      for (const [w, e] of rows) { const next = words[words.indexOf(w) + 1]?.at ?? w.end ?? w.at + .5, q = smooth(part(t, w.at, clamp(next - w.at, .2, .6))); e.style.opacity = q ? 1 : 0; e.style.clipPath = q < 1 ? `inset(-40% ${((1 - q) * 100).toFixed(1)}% -40% -10%)` : 'none'; } // written from left to right
      el.style.transform = `scale(${1 + .04 * part(t, shot.at, 6)})`;
    };
  },
  Trail(el, shot, words, r, lead, side) { // word after word in steps, and the camera goes along
    const W = innerWidth, H = innerHeight, room = { l: -.17, c: 0, r: .17 }[side] * W, way = r() < .5 ? 1 : -1; let y = 0, x = 0;
    const list = words.map((w, i) => {
      const big = i === lead, e = add(el, big ? 'w hand' : i % 2 ? 'w script' : 'w hand', w.text), s = fit(e, W * (big ? .62 : .3), H * (big ? .46 : .17)); e.style.color = big ? song.colors.lead : '';
      if (i) x += way * W * (.05 + .05 * r()); const at = { w, e, s, x: x - (big ? s.width * .3 : 0), y, ls: letters(e, w.text).map(e => ({ e, fall: .3 + .5 * r() })) }; y += s.height * (big ? .98 : 1.02); return at;
    });
    for (const it of list) put(it.e, W / 2 + it.x, it.y);
    const sum = list.at(-1).y + list.at(-1).s.height, middle = -(Math.min(...list.map(k => k.x)) + Math.max(...list.map(k => k.x + k.s.width))) / 2 + room, whole = Math.min(1, H * .8 / sum); el.style.transformOrigin = '50% 50%';
    const spot = i => [room - (list[i].x + list[i].s.width * .4), H * .42 - (list[i].y + list[i].s.height / 2)];
    return t => {
      let i = 0; while (i + 1 < list.length && list[i + 1].w.at <= t) i++;
      const [ax, ay] = spot(Math.max(0, i - 1)), [bx, by] = spot(i), p = i ? 1 - Math.pow(1 - part(t, list[i].w.at - .02, .55), 3) : 1; // ends on the whole sentence, if there's time
      const end = shot.until - list.at(-1).w.at > 1 ? smooth(part(t, list.at(-1).w.at + .45, .7)) : 0, mix = (a, b) => a + (b - a) * end, k = mix(1, whole), sx = mix(ax + (bx - ax) * p, middle), sy = mix(ay + (by - ay) * p, H / 2 - sum / 2);
      el.style.transform = `scale(${k.toFixed(4)}) translate(${sx.toFixed(1)}px,${sy.toFixed(1)}px)`;
      list.forEach(({ w, ls }, k) => ls.forEach(({ e, fall }, n) => { const q = 1 - Math.pow(1 - part(t, w.at + n * .025, .4), 3); e.style.opacity = q * (k < i - 1 ? .45 + .55 * end : 1); e.style.transform = `translateY(${(-(1 - q) * fall).toFixed(3)}em)`; }));
    };
  },
  Line(el, shot, words, r) { // a whole line, hand-lettered in rows
    const box = add(el, 'flow hand'); box.dir = 'auto'; box.style.cssText = `width:${innerWidth * .74}px;left:${innerWidth * .13}px;text-align:center;color:${song.colors.lead}`;
    let size = innerHeight * .26; const list = words.map((w, i) => { if (i) box.append(' '); return add(box, 'w', w.text, 'span'); });
    do { box.style.fontSize = size + 'px'; size *= .93; } while (box.offsetHeight > innerHeight * .56 && size > 20);
    box.style.top = innerHeight * .4 - box.offsetHeight / 2 + 'px';
    return t => list.forEach((e, i) => { const p = smooth(part(t, shot.at + i * .05, .45)); e.style.opacity = p; e.style.transform = `translateY(${(1 - p) * .1}em)`; });
  },
  Slam(el, shot, words, r) {
    const list = words.map(w => { const e = add(el, 'w big', w.text), s = fit(e, innerWidth * .86, innerHeight * .8); put(e, (innerWidth - s.width) / 2, (innerHeight - s.height) / 2); return e; });
    return t => list.forEach((e, i) => {
      const here = t >= (i ? words[i].at : shot.at) && !(i + 1 < words.length && t >= words[i + 1].at), p = out(part(t, words[i].at, .22));
      e.style.visibility = here ? 'visible' : 'hidden'; if (here) e.style.transform = `scale(${1.5 - .5 * p + .03 * part(t, words[i].at, 2)})`;
    });
  },
  Stack(el, shot, words, r) {
    const n = words.length, room = innerHeight * .84 / n, right = r() < .3; let y = 0;
    const list = words.map((w, i) => { const e = add(el, 'w big', w.text), s = fit(e, innerWidth * .8, Math.min(room, innerHeight * .4)); const at = { e, s, y, side: i % 2 ? 1 : -1 }; y += s.height * 1.02; return at; });
    for (const it of list) { put(it.e, right ? innerWidth * .94 - it.s.width : innerWidth * .06, (innerHeight - y) / 2 + it.y); it.e.style.transformOrigin = right ? '100% 50%' : '0 50%'; }
    return t => list.forEach(({ e, side }, i) => { const p = out(part(t, words[i].at, .3)); e.style.opacity = t >= words[i].at ? 1 : 0; e.style.transform = `translateX(${(1 - p) * side * 45}vw)`; });
  },
  Poster(el, shot, words, r) {
    const per = words.length > 3 ? 2 : 1, rows = []; let y = 0;
    for (let i = 0; i < words.length; i += per) {
      const row = add(el, 'w big'), list = words.slice(i, i + per).map((w, k) => { if (k) row.append(' '); return [w, add(row, 'l', w.text, 'span')]; });
      const s = fit(row, innerWidth * .8, innerHeight * .62); rows.push({ row, list, s, y }); y += s.height;
    }
    const all = Math.min(1, innerHeight * .88 / y); // too tall: everything smaller together
    for (const { row, s, y: at } of rows) { row.style.fontSize = s.size * all + 'px'; put(row, (innerWidth - s.width * all) / 2, (innerHeight - y * all) / 2 + at * all); }
    return t => { for (const { list } of rows) for (const [w, e] of list) { const p = out(part(t, w.at, .25)); e.style.opacity = t >= w.at ? 1 : 0; e.style.transform = `translateY(${(1 - p) * .35}em) scaleY(${1.3 - .3 * p})`; } };
  },
  Split(el, shot, words, r) {
    const half = Math.ceil(words.length / 2), sides = [words.slice(0, half), words.slice(half)];
    const list = sides.flatMap((group, k) => {
      const row = add(el, 'w big'), parts = group.map((w, i) => { if (i) row.append(' '); return [w, add(row, 'l', w.text, 'span'), k]; });
      const s = fit(row, innerWidth * .7, innerHeight * .4); put(row, k ? innerWidth * .95 - s.width : innerWidth * .05, k ? innerHeight * .94 - s.height : innerHeight * .06); return parts;
    });
    return t => { for (const [w, e, k] of list) { const p = out(part(t, w.at, .3)); e.style.opacity = t >= w.at ? 1 : 0; e.style.transform = `translateY(${(1 - p) * (k ? 1 : -1)}em)`; } };
  },
  Echo(el, shot, words, r) {
    const text = words.map(w => w.text).join(' '), rows = [];
    for (let i = -2; i <= 2; i++) { const e = add(el, 'w big' + (i ? ' outline' : ''), text), s = fit(e, innerWidth * .88, innerHeight * .3); put(e, (innerWidth - s.width) / 2, innerHeight / 2 + (i - .5) * s.height * 1.02); rows.push([e, i]); }
    const main = rows[2][0]; main.textContent = ''; const list = words.map((w, i) => { if (i) main.append(' '); return [w, add(main, 'l', w.text, 'span')]; });
    return t => { for (const [w, e] of list) e.style.opacity = t >= w.at ? 1 : .15; for (const [e, i] of rows) if (i) { const p = out(part(t, shot.at + Math.abs(i) * .1, .4)); e.style.opacity = p * (.75 - .2 * Math.abs(i)); e.style.transform = `translateX(${i * (3 + 4 * part(t, shot.at, 4))}vw)`; } };
  },
  Spread(el, shot, words, r) {
    const list = words.map((w, k) => { const e = add(el, 'w big', w.text), s = fit(e, innerWidth * .55, innerHeight * .5 / words.length); put(e, (innerWidth - s.width) / 2, innerHeight / 2 + (k - words.length / 2) * s.height); return [w, letters(e, w.text), (innerWidth * .9 - s.width) / Math.max(1, [...w.text].length - 1)]; });
    return t => { for (const [w, ls, room] of list) { const open = smooth(part(t, w.at, Math.max(.8, (w.end ?? shot.until) - w.at))); ls.forEach((e, i) => { e.style.opacity = t >= w.at ? 1 : 0; e.style.transform = `translateX(${(i - (ls.length - 1) / 2) * room * open}px)`; }); } };
  },
  Drift(el, shot, words, r, small) {
    const box = add(el, 'flow soft'); box.dir = 'auto'; let size = innerHeight * (small ? .07 : .13); const width = innerWidth * (small ? .36 : .72);
    const list = words.map((w, i) => { if (i) box.append(' '); return [w, add(box, 'w', w.text, 'span')]; });
    box.style.width = width + 'px'; do { box.style.fontSize = size + 'px'; size *= .93; } while (box.offsetHeight > innerHeight * (small ? .3 : .7) && size > 14);
    const x = small ? innerWidth * .06 : (innerWidth - width) * (.2 + .6 * r()); box.style.left = x + 'px'; box.style.top = small ? innerHeight * .88 - box.offsetHeight + 'px' : (innerHeight - box.offsetHeight) / 2 + 'px';
    return t => { list.forEach(([w, e], i) => { const p = smooth(part(t, w.at + (w.whole ? i * .04 : 0), .4)); e.style.opacity = p; e.style.transform = `translateY(${(1 - p) * .18}em)`; }); if (!small) box.style.transform = `translateX(${-1.5 * part(t, shot.at, 6)}vw)`; };
  },
  Quiet: (el, shot, words, r) => Layouts.Drift(el, shot, words, r, true),
  Title(el, shot, words, r) {
    const hand = song.style === 'Cinematic', title = add(el, 'w ' + (hand ? 'hand' : 'big'), song.title), s = fit(title, innerWidth * .74, innerHeight * .34); if (hand) title.style.color = song.colors.lead;
    const y = innerHeight * .4 - s.height / 2, x = (innerWidth - s.width) / 2; put(title, x, y);
    const artist = add(el, 'w ' + (hand ? 'small' : 'soft'), song.artist), a = fit(artist, innerWidth * .6, innerHeight * .07); put(artist, (innerWidth - a.width) / 2, y + s.height * 1.04);
    return t => { const p = smooth(part(t, shot.at, .9)); title.style.opacity = p; title.style.transform = `translateY(${(1 - p) * .08}em)`; artist.style.opacity = .85 * smooth(part(t, shot.at + .4, .9)); };
  },
  Empty: () => () => { },
};

function build(shot) {
  const el = add(stage, 'shot'), has = e => shot.effects.includes(e), words = shot.line >= 0 ? wordsOf(shot) : [], r = random(shot.seed);
  if (has('Swap')) { add(el, 'plane'); el.style.color = song.colors.ink; }
  const inner = add(el, 'shot'); if (has('Swap')) inner.style.color = song.colors.ink;
  const update = shot.line >= 0 && !words.length ? () => { } : Layouts[shot.layout](inner, shot, words, r), hits = shot.layout === 'Slam' ? words.map(w => w.at) : [shot.at];
  const soft = shot.enter === 'Fade', leave = Math.min(.3, (shot.until - shot.at) * .25);
  stage.style.zIndex = inner.behind ? 'auto' : 1; // in front of everything, or behind what is near
  return t => {
    update(t); const p = out(part(t, shot.at, .35)); let x = 0, y = 0, scale = 1 + (song.calm ? 0 : level * .015);
    if (shot.enter === 'Punch') scale *= 1.2 - .2 * p; else if (shot.enter === 'Whip') x += (1 - p) * innerWidth * .7;
    if (has('Shake')) { let hit = hits[0]; for (const h of hits) if (h <= t) hit = h; const a = innerHeight * .016 * Math.exp(-Math.max(0, t - hit) * 11); x += a * Math.sin(t * 83 + shot.seed); y += a * Math.cos(t * 71); }
    if (has('Ghost')) { const d = innerWidth * .014 * (1 - part(t, shot.at, .4)); inner.style.textShadow = d > .3 ? `${d}px 0 ${song.colors.hot}, ${-d}px 0 ${song.colors.second}` : 'none'; }
    el.style.transform = `translate(${x}px,${y}px) scale(${scale})`;
    el.style.opacity = soft ? Math.min(part(t, shot.at, .15), 1 - smooth(part(t, shot.until - leave, leave))) : 1;
  };
}

// ---- drawing one moment
const last = (list, t) => { let a = 0, b = list.length - 1; while (a < b) { const m = (a + b + 1) >> 1; if (list[m].at <= t) a = m; else b = m - 1; } return list[a]; };
// The photos are only moved, by the compositor. The drawn backgrounds and the snow are
// slow, so fewer pixels and 30 redraws a second do.
let quality = 1, drawn = null, painted = { scene: null, stamp: 0 };
function draw(t) {
  if (!song) return;
  const { scenes, shots } = song.montage, scene = last(scenes, t), next = scenes[scenes.indexOf(scene) + 1], shot = last(shots, t);
  // Into the next scene: a fast pan, or a dip to dark in the calm version.
  const change = Math.max(scene === scenes[0] ? 0 : 1 - part(t, scene.at, .28), next ? part(t, next.at - .14, .14) : 0), pan = change * change * (next && t > next.at - .14 ? -1 : 1);
  const stamp = performance.now(), paint = window.frozen || painted.scene !== scene || stamp - painted.stamp > 30;
  if (paint) painted = { scene, stamp };
  pictures.show(scene); pictures.move(scene, t, song.calm ? 0 : level, song.calm);
  if (paint) { drawnBack.draw(scene, t, song.calm ? 0 : level, quality * .7); pictures.breathe(scene, t, song.calm); }
  {
    const c = $('world').style;
    if (song.calm || song.style === 'Dreamy') { c.opacity = 1 - change; c.transform = 'none'; }
    else if (song.style === 'Cinematic') { c.opacity = 1; c.transform = !change ? 'none' : (t >= scene.at ? scene : next).seed % 4 ? `translateX(${pan * 9}vw) scale(${1 + change * .3})` : `rotate(${pan * 16}deg) scale(${1 + change * .7})`; } // now and then the camera turns
    else { c.opacity = 1; c.transform = change && t >= scene.at ? `scale(${1 + .08 * change * change})` : 'none'; }
  }
  $('front').style.transform = $('world').style.transform; if (song.style !== 'Cinematic' || song.calm) $('front').style.opacity = $('world').style.opacity;
  // A blur over the whole screen would do, but the browser keeps the memory of every size of it.
  if (song.style === 'Cinematic' && !song.calm) pictures.rush(clamp(change * 1.7));
  if (next && next.at - t < 4 && pictures.shown === scene) pictures.make(next); // ahead of the cut
  if (shown?.shot !== shot) { stage.textContent = ''; shown = { shot, update: build(shot) }; }
  stage.style.visibility = t < shot.until ? 'visible' : 'hidden'; shown.update(t);
  $('flash').style.opacity = shot.effects.includes('Flash') ? .55 * (1 - part(t, shot.at, .22)) : 0;
}

let frames = [], previous = 0;
function frame(stamp) {
  requestAnimationFrame(frame); if (!song || window.frozen) return;
  const t = Math.max(0, now() + LEAD);
  if (t !== drawn) { drawn = t; draw(t); } // paused: nothing to redraw
  if (clock.playing && previous) { frames.push(stamp - previous); if (frames.length >= 90) { frames.sort((a, b) => a - b); if (frames[60] > 24 && quality > .6) quality -= .2; frames = []; } } // too slow here: coarser backgrounds
  previous = stamp;
}
requestAnimationFrame(frame);
addEventListener('resize', () => { pictures.clear(); shown = drawn = painted.scene = null; });

// ---- messages from the island
let asked = 0;
async function load(m) {
  const turn = ++asked;
  await Promise.all(['700 200px Hand', '400 100px Hand'].map(f => document.fonts.load(f)));
  if (turn !== asked) return; // another song came meanwhile
  await pictures.load(m.montage, m.colors); if (turn !== asked) return;
  drawnBack.colors(m.colors, m.montage.calm); drawnBack.prepare(m.montage.scenes);
  song = { ...m, style: m.montage.style, calm: m.montage.calm }; shown = drawn = painted.scene = null;
  for (const [k, v] of Object.entries(m.colors)) document.documentElement.style.setProperty('--' + k, v);
  $('name').textContent = m.artist ? `${m.title} · ${m.artist}` : m.title; $('style').textContent = 'Style: ' + m.chosen + (m.chosen === 'Auto' ? ` (${song.style})` : '');
  await placeStills(); if (turn !== asked) return;
  document.body.style.setProperty('visibility', 'visible'); send('ready');
}
// Pictures made for the song (Services/AiStills.cs) can be there before the page has loaded the song itself.
let stills = [];
const placeStills = () => { const mine = stills.filter(s => s.set === song?.set); stills = stills.filter(s => s.set > (song?.set ?? 0)); return Promise.all(mine.map(s => pictures.still(s).catch(e => send('error', 'still: ' + e)))); };
/** For test pictures: draws a moment once its scene is there. */
window.drawWhole = async t => { const scene = last(song.montage.scenes, t); pictures.make(scene); await pictures.ready.get(scene)?.done; painted.scene = null; draw(t); };
window.receive = m => {
  if (m.type === 'song') load(m).catch(e => send('error', String(e)));
  else if (m.type === 'still') { stills.push(m); placeStills(); }
  else if (m.type === 'level') level += (m.value - level) * .5;
  else if (m.type === 'clock') {
    const error = m.position - now(), jump = Math.abs(error) > .25 || clock.playing !== m.playing || !m.playing;
    clock.at = jump ? m.position : now() + error * .2; clock.stamp = performance.now(); clock.playing = m.playing; // small differences are drift: glide
    $('play').innerHTML = m.playing ? '&#xE769;' : '&#xE768;';
  }
};
window.chrome?.webview?.addEventListener('message', e => window.receive(e.data));

// ---- controls
let hide = 0;
const pointer = () => { document.body.classList.add('pointer'); clearTimeout(hide); hide = setTimeout(() => { if (!$('bar').matches(':hover')) document.body.classList.remove('pointer'); }, 2500); };
let where = null;
addEventListener('mousemove', e => { if (where && Math.hypot(e.screenX - where[0], e.screenY - where[1]) < 4) return; if (where) pointer(); where = [e.screenX, e.screenY]; });
addEventListener('mousedown', pointer); addEventListener('contextmenu', e => e.preventDefault());
const actions = { prev: () => send('previous'), next: () => send('next'), play: () => send('play'), close: () => send('close'), remix: () => send('remix'), style: () => song && send('style', Styles[(Styles.indexOf(song.chosen) + 1) % Styles.length]) };
for (const [id, act] of Object.entries(actions)) $(id).addEventListener('click', act);
addEventListener('keydown', e => {
  const act = { Escape: 'close', ' ': 'play', ArrowLeft: 'prev', ArrowRight: 'next', r: 'remix', s: 'style' }[e.key.length === 1 ? e.key.toLowerCase() : e.key];
  if (act && !e.repeat && !(e.key === ' ' && document.activeElement?.tagName === 'BUTTON')) { e.preventDefault(); actions[act](); }
});
addEventListener('error', e => send('error', `${e.message} (${e.filename}:${e.lineno})`));
send('loaded');
