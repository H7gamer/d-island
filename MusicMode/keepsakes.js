// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// Small things cut out of photos (Services/SmallThings.cs) that come to the words that name them: a feather sinks onto its word,
// a lantern rises beside it, a train rolls up. Each has its own way to come and to be there, and it never lies on another word.
// Like everything else, where it is follows from the position alone.

/** How a thing comes, how large it is beside its word, and where it likes to be: above (a), below (b), at the side (s). */
const Manners = {
  butterfly: ['flutter', .95, 'a'], bird: ['fly', 1.15, 'as'], airplane: ['fly', 1.2, 'a'], dragonfly: ['flutter', .9, 'a'], beetle: ['crawl', .55, 'a'],
  leaf: ['sink', .85, 'asb'], feather: ['sink', 1, 'as'], snowflake: ['sink', .8, 'as'], balloon: ['rise', 1.3, 'sa'], lantern: ['rise', 1.15, 'sa'],
  flower: ['grow', 1.05, 'bsa'], rose: ['grow', 1.05, 'bsa'], sunflower: ['grow', 1.1, 'bsa'], mushroom: ['grow', .85, 'bs'], cactus: ['grow', 1.1, 'sb'], tree: ['grow', 1.3, 'sb'],
  clock: ['pop', 1.15, 'as'], calendar: ['pop', 1.15, 'sa'], sun: ['glow', 1.15, 'as'], sunup: ['glow', 1.35, 'as'], sundown: ['glow', 1.35, 'as'], kiss: ['pop', 1, 'sa'], wings: ['pop', 1.6, 'as'], window: ['pop', 1.15, 'as'], bridge: ['grow', 1.5, 'ba'], mountain: ['grow', 1.5, 'ab'], tower: ['grow', 1.4, 'sb'],
  umbrella: ['pop', 1.3, 'as'], bolt: ['strike', 1.5, 'as'], toon: ['strike', 1.25, 'as'], cloud: ['drift', 1.35, 'as'], star: ['glow', .85, 'as'], rainbow: ['drift', 1.6, 'a'],
  candle: ['glow', 1.15, 's'], flame: ['glow', 1.1, 'sb'], moon: ['glow', 1.05, 'as'],
  eye: ['pop', 1.15, 'as'], door: ['grow', 1.35, 'sb'], phone: ['pop', 1.2, 'sa'], mirror: ['pop', 1.25, 'sa'], sword: ['pop', 1.25, 'sa'], smoke: ['rise', 1.25, 'as'], ghost: ['rise', 1.15, 'sa'], kite: ['fly', 1.25, 'as'], crown: ['fall', 1, 'as'], wine: ['pop', 1.2, 'sa'], book: ['pop', 1.2, 'ab'], money: ['pop', 1.15, 'as'], chain: ['pop', 1.2, 'ab'], gift: ['pop', 1.1, 'sb'], life: ['grow', 1.1, 'sa'], mind: ['pop', 1.25, 'as'], face: ['pop', 1.05, 'as'], war: ['pop', 1.3, 'as'],
  boat: ['sail', 1.15, 'ba'], ship: ['sail', 1.3, 'ba'], fish: ['swim', 1, 'bs'], jelly: ['rise', 1.1, 'sb'], car: ['roll', 1.2, 'ba'], train: ['roll', 1.4, 'ba'],
};
const Other = ['pop', .95, 'sab']; // shells, hearts, keys, instruments: put there by a hand
/** Round things that can stand for the letter O of their word, as in many fan edits. */
const Round = ['moon', 'flower', 'rose', 'sunflower', 'shell', 'snowflake', 'umbrella', 'balloon', 'candle', 'clock', 'record', 'gold'];
const swing = (t, seed, a = 1.1, b = 1.9) => Math.sin(t * a + seed) * .65 + Math.sin(t * b + seed * 1.7) * .35;
/** Past its end and back, once. */
const bounce = p => p >= 1 ? 1 : p <= 0 ? 0 : 1 - Math.pow(1 - p, 3) * Math.cos(p * 5.2);

