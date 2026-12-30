// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// Plays a montage (Services/Montage.cs). Everything on screen follows from the song's position alone, so
// pausing and seeking just work, and any moment can be drawn on its own.
const $ = id => document.getElementById(id), stage = $('stage');
const send = (type, value) => window.chrome?.webview?.postMessage(JSON.stringify({ type, value }));
addEventListener('unhandledrejection', e => send('error', String(e.reason?.stack ?? e.reason)));
addEventListener('error', e => send('error', `${e.message} (${e.filename}:${e.lineno})`));
const random = seed => () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
const drawnBack = new Scenery($('drawn')), pictures = new Pictures($('back'), $('front')), air = new Air($('air')), keepsakes = new Keepsakes();
const Styles = ['Auto', 'Cinematic', 'Hype', 'Clean', 'Dreamy', 'Theatre', 'Cosmos', 'Collage'];
const LEAD = 0.1; // words come a little early rather than late

let effects = new Map(), worlds = null, collage = null, song = null, soul = null, shown = null, level = 0;
const clock = { at: 0, stamp: performance.now(), playing: false, rate: 1 }; // rate: 0 while the player waits for data
const now = () => clock.playing ? clock.at + (performance.now() - clock.stamp) / 1000 * clock.rate : clock.at;

// ---- motion
const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
const part = (t, from, length) => clamp((t - from) / length);
const out = x => x >= 1 ? 1 : 1 - Math.pow(2, -10 * x);
const smooth = x => x * x * (3 - 2 * x);
// Letters that may stand apart; joined scripts (Arabic, Hindi, Tamil, …) stay whole words.
const separable = text => /^[\u0000-\u058F\u2010-\u2027\u3040-\u30FF\u4E00-\u9FFF\uAC00-\uD7A3]*$/.test(text);

const latin = text => /^[\u0000-\u058F\u2010-\u2027]*$/.test(text);

// ---- building blocks
/** How far a word is with coming in over so many seconds (0 to 1): done as it's sung. So it begins before its time, or goes faster if its shot has only just begun. */
const sung = (t, w, shot, time = .3) => { const long = clamp(Math.min(time, w.at - shot.at + Readable), .05, time); return part(t, w.at + Readable - long, long); };
/** The word's syllables, if they have times: { from, n: which of its letters, at, until }. The word stays in one piece; they only move one after the other. */
function syllables(w) {
  if (w.syl !== undefined) return w.syl; const total = [...w.text].length, list = []; let from = 0; for (const p of w.parts ?? []) { const n = [...p.text].length; if (n) list.push({ from, n, at: Math.max(p.at, list.at(-1)?.at ?? w.at), more: p.more }); from += n; }
  list.forEach((s, i) => s.until = list[i + 1]?.at ?? Math.max(s.at + .15, w.end ?? s.at + .4)); return w.syl = from === total && list.length > 1 ? list : null;
}
/** How much of a word is there (0 to 1), written from its first letter to its last: syllable by syllable, if their times are known. */
const spelled = (t, w, shot, time) => { const list = syllables(w); if (!list) return sung(t, w, shot, time); const all = [...w.text].length; return list.reduce((sum, s, i) => { const long = clamp(Math.min(time, i ? s.at - list[i - 1].at : s.at - shot.at + Readable), .05, time); return sum + part(t, s.at + Readable - long, long) * s.n / all; }, 0); };
const add = (parent, cls, text, tag = 'div') => { const e = document.createElement(tag); e.className = cls; if (cls[0] === 'w') e.dir = 'auto'; if (text !== undefined) e.textContent = text; parent.append(e); return e; };
const letters = (e, text) => { e.textContent = ''; return (separable(text) ? [...text] : [text]).map(c => add(e, 'l', c === ' ' ? '\u00a0' : c, 'span')); };
/** How large the shot's words are, by how much they stand out in the song; 1 if that isn't known. */
let loud = 1; const loudness = shot => shot.impact == null ? 1 : Math.min(1, .66 + .45 * shot.impact);
/** The largest font size at which the element fits. */
const fit = (e, width, height) => {
  if (height > innerHeight * .2) { width *= loud; height *= loud; } // the small words beside stay readable
  if (!latin(e.textContent)) { e.style.lineHeight = 1.45; e.style.letterSpacing = 0; } // room for the marks above and below, and nothing torn apart
  e.style.fontSize = '200px'; const w = e.offsetWidth || 1, h = e.offsetHeight || 1, size = 200 * Math.min(width / w, height / h);
  e.style.fontSize = size + 'px'; return { size, width: w * size / 200, height: h * size / 200 };
};
const put = (e, x, y) => { e.style.left = x + 'px'; e.style.top = y + 'px'; };

const clusters = new Intl.Segmenter(undefined, { granularity: 'grapheme' });
/** What a held word goes on with, as it's written by hand: loveeee, காஆஆ, नीईई, そらーー. Null if its script has no such way. */
function goesOn(text) {
  const last = [...clusters.segment(text)].at(-1)?.segment ?? '', code = last.codePointAt(last.length - 1), block = code & ~127, at = code - block; if (/^[iI]$/.test(text)) return null;
  if (latin(last)) return /\p{L}/u.test(last) ? last : null; if (/[\u3040-\u30FF]$/.test(last)) return 'ー'; if (code < 0x900 || code > 0xD7F) return null;
  if (at >= 0x3E && at <= 0x4C) return String.fromCodePoint(code - 0x38); if (at === 0x4D) return last; if (at >= 5 && at <= 0x14) return last; // a vowel sign goes on as the vowel's own letter, as all these scripts have both in the same order
  return at >= 0x15 && at <= 0x39 && block >= 0xB80 ? String.fromCodePoint(block + 5) : null; // the "a" in a bare letter; not sung at the end of a word in the northern ones
}
/** A long note: the word gets more letters, which come one after the other until the singer stops, like syllables. One word in a shot at most, and only a few letters. */
function stretched(words, shot) {
  const end = w => Math.min(w.held, shot.until - .12), long = w => end(w) - (w.parts?.at(-1).at ?? w.at), w = words.filter(w => w.held).sort((a, b) => long(b) - long(a))[0]; if (!w || long(w) < 1) return words;
  const [, body, rest] = /^(.*?)([^\p{L}\p{M}]*)$/su.exec(w.text), more = body && goesOn(body); if (!more) return words;
  const from = w.parts?.at(-1).at ?? w.at, n = clamp(Math.round(long(w) * .9) + 1, 2, [...body].length > 6 ? 2 : 4), first = from + Math.min(.45, long(w) * .3), step = (end(w) - .3 - first) / Math.max(1, n - 1), before = w.parts?.map(p => ({ ...p })) ?? [{ text: body, at: w.at }];
  if (w.parts) before.at(-1).text = before.at(-1).text.slice(0, before.at(-1).text.length - rest.length); w.plain = w.text; w.text = body + more.repeat(n) + rest; w.parts = [...before, ...Array.from({ length: n }, (_, i) => ({ text: more + (i === n - 1 ? rest : ''), at: first + i * step, more: true }))]; return words;
}

