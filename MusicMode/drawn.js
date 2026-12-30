// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// Cutouts that no photo can give, as something in them moves by itself: a clock whose hands spin, a calendar that loses its sheets, a sun that rises, wings that beat.
// Their name says how they look: kind-type-colour (SmallThings.Drawn). Each gives { image: what stands still, parts(box): the moving ones on top, returns what to do at an age }.
// Everything follows from the age alone. The page's scripts share their names, so all helpers stay in here.
const Drawn = (() => {
  const canvas = (w, h) => { const c = document.createElement('canvas'); c.width = Math.max(1, Math.round(w)); c.height = Math.max(1, Math.round(h)); return [c, c.getContext('2d')]; };
  const tone = (hue, s, l, a = 1) => hue === null ? `hsla(215,8%,${l}%,${a})` : `hsla(${hue},${s}%,${l}%,${a})`, ease = p => 1 - Math.pow(1 - clamp(p), 3);
  const disc = (g, x, y, r, fill) => { g.fillStyle = fill; g.beginPath(); g.arc(x, y, r, 0, 7); g.fill(); };
  const ball = (g, x, y, r, ...stops) => { const f = g.createRadialGradient(x - r * .35, y - r * .4, r * .05, x, y, r); stops.forEach((s, i) => f.addColorStop(i / (stops.length - 1), s)); return f; };
  const slope = (g, x0, y0, x1, y1, ...stops) => { const f = g.createLinearGradient(x0, y0, x1, y1); stops.forEach((s, i) => f.addColorStop(i / (stops.length - 1), s)); return f; };
  const metal = (g, x, y, r, hue, s) => slope(g, x - r, y - r, x + r, y + r, tone(hue, s, 90), tone(hue, s, 56), tone(hue, s, 78), tone(hue, s, 38), tone(hue, s, 62));
  const near = does => (does ?? []).filter(d => d[0] !== '~');

  const Roman = ['XII', 'I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII', 'IX', 'X', 'XI'];
  function dial(g, x, y, r, type, hue) {
    disc(g, x, y, r, ball(g, x, y, r, '#ffffff', type === 'pocket' || type === 'wood' ? '#f6ecd2' : '#f4f5f7', type === 'pocket' || type === 'wood' ? '#dcc9a0' : '#cfd3da')); const ink = type === 'wall' ? tone(hue, 60, 26) : '#23252b';
    for (let i = 0; i < 60; i++) { const five = i % 5 === 0; if (type !== 'station' && five && type !== 'wall') { disc(g, x + Math.sin(i * Math.PI / 30) * r * .93, y - Math.cos(i * Math.PI / 30) * r * .93, r * .018, ink); continue; } g.save(); g.translate(x, y); g.rotate(i * Math.PI / 30); g.fillStyle = ink; const w = r * (type === 'station' ? five ? .085 : .028 : five ? .035 : .012), l = r * (type === 'station' ? five ? .24 : .07 : five ? .09 : .05); g.fillRect(-w / 2, -r * .95, w, l); g.restore(); }
    if (type !== 'station') { g.fillStyle = ink; g.textAlign = 'center'; g.textBaseline = 'middle'; const roman = type === 'pocket' || type === 'wood', size = r * (roman ? .2 : type === 'alarm' ? .27 : .25); g.font = `${size}px "${type === 'alarm' ? 'Round' : 'Fat'}", serif`;
      for (let i = 0; i < 12; i++) { const a = i * Math.PI / 6, d = r * (roman ? .74 : .71); g.save(); g.translate(x + Math.sin(a) * d, y - Math.cos(a) * d); if (roman) g.rotate(i > 3 && i < 9 ? a + Math.PI : a); g.fillText(roman ? Roman[i] : i || 12, 0, size * .06); g.restore(); } }
    const rim = g.createRadialGradient(x, y, r * .86, x, y, r); rim.addColorStop(0, '#0000'); rim.addColorStop(1, '#0005'); disc(g, x, y, r, rim);
  }
  /** The case of a clock without its hands, and where its middle is. */
  function clock(type, hue) {
    const W = 440, H = type === 'alarm' ? 500 : type === 'pocket' ? 540 : 440, [c, g] = canvas(W, H), x = W / 2, y = type === 'alarm' ? 285 : type === 'pocket' ? 330 : 220, s = hue === null ? 0 : 62; let r = 160;
    if (type === 'alarm') {
      for (const k of [-1, 1]) { g.save(); g.translate(x + k * 118, y + 165); g.rotate(k * -.5); g.fillStyle = metal(g, 0, 0, 30, 42, 45); g.beginPath(); g.roundRect(-13, -30, 26, 66, 13); g.fill(); g.restore(); // feet, bells
        g.save(); g.translate(x + k * 98, y - 188); g.rotate(k * .55); g.fillStyle = ball(g, 0, 0, 78, '#fff6d8', '#e2b54e', '#8d6114'); g.beginPath(); g.arc(0, 18, 74, Math.PI, 0); g.closePath(); g.fill(); g.fillStyle = '#7b5412'; g.fillRect(-9, 16, 18, 34); disc(g, 0, -56, 10, '#c4922f'); g.restore(); }
      g.strokeStyle = metal(g, x, 70, 60, 42, 45); g.lineWidth = 13; g.beginPath(); g.arc(x, y - 205, 38, Math.PI, 0); g.stroke(); g.fillStyle = '#9a6d1c'; g.fillRect(x - 6, y - 232, 12, 62); g.beginPath(); g.roundRect(x - 24, y - 240, 48, 20, 9); g.fill();
      disc(g, x, y, 198, ball(g, x, y, 198, tone(hue, s, 78), tone(hue, s + 6, 50), tone(hue, s + 8, 24))); disc(g, x, y, 172, metal(g, x, y, 172, 42, 12)); r = 160;
    } else if (type === 'pocket') {
      const m = hue === null ? [215, 6] : hue === 40 ? [42, 62] : [hue, 34]; g.strokeStyle = metal(g, x, 60, 60, ...m); g.lineWidth = 15; g.beginPath(); g.arc(x, 58, 44, 0, 7); g.stroke(); g.fillStyle = metal(g, x, 118, 34, ...m); g.beginPath(); g.roundRect(x - 28, 92, 56, 48, 12); g.fill();
      for (let i = -3; i < 4; i++) { g.fillStyle = '#0003'; g.fillRect(x + i * 8 - 1.5, 94, 3, 40); } disc(g, x, y, 205, metal(g, x, y, 205, ...m)); disc(g, x, y, 188, metal(g, x + 60, y + 60, 188, ...m)); disc(g, x, y, 180, '#0006'); r = 175;
    } else if (type === 'wood') {
      const poly = (R, f) => { g.beginPath(); for (let i = 0; i < 8; i++) g.lineTo(x + Math.cos((i + .5) * Math.PI / 4) * R, y + Math.sin((i + .5) * Math.PI / 4) * R); g.closePath(); g.fillStyle = f; g.fill(); }, h = hue === null ? 24 : hue === 40 ? 32 : hue; poly(216, slope(g, 0, 0, W, H, `hsl(${h},48%,46%)`, `hsl(${h},52%,24%)`)); g.save(); poly(216, '#0000'); g.clip();
      for (let i = 0; i < 46; i++) { g.strokeStyle = `hsla(${h},55%,${i % 3 ? 14 : 62}%,.16)`; g.lineWidth = 1 + i % 4; g.beginPath(); for (let k = 0; k <= W; k += 22) g.lineTo(k, i * 10 + Math.sin(k / 70 + i * .4) * 7); g.stroke(); } g.restore(); disc(g, x, y, 178, metal(g, x, y, 178, 42, 55)); r = 163;
    } else { const wide = type === 'station' ? 24 : 40; r = 212 - wide; disc(g, x, y, 212, type === 'station' && hue === null ? ball(g, x, y, 212, '#6a6e78', '#24262c', '#0c0d10') : ball(g, x, y, 212, tone(hue, s, 80), tone(hue, s + 8, 52), tone(hue, s + 8, 30))); disc(g, x, y, r + 6, '#0007'); }
    dial(g, x, y, r, type, hue); g.save(); g.beginPath(); g.arc(x, y, r, 0, 7); g.clip(); g.fillStyle = slope(g, x - r, y - r, x + r * .3, y + r * .5, '#ffffff66', '#ffffff00', '#ffffff00'); g.beginPath(); g.ellipse(x - r * .25, y - r * .55, r * .95, r * .55, -.5, 0, 7); g.fill(); g.restore();
    return { c, x, y, r };
  }
  const hand = (type, which, r) => { // points up; its axis is at y = r * .22 from the bottom
    const long = r * (which === 'hour' ? .5 : which === 'minute' ? .8 : .88), tail = r * .22, wide = r * (which === 'hour' ? .11 : which === 'minute' ? .075 : .024), W = wide * 3, [c, g] = canvas(W, long + tail); g.fillStyle = which === 'second' ? '#d8232f' : type === 'pocket' ? '#1d2f66' : '#1b1c21';
    if (which === 'second') { g.fillRect(W / 2 - wide / 2, 0, wide, long + tail); g.beginPath(); g.arc(W / 2, long * (type === 'station' ? .16 : 1.13), W * (type === 'station' ? .48 : .3), 0, 7); g.fill(); }
    else if (type === 'station' || type === 'wall') { g.beginPath(); g.moveTo(W / 2 - wide * .38, 0); g.lineTo(W / 2 + wide * .38, 0); g.lineTo(W / 2 + wide * .6, long + tail * .8); g.lineTo(W / 2 - wide * .6, long + tail * .8); g.fill(); }
    else { g.beginPath(); g.moveTo(W / 2, 0); g.quadraticCurveTo(W / 2 + wide * 1.1, long * .35, W / 2 + wide * .3, long); g.lineTo(W / 2 + wide * .34, long + tail * .7); g.lineTo(W / 2 - wide * .34, long + tail * .7); g.lineTo(W / 2 - wide * .3, long); g.quadraticCurveTo(W / 2 - wide * 1.1, long * .35, W / 2, 0); g.fill(); }
    return { c, tail };
  };
  /** Its hands race, and then go on at their own pace; what the line says changes how: they crawl, hurry, run backwards, or stop when it breaks. */
  function clockParts(type, made) {
    return ({ put, seed, does }) => {
      const d = near(does), whole = made.c.width, hands = ['hour', 'minute', ...(type === 'wood' || type === 'pocket' ? [] : ['second'])].map(which => { const h = hand(type, which, made.r); return { which, e: put(h.c, (made.x - h.c.width / 2) / whole, (made.y - h.c.height + h.tail) / made.c.height, h.c.width / whole, `50% ${100 * (1 - h.tail / h.c.height)}%`) }; });
      const [cap, g] = canvas(made.r * .16, made.r * .16); disc(g, cap.width / 2, cap.width / 2, cap.width / 2, ball(g, cap.width / 2, cap.width / 2, cap.width / 2, '#fff', '#b9a06a', '#4a3a18')); put(cap, (made.x - cap.width / 2) / whole, (made.y - cap.height / 2) / made.c.height, cap.width / whole);
      const first = 60 * (1 + Math.floor(seed * 7) % 11) + 50 + seed * 3, back = d.some(x => x === 'come' || x === 'lose') ? -1 : 1, pace = d.some(x => ['slow', 'sleep', 'hold', 'cold'].includes(x)) ? .1 : d.some(x => ['run', 'fly', 'spin', 'dance'].includes(x)) ? 1.5 : .5, burst = pace < .2 ? .25 : 1.7;
      return age => { const a = d.includes('break') ? Math.min(age, .55) : age, laps = back * (pace * a + burst * (1 - Math.exp(-a * 1.35))), at = { hour: (first / 60 + laps) * 30, minute: (first % 60) * 6 + laps * 360, second: pace < .2 ? (Math.floor(a * 1.6) + ease((a * 1.6 % 1) * 5)) * 6 : laps * 1440 }; for (const h of hands) h.e.style.transform = `rotate(${at[h.which].toFixed(2)}deg)`; };
    };
  }

  /** Where the sheets are on a calendar, as shares of its picture. */
  const Pages = { block: [.14, .2, .72, .68], desk: [.1, .16, .8, .6], nail: [.12, .27, .76, .64] };
  function calendar(type, hue) {
    const W = 400, H = type === 'desk' ? 400 : type === 'nail' ? 500 : 460, [c, g] = canvas(W, H), p = Pages[type], [x, y, w, h] = [p[0] * W, p[1] * H, p[2] * W, p[3] * H], s = 64;
    if (type === 'desk') { g.fillStyle = slope(g, 0, 0, 0, H, tone(hue, s, 58), tone(hue, s, 34)); g.beginPath(); g.moveTo(24, 40); g.lineTo(W - 24, 40); g.lineTo(W - 2, H - 6); g.lineTo(2, H - 6); g.closePath(); g.fill(); }
    else { g.fillStyle = slope(g, 0, 0, W, H, tone(hue, s, 60), tone(hue, s + 6, 32)); g.beginPath(); g.roundRect(6, type === 'nail' ? 70 : 6, W - 12, H - (type === 'nail' ? 76 : 12), 22); g.fill(); if (type === 'nail') { g.strokeStyle = '#8b8f98'; g.lineWidth = 5; g.beginPath(); g.moveTo(80, 84); g.lineTo(W / 2, 20); g.lineTo(W - 80, 84); g.stroke(); disc(g, W / 2, 18, 13, ball(g, W / 2, 18, 13, '#fff', '#9aa0aa', '#3c4048')); } }
    for (let i = 7; i >= 0; i--) { g.fillStyle = i % 2 ? '#d9d4c6' : '#f3efe4'; g.fillRect(x + i * .7, y + i * 1.6, w, h); } // the block of sheets still to come
    g.fillStyle = slope(g, 0, y - 26, 0, y + 6, tone(hue, s, 44), tone(hue, s, 24)); if (type !== 'desk') { g.beginPath(); g.roundRect(x - 8, y - 26, w + 16, 32, 8); g.fill(); for (const k of [.2, .8]) disc(g, x + w * k, y - 10, 8, ball(g, x + w * k, y - 10, 8, '#fff', '#b9bec8', '#565b66')); }
    return { c, W, H, box: p };
  }
  function sheet(number, w, h, hue, red) {
    const [c, g] = canvas(w, h); g.fillStyle = slope(g, 0, 0, w, h, '#fffefa', '#f1ecdf'); g.fillRect(0, 0, w, h); g.fillStyle = tone(hue ?? 4, 66, 48); g.fillRect(0, 0, w, h * .17); g.fillStyle = '#fff8'; for (let i = 0; i < 9; i++) disc(g, w * (i + .5) / 9, h * .045, w * .011, '#0004'); // torn along these
    g.fillStyle = red ? '#cf2532' : '#24262d'; g.textAlign = 'center'; g.textBaseline = 'middle'; g.font = `${h * .56}px Fat, serif`; g.fillText(number, w / 2, h * .53, w * .86); g.fillStyle = '#0002'; g.fillRect(w * .1, h * .855, w * .8, h * .008);
    for (let i = 0; i < 7; i++) disc(g, w * (.2 + i * .1), h * .925, w * .017, i === number % 7 ? tone(hue ?? 4, 66, 48) : '#0003'); return c;
  }
  /** Sheet after sheet lifts, tears off and flies away; for "yesterday" they come back and the numbers go down. */
  function calendarParts(type, hue, made) {
    return ({ put, seed, does, what, span, side }) => {
      const d = near(does), [x, y, w, h] = made.box, back = what === 'yesterday' || d.includes('come') || d.includes('lose'), pace = d.some(k => ['slow', 'sleep', 'hold', 'cold'].includes(k)) ? 1.05 : d.some(k => ['run', 'fly', 'blow', 'spin'].includes(k)) ? .3 : .5, first = .4, flight = .85;
      const count = Math.round(clamp(Math.floor((span - first - flight * .4) / pace) + 1, 1, 11)), day = 1 + Math.floor(seed * 137) % 31, total = first + (count - 1) * pace + flight, all = [];
      for (let i = count; i >= 0; i--) { const n = (day + i - 1) % 31 + 1; all[i] = put(sheet(n, made.W * w, made.H * h, hue, n % 7 === 0), x, y, w, '50% 0%'); }
      return (age, S) => {
        const a = Math.max(0, d.includes('break') ? Math.min(age, .55) : age), v = back ? Math.max(0, Math.min(total, span * .86) - a) : a;
        for (let i = 0; i <= count; i++) {
          const f = i === count ? 0 : (v - first - i * pace) / flight, over = i > 0 && v < first + (i - 1) * pace, e = all[i]; if (f >= 1 || over) { e.style.visibility = 'hidden'; continue; } e.style.visibility = 'inherit'; if (f <= 0) { e.style.transform = 'none'; e.style.opacity = 1; continue; }
          const lift = ease(f / .34), g = clamp((f - .2) / .8), way = side * (i % 3 === 2 ? .45 : 1), k = i * 2.4 + seed;
          e.style.transform = `translate(${(way * S * (.75 * g + .35 * g * g)).toFixed(1)}px,${(S * (-.42 * Math.sin(g * Math.PI * .8) + .62 * g * g)).toFixed(1)}px) perspective(${(S * 3).toFixed(0)}px) rotate(${(way * g * (75 + 40 * Math.sin(k))).toFixed(1)}deg) rotateX(${(lift * 48 + 26 * Math.sin(g * 6)).toFixed(1)}deg) rotateY(${(Math.sin(g * 5 + k) * 34 * g).toFixed(1)}deg)`;
          e.style.opacity = (1 - smooth(clamp((g - .62) / .38))).toFixed(3);
        }
      };
    };
  }

  /** A sun with turning rays; "up" and "down" rise and set behind a line of haze. */
  function sun(type, hue) {
    const S = 440, [c, g] = canvas(S, type === 'day' ? S : S * .68), h = hue ?? 45; if (type === 'day') { g.globalAlpha = .012; disc(g, 6, 6, 5, '#fff'); disc(g, S - 6, S - 6, 5, '#fff'); return { c, S, h }; } // its size; the parts are the sun
    const y = c.height * .93; g.fillStyle = slope(g, 0, 0, S, 0, `hsla(${h - 18},95%,60%,0)`, `hsla(${h - 10},100%,72%,1)`, `hsla(${h - 18},95%,60%,0)`); g.beginPath(); g.ellipse(S / 2, y, S * .49, S * .016, 0, 0, 7); g.fill(); g.globalAlpha = .01; disc(g, S / 2, 6, 5, '#fff'); return { c, S, h };
  }
  function sunParts(type, made) {
    return ({ put, window: pane, seed, does }) => {
      const { S, h, c } = made, high = c.height, [rays, g] = canvas(S, S), [core, q] = canvas(S * .56, S * .56), m = S / 2, slow = near(does).includes('slow');
      for (let i = 0; i < 16; i++) { g.save(); g.translate(m, m); g.rotate(i * Math.PI / 8); const long = S * (i % 2 ? .4 : .49), wide = S * (i % 2 ? .035 : .055); g.fillStyle = slope(g, 0, -S * .27, 0, -long, `hsl(${h},100%,62%)`, `hsl(${h - 14},100%,58%)`); g.beginPath(); g.moveTo(-wide, -S * .285); g.quadraticCurveTo(0, -S * .3, wide, -S * .285); g.lineTo(0, -long); g.fill(); g.restore(); }
      disc(q, core.width / 2, core.width / 2, core.width * .485, ball(q, core.width / 2, core.width / 2, core.width * .5, `hsl(${h + 8},100%,90%)`, `hsl(${h},100%,64%)`, `hsl(${h - 16},96%,52%)`));
      const inner = type === 'day' ? put : pane(0, 0, 1, .925), top = type === 'day' ? 0 : .1, r = inner(rays, 0, top, 1), k = inner(core, .22, top + .22 * S / (type === 'day' ? high : high * .925), .56);
      return (age, size) => { const q = type === 'day' ? 1 : ease(age / 3.2), low = type === 'day' ? 0 : type === 'down' ? (.06 + .4 * q) * size : (.8 * (1 - q) + .1) * size, turn = (slow ? 5 : 17) * age + 90 * (1 - Math.exp(-age * 2)), pulse = 1 + .025 * Math.sin(age * 3 + seed); r.style.transform = `translateY(${low.toFixed(1)}px) rotate(${turn.toFixed(1)}deg) scale(${pulse.toFixed(3)})`; k.style.transform = `translateY(${low.toFixed(1)}px)`; };
    };
  }

  /** The mark of a kiss in lipstick. */
  function kiss(type, hue) {
    const W = 440, H = 300, [c, g] = canvas(W, H), x = W / 2, r = random(97 + (hue ?? 0) + type.length * 31); g.fillStyle = slope(g, 0, 40, 0, H, tone(hue ?? 350, 82, 54), tone(hue ?? 350, 86, 38));
    g.beginPath(); g.moveTo(14, 142); g.bezierCurveTo(80, 96, 130, 28, 178, 30); g.bezierCurveTo(200, 30, 212, 44, x, 52); g.bezierCurveTo(228, 44, 240, 30, 262, 30); g.bezierCurveTo(310, 28, 360, 96, W - 14, 142); g.bezierCurveTo(340, 126, 280, 128, x, 140); g.bezierCurveTo(160, 128, 100, 126, 14, 142); g.fill(); // upper lip, lower lip
    g.beginPath(); g.moveTo(34, 160); g.bezierCurveTo(110, 156, 160, 164, x, 166); g.bezierCurveTo(280, 164, 330, 156, W - 34, 160); g.bezierCurveTo(360, 220, 290, 278, x, 278); g.bezierCurveTo(150, 278, 80, 220, 34, 160); g.fill();
    g.globalCompositeOperation = 'destination-out'; g.lineCap = 'round'; for (let i = 0; i < 74; i++) { const u = r() * 2 - 1, low = r() < .55, px = x + u * 190, mid = low ? 215 : 92, l = (1 - u * u) * (low ? 52 : 44) * (.5 + .5 * r()); g.strokeStyle = `rgba(0,0,0,${(.35 + .6 * r()).toFixed(2)})`; g.lineWidth = 1 + r() * 3.2; g.beginPath(); g.moveTo(px - u * 9, mid - l); g.quadraticCurveTo(px + u * 14 * (low ? 1 : -1), mid, px + u * 4, mid + l); g.stroke(); }
    for (let i = 0; i < 260; i++) { g.globalAlpha = .3 + .5 * r(); g.beginPath(); g.arc(r() * W, r() * H, r() * 2.1, 0, 7); g.fill(); } return { c };
  }

  /** One wing, its root at the left edge, of three rows of feathers. */
  function wing(hue) {
    const W = 300, H = 380, [c, g] = canvas(W, H), light = (l, a = 1) => tone(hue, hue === null ? 0 : 42, l, a), feather = (x, y, long, wide, turn, l) => { g.save(); g.translate(x, y); g.rotate(turn); g.fillStyle = slope(g, 0, 0, 0, long, light(Math.min(99, l + 5)), light(l), light(l - 13)); g.shadowColor = '#0004'; g.shadowBlur = 5; g.beginPath(); g.moveTo(-wide * .3, 0); g.bezierCurveTo(-wide, long * .35, -wide * .8, long * .85, 0, long); g.bezierCurveTo(wide * .9, long * .8, wide * .9, long * .3, wide * .3, 0); g.fill(); g.shadowBlur = 0; g.strokeStyle = light(l - 20, .55); g.lineWidth = 1.2; g.beginPath(); g.moveTo(0, 4); g.lineTo(0, long * .92); g.stroke(); g.restore(); };
    const bone = u => [18 + 190 * Math.sin(u * 1.45), 190 - 160 * Math.sin(u * 2.1) + 34 * u * u];
    for (const [n, long, wide, l] of [[12, 215, 19, 90], [11, 135, 17, 93], [10, 74, 15, 96]]) for (let i = 0; i < n; i++) { const u = i / (n - 1), [x, y] = bone(u); feather(x, y, long * (.62 + .5 * Math.sin(u * 2.4)), wide, .28 - u * 1.12, l); }
    return c;
  }
  function wingParts(one, made) { return ({ put, does }) => { const l = put(one, .5 - 300 / 600, 0, .5, '100% 55%', true), r = put(one, .5, 0, .5, '0% 55%'), d = near(does), fast = d.includes('fly') || d.includes('rise') ? 7 : d.includes('slow') || d.includes('sleep') ? 1.9 : 3.6; return age => { const beat = Math.sin(age * fast), open = ease(age / .8), k = open * (.8 + .2 * beat), turn = 9 * beat * open - 40 * (1 - open); r.style.transform = `rotate(${turn.toFixed(1)}deg) scaleX(${k.toFixed(3)})`; l.style.transform = `rotate(${(-turn).toFixed(1)}deg) scaleX(${k.toFixed(3)})`; }; }; }

  /** A window with sky behind it; its two sashes swing open, and shut again if the line says so. */
  const Glass = { night: ['#0d1536', '#31407c', '#8a86b8'], dawn: ['#5c7fc4', '#f3a98c', '#ffe0a3'], day: ['#3f8fe0', '#9fd0f5', '#eef8ff'] };
  function pane(type, hue) {
    const W = 380, H = 480, [c, g] = canvas(W, H), wood = l => tone(hue, 46, l), r = random((hue ?? 7) * 3 + type.length); g.fillStyle = slope(g, 0, 0, W, 0, wood(82), wood(64)); g.beginPath(); g.roundRect(14, 6, W - 28, H - 40, 10); g.fill(); g.fillStyle = slope(g, 0, H - 44, 0, H, wood(92), wood(58)); g.beginPath(); g.roundRect(0, H - 44, W, 40, 7); g.fill();
    g.fillStyle = slope(g, 0, 36, 0, H - 48, ...Glass[type]); g.fillRect(44, 36, W - 88, H - 84); g.save(); g.beginPath(); g.rect(44, 36, W - 88, H - 84); g.clip();
    if (type === 'night') { for (let i = 0; i < 60; i++) disc(g, 44 + r() * (W - 88), 36 + r() * 260, .6 + r() * 1.7, `rgba(255,255,255,${.4 + .6 * r()})`); disc(g, 250, 120, 34, '#fff6d6'); disc(g, 236, 110, 31, '#1c2858'); } else { if (type === 'dawn') disc(g, 200, 330, 44, '#fff3c4'); g.fillStyle = '#ffffffb8'; for (let i = 0; i < 3; i++) for (let k = 0; k < 6; k++) disc(g, 90 + i * 95 + k * 15, 110 + i * 62 - Math.sin(k / 5 * Math.PI) * 13, 13 + 9 * Math.sin(k / 5 * Math.PI), '#ffffffa8'); }
    g.fillStyle = type === 'night' ? '#0a1026' : type === 'dawn' ? '#8d5f6d' : '#6f9d62'; g.beginPath(); g.moveTo(44, H); for (let x = 0; x <= W; x += 10) g.lineTo(x, 372 + 22 * Math.sin(x / 60) + 9 * Math.sin(x / 21)); g.lineTo(W, H); g.fill(); g.restore(); g.strokeStyle = '#0005'; g.lineWidth = 6; g.strokeRect(44, 36, W - 88, H - 84);
    const [s, q] = canvas(150, H - 84), w = 150, h = H - 84; q.fillStyle = '#dff1ff3a'; q.fillRect(0, 0, w, h); q.fillStyle = slope(q, 0, 0, w, h * .6, '#ffffff70', '#ffffff08', '#ffffff30'); q.fillRect(0, 0, w, h); q.fillStyle = slope(q, 0, 0, w, 0, wood(90), wood(74)); for (const [x, y, a, b] of [[0, 0, 17, h], [w - 17, 0, 17, h], [0, 0, w, 17], [0, h - 17, w, 17], [0, h / 3 - 5, w, 10], [0, h * 2 / 3 - 5, w, 10]]) q.fillRect(x, y, a, b); q.fillStyle = '#0002'; q.fillRect(17, 17, w - 34, 4); return { c, s, W, H };
  }
  function paneParts(made) { return ({ put, does, span }) => { const x = 40 / made.W, y = 36 / made.H, w = 150 / made.W, l = put(made.s, x, y, w, '0% 50%'), r = put(made.s, 1 - x - w, y, w, '100% 50%', true), shut = near(does).includes('close'); return (age, S) => { const a = shut ? Math.max(0, span * .75 - age) : age, k = clamp((a - .3) / .9), o = clamp(k < 1 ? 1 - Math.pow(1 - k, 3) * Math.cos(k * 5.2) : 1, 0, 1.08), turn = 72 * o + 2 * Math.sin(age * 1.6) * o; l.style.transform = `perspective(${(S * 2.2).toFixed(0)}px) rotateY(${turn.toFixed(1)}deg)`; r.style.transform = `perspective(${(S * 2.2).toFixed(0)}px) rotateY(${(-turn).toFixed(1)}deg)`; }; }; }

  /** A bridge that a small car crosses. */
  function bridge(type, hue) {
    const W = 560, H = type === 'rope' ? 300 : 260, [c, g] = canvas(W, H), road = type === 'rope' ? 205 : 78, body = l => tone(hue, 42, l);
    if (type === 'rope') { const ends = [120, W - 120], sag = x => 34 + 150 * Math.pow((x - W / 2) / (W / 2 - 120), 2) * (x > 120 && x < W - 120 ? -1 : 0) + (x > 120 && x < W - 120 ? 150 : 0); g.strokeStyle = body(46); g.lineWidth = 3.5; for (let x = 132; x < W - 125; x += 17) { g.beginPath(); g.moveTo(x, sag(x)); g.lineTo(x, road); g.stroke(); }
      g.lineWidth = 9; g.strokeStyle = body(56); g.beginPath(); g.moveTo(4, road); g.lineTo(120, 34); for (let x = 120; x <= W - 120; x += 8) g.lineTo(x, sag(x)); g.lineTo(W - 4, road); g.stroke(); for (let i = 1; i < 6; i++) for (const k of [0, 1]) { const x = k ? W - 120 + i * 19 : 120 - i * 19, y = 34 + (road - 34) * i * 19 / 116; g.lineWidth = 3.5; g.beginPath(); g.moveTo(x, y); g.lineTo(x, road); g.stroke(); }
      for (const x of ends) { g.fillStyle = slope(g, x - 14, 0, x + 14, 0, body(70), body(42)); g.fillRect(x - 15, 14, 11, H - 18); g.fillRect(x + 4, 14, 11, H - 18); for (const y of [30, 80, 130, 245]) g.fillRect(x - 15, y, 30, 9); } g.fillStyle = slope(g, 0, road, 0, road + 16, body(66), body(32)); g.fillRect(0, road, W, 15); }
    else { g.fillStyle = slope(g, 0, 60, 0, H, body(76), body(44)); g.beginPath(); g.moveTo(0, road); g.lineTo(W, road); g.lineTo(W, H - 4); for (const [m, r] of [[455, 72], [280, 82], [105, 72]]) { g.lineTo(m + r, H - 4); g.lineTo(m + r, H - 60); g.arc(m, H - 60, r, 0, Math.PI, true); g.lineTo(m - r, H - 4); } g.lineTo(0, H - 4); g.fill(); g.save(); g.globalCompositeOperation = 'source-atop'; const r = random(5); for (let y = road; y < H; y += 19) for (let x = -20 + (y / 19 % 2) * 18; x < W; x += 37) { g.strokeStyle = '#0003'; g.lineWidth = 1.6; g.strokeRect(x, y, 37, 19); g.fillStyle = `rgba(${r() < .5 ? '0,0,0' : '255,255,255'},${.1 * r()})`; g.fillRect(x, y, 37, 19); } g.restore(); g.fillStyle = body(84); g.fillRect(0, road - 16, W, 9); for (let x = 10; x < W; x += 30) g.fillRect(x, road - 12, 7, 14); }
    const [car, q] = canvas(92, 48), h = hue === 4 ? 205 : 4; q.fillStyle = slope(q, 0, 0, 0, 40, `hsl(${h},78%,62%)`, `hsl(${h},74%,40%)`); q.beginPath(); q.roundRect(3, 19, 86, 20, 8); q.fill(); q.beginPath(); q.moveTo(18, 21); q.lineTo(31, 4); q.lineTo(60, 4); q.lineTo(74, 21); q.fill(); q.fillStyle = '#cfe8fb'; q.beginPath(); q.moveTo(25, 20); q.lineTo(34, 8); q.lineTo(44, 8); q.lineTo(44, 20); q.fill(); q.beginPath(); q.moveTo(48, 20); q.lineTo(48, 8); q.lineTo(58, 8); q.lineTo(67, 20); q.fill(); for (const x of [23, 69]) { disc(q, x, 39, 8.5, '#1a1b20'); disc(q, x, 39, 3.6, '#c9ced6'); } disc(q, 86, 27, 3, '#fff3b0');
    return { c, W, H, car, y: (road - (type === 'rope' ? 45 : 60)) / H };
  }
  function bridgeParts(made) { return ({ window: pane, seed, does }) => { const e = pane(0, 0, 1, 1)(made.car, -.17, made.y, .16), d = near(does), pace = d.includes('slow') ? .13 : d.includes('run') ? .8 : .36; return (age, S) => { const p = (Math.max(0, age - .5) * pace + .12 * (seed % 1)) % 1.15; e.style.transform = `translate(${(p * S * 1.18).toFixed(1)}px,${(Math.sin(age * 21) * S * .002).toFixed(1)}px)`; }; }; }

  /** Snowy peaks, and a cloud that passes in front of them. */
  function mountain(type, hue) {
    const W = 520, H = 330, [c, g] = canvas(W, H), r = random(type.length * 41 + (hue ?? 3)), peaks = type === 'one' ? [[262, 18, 250]] : type === 'two' ? [[350, 74, 190], [176, 22, 200]] : [[112, 118, 130], [410, 92, 150], [258, 14, 205]];
    for (const [x, y, wide] of peaks) {
      const edge = k => { const out = []; for (let i = 0; i <= 9; i++) { const u = i / 9; out.push([x + k * wide * Math.pow(u, .92) + (i && i < 9 ? (r() - .5) * 20 : 0), y + (H - 4 - y) * u + (i && i < 9 ? (r() - .5) * 12 : 0)]); } return out; }, left = edge(-1), right = edge(1), mid = [...Array(9)].map((_, i) => [x + Math.sin(i * 1.7 + x) * 17 * i / 5 + 9, y + (H - 4 - y) * (i + 1) / 9]);
      const face = (a, light, dark) => { g.fillStyle = slope(g, 0, y, 0, H, light, dark); g.beginPath(); g.moveTo(x, y); for (const p of a) g.lineTo(...p); g.lineTo(x, H - 4); for (const p of [...mid].reverse()) g.lineTo(...p); g.closePath(); g.fill(); }; face(left, tone(hue, 22, 66), tone(hue, 26, 42)); face(right, tone(hue, 24, 44), tone(hue, 30, 22));
      const snow = (a, colour, deep) => { g.fillStyle = colour; g.beginPath(); g.moveTo(x, y - 1); g.lineTo(...a[1]); g.lineTo(...a[2]); g.lineTo(...a[3]); const [ex, ey] = a[3]; for (let i = 1; i < 6; i++) g.lineTo(ex + (mid[2][0] - ex) * i / 6, ey + (i % 2 ? -26 : deep) * (H - y) / 330); g.lineTo(...mid[2]); g.lineTo(...mid[1]); g.lineTo(...mid[0]); g.closePath(); g.fill(); }; snow(left, '#ffffff', 26); snow(right, '#c9d8ee', 18);
    }
    const [cloud, q] = canvas(230, 86); for (const [x, y, s] of [[45, 58, 26], [85, 44, 36], [130, 38, 38], [172, 52, 30], [200, 62, 20], [110, 62, 24]]) disc(q, x, y, s, ball(q, x, y, s, '#ffffff', '#ffffffee', '#dfe8f5cc')); return { c, cloud, H };
  }
  function mountainParts(made) { return ({ window: pane, seed, does }) => { const put = pane(0, 0, 1, 1), a = put(made.cloud, -.4, .36, .4), b = put(made.cloud, -.3, .56, .28), fast = near(does).some(d => d === 'blow' || d === 'run') ? 3 : 1; return (age, S) => { const go = (e, k, speed) => { const p = (k + age * speed * fast) % 1; e.style.transform = `translateX(${(p * S * 1.45).toFixed(1)}px)`; }; go(a, .2 + seed % 1 * .3, .085); go(b, .5 + seed % 1 * .2, .055); }; }; }

  /** Houses against the sky; their windows light up one after another. */
  function city(type, hue) {
    const W = 540, H = 380, [c, g] = canvas(W, H), [lit, q] = canvas(W, H), r = random(type.length * 57 + (hue ?? 11)), n = type === 'old' ? 7 : 8, all = []; for (let i = 0; i < n; i++) { const wide = W / n * (.95 + .3 * r()), x = i * W / n - (wide - W / n) / 2, tall = type === 'old' ? 130 + r() * 110 : 130 + 215 * Math.pow(Math.sin((i + .6) / n * Math.PI), 1.3) * (.6 + .4 * r()); all.push([Math.max(2, x), wide > W - x ? W - x - 2 : wide, tall, r()]); }
    const spots = []; for (const [x, wide, tall, k] of all.sort((a, b) => b[2] - a[2])) {
      const y = H - 4 - tall, l = 22 + k * 20; g.fillStyle = slope(g, x, 0, x + wide, 0, tone(type === 'old' ? (hue ?? 20) + k * 40 : hue, type === 'old' ? 40 : 26, l + 14 + (type === 'old' ? 18 : 0)), tone(type === 'old' ? (hue ?? 20) + k * 40 : hue, type === 'old' ? 40 : 30, l - 3 + (type === 'old' ? 14 : 0))); g.fillRect(x, y, wide, tall); g.fillStyle = '#ffffff30'; g.fillRect(x, y, 3, tall);
      if (type === 'old') { g.fillStyle = `hsl(${8 + k * 16},48%,36%)`; g.beginPath(); g.moveTo(x - 5, y + 2); g.lineTo(x + wide / 2, y - 48 - k * 24); g.lineTo(x + wide + 5, y + 2); g.fill(); } else if (k > .55) { g.fillStyle = tone(hue, 26, l + 8); g.fillRect(x + wide * .2, y - 16, wide * .6, 17); g.fillRect(x + wide * .48, y - 48, 4, 33); }
      const cols = Math.max(2, Math.floor(wide / 19)), sx = wide / cols; for (let a = 0; a < cols; a++) for (let b = 0; b * 25 < tall - 34; b++) { const wx = x + sx * (a + .5) - 5, wy = y + 14 + b * 25; g.fillStyle = '#0b1020aa'; g.fillRect(wx, wy, 10, 14); q.clearRect(wx - 1, wy - 1, 12, 16); if (r() < .72) spots.push([wx, wy, r()]); }
      for (let i = spots.length - 1; i >= 0; i--) if (spots[i][3] !== x && spots[i].length === 4 && spots[i][0] > x - 10 && spots[i][0] < x + wide && spots[i][1] > y - 14) spots.splice(i, 1); for (const s of spots) if (s.length === 3) s.push(x); // hidden by the house before it
    }
    const parts = [0, 1, 2, 3, 4, 5].map(k => { const [e, o] = canvas(W, H); for (const [x, y, z] of spots) if (Math.floor(z * 6) === k) { o.fillStyle = z * 60 % 10 < 7 ? '#ffd978' : '#fff1c9'; o.shadowColor = '#ffb93fcc'; o.shadowBlur = 9; o.fillRect(x, y, 10, 14); } return e; }); return { c, parts };
  }
  function cityParts(made) { return ({ put, seed, does }) => { const all = made.parts.map(e => put(e, 0, 0, 1)), off = near(does).some(d => d === 'sleep' || d === 'close' || d === 'lose'); return age => all.forEach((e, k) => { const on = clamp((age - .35 - k * .24) / .12); e.style.opacity = (off ? 1 - on : on * (.93 + .07 * Math.sin(age * 2.3 + k * 2 + seed))).toFixed(3); }); }; }

  const ready = () => Promise.all(['Round', 'Fat'].map(f => document.fonts.load(`40px ${f}`, 'XI0123')));
  return async file => {
    await ready(); const [kind, type, colour] = file.split('/').pop().split('-'), hue = colour === 'w' ? null : +colour;
    if (kind === 'clock') { const made = clock(type, hue); return { image: made.c, parts: clockParts(type, made) }; }
    if (kind === 'calendar') { const made = calendar(type, hue); return { image: made.c, parts: calendarParts(type, hue, made) }; }
    if (kind === 'sun') { const made = sun(type, hue); return { image: made.c, parts: sunParts(type, made), light: true }; }
    if (kind === 'window') { const made = pane(type, hue); return { image: made.c, parts: paneParts(made) }; }
    if (kind === 'bridge') { const made = bridge(type, hue); return { image: made.c, parts: bridgeParts(made) }; }
    if (kind === 'mountain') { const made = mountain(type, hue); return { image: made.c, parts: mountainParts(made) }; }
    if (kind === 'city') { const made = city(type, hue); return { image: made.c, parts: cityParts(made) }; }
    if (kind === 'kiss') return { image: kiss(type, hue).c };
    if (kind === 'wings') { const [c, g] = canvas(600, 380); g.globalAlpha = .012; disc(g, 5, 5, 4, '#fff'); disc(g, 595, 375, 4, '#fff'); return { image: c, parts: wingParts(wing(hue)), light: true }; }
    if (Object.hasOwn(Objects, kind)) return Objects[kind](type, hue); // objects.js
    throw new Error('nothing drawn is called ' + file);
  };
})();