/** The letter O of a word whose letters stand apart in the page, if it's large enough to be replaced. */
function letterOf(w, least) {
  const leaves = [w.el, ...(w.el.querySelector('.core') ?? w.el).querySelectorAll('*')].filter(e => !e.children.length), text = [...w.text], i = text.findIndex(c => /[o0]/i.test(c)); if (i < 0) return null;
  if (leaves.length === 1 && leaves[0].textContent === w.text) { // drawn in one piece: its letter gets a box of its own
    const parts = [text.slice(0, i), [text[i]], text.slice(i + 1)].map(x => { const e = document.createElement('span'); e.textContent = x.join(''); return e; }); leaves[0].replaceChildren(...parts);
    if (parts[1].offsetWidth > least) return parts[1]; leaves[0].textContent = w.text; return null;
  }
  return leaves.length === text.length && leaves[i].offsetWidth > least ? leaves[i] : null;
}

class Keepsakes {
  constructor() { this.made = new Map(); }
  load(song) { this.song = song; this.plan = null; this.made.clear(); this.parts = new Map(); this.shots = [];
    for (const s of song.montage.shots) if (s.things?.length) { const parts = s.things.map((x, i) => i ? { ...s, things: [x], seed: s.seed ^ 0x51f3 * i } : { ...s, things: [x] }); this.parts.set(s, parts); this.shots.push(...parts); } // each thing as if it had the shot to itself
  }
  /** Gets the pictures of the next seconds, and lets go of those that are over. */
  ahead(t) {
    for (const s of this.shots) if (s.at < t + 7 && s.until > t - 1) this.get(s); else if (this.made.has(s) && (s.until < t - 12 || s.at > t + 20)) this.made.delete(s);
  }
  get(shot) {
    let m = this.made.get(shot); if (m) return m; const thing = shot.things[0]; m = { image: null, done: null }; this.made.set(shot, m);
    if (thing.file.startsWith('drawn/')) { m.done = Drawn(thing.file).then(own => { m.own = own; m.image = own.image; }).catch(e => send('error', 'thing: ' + e)); return m; }
    m.done = fetch('thing/' + thing.file.split('/').map(encodeURIComponent).join('/')).then(a => { if (!a.ok) throw new Error(`${thing.file}: ${a.status}`); return a.blob(); }).then(createImageBitmap).then(image => { m.image = image; }).catch(e => send('error', 'thing: ' + e));
    return m;
  }