function wordsOf(shot) {
  const line = song.lines[shot.line];
  if (line?.words) { const words = line.words.slice(shot.from, shot.from + shot.count).map(w => ({ text: w.text.trim(), at: w.at, end: w.end, parts: w.parts, held: w.held })); return song.calm || ['Echo', 'Spread', 'Orbit'].includes(shot.layout) ? words : stretched(words, shot); }
  return (line?.text ?? '').split(/\s+/).filter(Boolean).map(text => ({ text, at: shot.at, whole: true })); // no times: all at once
}

/** Gives a word of the shot being built its effect (effects.js); the words beside the main one get it only if it is a light one. */
let acting = null;
function sing(e, w, main, until) {
  w.el ??= e; // where the small things look for it
  if (!acting) return; const { shot, E, exit, acts, words, r } = acting, next = words[words.indexOf(w) + 1]?.at ?? w.end ?? shot.until, slow = song.calm || song.style === 'Dreamy' || song.style === 'Cosmos'; until = Math.min(until ?? shot.until, shot.until);
  const c = song.colors, swap = shot.effects.includes('Swap'), length = clamp((w.whole ? shot.until - shot.at : Math.min(next, until) - w.at) * .75, .16, slow ? 1.9 : 1.3), colors = swap ? { ...c, lead: c.ink, hot: c.paper, line: c.ink } : { ...c, line: { Cinematic: c.paper, Theatre: c.paper, Cosmos: '#cfe2ff' }[song.style] ?? c.hot };
  acts.push(act(e, w, main || !heavy(E) ? E : Plain, { until, length, head: ['Slam', 'Flight'].includes(shot.layout) ? 0 : clamp(w.at - shot.at, 0, .35), colors, swap, calm: song.calm, exit, seed: Math.floor(r() * 1e9), line: song.lines[shot.line]?.text }));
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
    const wide = W * (side === 'c' ? .66 : .43), rowsAt = [lead > 0, lead < words.length - 1], high = H * (plain || rowsAt[0] && rowsAt[1] ? .5 : .66), less = s => Math.max(s * .27, H * .06) * (plain ? 1 : 1.9); let size; // lines of other scripts are taller, so the small words need more to look as large
    for (const k of [1, .82, .66]) {
      size = fit(main, wide * k, high * k); const small = across ? 0 : less(size.size), x = { l: W * .08, c: (W - size.width) / 2, r: W * .92 - size.width }[side];
      const top = H * .05 + (rowsAt[0] ? small : 0), [all, most] = pictures.covered(scene, x / W, top / H, size.width / W, (size.height * .85 + (rowsAt[1] ? small : 0)) / H); if (all <= .15 && most <= .5) break;
      if (k === .66) size = fit(main, wide, high);
    }
    if (across) return Layouts.Across(el, shot, words, r, { main, size, side, scene, lead });
    const rows = [[words.slice(0, lead), -1], [words.slice(lead + 1), 1]].filter(([w]) => w.length).map(([group, side]) => {
      const row = add(el, 'w small', group.map(w => w.text).join(' ')); row.style.color = song.colors.lead;
      const s = fit(row, Math.max(size.width, W * .3), less(size.size)); row.textContent = '';
      const parts = group.map((w, i) => { if (i) add(row, 'l', '\u00a0', 'span'); const e = w.el = add(row, 'l', undefined, 'span'); const list = !separable(w.text) && syllables(w); return [w, list ? Object.assign(list.map(s => add(e, 'syl', [...w.text].slice(s.from, s.from + s.n).join(''), 'span')), { list }) : letters(e, w.text)]; });
      return { row, side, s, parts };
    });
    const above = rows.find(x => x.side < 0)?.s.height ?? 0, below = rows.find(x => x.side > 0)?.s.height ?? 0;
    const x = { l: W * .08, c: (W - size.width) / 2, r: W * .92 - size.width }[side], usual = clamp(H * .47 - (size.height + above + below) / 2, H * .06, H) + above;
    // Behind what is near, as low as it can be read: never much of the word, or of any letter, and nothing of the small words.
    let y = null; for (let at = usual + H * .16; at >= H * .05 + above; at -= H * .02) { const [all, most] = pictures.covered(scene, x / W, (at + size.height * .1) / H, size.width / W, size.height * .8 / H), [low] = below ? pictures.covered(scene, x / W, (at + size.height) / H, size.width / W, below / H) : [0]; if (all <= .2 && most <= .55 && low <= .04) { y = at; break; } }
    const behind = y !== null && pictures.covered(scene, x / W, y / H, size.width / W, (size.height + below) / H)[1] > 0; if (!behind) y = usual; el.behind = behind;
    put(main, x, y); for (const { row, side, s } of rows) put(row, clamp(rtl ? x + size.width - s.width : x + size.size * .02, W * .04, Math.max(W * .04, W * .96 - s.width)), side < 0 ? y - s.height * .9 : y + size.height * .96);
    if (plain && !behind && !song.calm && size.size > H * .3) { const ghost = add(el, 'w hand echo', words[lead].text); ghost.style.cssText += `;color:${song.colors.lead};font-size:${size.size * 2.1}px`; put(ghost, x - size.width * .5, y - size.height * .55); el.prepend(ghost); el.ghost = ghost; }
    const write_ = clamp((words[lead].end ?? words[lead + 1]?.at ?? shot.until) - words[lead].at, .15, 1.2) * .6; el.box = { x, y, w: size.width, h: size.height, at: words[lead].at, done: words[lead].at + write_ + .2, rtl };
    main.style.rotate = ((r() - .5) * 2).toFixed(2) + 'deg'; sing(main, words[lead], true); // written by hand, so never quite in line
    const write = (list, w, t) => {
      if (list.list) { list.forEach((e, i) => { const k = smooth(part(t, list.list[i].at + Readable - .16, .16)); e.style.opacity = k >= 1 ? '' : k; }); return; } // joined letters: a syllable at a time
      const next = w.end ?? words[words.indexOf(w) + 1]?.at ?? shot.until, step = Math.min(song.calm ? .06 : .04, clamp(next - w.at, .15, 1.2) * .4 / list.length); // there as it's sung, not once it's written out
      const each = song.calm ? .4 : .2, all = each + step * (list.length - 1), p = spelled(t, w, shot, all) * all; list.forEach((e, i) => { e.style.opacity = smooth(clamp((p - i * step) / each)); });
    };
    return t => {
      if (el.ghost) { const p = smooth(part(t, words[lead].at, .6)); el.ghost.style.opacity = .07 * p; el.ghost.style.transform = `translateX(${(-2 * part(t, shot.at, 6)).toFixed(3)}vw)`; }
      for (const { parts } of rows) for (const [w, list] of parts) write(list, w, t);
      el.style.transform = `scale(${1 + .035 * part(t, shot.at, 6)})`;
    };
  },
  Across(el, shot, words, r, { main, size, side, scene, lead }) { // capitals as large as they get, the rest written across their edges
    const W = innerWidth, H = innerHeight, x = { l: W * .08, c: (W - size.width) / 2, r: W * .92 - size.width }[side], big = words[lead], groups = [[words.slice(0, lead), -.13], [words.slice(lead + 1), .8]].filter(([g]) => g.length);
    let y = null; for (let at = H * .3; at >= H * .05; at -= H * .02) { const [all, most] = pictures.covered(scene, x / W, at / H, size.width / W, size.height * .85 / H); if (all <= .15 && most <= .5) { y = at; break; } }
    el.behind = y !== null && pictures.covered(scene, x / W, y / H, size.width / W, size.height / H)[1] > 0; y ??= H * .4 - size.height / 2; put(main, x, y);
    el.box = { x, y, w: size.width, h: size.height, at: big.at, done: big.at + .6 };
    sing(main, big, true); const rows = groups.map(([group, down]) => {
      const e = add(el, 'w script', group.map(w => w.text).join(' ')), s = fit(e, Math.max(size.width * .8, W * .22), Math.max(size.height * .3, H * .08)); e.textContent = '';
      const left = clamp(x + (size.width - s.width) * (down < .5 ? .1 : .85), W * .04, Math.max(W * .04, W * .96 - s.width)), free = [down, down + .06, down - .06, down < .5 ? .8 : -.13].find(d => pictures.covered(scene, left / W, (y + size.height * d) / H, s.width / W, s.height / H)[0] <= .04); // small words are never behind anything
      put(e, left, y + size.height * (free ?? down)); e.style.transform = 'rotate(-3deg)'; e.style.textShadow = '0 0 .3em #000a,0 0 .08em #000a'; // over the edge of the capitals, where they'd be hard to read in the middle
      return group.map((w, i) => { if (i) add(e, 'l', '\u00a0', 'span'); const s = w.el = add(e, 'l', w.text, 'span'); return [w, s]; });
    }).flat();
    return t => {
      for (const [w, e] of rows) { const next = words[words.indexOf(w) + 1]?.at ?? w.end ?? w.at + .5, q = syllables(w) ? spelled(t, w, shot, .2) : smooth(sung(t, w, shot, clamp((next - w.at) * .7, .15, .35))); e.style.opacity = q ? 1 : 0; e.style.clipPath = q < 1 ? `inset(-40% ${((1 - q) * 100).toFixed(1)}% -40% -10%)` : 'none'; } // written from left to right
      el.style.transform = `scale(${1 + .04 * part(t, shot.at, 6)})`;
    };
  },
  Trail(el, shot, words, r, lead, side) { // word after word in steps, and the camera goes along
    const W = innerWidth, H = innerHeight, room = { l: -.17, c: 0, r: .17 }[side] * W, way = r() < .5 ? 1 : -1; let y = 0, x = 0;
    const list = words.map((w, i) => {
      const big = i === lead, e = add(el, big ? 'w hand' : i % 2 ? 'w script' : 'w hand', w.text), s = fit(e, W * (big ? .62 : .3), H * (big ? .46 : .17)); e.style.color = big ? song.colors.lead : '';
      if (i) x += way * W * (.05 + .05 * r()); const at = { w, e, s, x: x - (big ? s.width * .3 : 0), y }; sing(e, w, big); y += s.height * (big ? .98 : 1.02); return at;
    });
    for (const it of list) put(it.e, W / 2 + it.x, it.y);
    const sum = list.at(-1).y + list.at(-1).s.height, middle = -(Math.min(...list.map(k => k.x)) + Math.max(...list.map(k => k.x + k.s.width))) / 2 + room, whole = Math.min(1, H * .8 / sum); el.style.transformOrigin = '50% 50%';
    const spot = i => [room - (list[i].x + list[i].s.width * .4), H * .42 - (list[i].y + list[i].s.height / 2)];
    return t => {
      let i = 0; while (i + 1 < list.length && list[i + 1].w.at - .22 <= t) i++;
      const [ax, ay] = spot(Math.max(0, i - 1)), [bx, by] = spot(i), p = i ? 1 - Math.pow(1 - part(t, list[i].w.at - .22, .55), 3) : 1; // ends on the whole sentence, if there's time
      const end = shot.until - list.at(-1).w.at > 1 ? smooth(part(t, list.at(-1).w.at + .45, .7)) : 0, mix = (a, b) => a + (b - a) * end, k = mix(1, whole), sx = mix(ax + (bx - ax) * p, middle), sy = mix(ay + (by - ay) * p, H / 2 - sum / 2);
      el.style.transform = `scale(${k.toFixed(4)}) translate(${sx.toFixed(1)}px,${sy.toFixed(1)}px)`;
      list.forEach(({ e }, k) => { e.style.opacity = k < i - 1 ? .45 + .55 * end : 1; });
    };
  },
  Flight(el, shot, words, r) { // the words hang in space, and the camera flies from one to the next
    const W = innerWidth, H = innerHeight, far = H * 1.15, kinds = song.style === 'Cinematic' ? ['hand', 'script'] : song.style === 'Cosmos' ? ['wide', 'wide fine'] : song.style === 'Hype' ? ['big', 'big'] : ['fat', 'thin'];
    const stars = add(el, 'stars', undefined, 'canvas'), g = stars.getContext('2d'), sw = stars.width = Math.round(W / 2), sh = stars.height = Math.round(H / 2);
    const space = el.host = add(el, 'space'); el.style.perspective = far + 'px'; el.style.perspectiveOrigin = '50% 50%';
    const lead = clamp(shot.lead - shot.from, 0, words.length - 1), way = /[\u0590-\u08FF]/.test(words.map(w => w.text).join('')) ? -1 : 1; let x = 0, y = 0, z = 0, turn = 0, angle = r() - .5, was = null;
    const list = words.map((w, i) => {
      const big = i === lead || w.text.length > 6, e = add(space, 'w ' + kinds[big || i % 2 === 0 ? 0 : 1], w.text), s = fit(e, W * (big ? .62 : .38), H * (big ? .4 : .24)); if (i === lead) { e.style.color = song.colors.lead; e.style.textShadow = `0 0 .3em ${song.colors.lead}66`; }
      if (i) { angle = clamp(angle + (r() < .5 ? -1 : 1) * (.5 + .9 * r()), -.5, 1.9); const c = Math.cos(angle), d = Math.sin(angle), step = Math.min(((was.width + s.width) / 2 + W * .05) / Math.max(.01, Math.abs(c)), ((was.height + s.height) / 2 + H * .02) / Math.max(.01, Math.abs(d))); x += way * c * step; y += d * step; z -= H * (.1 + .3 * r()); // beside or below the last one, close enough to see both
        turn += (r() < .5 ? -1 : 1) * (8 + 14 * r()); turn = clamp(turn, -20, 20); } was = s;
      put(e, (W - s.width) / 2, (H - s.height) / 2); const yaw = i ? (r() - .5) * 36 : 0, at = { w, e, s, x, y, z, turn, yaw }; w.shift = [x, y]; sing(e, w, i === lead); e.style.transform = `translate3d(${x}px,${y}px,${z}px) rotateZ(${turn}deg) rotateY(${yaw}deg)`; return at;
    });
    const dots = Array.from({ length: 130 }, () => { const k = list[Math.floor(r() * list.length)]; return [k.x + (r() - .5) * W * 2.6, k.y + (r() - .5) * H * 2.6, k.z + (r() - .8) * H * 2.5, .5 + r()]; });
    const left = Math.min(...list.map(k => k.x - k.s.width / 2)), right = Math.max(...list.map(k => k.x + k.s.width / 2)), up = Math.min(...list.map(k => k.y - k.s.height / 2)), down = Math.max(...list.map(k => k.y + k.s.height / 2));
    const whole = { x: (left + right) / 2, y: (up + down) / 2, z: far * (Math.max((right - left) / (W * .84), (down - up) / (H * .8), 1) - 1), turn: 0, yaw: 0 }, stop = list.at(-1).w.at + .5, overview = list.length > 1 && shot.until - stop > .7; // at last all of them, if there's time
    const ahead = (a, b) => Math.min(.25, Math.max(.06, (b.w.at - a.w.at) * .3)); // the camera sets off early, to be there as the word is sung
    const camera = t => { // from word to word, never quite still
      if (overview && t > stop) { const a = camera(stop), q = smooth(part(t, stop, .8)), on = {}; for (const k of ['x', 'y', 'z', 'turn', 'yaw']) on[k] = a[k] + (whole[k] - a[k]) * q; on.z -= H * .05 * part(t, stop + .8, 4); return { ...on, i: a.i, all: q }; }
      let i = 0; while (i + 1 < list.length && list[i + 1].w.at - ahead(list[i], list[i + 1]) <= t) i++;
      const a = list[Math.max(0, i - 1)], b = list[i], next = list[i + 1]?.w.at ?? shot.until, p = i ? 1 - Math.pow(1 - part(t, b.w.at - ahead(a, b), Math.min(.75, Math.max(.22, (next - b.w.at) * .9))), 3) : 1, on = part(t, b.w.at, 4), mix = k => a[k] + (b[k] - a[k]) * p;
      return { x: mix('x'), y: mix('y'), z: mix('z') + H * .22 - H * .1 * on, turn: mix('turn') + (i % 2 ? 1 : -1) * 2 * on, yaw: mix('yaw') * .8, i };
    };
    el.fly = t => { const c = camera(t), env = smooth(Math.min(part(t, shot.at, .5), part(-t, -shot.until, .3))); return { x: -Math.tanh(c.x / W) * 2.2 * env, y: -Math.tanh(c.y / H) * 1.6 * env, turn: -c.turn * .09 * env, close: .09 * env }; };
    const see = (c, [px, py, pz, size]) => { const dx = px - c.x, dy = py - c.y, a = -c.turn * Math.PI / 180, depth = far - (pz - c.z); if (depth < far * .12) return null; const k = far / depth; return [sw / 2 + (dx * Math.cos(a) - dy * Math.sin(a)) * k / 2, sh / 2 + (dx * Math.sin(a) + dy * Math.cos(a)) * k / 2, size * k * H / 1500, k]; };
    return t => {
      const c = camera(t); space.style.transform = `rotateY(${(-c.yaw).toFixed(3)}deg) rotateZ(${(-c.turn).toFixed(3)}deg) translate3d(${(-c.x).toFixed(1)}px,${(-c.y).toFixed(1)}px,${(-c.z).toFixed(1)}px)`; space.style.transformOrigin = '50% 50%';
      list.forEach(({ w, e, z }, i) => {
        const near = z - c.z > far * .55; e.style.visibility = near || t < w.at - .25 ? 'hidden' : 'visible'; e.style.opacity = i < c.i ? .5 + .5 * (c.all ?? 0) : 1; // what the camera has passed is gone
      });
      const before = camera(t - .035); g.clearRect(0, 0, sw, sh); g.lineCap = 'round'; g.strokeStyle = song.colors.lead; const env = smooth(part(t, shot.at, .4));
      for (const d of dots) { const a = see(c, d), b = a && see(before, d); if (!b || a[2] > 9) continue; g.globalAlpha = env * Math.min(.75, .22 + .3 * a[3]); g.lineWidth = Math.max(.7, a[2]); g.beginPath(); g.moveTo(b[0], b[1]); g.lineTo(a[0] + .1, a[1]); g.stroke(); } // streaks as fast as the camera
    };
  },
  Block(el, shot, words, r) { // rows of different kinds, all as wide as each other, one word perhaps on its side
    const W = innerWidth, H = innerHeight, plain = words.every(w => latin(w.text)), cine = song.style === 'Cinematic', lead = clamp(shot.lead - shot.from, 0, words.length - 1), box = el.host = add(el, 'w'); box.style.cssText = 'left:0;top:0;width:100%;height:100%';
    const upright = plain && words.length >= 4 && words[0].text.length <= 6 && r() < .6 ? words[0] : null, rest = upright ? words.slice(1) : words, wide = W * .5, rows = []; let y = 0, k = 0;
    while (k < rest.length) { const one = words.indexOf(rest[k]) === lead || rest[k].text.length > 6 || k === rest.length - 1; rows.push(rest.slice(k, k += one || words.indexOf(rest[k + 1]) === lead ? 1 : 2)); }
    const built = rows.map((group, n) => {
      const main = group.some(w => words.indexOf(w) === lead), kind = cine ? main || n % 2 === 0 ? 'hand' : 'small' : main ? 'big' : ['big', 'thin', 'fat'][n % 3], row = add(box, 'w ' + kind), parts = group.map((w, i) => { if (i) add(row, 'l', ' ', 'span'); return [w, add(row, 'l', w.text, 'span')]; });
      row.style.color = main ? shot.effects.includes('Swap') ? '' : song.colors.lead : ''; const s = fit(row, wide, H * .5), at = { row, parts, s, y, n }; y += s.height * (kind === 'big' ? .98 : kind === 'fat' ? 1.12 : .98) + H * .014; return at;
    });
    const all = Math.min(1, H * .84 * loud / y), tall = y * all; let side = 0;
    if (upright) { const e = add(box, 'w big', upright.text), s = fit(e, tall, W * .17); side = s.height + W * .012; e.style.transformOrigin = '0 0'; put(e, (W - wide * all - side) / 2, H / 2 + s.width / 2); box.taken = { x: (W - wide * all - side) / 2, y: (H - tall) / 2, w: side, h: tall }; built.unshift({ up: e, parts: [[upright, e]], y: 0, s: { height: y } }); }
    for (const { row, s, y: at } of built) if (row) { row.style.fontSize = s.size * all + 'px'; put(row, (W - wide * all + side) / 2 + (wide - s.width) * all / 2, (H - tall) / 2 + at * all); }
    for (const { up, parts } of built) if (!up) for (const [w, e] of parts) sing(e, w, words.indexOf(w) === lead);
    return t => {
      let low = 0, before = 0; for (const b of built) if (b.row) { const p = 1 - Math.pow(1 - part(t, b.parts[0][0].at - .18, .5), 3); if (p) { before = low; low += ((b.y + b.s.height) * all - low) * p; } }
      if (upright) low = tall; const some = clamp(low / tall, .001, 1), close = 1 + .28 * (1 - some); // near at first, and further away as the block grows
      box.style.transform = `translateY(${((tall - low) / 2 * close).toFixed(1)}px) scale(${(close * (1 + .03 * part(t, shot.at, 5))).toFixed(4)}) rotate(${((1 - some) * -3).toFixed(2)}deg)`;
      for (const { up, parts } of built) if (up) for (const [w, e] of parts) { const p = sung(t, w, shot, .32); e.style.opacity = p ? 1 : 0; e.style.transform = `rotate(-90deg) translateX(${((1 - out(p)) * -40).toFixed(2)}vh)`; }
    };
  },
  Line(el, shot, words, r) { // a whole line, hand-lettered in rows
    const box = add(el, 'flow hand'); box.dir = 'auto'; box.style.cssText = `width:${innerWidth * .74}px;left:${innerWidth * .13}px;text-align:center;color:${song.colors.lead}`;
    let size = innerHeight * .26 * loud; const list = words.map((w, i) => { if (i) box.append(' '); return add(box, 'w', w.text, 'span'); });
    do { box.style.fontSize = size + 'px'; size *= .93; } while (box.offsetHeight > innerHeight * .56 && size > 20);
    const y = innerHeight * .4 - box.offsetHeight / 2; box.style.top = y + 'px'; el.box = { x: innerWidth * .2, y, w: innerWidth * .6, h: size, at: shot.at + .2, done: shot.at + .8 + list.length * .05, rtl: /[\u0590-\u08FF]/.test(box.textContent) };
    const lead = clamp(shot.lead - shot.from, 0, words.length - 1); list.forEach((e, i) => { words[i].el = e; sing(e, words[i].whole ? { ...words[i], at: shot.at + i * .07 } : words[i], i === lead); }); return () => { };
  },
  Slam(el, shot, words, r) {
    const list = words.map(w => { const e = add(el, 'w big', w.text), s = fit(e, innerWidth * .86, innerHeight * .8); put(e, (innerWidth - s.width) / 2, (innerHeight - s.height) / 2); return e; }), lead = clamp(shot.lead - shot.from, 0, words.length - 1); list.forEach((e, i) => sing(e, words[i], i === lead, words[i + 1]?.at)); const own = acting && !heavy(acting.E) ? 0 : .5;
    return t => list.forEach((e, i) => {
      const here = t >= (i ? words[i].at : shot.at) && !(i + 1 < words.length && t >= words[i + 1].at), p = out(part(t, words[i].at, .22));
      e.style.visibility = here ? 'visible' : 'hidden'; if (here) e.style.transform = `scale(${1 + (i === lead ? 0 : own) * (1 - p) + .03 * part(t, words[i].at, 2)})`;
    });
  },
  Stack(el, shot, words, r) {
    const n = words.length, room = innerHeight * .84 / n, right = r() < .3; let y = 0;
    const list = words.map((w, i) => { const e = w.el = add(el, 'w big', w.text), s = fit(e, innerWidth * .8, Math.min(room, innerHeight * .4)); const at = { e, s, y, side: i % 2 ? 1 : -1 }; y += s.height * 1.02; return at; });
    for (const it of list) { put(it.e, right ? innerWidth * .94 - it.s.width : innerWidth * .06, (innerHeight - y) / 2 + it.y); it.e.style.transformOrigin = right ? '100% 50%' : '0 50%'; }
    const lead = clamp(shot.lead - shot.from, 0, n - 1), slide = shot.seed % 5 === 0; if (!slide) list.forEach(({ e }, i) => sing(e, words[i], i === lead));
    return t => { if (slide) list.forEach(({ e, side }, i) => { const q = sung(t, words[i], shot, .3), p = out(q); e.style.opacity = q ? 1 : 0; e.style.transform = `translateX(${(1 - p) * side * 45}vw)`; }); };
  },
  Poster(el, shot, words, r) {
    const per = words.length > 3 ? 2 : 1, rows = []; let y = 0;
    for (let i = 0; i < words.length; i += per) {
      const row = add(el, 'w big'), list = words.slice(i, i + per).map((w, k) => { if (k) row.append(' '); return [w, add(row, 'l', w.text, 'span')]; });
      const s = fit(row, innerWidth * .8, innerHeight * .62); rows.push({ row, list, s, y }); y += s.height;
    }
    const all = Math.min(1, innerHeight * .88 * loud / y); // too tall: everything smaller together
    for (const { row, s, y: at } of rows) { row.style.fontSize = s.size * all + 'px'; put(row, (innerWidth - s.width * all) / 2, (innerHeight - y * all) / 2 + at * all); }
    for (const { list } of rows) for (const [w, e] of list) sing(e, w, words.indexOf(w) === clamp(shot.lead - shot.from, 0, words.length - 1)); return () => { };
  },
  Split(el, shot, words, r) {
    const half = Math.ceil(words.length / 2), sides = [words.slice(0, half), words.slice(half)];
    const list = sides.flatMap((group, k) => {
      const row = add(el, 'w big'), parts = group.map((w, i) => { if (i) row.append(' '); return [w, add(row, 'l', w.text, 'span'), k]; });
      const s = fit(row, innerWidth * .7, innerHeight * .4); put(row, k ? innerWidth * .95 - s.width : innerWidth * .05, k ? innerHeight * .94 - s.height : innerHeight * .06); return parts;
    });
    for (const [w, e] of list) sing(e, w, words.indexOf(w) === clamp(shot.lead - shot.from, 0, words.length - 1)); return () => { };
  },
  Echo(el, shot, words, r) {
    const text = words.map(w => w.text).join(' '), rows = [];
    for (let i = -2; i <= 2; i++) { const e = add(el, 'w big' + (i ? ' outline' : ''), text), s = fit(e, innerWidth * .88, innerHeight * .3); put(e, (innerWidth - s.width) / 2, innerHeight / 2 + (i - .5) * s.height * 1.02); rows.push([e, i]); }
    const main = rows[2][0]; main.textContent = ''; const list = words.map((w, i) => { if (i) main.append(' '); return [w, w.el = add(main, 'l', w.text, 'span')]; });
    return t => { for (const [w, e] of list) e.style.opacity = t >= w.at ? 1 : .15; for (const [e, i] of rows) if (i) { const p = out(part(t, shot.at + Math.abs(i) * .1, .4)); e.style.opacity = p * (.75 - .2 * Math.abs(i)); e.style.transform = `translateX(${i * (3 + 4 * part(t, shot.at, 4))}vw)`; } };
  },
  Spread(el, shot, words, r) {
    const list = words.map((w, k) => { const e = add(el, 'w big', w.text), s = fit(e, innerWidth * .55, innerHeight * .5 / words.length); put(e, (innerWidth - s.width) / 2, innerHeight / 2 + (k - words.length / 2) * s.height); return [w, letters(e, w.text), (innerWidth * .9 - s.width) / Math.max(1, [...w.text].length - 1)]; });
    return t => { for (const [w, ls, room] of list) { const open = smooth(part(t, w.at, Math.max(.8, (w.end ?? shot.until) - w.at))); ls.forEach((e, i) => { e.style.opacity = t >= w.at ? 1 : 0; e.style.transform = `translateX(${(i - (ls.length - 1) / 2) * room * open}px)`; }); } };
  },
  Drift(el, shot, words, r, small) {
    const box = add(el, 'flow soft'); box.dir = 'auto'; let size = innerHeight * (small ? .07 : .13); const width = innerWidth * (small ? .36 : .72);
    const list = words.map((w, i) => { if (i) box.append(' '); return [w, w.el = add(box, 'w', w.text, 'span')]; }), main = list[clamp(shot.lead - shot.from, 0, words.length - 1)]?.[1];
    if (!small && main && words.length > 1 && !words[0].whole && r() < .85) { main.style.fontSize = words.length > 6 ? '1.6em' : '2em'; main.style.lineHeight = latin(main.textContent) ? 1 : 1.35; main.style.color = song.colors.lead; } // the word that matters is larger, as in the best lyric edits
    box.style.width = width + 'px'; do { box.style.fontSize = size + 'px'; size *= .93; } while (box.offsetHeight > innerHeight * (small ? .3 : .7) && size > 14);
    const x = small ? innerWidth * .06 : (innerWidth - width) * (.2 + .6 * r()); box.style.left = x + 'px'; box.style.top = small ? innerHeight * .88 - box.offsetHeight + 'px' : (innerHeight - box.offsetHeight) / 2 + 'px';
    list.forEach(([w, e], i) => sing(e, w.whole ? { ...w, at: w.at + i * .06 } : w, i === clamp(shot.lead - shot.from, 0, words.length - 1)));
    return t => { if (!small) box.style.transform = `translateX(${-1.5 * part(t, shot.at, 6)}vw)`; };
  },
  Quiet: (el, shot, words, r) => Layouts.Drift(el, shot, words, r, true),
  Title(el, shot, words, r) {
    const hand = song.style === 'Cinematic', world = { Theatre: ['show', 'note'], Cosmos: ['wide', 'wide fine'] }[song.style], title = add(el, 'w ' + (world?.[0] ?? (hand ? 'hand' : 'big')), song.title), s = fit(title, innerWidth * .74, innerHeight * .34); if (hand) title.style.color = song.colors.lead;
    const y = innerHeight * .4 - s.height / 2, x = (innerWidth - s.width) / 2; put(title, x, y);
    const artist = add(el, 'w ' + (world?.[1] ?? (hand ? 'small' : 'soft')), song.artist), a = fit(artist, innerWidth * .6, innerHeight * .07); put(artist, (innerWidth - a.width) / 2, y + s.height * 1.04);
    return t => { const p = smooth(part(t, shot.at, .9)); title.style.opacity = p; title.style.transform = `translateY(${(1 - p) * .08}em)`; artist.style.opacity = .85 * smooth(part(t, shot.at + .4, .9)); };
  },
  Empty: () => () => { },
};