  /** Puts the things of a shot beside their words, once the words are set. Returns what to do for a moment t. */
  place(shot, words, host, tight = true) {
    const there = [], acts = (this.parts?.get(shot) ?? []).map(part => this.put(part, words, host, tight, there)).filter(Boolean); if (!acts.length) return null;
    return acts.length === 1 ? acts[0] : t => { for (const go of acts) go(t); };
  }
  /** `there`: what else came to this shot already, so that the next one keeps clear of it. */
  put(shot, words, host, tight, there) {
    const thing = shot.things?.[0], k = thing ? thing.word - shot.from : -1, w = words[k]; if (!w?.el && !w?.box || this.song.calm) return null;
    const W = innerWidth, H = innerHeight, [usual, much, likes] = Manners[thing.kind] ?? Other, manner = thing.kind === 'bird' && Math.abs(thing.faces) < 2 ? 'hop' : !thing.faces && ['sail', 'swim', 'roll'].includes(usual) ? 'pop' : usual, // not backwards
      r = random(shot.seed ^ 0x7e11), slam = shot.layout === 'Slam', space = host.classList.contains('space');
    const boxOf = e => { let x = 0, y = 0; for (let n = e; n && n !== host; n = n.offsetParent) { x += n.offsetLeft; y += n.offsetTop; } const h = e.offsetHeight; return { x, y: y + h * .1, w: e.offsetWidth, h: h * .8 }; };
    const own = w.box ?? boxOf(w.el), others = slam ? [] : words.filter(o => o !== w && (o.el || o.box)).map(o => { const b = o.box ?? boxOf(o.el); if (space) { b.x += o.shift[0] - w.shift[0]; b.y += o.shift[1] - w.shift[1]; } return b; }); if (host.taken) others.push(host.taken); if (!own.w || !own.h) return null;
    const until = slam ? words[k + 1]?.at ?? shot.until : shot.until, mark = ownOf(thing.file), one = (this.plan ??= direct({ ...this.song, montage: { ...this.song.montage, shots: this.shots } }, t => soul.strength(t))).get(shot), trick = one && until - w.at > .55 ? one : null, // tricks.js decides for the whole song
      big = .8 + (mark % 97) / 97 * .45,
      pace = trick ? clamp(one.need / ((until - w.at + .3) * .62), .5, .95) * (.92 + (mark % 53) / 53 * .16) : 1; // it takes the time its word has, so one can see it
    if (until - w.at < .55) return null; const stays = this.song.style === 'Collage'; // it goes with its poster
    const m = this.get(shot), seed = r() * 6.28, scene = last(this.song.montage.scenes, shot.at), free = tight && !space && shot.layout !== 'Trail';
    const cx = own.x + own.w / 2, cy = own.y + own.h / 2; // the middle its word turns around in space
    if (thing.kind === 'drop') return this.drip(shot, w, host, own, others, until, space && w.el ? [cx, cy] : null, r, m);
    const holder = add(host, 'keep'), own2 = thing.file.startsWith('drawn/'), e = document.createElement(own2 ? 'div' : 'canvas'), live = []; holder.append(e); holder.style.visibility = 'hidden'; let ready = null, half = null, build = null;
    /** Only once the picture is there: its shape decides where there's room for it. */
    const settle = () => {
      const a = m.image.width / m.image.height, taken = (x, y, w, h, b) => Math.max(0, Math.min(x + w, b.x + b.w) - Math.max(x, b.x)) * Math.max(0, Math.min(y + h, b.y + b.h) - Math.max(y, b.y)) / (w * h);
      for (const b of there) others.push(space ? { ...b, x: b.x + b.word.shift[0] - w.shift[0], y: b.y + b.word.shift[1] - w.shift[1] } : b);
      let best = null; const ring = !slam && w.el && latin(w.text) && Round.includes(thing.kind) && a > .8 && a < 1.25 && r() < .7 ? letterOf(w, H * .035) : null;
      if (ring) { // it takes the place of the letter
        const b = boxOf(ring), low = [...w.text].find(c => /[o0]/i.test(c)) === 'o' && getComputedStyle(ring).textTransform !== 'uppercase', s = Math.max(b.w * 1.08, H * .05); ring.classList.add('gone'); w.el.classList.add('open');
        best = { x: b.x + b.w / 2 - s * Math.min(1, a) / 2, y: b.y + b.h * (low ? .6 : .52) - s / Math.max(1, a) / 2, w: s * Math.min(1, a), h: s / Math.max(1, a), side: 1, letter: true };
      }
      if (!best) for (const k of [1, .82, .66, .5]) {
        const S = clamp((own.tall ?? own.h) * 1.15, H * .2, H * .36) * much * k * (shot.impact == null ? 1 : .85 + .3 * shot.impact), w = a > 1 ? S : S * a, h = a > 1 ? S / a : S, over = (of, most) => Math.min(h * of, own.h * most), tries = []; // it may touch its word, but a small word stays readable
        for (const side of [-1, 1]) {
          tries.push(['a', side < 0 ? own.x - w * .3 : own.x + own.w - w * .7, own.y - h + over(.18, .28)], ['a', own.x + own.w * (.5 + side * (.15 + .2 * r())) - w / 2, own.y - h + over(.08, .15)]);
          tries.push(['s', side < 0 ? own.x - w * .97 : own.x + own.w - w * .03, own.y + own.h * (.1 + .5 * r()) - h * .3]);
          tries.push(['b', own.x + own.w * (.5 + side * (.2 + .2 * r())) - w / 2, own.y + own.h * .93], ['b', side < 0 ? own.x - w * .35 : own.x + own.w - w * .65, own.y + own.h - over(.15, .25)]);
        }
        for (const [where, x, y] of tries) {
          const cut = free ? 1 - Math.max(0, Math.min(x + w, W * .985) - Math.max(x, W * .015)) * Math.max(0, Math.min(y + h, H * .985) - Math.max(y, H * .015)) / (w * h) : 0, mine = taken(x, y, w, h, own), theirs = others.reduce((sum, b) => sum + taken(x, y, w, h, b), 0);
          if (cut > .04 || mine > .13 || theirs > .03) continue; const hidden = free && host.behind ? pictures.covered(scene, x / W, y / H, w / W, h / H)[0] : 0; if (hidden > .1) continue;
          const at = likes.indexOf(where), score = (at < 0 ? -1 : -.35 * at) - mine * 1.5 - theirs * 8 - cut * 4 + .5 * r(); if (!best || score > best.score) best = { score, x, y, w, h, beside: where === 's', side: x + w / 2 < own.x + own.w / 2 ? -1 : 1 };
        }
        if (best) break;
      }
      if (!best) { holder.remove(); return false; }
      const kpx = Math.min(1, 400 / Math.max(best.w, best.h) / devicePixelRatio) * devicePixelRatio, face = own2 ? document.createElement('canvas') : e, pad = this.bake(face, m.image, best.w * kpx, best.h * kpx, shot, thing, m.own?.light) / kpx;
      e.style.cssText = `position:absolute;left:${-best.w / 2 - pad}px;top:${-best.h / 2 - pad}px;width:${best.w + 2 * pad}px;height:${best.h + 2 * pad}px;transform-origin:${trick ? trick.at ?? '50% 50%' : `50% ${manner === 'grow' ? 100 * (best.h + pad) / (best.h + 2 * pad) : 50}%`}`; if (trick) best.round = this.isRound(m.image);
      if (own2) (build = (into, front) => { // what stands still, and its moving parts on top (drawn.js)
        front.style.cssText = 'position:absolute;left:0;top:0;width:100%;height:100%'; into.append(front);
        const place = (host, ox, oy) => (image, x, y, wide, origin = '50% 50%', mirror = false) => {
          const w = wide * best.w, h = w * image.height / image.width, c = document.createElement('canvas'), k = Math.min(1, 400 / Math.max(w, h) / devicePixelRatio) * devicePixelRatio; this.bake(c, image, w * k, h * k, shot, thing, true); if (mirror) { const f = c.cloneNode(); f.getContext('2d').setTransform(-1, 0, 0, 1, c.width, 0); f.getContext('2d').drawImage(c, 0, 0); f.style.cssText = ''; host.append(f); f.style.cssText = `position:absolute;left:${x * best.w - ox}px;top:${y * best.h - oy}px;width:${w}px;height:${h}px;transform-origin:${origin}`; return f; }
          host.append(c); c.style.cssText = `position:absolute;left:${x * best.w - ox}px;top:${y * best.h - oy}px;width:${w}px;height:${h}px;transform-origin:${origin}`; return c;
        }, pane = (x, y, w, h) => { const d = document.createElement('div'); d.style.cssText = `position:absolute;overflow:hidden;left:${pad + x * best.w}px;top:${pad + y * best.h}px;width:${w * best.w}px;height:${h * best.h}px`; into.append(d); return place(d, x * best.w, y * best.h); };
        const parts = m.own.parts?.({ put: place(into, -pad, -pad), window: pane, seed, does: thing.does, what: thing.what, span: until - Math.max(shot.at, w.at - .3), side: best.side }); if (parts) live.push(parts);
      })(e, face);
      return best;
    };
    const from = Math.max(shot.at, w.at - .3), step = stays ? 1 / 12 : 0; // it's there just before its word; on paper it moves like stop motion
    const lean = (r() - .5) * 2, side0 = Math.sign(thing.faces) * +(Math.abs(thing.faces) < 3), way = side0 || (r() < .5 ? -1 : 1), far = side0 ? 1 : .25, // unless one sees which way it looks, it comes from above
      slow = ['Dreamy', 'Cosmos'].includes(this.song.style) ? 1.3 : this.song.style === 'Hype' ? .75 : 1;
    return t => {
      if (ready === false || !m.image) return; if (t < from || t >= until && !stays || space && w.el.style.visibility === 'hidden') { holder.style.visibility = 'hidden'; return; } if (!ready) { ready = settle(); if (!ready) return; there.push({ x: ready.x, y: ready.y, w: ready.w, h: ready.h, word: w }); }
      const { x, y, w: wide, h, side, letter } = ready; if (step) t = Math.max(from, Math.floor(t / step) * step); const age = t - from, a = (Manners.long[manner] ?? .5) * slow, p = clamp(age / a), q = 1 - Math.pow(1 - p, 3), on = Math.max(0, age - a * .7), S = Math.max(wide, h); let dx = 0, dy = 0, turn = 0, sx = 1, sy = 1, o = smooth(clamp(age / .14)), light = 1, spin = 0, part = 1, crack = 0, look = '';
      if (letter) { const b = bounce(clamp(age / .5)); sx = sy = Math.max(.01, b); turn = (1 - b) * -160 + swing(t, seed) * 5; o = smooth(clamp(age / .08)); }
      else if (trick) /* beside its word, it comes from the far side, not across the word */ ({ dx = 0, dy = 0, turn = 0, sx = 1, sy = 1, o = 1, light = 1, spin = 0, from: part = 1, crack = 0, look = '' } = trick.go(age * pace, { S, W, H, way: side0 || (ready.beside ? -ready.side : mark & 1 ? 1 : -1), lean, big, seed, t, left: until - t, round: ready.round, sway: swing(t, seed) }));
      else if (manner === 'fly') { dx = -(1 - q) * way * W * .34 * far; dy = -Math.sin(q * Math.PI) * H * .06 - (1 - q) * H * (side0 ? .16 : .34); turn = -way * (1 - q) * 16 + swing(t, seed) * 3; dy += swing(t, seed) * S * .035; dx += way * on * S * .03; }
      else if (manner === 'flutter') { const up = 1 - q; dx = side * up * W * .16 + Math.sin(age * 7 + seed) * up * S * .5; dy = -up * H * .22 + Math.cos(age * 9 + seed) * up * S * .3 + swing(t, seed) * S * .03; turn = lean * 14 + swing(t, seed) * 5 + up * side * 25; sx = 1 - .42 * (up > .02 ? Math.abs(Math.sin(age * 15)) * Math.min(1, up * 3) : 0) - .13 * (1 + Math.sin(t * 2.1 + seed)) * (1 - up); }
      else if (manner === 'hop') { const fall = clamp(age / .3), up = fall < 1 ? 1 - fall * fall : .16 * Math.abs(Math.sin((age - .3) * 7.5)) * Math.exp(-(age - .3) * 5), beat = ((t * .55 + seed) % 1 + 1) % 1, small = beat < .09 ? Math.sin(beat / .09 * Math.PI) : 0; dy = -up * H * .26 - small * S * .07; dx = -(1 - fall) * way * S * .7; turn = -way * small * 5 + (1 - fall) * way * 12; sy = 1 - .1 * Math.exp(-Math.abs(age - .3) * 14); }
      else if (manner === 'crawl') { dx = -(1 - q) * way * S * 1.4 + way * Math.min(on, 5) * S * .05; turn = swing(t, seed) * 4; }
      else if (manner === 'sink') { const up = 1 - q; dx = Math.sin(age * 3.4 + seed) * up * S * .9; dy = -up * H * .3 + swing(t, seed) * S * .02; turn = lean * 22 + Math.sin(age * 3.4 + seed + 1) * up * 55 + swing(t, seed) * 3; }
      else if (manner === 'rise') { dy = (1 - q) * H * .26 - Math.min(on, 6) * S * .045; dx = swing(t, seed, .8, 1.3) * S * .05; turn = swing(t, seed + 1, .8, 1.3) * 4; }
      else if (manner === 'grow') { sx = sy = Math.max(0, bounce(p)); turn = lean * 9 + (1 - q) * side * 18 + swing(t, seed) * 2.2; o = 1; }
      else if (manner === 'glow') { sx = sy = .94 + .06 * q; o = smooth(p); light = thing.kind === 'moon' ? 1 : 1 + .07 * swing(t, seed, 7.3, 12.1); dy = (1 - q) * S * .06; }
      else if (manner === 'strike') { const down = clamp(age / .11), after = Math.max(0, age - .11); dy = -(1 - down) * H * .3; sy = .35 + .65 * down; sx = 1 + .12 * Math.exp(-after * 9); turn = lean * 6; o = smooth(clamp(age / .05)); light = 1 + .5 * Math.exp(-after * 6) + .05 * swing(t, seed, 2.3, 4.1); dx = Math.sin(after * 46) * Math.exp(-after * 9) * S * .03; } // one flash, no flicker
      else if (manner === 'drift') { dx = -(1 - q) * way * W * .1 + way * Math.min(on, 8) * S * .025; dy = swing(t, seed, .5, .8) * S * .02; o = smooth(p); }
      else if (manner === 'fall') { const f = clamp(age / .32), after = Math.max(0, age - .32), b = Math.exp(-after * 7) * Math.sin(after * 22); dy = -(1 - f * f) * H * .34 + swing(t, seed, .9, 1.4) * S * .015; sy = 1 + .18 * (1 - f) * f * 4 - .16 * b; sx = 1 - .1 * (1 - f) * f * 4 + .12 * b; o = smooth(clamp(age / .1)); }
      else if (manner === 'sail') { dx = -(1 - q) * way * W * .14 + way * Math.min(on, 6) * S * .03; dy = swing(t, seed, 1.5, 2.3) * S * .03; turn = swing(t, seed + 1, 1.5, 2.3) * 4; }
      else if (manner === 'swim') { dx = -(1 - q) * way * W * .16 + way * Math.min(on, 6) * S * .035; dy = swing(t, seed, 1.7, 2.9) * S * .05; turn = swing(t, seed + 1, 1.7, 2.9) * 5; sx = 1 - .05 * (1 + Math.sin(t * 6 + seed)); }
      else if (manner === 'roll') { dx = -(1 - q) * way * W * .22; turn = way * (p < 1 ? -2.5 * (1 - q) : 2 * Math.exp(-on * 6) * Math.sin(on * 18)); dy = p < 1 ? Math.sin(age * 40) * S * .006 : 0; }
      else { const b = bounce(p); sx = sy = 1.35 - .35 * b; o = smooth(clamp(age / .1)); turn = lean * 13 + (1 - b) * (lean < 0 ? -1 : 1) * 75 + swing(t, seed) * 1.6; }
      const leave = Math.min(.25, (until - from) * .2); if (!slam && !stays && t > shot.until - leave) o *= 1 - smooth((t - shot.until + leave) / leave);
      if (space) o *= +w.el.style.opacity || 1; holder.style.visibility = 'visible'; holder.style.opacity = o.toFixed(3); const at = `translate(${(x + wide / 2 + dx).toFixed(1)}px,${(y + h / 2 + dy).toFixed(1)}px)`;
      holder.style.transform = space ? `translate(${cx}px,${cy}px) ${w.el.style.transform} translate3d(${(x + wide / 2 + dx - cx).toFixed(1)}px,${(y + h / 2 + dy - cy).toFixed(1)}px,${(H * .03).toFixed(1)}px)` : at;
      if (spin) { const c = Math.cos(spin); sx *= Math.abs(c) < .08 ? .08 : c; } if (trick && !crack) e.style.clipPath = part < 1 ? `inset(0 ${(100 * (1 - part)).toFixed(1)}% 0 0)` : 'none'; e.style.transform = `rotate(${turn.toFixed(2)}deg) scale(${sx.toFixed(3)},${sy.toFixed(3)})`; if (look || light !== 1) e.style.filter = look || `brightness(${light.toFixed(3)})`; if (crack || half) half = this.crack(holder, e, half, crack, S, build); for (const go of live) go(age, S);
    };
  }

  /** Tears and rain: small drops that swell under the letters one after another, let go and fall. One large drop beside the word looked like a letter of its own. */
  drip(shot, w, host, own, others, until, turns, r, m) {
    const H = innerHeight, holder = add(host, 'keep'), count = clamp(Math.round(own.w / (H * .13)), 2, 5), from = w.at - .05, size = clamp(own.h * .34, H * .035, H * .075), low = own.y + own.h * 1.02, drops = []; holder.style.visibility = 'hidden';
    const settle = () => {
      for (let i = 0; i < count; i++) {
        const s = size * (.7 + .5 * r()), a = m.image.width / m.image.height, e = document.createElement('canvas'), k = devicePixelRatio, pad = this.bake(e, m.image, s * a * k, s * k, shot, shot.things[0]) / k, x = own.x + own.w * ((i + .5) / count + (r() - .5) * .5 / count);
        const under = others.filter(o => o.y > own.y + own.h * .6 && x > o.x && x < o.x + o.w).map(o => o.y - low), far = Math.min(H * .2, ...under.map(u => Math.max(H * .05, u))); // gone before it reaches the words below
        holder.append(e); e.style.cssText = `position:absolute;left:${x - s * a / 2 - pad}px;top:${low - pad}px;width:${s * a + 2 * pad}px;height:${s + 2 * pad}px;transform-origin:50% ${100 * pad / (s + 2 * pad)}%`; drops.push({ e, far, late: (i * .618 % 1) * 1.1, pace: 1.5 + .7 * r() });
      }
    };
    return t => {
      if (!m.image) return; const on = t >= from && t < until; holder.style.visibility = on ? 'visible' : 'hidden'; if (!on) return; if (!drops.length) settle();
      if (turns) holder.style.transform = `translate(${turns[0]}px,${turns[1]}px) ${w.el.style.transform} translate(${-turns[0]}px,${-turns[1]}px)`;
      const all = Math.min(1, (until - t) / .25) * (turns ? +w.el.style.opacity || 1 : 1);
      for (const d of drops) {
        const age = t - from - d.late, p = age < 0 ? -1 : age % d.pace / d.pace; if (p < 0) { d.e.style.opacity = 0; continue; } // swells for a bit more than half of its time, then falls
        const grow = smooth(clamp(p / .55)), f = clamp((p - .58) / .42), y = d.far * f * f; d.e.style.opacity = (all * Math.min(1, p / .12) * (1 - smooth(clamp((f - .55) / .45)))).toFixed(3); d.e.style.transform = `translateY(${y.toFixed(1)}px) scale(${(.25 + .75 * grow - .12 * f).toFixed(3)},${(.2 + .8 * grow + .22 * Math.sin(f * Math.PI)).toFixed(3)})`;
      }
    };
  }