function build(shot) {
  const el = add(stage, 'shot'), has = e => shot.effects.includes(e), words = shot.line >= 0 ? wordsOf(shot) : [], r = random(shot.seed);
  if (has('Swap')) { add(el, 'plane'); el.style.color = song.colors.ink; }
  const inner = add(el, 'shot'); if (has('Swap')) inner.style.color = song.colors.ink;
  const mine = effects.get(shot); acting = mine && words.length ? { shot, words, ...mine, acts: [], r: random(shot.seed ^ 0x3a7) } : null; const acts = acting?.acts ?? [];
  loud = loudness(shot);
  const update = shot.line >= 0 && !words.length ? () => { } : Layouts[shot.layout](inner, shot, words, r), hits = shot.layout === 'Slam' ? words.map(w => w.at) : [shot.at];
  const keep = keepsakes.place(shot, words, inner.host ?? inner, !inner.host?.classList.contains('space'));
  acting = null; const after = song.montage.shots[song.montage.shots.indexOf(shot) + 1], through = !song.calm && after?.enter === 'Through' && after.at - shot.until < .05 && shot.until - shot.at > .5; // the next words come from behind these
  // The last word can still be read before the shot goes.
  const soft = shot.enter === 'Fade', leave = Math.min(.55, (shot.until - shot.at) * .28, Math.max(.12, shot.until - (words.length ? syllables(words.at(-1))?.at(-1).at ?? words.at(-1).at : 0) - .45)), loose = soft && !song.calm && song.style === 'Cinematic' ? [...inner.querySelectorAll('.l, .flow .w')].filter(e => e.textContent.trim() && !e.querySelector('.l') && !e.closest('.tiles,.behind')) : []; let left = false; // letters that go one by one
  stage.style.zIndex = inner.behind ? 'auto' : 1; // in front of everything, or behind what is near
  const draws = t => {
    update(t); keep?.(t); for (const f of acts) f(t, song.calm ? 0 : level, left || loose.length > 0 && t > shot.until - leave); const p = out(part(t, shot.at, .35)); let x = 0, y = 0, scale = 1 + (song.calm ? 0 : level * .015);
    if (shot.enter === 'Punch') scale *= 1.2 - .2 * p; else if (shot.enter === 'Whip') x += (1 - p) * innerWidth * .7; else if (shot.enter === 'Through') scale *= .35 + .65 * p;
    const rush = through ? part(t, shot.until - .2, .2) : 0; if (rush) scale *= 1 + 5 * rush * rush * rush;
    if (has('Shake')) { let hit = hits[0]; for (const h of hits) if (h <= t) hit = h; const a = innerHeight * .016 * Math.exp(-Math.max(0, t - hit) * 11); x += a * Math.sin(t * 83 + shot.seed); y += a * Math.cos(t * 71); }
    if (has('Ghost')) { const d = innerWidth * .014 * (1 - part(t, shot.at, .4)); inner.style.textShadow = d > .3 ? `${d}px 0 ${song.colors.hot}, ${-d}px 0 ${song.colors.second}` : 'none'; }
    el.style.transform = `translate(${x}px,${y}px) scale(${scale})`;
    if (loose.length && (left || t > shot.until - leave)) {
      left = t > shot.until - leave; if (inner.ghost) inner.ghost.style.opacity *= 1 - smooth(part(t, shot.until - leave, leave)); const each = leave * .55; loose.forEach((e, i) => { const q = left ? smooth(part(t, shot.until - leave + (leave - each) * i / loose.length, each)) : 0; e.style.translate = q ? soul.loose(q, i, t) : 'none'; if (q) e.style.opacity *= 1 - q; });
    }
    const gone = loose.length ? Math.min(.12, leave) : leave; el.style.opacity = soft ? Math.min(part(t, shot.at, .15), 1 - smooth(part(t, shot.until - gone, gone))) : 1 - rush * rush;
  };
  draws.fly = inner.fly; return draws;
}