  /** Light and mist (lightning, glints, clouds) are mostly half see-through: a paper edge around them would be a white blob. */
  soft(image) {
    const c = document.createElement('canvas'), q = c.getContext('2d', { willReadFrequently: true }); c.width = c.height = 48; q.drawImage(image, 0, 0, 48, 48); const p = q.getImageData(0, 0, 48, 48).data; let some = 0, half = 0;
    for (let i = 3; i < p.length; i += 4) if (p[i] > 12) { some++; if (p[i] < 215) half++; } return half > some * .5;
  }

  /** Its two halves, pulled apart along a jagged line. Returns the second one. */
  crack(holder, e, half, much, S, build) {
    if (!half && build) { half = document.createElement('div'); half.style.cssText = e.style.cssText; const c = document.createElement('canvas'), from = e.firstChild; c.width = from.width; c.height = from.height; c.getContext('2d').drawImage(from, 0, 0); build(half, c); holder.append(half); }
    if (!half) { half = document.createElement('canvas'); half.width = e.width; half.height = e.height; half.getContext('2d').drawImage(e, 0, 0); half.style.cssText = e.style.cssText; holder.append(half); }
    const line = [[52, 0], [46, 18], [56, 33], [44, 50], [55, 66], [46, 82], [51, 100]], poly = side => `polygon(${side} 0,${line.map(p => `${p[0]}% ${p[1]}%`).join(',')},${side} 100%)`, base = e.style.transform;
    half.style.visibility = much ? 'visible' : 'hidden'; e.style.clipPath = much ? poly('0') : 'none'; if (!much) return half; half.style.clipPath = poly('100%'); half.style.filter = e.style.filter;
    e.style.transform = `translate(${(-S * .1 * much).toFixed(1)}px,${(S * .02 * much).toFixed(1)}px) ${base} rotate(${(-11 * much).toFixed(1)}deg)`; half.style.transform = `translate(${(S * .1 * much).toFixed(1)}px,${(S * .05 * much).toFixed(1)}px) ${base} rotate(${(12 * much).toFixed(1)}deg)`; return half;
  }

  /** Seen from above, such as an open umbrella or a disc: it fills its box as a circle does. */
  isRound(image) {
    const a = image.width / image.height; if (a < .85 || a > 1.18) return false; const c = document.createElement('canvas'), q = c.getContext('2d', { willReadFrequently: true }); c.width = c.height = 40; q.drawImage(image, 0, 0, 40, 40); const p = q.getImageData(0, 0, 40, 40).data; let inside = 0, all = 0, out = 0;
    for (let i = 0; i < 1600; i++) { const r = Math.hypot(i % 40 - 19.5, Math.floor(i / 40) - 19.5), on = p[i * 4 + 3] > 120; if (r < 16.5) { all++; inside += on; } else if (r > 21.5) out += on; } return inside > all * .93 && out < 25;
  }

  /** Draws it as the style has it: in its own light, as a sticker with a paper edge, or in the one colour of the theatre. Returns the room around it. */
  bake(e, image, w, h, shot, thing, plain = false) {
    const { style, colors } = this.song, edge = !plain && (style === 'Collage' || style === 'Hype') && !this.soft(image) ? Math.max(2, Math.min(w, h) * .03) : 0, soft = Math.max(3, Math.min(w, h) * .05), pad = plain ? 0 : Math.ceil(edge + soft * 2.2); w = Math.max(1, Math.round(w)); h = Math.max(1, Math.round(h));
    const one = document.createElement('canvas'), q = one.getContext('2d', { willReadFrequently: true }); one.width = w; one.height = h; q.imageSmoothingQuality = 'high'; q.drawImage(image, 0, 0, w, h);
    if (style === 'Theatre') { const c = worlds.tone(shot.at + .8), paper = rgbOf(colors.paper), d = q.getImageData(0, 0, w, h), p = d.data; for (let i = 0; i < p.length; i += 4) { const v = clamp(((p[i] * .3 + p[i + 1] * .59 + p[i + 2] * .11) / 255 - .08) * 1.25); for (let k = 0; k < 3; k++) p[i + k] = 255 * (v < .5 ? c[k] * (.16 + 1.3 * v) : c[k] * .81 + (paper[k] - c[k] * .81) * (v - .5) * 1.8); } q.putImageData(d, 0, 0); }
    else { q.globalCompositeOperation = 'source-atop'; q.fillStyle = style === 'Cosmos' ? '#7fa4ff' : colors.lead; q.globalAlpha = style === 'Cosmos' ? .2 : edge ? 0 : .08; q.fillRect(0, 0, w, h); } // a little of the scene's light
    e.width = w + 2 * pad; e.height = h + 2 * pad; const g = e.getContext('2d');
    if (edge) { const flat = document.createElement('canvas'), f = flat.getContext('2d'); flat.width = w; flat.height = h; f.drawImage(one, 0, 0); f.globalCompositeOperation = 'source-in'; f.fillStyle = '#faf6ec'; f.fillRect(0, 0, w, h); const all = document.createElement('canvas'), l = all.getContext('2d'); all.width = e.width; all.height = e.height; for (let k = 0; k < 20; k++) l.drawImage(flat, pad + Math.cos(k / 20 * 6.2832) * edge, pad + Math.sin(k / 20 * 6.2832) * edge); g.shadowColor = '#0008'; g.shadowBlur = soft * .8; g.shadowOffsetY = soft * .4; g.drawImage(all, 0, 0); g.shadowColor = 'transparent'; }
    else if (!plain) { g.shadowColor = style === 'Cosmos' ? '#9cc0ff88' : '#0009'; g.shadowBlur = soft * (style === 'Cosmos' ? 2 : 1.2); g.shadowOffsetY = style === 'Cosmos' ? 0 : soft * .45; }
    g.drawImage(one, pad, pad); return pad;
  }
}
Manners.long = { fly: .95, flutter: 1.1, crawl: .9, hop: .5, sink: 1.25, rise: 1.2, grow: .6, glow: .7, strike: .3, drift: 1.4, fall: .45, sail: 1.1, swim: 1, roll: .8, pop: .42 };