/** Where a shot's big word will be, from setting it out of sight. */
function measure(shot) {
  if (!['Lead'].includes(shot.layout)) return null; const words = wordsOf(shot), el = add(document.body, 'shot'); el.style.visibility = 'hidden'; if (words.length) Layouts.Lead(el, shot, words, random(shot.seed)); el.remove(); return el.box ?? null;
}

// ---- drawing one moment
const last = (list, t) => { let a = 0, b = list.length - 1; while (a < b) { const m = (a + b + 1) >> 1; if (list[m].at <= t) a = m; else b = m - 1; } return list[a]; };
// The photos are only moved, by the compositor. The drawn backgrounds and the snow are
// slow, so fewer pixels and 30 redraws a second do.
/** Some scenes that begin with a cut come up out of the dark. Never near a flash, so never three changes in a second. */
const lightsOn = scene => scene.lights ??= scene.seed % 3 === 1 && scene !== song.montage.scenes[0] && !['Clean', 'Dreamy', 'Cosmos'].includes(song.style) && (song.style !== 'Cinematic' || soul.opens.some(o => Math.abs(o - scene.at) < .5) || soul.strength(scene.at) >= .62) && !song.montage.shots.some(s => Math.abs(s.at - scene.at) < 1.2 && s.effects.some(e => e === 'Flash' || e === 'Swap'));
let quality = 1, drawn = null, painted = { scene: null, stamp: 0 }, aired = 0;
function draw(t) {
  if (!song?.montage.shots.length) return; if (song.style === 'Collage') { keepsakes.ahead(t); return collage.draw(t, song.calm ? 0 : level); }
  const { scenes, shots } = song.montage, scene = last(scenes, t), next = scenes[scenes.indexOf(scene) + 1], shot = last(shots, t);
  const flows = s => song.style === 'Dreamy' || song.style === 'Cosmos' || song.style === 'Cinematic' && soul.strength(s.at) < .62 && !soul.opens.some(o => Math.abs(o - s.at) < .5); // in quiet parts one scene melts into the next
  const melts = !song.calm && scene !== scenes[0] && flows(scene) && Photos[scene.background] && Photos[scenes[scenes.indexOf(scene) - 1].background], willMelt = !song.calm && next && flows(next) && Photos[next.background] && Photos[scene.background];
  // Into the next scene: a fast pan, or a dip to dark in the calm version.
  const change = Math.max(scene === scenes[0] || melts ? 0 : 1 - part(t, scene.at, .28), next && !willMelt ? part(t, next.at - .14, .14) : 0), pan = change * change * (next && t > next.at - .14 ? -1 : 1);
  const stamp = performance.now(), paint = window.frozen || painted.scene !== scene || stamp - painted.stamp > 30;
  if (paint) painted = { scene, stamp };
  pictures.show(scene, melts && t - scene.at < .5); pictures.move(scene, t, song.calm ? 0 : level, song.calm);
  if (paint) { drawnBack.draw(scene, t, song.calm ? 0 : level, quality * .7, song.style === 'Theatre' && worlds.tone(t)); pictures.live(scene, t, soul, quality, { duo: worlds.duo(scene, t), twinkle: song.style === 'Cosmos' }); }
  worlds.draw(scene, t, shot, song.calm ? 0 : level);
  if (window.frozen || stamp - aired > (paint ? 45 : 30)) { aired = stamp; air.draw(scene, t, soul); } // by turns with the photo, so no frame has to do both
  {
    const c = $('world').style;
    if (song.calm || song.style === 'Dreamy' || song.style === 'Cosmos') { c.opacity = 1 - change; c.transform = 'none'; }
    else if (song.style === 'Cinematic') { c.opacity = 1; c.transform = !change ? 'none' : (t >= scene.at ? scene : next).seed % 4 ? `translateX(${pan * 9}vw) scale(${1 + change * .3})` : `rotate(${pan * 16}deg) scale(${1 + change * .7})`; } // now and then the camera turns
    else { c.opacity = 1; c.transform = change && t >= scene.at ? `scale(${1 + .08 * change * change})` : 'none'; }
  }
  if (shown?.shot !== shot) { stage.textContent = ''; shown = { shot, update: build(shot) }; }
  if (!song.calm && lightsOn(scene)) { const c = $('world').style, p = t - scene.at; c.opacity = p < .07 ? p / .07 * .7 : p < .15 ? .7 - .5 * (p - .07) / .08 : .2 + .8 * smooth(part(p, .15, .35)); c.transform = 'none'; } // a lamp that flickers once
  const hand = soul.camera(t), fly = shown.update.fly?.(t); if (fly) { hand.x += fly.x / 100; hand.y += fly.y / 100; hand.turn += fly.turn; hand.close += fly.close; }
  const held = `translate(${(hand.x * 100).toFixed(3)}vw,${(hand.y * 100).toFixed(3)}vh) rotate(${hand.turn.toFixed(3)}deg) scale(${(1.018 + hand.close).toFixed(4)})`; // the words are nearer than the photo, so they go the other way a little
  if (!song.calm) { const c = $('world').style; c.transform = c.transform === 'none' ? held : `${c.transform} ${held}`; stage.style.transform = `translate(${(-hand.x * 70).toFixed(3)}vw,${(-hand.y * 70).toFixed(3)}vh) scale(${(1 + (fly ? 0 : hand.close * 1.6)).toFixed(4)})`; } else stage.style.transform = 'none';
  $('front').style.transform = $('world').style.transform; if (song.style !== 'Cinematic' || song.calm || lightsOn(scene)) $('front').style.opacity = $('world').style.opacity;
  // A blur over the whole screen would do, but the browser keeps the memory of every size of it.
  if (song.style === 'Cinematic' && !song.calm) pictures.rush(lightsOn(scene) && t - scene.at < .5 ? 0 : clamp(change * 1.7));
  if (next && next.at - t < 4 && pictures.shown === scene) pictures.make(next); // ahead of the cut
  stage.style.visibility = t < shot.until ? 'visible' : 'hidden'; shown.update(t);
  $('nearer').style.transform = $('front').style.transform; $('nearer').style.opacity = $('world').style.opacity;
  keepsakes.ahead(t); soul.fly(t, $('friend'), measure); $('flash').style.opacity = shot.effects.includes('Flash') ? .55 * (1 - part(t, shot.at, .22)) : 0;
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
addEventListener('resize', () => { pictures.clear(); if (worlds) worlds.shown = null; collage?.clear(); shown = drawn = painted.scene = null; });

// ---- messages from the island
let asked = 0;
async function load(m) {
  if (m.montage.style === 'Cosmos') m = { ...m, colors: { ...m.colors, lead: '#e8f0ff', paper: '#f4f8ff' } };
  const turn = ++asked;
  await Promise.all(['700 200px Hand', '400 100px Hand', '400 100px Fat', 'italic 400 100px Thin', ...m.montage.style === 'Theatre' ? ['900 100px Show', '100px Note'] : [], ...m.montage.style === 'Collage' ? ['100px Slab', '100px Round', '100px Broad', '800 100px Paper', '100px Note'] : []].map(f => document.fonts.load(f, 'A' + (m.lines?.find(l => /[^\u0000-\u024F]/.test(l.text))?.text ?? ''))));
  if (turn !== asked) return; // another song came meanwhile
  await pictures.load(m.montage, m.colors); if (turn !== asked) return;
  drawnBack.colors(m.colors, m.montage.calm); drawnBack.prepare(m.montage.scenes);
  song = { ...m, style: m.montage.style, calm: m.montage.calm }; soul = new Soul(song); effects = cast(song, t => soul.strength(t)); worlds ??= new Worlds($('set'), $('nearer'), $('film'), $('box'), $('marks')); worlds.load(song); keepsakes.load(song); (collage ??= new Collage($('table'))).load(song); shown = drawn = painted.scene = null;
  for (const [k, v] of Object.entries(m.colors)) document.documentElement.style.setProperty('--' + k, v);
  document.body.classList.toggle('book', song.style === 'Cinematic' && m.montage.scenes[0].seed % 5 < 2); // not every song has the same lettering
  $('name').textContent = m.artist ? `${m.title} · ${m.artist}` : m.title; $('style').textContent = 'Style: ' + m.chosen + (m.chosen === 'Auto' ? ` (${song.style})` : '');
  await placeStills(); if (turn !== asked) return;
  document.body.style.setProperty('visibility', 'visible'); $('wait').classList.remove('on'); send('ready', String(m.set));
}
// Pictures made for the song (Services/AiStills.cs) can be there before the page has loaded the song itself.
let stills = [];
const placeStills = () => { const mine = stills.filter(s => s.set === song?.set); stills = stills.filter(s => s.set > (song?.set ?? 0)); return Promise.all(mine.map(s => pictures.still(s).catch(e => send('error', 'still: ' + e)))); };
/** For test pictures: draws a moment once its scene is there. */
window.drawWhole = async t => { if (song.style === 'Collage') { keepsakes.ahead(t); await Promise.all([...keepsakes.made.values()].map(m => m.done)); await collage.whole(t); return draw(t); } const scene = last(song.montage.scenes, t); pictures.make(scene); await pictures.ready.get(scene)?.done; keepsakes.ahead(t); await Promise.all([...keepsakes.made.values()].map(m => m.done)); painted.scene = null; draw(t); };
window.receive = m => {
  if (m.type === 'song') load(m).catch(e => { send('error', String(e)); $('wait').classList.remove('on'); send('ready', String(m.set)); });
  else if (m.type === 'wait') { const [name, note] = $('wait').children; name.textContent = m.artist ? `${m.title} · ${m.artist}` : m.title; note.textContent = 'Getting the lyrics ready…'; $('name').textContent = name.textContent; $('wait').classList.add('on'); }
  else if (m.type === 'still') { stills.push(m); placeStills(); }
  else if (m.type === 'level') level += (m.value - level) * .5;
  else if (m.type === 'clock') {
    const rate = m.rate ?? 1, position = m.position + (m.playing && m.sent ? clamp((Date.now() - m.sent) / 1000) * rate : 0), error = position - now(), jump = Math.abs(error) > .25 || clock.playing !== m.playing || !m.playing || rate !== clock.rate;
    clock.at = jump ? position : now() + error * .35; clock.stamp = performance.now(); clock.playing = m.playing; clock.rate = rate; // small differences are drift: glide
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
addEventListener('DOMContentLoaded', () => { if (window.again) send('error', 'a part of the page is missing: loading it again'); else send('loaded'); }); // not before the scripts after this one: the song can come at once, and the page once stayed black
