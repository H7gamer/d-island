// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// The lyric effects: how the words of a shot come in, live and are dressed. One entry of the list is one effect; the letters say which
// styles use it: C Cinematic, H Hype, L Clean, D Dreamy, T Theatre, S Cosmos, P Collage. Every style has at least 100 (tools/scenes/effects.test.js counts
// them and finds twins). A word is cut into units (letters, the whole word, strips or tiles); an effect says where unit c is at progress p, from 0 to 1.
// Sizes: x, y, z in em; X, Y in % of the screen; r, rx, ry, kx in degrees; b: blur, 0 to 3; o: opacity.

const Effects = [], TAU = Math.PI * 2;
const effect = (name, styles, options, move) => Effects.push({ name, styles, cut: 'letter', order: 'ltr', time: .4, gap: .035, ...options, move });
const cube = p => 1 - Math.pow(1 - p, 3), quint = p => 1 - Math.pow(1 - p, 5), back = (p, k = 1.9) => 1 + (k + 1) * Math.pow(p - 1, 3) + k * Math.pow(p - 1, 2), fast = p => p * p * p;
const spring = p => p <= 0 ? 0 : p >= 1 ? 1 : 1 - Math.pow(2, -9 * p) * Math.cos(p * 14), stair = (p, n) => Math.floor(p * n + .0001) / n, lerp = (a, b, p) => a + (b - a) * p;
const ball = p => { const n = 7.5625, d = 2.75; return p < 1 / d ? n * p * p : p < 2 / d ? n * (p -= 1.5 / d) * p + .75 : p < 2.5 / d ? n * (p -= 2.25 / d) * p + .9375 : n * (p -= 2.625 / d) * p + .984375; };
const quick = p => clamp(p * 4), soften = p => Math.ceil(3 * (1 - clamp(p * 1.15)));

// ---- letters: straight ways in
effect('rise', 'CLDTSP', { time: .5 }, p => ({ y: .55 * (1 - cube(p)), o: smooth(p) }));
effect('sink', 'CLDSP', { time: .5, order: 'rtl' }, p => ({ y: -.55 * (1 - cube(p)), o: smooth(p) }));
effect('lift out of a slot', 'CLTHP', { window: 1, time: .5 }, p => ({ y: 1.15 * (1 - quint(p)) }));
effect('drop into a slot', 'LTHP', { window: 1, time: .5, order: 'mid' }, p => ({ y: -1.15 * (1 - quint(p)) }));
effect('slide along a slot', 'LTSP', { window: 1, time: .5 }, p => ({ x: -1.2 * (1 - quint(p)) }));
effect('zip', 'CHLTP', { many: 1, window: 1, time: .45 }, (p, c) => ({ y: (c.i % 2 ? 1.15 : -1.15) * (1 - quint(p)) }));
effect('steps up, tilted', 'CLTP', { window: 1, time: .6, at: '0 100%' }, p => ({ y: .75 * (1 - quint(p)), x: -.3 * (1 - quint(p)), r: 80 * (1 - quint(p)) }));
effect('cascade', 'LTCP', { gap: .05 }, p => ({ x: -.45 * (1 - cube(p)), y: -.6 * (1 - cube(p)), o: quick(p) }));
effect('from the side of the screen', 'HLP', { time: .5, gap: .025, order: 'rtl' }, p => ({ X: -70 * (1 - quint(p)), kx: 24 * (1 - quint(p)), o: quick(p) }));
effect('both sides meet', 'HTSP', { many: 1, time: .55, gap: .015, order: 'mid' }, (p, c) => ({ X: (c.k < 0 ? -60 : 60) * (1 - quint(p)), o: quick(p) }));
effect('rain from the top', 'HTSP', { time: .55, gap: .03, order: 'rand' }, p => ({ Y: -75 * (1 - quint(p)), sy: 1 + 1.6 * (1 - quint(p)), o: quick(p) }));
effect('up from the ground', 'DSCP', { time: .9, gap: .05, order: 'rand' }, p => ({ Y: 38 * (1 - cube(p)), o: smooth(p) }));
// springs, weight
effect('bounce down', 'HLTP', { time: .75, gap: .045 }, p => ({ y: -2.2 * (1 - ball(p)), o: quick(p) }));
effect('bounce up', 'LHP', { time: .7, gap: .03, order: 'rand' }, p => ({ y: 1.4 * (1 - spring(p)), o: quick(p) }));
effect('pop', 'LHTP', { time: .45 }, p => ({ s: Math.max(.01, back(p, 2.6)), o: quick(p) }));
effect('jump over', 'LHP', { time: .55, gap: .06 }, p => ({ y: -Math.sin(p * Math.PI) * .75, x: -.5 * (1 - p), o: quick(p) }));
effect('jelly', 'LHP', { time: .8, gap: .03, at: '50% 100%' }, p => { const w = Math.pow(1 - p, 2) * Math.cos(p * 18); return { sx: 1 + .5 * w, sy: 1 - .55 * w, o: quick(p * 2) }; });
effect('rubber band', 'HP', { cut: 'word', time: .8 }, p => ({ sx: 1 + 1.5 * (1 - spring(p)), sy: 1 - .6 * (1 - spring(p)), o: quick(p * 2) }));
effect('stamp', 'HTCP', { cut: 'word', time: .26 }, p => ({ s: 1 + 2.4 * (1 - out(p)), b: p < .4 ? 2 : 0, o: quick(p) }));
effect('stamp letter by letter', 'HTP', { time: .22, gap: .06 }, (p, c) => ({ s: 1 + 2 * (1 - out(p)), r: (c.a - .5) * 30 * (1 - out(p)), o: quick(p) }));
effect('heavy landing', 'HTP', { cut: 'word', time: .5, at: '50% 100%' }, p => { const q = clamp(p / .35), w = p > .35 ? Math.exp(-(p - .35) * 9) * Math.cos((p - .35) * 28) : 0; return { Y: -50 * (1 - q * q), sy: 1 - .35 * w, sx: 1 + .25 * w, o: quick(p) }; });
effect('heartbeat', 'CDHP', { cut: 'word', time: .7, live: t => ({ s: 1 + .05 * Math.exp(-((t * 1.1) % 1) * 9) }) }, p => ({ s: .86 + .14 * spring(p), o: smooth(clamp(p * 2)) }));
// turning
effect('flap down', 'CLHTP', { time: .55, at: '50% 0' }, p => ({ rx: -95 * (1 - back(p)), o: quick(p) }));
effect('flap up', 'LTCP', { time: .55, at: '50% 100%', order: 'mid' }, p => ({ rx: 95 * (1 - back(p)), o: quick(p) }));
effect('swing doors', 'CTLP', { time: .6, at: '0 50%' }, p => ({ ry: -100 * (1 - cube(p)), o: quick(p) }));
effect('coins', 'CSHP', { time: .8, gap: .05 }, p => ({ ry: 540 * (1 - cube(p)), o: quick(p) }));
effect('spin in', 'HSP', { time: .5 }, p => ({ r: -200 * (1 - quint(p)), s: Math.max(.01, cube(p)), o: quick(p) }));
effect('roll in', 'HLTP', { time: .8, gap: .04, order: 'rtl' }, (p, c) => ({ X: -45 * (1 - cube(p)), r: -720 * (1 - cube(p)), o: quick(p) }));
effect('hang and swing', 'CTDP', { time: 1.3, gap: .06, at: '50% -20%' }, p => ({ r: 50 * Math.pow(1 - p, 2) * Math.cos(p * 13), o: quick(p) }));
effect('dominoes', 'HLTP', { time: .5, gap: .07, at: '0 100%' }, p => ({ r: -88 * (1 - ball(p)), o: quick(p * 2) }));
effect('fan', 'CTHP', { many: 1, time: .7, gap: 0, at: '50% 420%' }, (p, c) => ({ r: -c.k * 38 * (1 - back(p, 1.2)), o: quick(p) }));
effect('page turn', 'CTLP', { cut: 'word', time: .75, at: '0 50%' }, p => ({ ry: 105 * (1 - cube(p)), o: quick(p) }));
effect('fold up', 'LTCP', { cut: [1, 3], time: .5, gap: .11 }, (p, c) => ({ rx: (c.i % 2 ? 90 : -90) * (1 - cube(p)), o: quick(p * 2), at: c.i % 2 ? '50% 34%' : '50% 0' }));
effect('turnstile', 'HSP', { cut: 'word', time: .6 }, p => ({ ry: -180 * (1 - quint(p)), s: .5 + .5 * cube(p), o: quick(p) }));
effect('tumble', 'CDSP', { time: 1, gap: .05, order: 'rand' }, (p, c) => ({ y: -1.4 * (1 - cube(p)), rx: 260 * (c.a - .5) * (1 - cube(p)), r: 160 * (c.b - .5) * (1 - cube(p)), o: smooth(p) }));
// stretching
effect('grow from the line', 'LTHP', { time: .45, at: '50% 82%' }, p => ({ sy: Math.max(.001, back(p, 1.4)) }));
effect('grow from the top', 'LTP', { time: .45, at: '50% 12%', order: 'rand' }, p => ({ sy: Math.max(.001, quint(p)) }));
effect('open sideways', 'CLSDP', { time: .5, order: 'mid' }, p => ({ sx: Math.max(.001, cube(p)), o: quick(p) }));
effect('long letters', 'HTLP', { time: .55, at: '50% 100%' }, p => ({ sy: 1 + 4 * (1 - quint(p)), o: quick(p) }));
effect('wide to narrow', 'HSP', { cut: 'word', time: .4 }, p => ({ sx: 1 + 5 * (1 - quint(p)), sy: .3 + .7 * quint(p), o: smooth(p) }));
effect('accordion', 'HLTP', { many: 1, time: .7, gap: 0 }, (p, c) => ({ x: -c.k * c.n * .28 * (1 - spring(p)), sx: Math.max(.05, spring(p)), o: quick(p * 2) }));
effect('equaliser', 'HLSP', { time: .6, at: '50% 85%', gap: .02, live: (t, c) => ({ sy: 1 + .1 * Math.sin(t * 7 + c.i * 1.9) * c.beat }) }, (p, c) => ({ sy: Math.max(.01, 1 - Math.pow(1 - p, 2) * Math.cos(p * 16 + c.i)), o: quick(p * 2) }));
effect('italic brake', 'HLP', { cut: 'word', time: .55 }, p => ({ X: 45 * (1 - quint(p)), kx: -38 * (1 - quint(p)) + 16 * Math.sin(p * 9) * (1 - p), o: quick(p) }));
// far and near
effect('out of the distance', 'CSHD', { time: .7, gap: .05 }, p => ({ z: -26 * (1 - quint(p)), o: smooth(clamp(p * 1.6)) }));
effect('past the camera', 'SHD', { time: .6, gap: .05 }, p => ({ z: 4.4 * (1 - cube(p)), b: soften(p), o: smooth(p) }));
effect('whole word flies in', 'HSTP', { cut: 'word', time: .45 }, p => ({ z: 5 * (1 - quint(p)), b: soften(p), o: quick(p) }));
effect('leaning back', 'CTSD', { cut: 'word', time: .9, at: '50% 100%', live: t => ({ rx: 6 * Math.min(1, t / 4) }) }, p => ({ rx: 78 * (1 - cube(p)), z: -3 * (1 - cube(p)), o: smooth(clamp(p * 2)) }));
effect('side by side in depth', 'SC', { many: 1, time: .8, gap: .04, live: (t, c) => ({ z: .25 * Math.sin(t + c.i) }) }, (p, c) => ({ z: (c.i % 2 ? 4 : -12) * (1 - cube(p)), o: smooth(p) }));
// scattering, gathering
effect('gather', 'CSDP', { many: 1, time: .9, gap: .015, order: 'rand' }, (p, c) => ({ x: (c.a - .5) * 5 * (1 - cube(p)), y: (c.b - .5) * 3.4 * (1 - cube(p)), r: (c.d - .5) * 200 * (1 - cube(p)), o: smooth(p) }));
effect('snap together', 'HTP', { time: .3, gap: .01, order: 'rand' }, (p, c) => ({ X: (c.a - .5) * 110 * (1 - quint(p)), Y: (c.b - .5) * 90 * (1 - quint(p)), o: quick(p) }));
effect('burst from the middle', 'HSTP', { many: 1, time: .55, gap: 0 }, (p, c) => ({ x: -c.k * c.n * .27 * (1 - back(p, 1.3)), s: .2 + .8 * cube(p), o: quick(p) }));
effect('close in', 'CLSDP', { many: 1, time: .9, gap: 0 }, (p, c) => ({ x: c.k * c.n * .3 * (1 - quint(p)), o: smooth(p) }));
effect('one after another out of one', 'LTP', { many: 1, time: .5, gap: .05 }, (p, c) => ({ x: -c.i * .55 * (1 - quint(p)), o: quick(p * 2) }));
effect('spiral', 'SD', { many: 1, time: 1.1, gap: .03 }, (p, c) => { const q = 1 - cube(p), a = c.i + q * 6; return { x: Math.cos(a) * q * 2.6, y: Math.sin(a) * q * 2, r: q * 360, o: smooth(p) }; });
effect('orbit home', 'SD', { time: 1, gap: .06 }, (p, c) => { const a = (1 - cube(p)) * TAU, q = 1 - cube(p); return { x: Math.sin(a) * 1.5 * Math.sqrt(q), y: (1 - Math.cos(a)) * -.9, s: .6 + .4 * p, o: quick(p) }; });
effect('whirlpool', 'SHP', { many: 1, time: .8, gap: 0 }, (p, c) => { const q = 1 - quint(p); return { x: -c.k * c.n * .27 * q, y: Math.sin(c.k * 4 + q * 5) * q * 1.8, r: q * 420 * (c.k < 0 ? -1 : 1), o: quick(p) }; });
effect('swarm', 'SCD', { time: 1.2, gap: .02, order: 'rand' }, (p, c) => { const q = 1 - smooth(p); return { x: Math.sin(p * 9 + c.a * 9) * 1.6 * q + (c.b - .5) * 3 * q, y: Math.cos(p * 8 + c.d * 9) * 1.3 * q, o: smooth(p) }; });
// waves, floating
effect('wave', 'CDSLP', { time: .9, gap: .05, live: (t, c) => ({ y: .045 * Math.sin(t * 2.4 - c.i * .7) }) }, p => ({ y: .7 * Math.sin(p * Math.PI * 1.5 + Math.PI / 2) * (1 - p), o: smooth(p) }));
effect('arch', 'CDSP', { many: 1, time: .9, gap: 0, live: (t, c) => ({ y: .16 * c.k * c.k, r: c.k * 5 }) }, (p, c) => ({ y: (c.k * c.k * 1.4 - .5) * (1 - cube(p)), r: c.k * 40 * (1 - cube(p)), o: smooth(p) }));
effect('feather', 'DC', { time: 1.5, gap: .08, order: 'rand' }, (p, c) => ({ y: -1.7 * (1 - p), x: Math.sin(p * 7 + c.a * 6) * .55 * (1 - p), r: Math.sin(p * 7 + c.a * 6) * 38 * (1 - p), o: smooth(clamp(p * 1.7)) }));
effect('leaves', 'DCP', { time: 1.4, gap: .06, order: 'rand' }, (p, c) => ({ y: -2.2 * (1 - cube(p)), x: (.4 + c.a) * 1.6 * (1 - cube(p)), ry: 420 * (1 - cube(p)), r: 90 * (c.b - .3) * (1 - cube(p)), o: smooth(clamp(p * 2)) }));
effect('balloons', 'DLP', { time: 1.3, gap: .07, live: (t, c) => ({ y: .05 * Math.sin(t * 1.3 + c.a * 6), r: 2.5 * Math.sin(t + c.b * 6) }) }, (p, c) => ({ y: 1.8 * (1 - cube(p)), s: .3 + .7 * back(p), o: smooth(p) }));
effect('no gravity', 'SD', { time: 1.2, order: 'rand', live: (t, c) => ({ x: .06 * Math.sin(t * .8 + c.a * 9), y: .08 * Math.sin(t * .7 + c.b * 9), r: 7 * Math.sin(t * .6 + c.d * 9) }) }, (p, c) => ({ r: (c.a - .5) * 120 * (1 - cube(p)), y: (c.b - .5) * 1.4 * (1 - cube(p)), o: smooth(p) }));
effect('breath', 'DS', { cut: 'word', time: 1.4, live: t => ({ s: 1 + .025 * Math.sin(t * 1.6) }) }, p => ({ s: 1.12 - .12 * smooth(p), b: soften(p), o: smooth(p) }));
// light and focus
effect('fade in any order', 'CDSLP', { time: .7, gap: .05, order: 'rand' }, p => ({ o: smooth(p) }));
effect('fade from the middle', 'DSCP', { many: 1, time: .9, gap: .07, order: 'mid' }, p => ({ o: smooth(p), s: .94 + .06 * p }));
effect('focus', 'CDS', { time: .8, gap: .05 }, p => ({ b: soften(p), o: smooth(p) }));
effect('focus from the edges', 'DSL', { time: .8, gap: .06, order: 'edge' }, (p, c) => ({ b: soften(p), x: c.k * .5 * (1 - cube(p)), o: smooth(p) }));
effect('rack focus', 'CTD', { cut: 'word', time: .9 }, p => ({ s: 1.3 - .3 * cube(p), b: soften(p), o: smooth(clamp(p * 1.4)) }));
effect('smoke sideways', 'DCT', { time: 1, gap: .05 }, p => ({ x: .9 * (1 - cube(p)), kx: -30 * (1 - cube(p)), b: soften(p), o: smooth(p) }));
effect('neon switch', 'THSC', { cut: 'word', time: .7, glow: 1 }, p => ({ o: p <= 0 ? 0 : p < .12 ? .8 : p < .4 ? .25 : 1 }));
effect('bulbs, one by one', 'TH', { many: 1, time: .3, gap: .07, order: 'rand', glow: 1 }, p => ({ o: p > 0 ? 1 : .08, s: 1 + .18 * (1 - out(p)), idle: 1 }));
effect('glow up', 'DSC', { cut: 'word', time: 1.1 }, (p, c) => ({ o: smooth(p), shadow: `0 0 ${(.75 - .5 * p).toFixed(2)}em ${c.lead}, 0 0 .12em #0008` }));
// typed, decoded
effect('typewriter', 'LTHP', { many: 1, time: .01, gap: .055, cursor: 1 }, p => ({ o: p > 0 ? 1 : 0 }));
effect('typed blocks', 'HLT', { many: 1, time: .22, gap: .045 }, (p, c) => ({ o: p > 0 ? 1 : 0, bg: p < .55 ? c.lead : '', col: p < .55 ? '#0000' : '' }));
effect('decode', 'HSLP', { chars: 1, time: .5, gap: .03 }, (p, c) => ({ o: p > 0 ? 1 : 0, ch: p < 1 ? c.any(Math.floor(p * 9)) : null, col: p < 1 ? c.hot : '' }));
effect('decode in any order', 'HS', { chars: 1, time: .7, gap: .02, order: 'rand' }, (p, c) => ({ o: quick(p), ch: p < 1 ? c.any(Math.floor(p * 12)) : null, y: p < 1 ? (c.any.r(Math.floor(p * 12)) - .5) * .14 : 0 }));
effect('departure board', 'LTHP', { chars: 1, time: .6, gap: .04, at: '50% 50%' }, (p, c) => { const q = p * 4, k = Math.floor(q); return { o: p > 0 ? 1 : 0, rx: p < 1 ? -88 * (1 - (q - k)) : 0, ch: p < .76 ? c.any(k) : null }; });
effect('fruit machine', 'HLTP', { chars: 1, window: 1, time: .8, gap: .06 }, (p, c) => { const q = 5 * cube(p), k = Math.floor(q); return { y: p < 1 ? (q - k < .5 ? -(q - k) * 2 : 2 - (q - k) * 2) * (k < 4 ? 1 : 0) * 1.1 : 0, ch: p < .75 ? c.any(k) : null }; });
// drawn by hand
effect('boiling line', 'CTDP', { time: .25, gap: .05, live: (t, c) => { const k = Math.floor(t * 8); return { x: (c.any.r(k) - .5) * .035, y: (c.any.r(k + 40) - .5) * .035, r: (c.any.r(k + 80) - .5) * 4 }; } }, p => ({ o: stair(p, 3), s: 1.1 - .1 * p }));
effect('cut paper', 'TLCP', { many: 1, time: .3, gap: .07, live: (t, c) => ({ r: (c.a - .5) * 9, y: (c.b - .5) * .1 }), paper: 1 }, (p, c) => ({ s: p > 0 ? 1.35 - .35 * stair(cube(p), 3) : 0, r: (c.a - .5) * 40 * (1 - stair(p, 3)), o: p > 0 ? 1 : 0 }));
effect('stop motion', 'TCP', { time: .6, gap: .06 }, (p, c) => { const q = 1 - stair(cube(p), 5); return { x: (c.a - .5) * 3 * q, y: 1.6 * q, r: (c.b - .5) * 120 * q, o: p > .05 ? 1 : 0 }; });
effect('ransom note', 'HT', { many: 1, time: .18, gap: .06, note: 1, live: (t, c) => ({ r: (c.a - .5) * 13, s: .92 + .16 * c.b }) }, p => ({ s: 1.6 - .6 * out(p), o: p > 0 ? 1 : 0 }));

// ---- strips and tiles, for every script alike
effect('strips from both sides', 'HSLP', { cut: [1, 5], time: .5, gap: .035 }, (p, c) => ({ X: (c.i % 2 ? 60 : -60) * (1 - quint(p)), o: quick(p) }));
effect('columns up and down', 'HLTP', { cut: [7, 1], time: .55, gap: .035, window: 1 }, (p, c) => ({ y: (c.i % 2 ? 1.2 : -1.2) * (1 - quint(p)) }));
effect('two halves meet', 'HTLP', { cut: [1, 2], time: .5, gap: 0, window: 1 }, (p, c) => ({ x: (c.i ? 1 : -1) * c.wide * (1 - quint(p)) }));
effect('halves drift, then lock', 'CSHDP', { cut: [1, 2], time: 1, gap: 0 }, (p, c) => ({ x: (c.i ? .5 : -.5) * (1 - back(clamp(p * 1.3 - .3), 1.2)), o: smooth(clamp(p * 3)) }));
effect('sliced and shifted', 'HTP', { cut: [1, 3], time: .8, gap: .02, live: (t, c) => ({ x: (c.i - 1) * .035 }) }, (p, c) => ({ x: (c.i - 1) * 2.4 * (1 - quint(p)), kx: 18 * (1 - quint(p)), o: quick(p) }));
effect('blinds', 'LTCP', { cut: [1, 6], time: .5, gap: .05 }, p => ({ rx: 90 * (1 - cube(p)), o: quick(p) }));
effect('vertical blinds', 'LTSP', { cut: [8, 1], time: .5, gap: .04 }, p => ({ ry: 90 * (1 - cube(p)), o: quick(p) }));
effect('signal lost', 'HS', { cut: [1, 7], time: .55, gap: 0 }, (p, c) => { const k = Math.floor(p * 7); return { x: p < 1 ? (c.any.r(k) - .5) * 1.6 * (1 - p) : 0, o: p > 0 && (p > .5 || c.any.r(k + 9) > .3) ? 1 : 0, col: p < .6 && c.any.r(k + 5) > .72 ? c.hot : '' }; });
effect('interlaced', 'SHT', { cut: [1, 12], time: .7, gap: 0 }, (p, c) => ({ x: (c.i % 2 ? 1 : -1) * 1.5 * (1 - cube(p)), o: smooth(p) }));
effect('reflection in water', 'DSC', { cut: [1, 9], time: 1.4, gap: 0, live: (t, c) => ({ x: .012 * Math.sin(t * 2 + c.i * .9) }) }, (p, c) => ({ x: Math.sin(p * 9 + c.i * 1.1) * .45 * (1 - p), o: smooth(p) }));
effect('mosaic', 'HSLP', { cut: [9, 3], time: .3, gap: .025, order: 'rand' }, p => ({ o: p > .3 ? 1 : 0, s: 1.25 - .25 * p }));
effect('put back together', 'HTSP', { cut: [6, 3], time: .75, gap: .008, order: 'rand' }, (p, c) => ({ x: (c.a - .5) * 6 * (1 - quint(p)), y: (c.b - .5) * 4 * (1 - quint(p)), r: (c.d - .5) * 260 * (1 - quint(p)), o: quick(p) }));
effect('tiles turn over', 'LTSP', { cut: [8, 3], time: .5, gap: .025, order: 'diag' }, p => ({ ry: 180 * (1 - cube(p)), o: p > .35 ? 1 : 0 }));
effect('falling bricks', 'THLP', { cut: [6, 3], time: .5, gap: .035, order: 'up' }, p => ({ Y: -40 * (1 - ball(p)), o: quick(p) }));
effect('puzzle pieces', 'LTP', { cut: [4, 2], time: .55, gap: .06, order: 'rand' }, (p, c) => ({ x: (c.col - 1.5) * .7 * (1 - back(p)), y: (c.row - .5) * 1.2 * (1 - back(p)), o: smooth(clamp(p * 2)) }));
effect('shutter', 'CTLP', { cut: [5, 1], time: .5, gap: .06, order: 'mid' }, p => ({ sx: Math.max(.001, cube(p)) }));
effect('diagonal cut', 'HTSP', { cut: 'halves', time: .55, gap: 0 }, (p, c) => ({ x: (c.i ? 1 : -1) * 1.8 * (1 - quint(p)), y: (c.i ? -.7 : .7) * (1 - quint(p)), o: quick(p) }));
effect('dust to word', 'DSC', { cut: [14, 4], time: 1.1, gap: .008, order: 'diag' }, (p, c) => ({ x: (.4 + c.a) * 1.6 * (1 - cube(p)), y: -(c.b) * 1.3 * (1 - cube(p)), s: .3 + .7 * p, o: smooth(p) }));
effect('pixels build up', 'HSLP', { cut: [12, 4], time: .14, gap: .013, order: 'up' }, p => ({ o: p > 0 ? 1 : 0, y: -.25 * (1 - p) }));

// ---- wiped into view
const wipe = (name, styles, options, clip) => effect(name, styles, { cut: 'word', time: .6, ...options }, (p, c) => ({ o: p > 0 ? 1 : 0, clip: p < 1 ? clip(p, c) : 'none' }));
const pc = x => (x * 100).toFixed(1) + '%', ring = f => { const a = []; for (let i = 0; i < 40; i++) a.push(f(i / 40 * TAU).map(pc).join(' ')); return `polygon(${a.join(',')})`; }, edge_ = (n, f) => Array.from({ length: n + 1 }, (_, i) => f(i / n).map(pc).join(' ')).join(',');
wipe('written along', 'CDLTP', { way: 1, time: .7 }, p => `inset(-30% ${pc(1.05 * (1 - smooth(p)))} -30% -10%)`);
wipe('curtain', 'TLCP', {}, p => `inset(-30% ${pc(.5 * (1 - quint(p)))})`);
wipe('letterbox opens', 'CTLDP', { time: .7 }, p => `inset(${pc(.55 * (1 - quint(p)))} -10%)`);
wipe('iris', 'TCSDP', { time: .7 }, p => `circle(${pc(.9 * smooth(p))} at 50% 50%)`);
wipe('diamond', 'LTHP', {}, p => ring(a => { const q = 1.4 * smooth(p), m = Math.abs(Math.cos(a)) + Math.abs(Math.sin(a)); return [.5 + Math.cos(a) / m * q, .5 + Math.sin(a) / m * q * 1.6]; }));
wipe('slanted wipe', 'HLTP', { way: 1, time: .45 }, p => { const q = 1.5 * quint(p); return `polygon(-20% -30%,${pc(q)} -30%,${pc(q - .3)} 130%,-20% 130%)`; });
wipe('clock hand', 'TLSP', { time: .8 }, p => { const a = []; for (let i = 0; i <= 24; i++) { const w = -Math.PI / 2 + TAU * smooth(p) * i / 24; a.push(`${pc(.5 + Math.cos(w) * 1.3)} ${pc(.5 + Math.sin(w) * 1.8)}`); } return `polygon(50% 50%,${a.join(',')})`; });
wipe('torn edge', 'HTCP', { way: 1, time: .5 }, (p, c) => `polygon(-10% -30%,${edge_(14, u => [1.2 * cube(p) - .12 * c.any.r(Math.round(u * 14)), -.3 + 1.6 * u])},-10% 130%)`);
wipe('rising water', 'DSCP', { time: 1.3 }, p => `polygon(-10% 140%,${edge_(20, u => [-.1 + 1.2 * u, 1.2 - 1.5 * smooth(p) + .09 * Math.sin(u * 9 + p * 12)])},110% 140%)`);
wipe('saw teeth', 'HTP', { way: 1, time: .45 }, p => `polygon(-10% -30%,${edge_(16, u => [1.3 * cube(p) - (Math.round(u * 16) % 2 ? .12 : 0), -.3 + 1.6 * u])},-10% 130%)`);
wipe('star opens', 'STLDP', { time: .7 }, p => ring(a => { const q = 1.9 * smooth(p) * (.62 + .38 * Math.cos(a * 5 + Math.PI / 2)); return [.5 + Math.cos(a) * q, .5 + Math.sin(a) * q * 1.6]; }));
wipe('ink spreads', 'CDTP', { time: 1 }, (p, c) => ring(a => { const q = 1.05 * smooth(p) * (1 + .28 * Math.sin(a * 5 + c.a * 9) + .16 * Math.sin(a * 11 + c.b * 9)); return [.5 + Math.cos(a) * q, .5 + Math.sin(a) * q * 1.5]; }));
const veil = (name, styles, options, mask) => effect(name, styles, { cut: 'word', time: .8, ...options }, (p, c) => ({ o: p > 0 ? 1 : 0, mask: p < 1 ? mask(p, c) : 'none' }));
veil('out of the mist', 'DSC', { way: 1, time: 1.2 }, p => `linear-gradient(100deg,#000 ${pc(1.7 * p - .7)},#0000 ${pc(1.7 * p)})`);
veil('light from the middle', 'DTS', { time: 1 }, p => `radial-gradient(closest-side,#000 ${pc(2 * p - .6)},#0000 ${pc(2.4 * p)})`);
veil('stripes fill', 'HLTP', { time: .6 }, p => `repeating-linear-gradient(115deg,#000 0 ${(.24 * cube(p)).toFixed(3)}em,#0000 ${(.24 * cube(p) + .005).toFixed(3)}em .24em)`);
veil('printed dots', 'HTLP', { time: .7 }, p => `radial-gradient(circle,#000 ${pc(1.5 * p - .1)},#0000 ${pc(1.5 * p)}) 0 0/.09em .09em`);
veil('scan line', 'SHL', { time: .7 }, p => `linear-gradient(#000 ${pc(1.1 * p - .02)},#0004 ${pc(1.1 * p)},#0000 ${pc(1.1 * p + .12)})`);
veil('searchlight', 'TCSD', { time: 1.5 }, p => p < .75 ? `radial-gradient(circle .8em at ${pc(-.1 + 1.2 * smooth(p / .75))} 50%,#000 55%,#0000)` : `linear-gradient(rgba(0,0,0,${(.25 + .75 * smooth((p - .75) * 4)).toFixed(2)}),rgba(0,0,0,${(.25 + .75 * smooth((p - .75) * 4)).toFixed(2)}))`);

// ---- colours and outlines
effect('outline, then filled', 'HLTSDP', { time: .7, gap: .05, hollow: 1 }, (p, c) => ({ o: smooth(clamp(p * 4)), stroke: 1, col: p > .55 ? '' : '#0000', s: p > .55 ? 1 + .12 * (1 - out((p - .55) / .45)) : 1 }));
effect('filled like a glass', 'LDHSP', { cut: 'word', time: 1, stay: 1 }, (p, c) => ({ o: quick(p * 2), stroke: 1, paint: `linear-gradient(0deg,${c.lead} ${pc(smooth(p))},#0000 ${pc(smooth(p) + .01)})` }));
effect('shine', 'CLTSD', { cut: 'word', time: 1.1 }, (p, c) => ({ o: smooth(clamp(p * 3)), paint: p < 1 ? `linear-gradient(105deg,${c.lead} ${pc(p * 1.8 - .5)},#fff ${pc(p * 1.8 - .25)},${c.ink2} ${pc(p * 1.8)})` : '' }));
effect('colours run through', 'HLDP', { many: 1, time: .7, gap: .045 }, (p, c) => ({ o: quick(p), col: p < .3 ? c.hot : p < .65 ? c.second : '', y: .12 * Math.sin(p * Math.PI) }));
effect('flash of colour', 'HTP', { cut: 'word', time: .5 }, (p, c) => ({ o: p > 0 ? 1 : 0, col: p < .3 ? c.hot : '', s: 1 + .12 * (1 - out(p)) }));
effect('two colours', 'HLTP', { cut: [1, 2], time: .5, gap: .08 }, (p, c) => ({ y: (c.i ? .4 : -.4) * (1 - quint(p)), o: smooth(p), col: c.i ? c.lead : '' }));
effect('liquid colour', 'DHS', { cut: 'word', time: .8, stay: 1, live: () => ({}) }, (p, c) => ({ o: smooth(p), paint: `linear-gradient(${(100 + c.age * 25).toFixed(0)}deg,${c.lead},${c.hot} ${pc(.5 + .3 * Math.sin(c.age))},#fff)` }));
effect('embers', 'CHD', { cut: 'word', time: 1 }, (p, c) => ({ o: smooth(clamp(p * 2)), shadow: `0 -.04em .1em #ffd27a,0 -.12em ${(.3 - .1 * p).toFixed(2)}em #ff7a2a,0 -.25em .5em #c4200a${p < 1 ? 'cc' : '77'}`, y: .1 * (1 - p) }));
effect('hologram', 'SH', { cut: [1, 10], time: .8, gap: .02, live: (t, c) => ({ o: c.i % 2 ? .78 + .1 * Math.sin(t * 5) : 1 }) }, (p, c) => ({ o: smooth(p) * (c.i % 2 ? .78 : 1), x: .2 * Math.sin(c.i * 2) * (1 - p), col: p < .7 ? '#8fe9ff' : '', shadow: '0 0 .25em #4cd3ff88' }));
effect('long shadow', 'LTH', { cut: 'word', time: .7 }, (p, c) => ({ o: quick(p), x: -.12 * (1 - cube(p)), shadow: Array.from({ length: 8 }, (_, i) => `${((i + 1) * .028 * cube(p)).toFixed(3)}em ${((i + 1) * .028 * cube(p)).toFixed(3)}em 0 #000${i < 4 ? '6' : '3'}`).join() }));
effect('solid block', 'HTL', { cut: 'word', time: .5 }, (p, c) => ({ o: quick(p), x: -.1 * back(p), y: -.1 * back(p), shadow: Array.from({ length: 7 }, (_, i) => `${((i + 1) * .017 * back(p)).toFixed(3)}em ${((i + 1) * .017 * back(p)).toFixed(3)}em 0 ${c.hot}`).join() }));
effect('colour fringes', 'HS', { cut: 'word', time: .5, live: (t, c) => ({ shadow: `${(.012 + .012 * c.beat).toFixed(3)}em 0 ${c.hot},${(-.012 - .012 * c.beat).toFixed(3)}em 0 ${c.second}` }) }, (p, c) => ({ o: quick(p), shadow: `${(.35 * (1 - quint(p)) + .012).toFixed(3)}em 0 ${c.hot},${(-.35 * (1 - quint(p)) - .012).toFixed(3)}em 0 ${c.second}` }));

// ---- copies of the word
effect('trail to the right', 'HSLP', { cut: 'word', time: .5, copies: 5, late: .05 }, p => ({ X: -38 * (1 - quint(p)), o: quick(p) }));
effect('trail from above', 'HTCP', { cut: 'word', time: .6, copies: 5, late: .06 }, p => ({ Y: -45 * (1 - quint(p)), o: quick(p) }));
effect('echo from the depth', 'SHD', { cut: 'word', time: .7, copies: 5, late: .07 }, p => ({ s: .15 + .85 * quint(p), o: smooth(p) }));
effect('turning echo', 'SHTD', { cut: 'word', time: .8, copies: 6, late: .05 }, p => ({ r: -70 * (1 - quint(p)), s: .5 + .5 * cube(p), o: smooth(p) }));
const copies = (name, styles, options, place) => effect(name, styles, { cut: 'word', time: .6, ...options, extra: 'copies', place }, options.main ?? (p => ({ o: quick(p) })));
copies('printed three times', 'HLT', { n: 2, hollow: 1 }, (p, k, c) => ({ y: (k ? 1 : -1) * .98 * quint(p), o: .8 * p }));
copies('wall of words', 'HT', { n: 6, hollow: 1, live: 1 }, (p, k, c, t) => ({ y: ((k >> 1) + 1) * (k % 2 ? 1 : -1) * .98, x: (k % 2 ? 1 : -1) * (.6 * (1 - quint(p)) + .1 * t), o: p * (.7 - .2 * (k >> 1)) }));
copies('tunnel', 'SH', { n: 5, hollow: 1, live: 1 }, (p, k, c, t) => { const q = ((t * .35 + k / 5) % 1); return { s: 1 + q * 2.4, o: p * Math.sin(q * Math.PI) * .5 }; });
copies('mirror below', 'CDSL', { n: 1, time: 1, main: p => ({ y: .2 * (1 - cube(p)), o: smooth(p) }) }, p => ({ y: .82 + .3 * (1 - cube(p)), sy: -.75, o: .24 * smooth(p), mask: 'linear-gradient(#0000 25%,#000)' }));
copies('stairs of shadows', 'HTL', { n: 4 }, (p, k, c) => ({ x: (k + 1) * .06 * back(p), y: (k + 1) * .06 * back(p), o: p * (.5 - .1 * k), col: c.hot }));
copies('ghosts drift apart', 'DSC', { n: 2, time: 1.6, live: 1, main: p => ({ o: smooth(p) }) }, (p, k, c, t) => ({ x: (k ? 1 : -1) * (.05 + .07 * Math.min(t, 5)), s: 1.03 + .02 * t, o: .3 * smooth(p) * Math.max(.2, 1 - t * .18) }));
copies('giant copy behind', 'CLTD', { n: 1, live: 1, time: .9, main: p => ({ y: .25 * (1 - cube(p)), o: smooth(p) }) }, (p, k, c, t) => ({ s: 2.6, x: .7 - .12 * t, o: .1 * smooth(p) }));
copies('double vision', 'DHS', { n: 2, time: 1, live: 1, main: p => ({ o: smooth(p) }) }, (p, k, c, t) => ({ x: (k ? 1 : -1) * (.5 * (1 - cube(p)) + .025 * Math.sin(t * 1.7)), o: .4 * smooth(p), col: k ? c.lead : c.second }));
copies('carousel', 'SHTD', { n: 4, time: .8, live: 1, hollow: 1 }, (p, k, c, t) => { const a = t * .5 + (k + 1) * TAU / 5; return { y: Math.sin(a) * 1.25 * quint(p), s: .75 + .2 * Math.cos(a), o: p * (.35 + .25 * Math.cos(a)) }; });

// ---- drawn around the word
const sketch = (name, styles, options, draw, move) => effect(name, styles, { cut: 'word', time: .6, ...options, extra: 'svg', draw }, move ?? (p => ({ o: smooth(clamp(p * 2 - .5)), y: .18 * (1 - cube(p)) })));
sketch('underlined', 'CLTDP', {}, (d, p) => d.line(0, 1.02, 1, 1.02, p));
sketch('hand-drawn underline', 'CTDP', { time: .8 }, (d, p) => d.path(`M0 1.02C.25 .96 .4 1.07 .62 1S.9 1.03 1 .98M.9 1.05C.6 1.1 .4 1.05 .15 1.11`, p));
sketch('circled', 'TLCP', { time: .9 }, (d, p) => d.path('M.72 -.08C.3 -.16 -.08 .1 -.05 .52S.35 1.16 .62 1.1 1.09 .8 1.05 .44 .66 -.12 .4 -.05', p));
sketch('framed', 'LTH', { time: .8 }, (d, p) => d.path('M-.05 -.1H1.05V1.12H-.05Z', p));
sketch('corner marks', 'LSC', { time: .6 }, (d, p) => { const q = .35 * (1 - back(p)), a = -.06 - q, b = 1.06 + q, u = -.12 - q, v = 1.12 + q; d.path(`M${a} ${u + .25}V${u}H${a + .06}M${b - .06} ${u}H${b}V${u + .25}M${b} ${v - .25}V${v}H${b - .06}M${a + .06} ${v}H${a}V${v - .25}`, 1, p); });
sketch('line opens in two', 'LCTS', { time: .8 }, (d, p) => { const w = cube(clamp(p * 2)) / 2, q = quint(clamp(p * 2 - 1)); d.line(.5 - w, .5 - .62 * q, .5 + w, .5 - .62 * q, 1); d.line(.5 - w, .5 + .62 * q, .5 + w, .5 + .62 * q, 1); }, p => ({ clip: `inset(${pc(.5 * (1 - quint(clamp(p * 2 - 1))))} -10%)`, o: p > .5 ? 1 : 0 }));
sketch('brackets', 'LTC', { time: .7 }, (d, p) => { const q = .5 - .57 * quint(p); for (const [x, w] of [[q, 1], [1 - q, -1]]) d.path(`M${x + .035 * w} -.06H${x}V1.1H${x + .035 * w}`, 1, p); }, p => ({ clip: `inset(-20% ${pc(.5 * (1 - quint(p)))})`, o: p > 0 ? 1 : 0 }));
sketch('crossed out, then right', 'HT', { time: .7 }, (d, p) => d.line(-.04, .55, 1.04, .5, p < .5 ? p * 2 : 1, 1 - smooth(clamp(p * 4 - 2.6)), .07), p => ({ o: quick(p), s: 1 + .1 * Math.max(0, Math.sin((p - .6) * 8)) * (p > .6 ? 1 : 0) }));
sketch('sun rays', 'TCH', { time: .8 }, (d, p) => { for (let i = 0; i < 16; i++) { const a = i / 16 * TAU, q = .62 + .25 * cube(p); d.line(.5 + Math.cos(a) * q, .5 + Math.sin(a) * q * 1.6, .5 + Math.cos(a) * (q + .16 * Math.sin(p * Math.PI)), .5 + Math.sin(a) * (q + .16 * Math.sin(p * Math.PI)) * 1.6, 1); } }, p => ({ s: Math.max(.01, back(p)), o: quick(p) }));
sketch('ring of a wave', 'SHD', { time: 1 }, (d, p) => { for (const k of [0, .25]) { const q = clamp(p * 1.25 - k); d.ellipse(.5, .5, .7 * cube(q) + .1, 1.5 * cube(q) + .1, q > 0 && q < 1 ? 1 - q : 0); } }, p => ({ s: .7 + .3 * back(p), o: quick(p) }));
sketch('orbit rings', 'SD', { time: 1.2, live: 1 }, (d, p, t) => { for (const k of [0, 1, 2]) { d.ellipse(.5, .5, (.6 + .08 * k) * cube(p), (.42 + .12 * k), .35 * p); const a = t * (1.1 - .3 * k) + k * 2; d.dot(.5 + Math.cos(a) * (.6 + .08 * k), .5 + Math.sin(a) * (.42 + .12 * k), .035, p); } });
sketch('target', 'HSL', { time: .6 }, (d, p) => { const q = 1 - quint(p); d.line(-.3 - q, .5, -.05 - q, .5, 1, p); d.line(1.05 + q, .5, 1.3 + q, .5, 1, p); d.line(.5, -.6 - q, .5, -.18 - q, 1, p); d.line(.5, 1.2 + q, .5, 1.6 + q, 1, p); }, p => ({ s: 1.5 - .5 * quint(p), o: smooth(p) }));
sketch('musical staff', 'CTD', { time: 1, live: 1 }, (d, p, t) => { for (let k = 0; k < 5; k++) d.path('M' + Array.from({ length: 25 }, (_, i) => `${(-.15 + 1.3 * i / 24 * p).toFixed(3)} ${(.14 + .18 * k + .05 * Math.sin(i / 3 + t * 1.5)).toFixed(3)}`).join('L'), 1, .4); });
sketch('sound wave', 'HLS', { time: .6, live: 1 }, (d, p, t, c) => d.path('M' + Array.from({ length: 49 }, (_, i) => `${(-.1 + 1.2 * i / 48).toFixed(3)} ${(1.14 + (.03 + .11 * c.beat) * Math.sin(i * 1.7 + t * 9) * Math.sin(i / 48 * Math.PI) * p).toFixed(3)}`).join('L'), p, .9));
sketch('zigzag', 'HTL', { time: .5 }, (d, p) => d.path('M0 1.08' + Array.from({ length: 12 }, (_, i) => `L${((i + 1) / 12).toFixed(3)} ${i % 2 ? 1.08 : 1.18}`).join(''), p), p => ({ r: -4 * (1 - back(p, 3)), s: .8 + .2 * back(p, 3), o: quick(p) }));

// ---- a plane behind it
const plate = (name, styles, options, place, move) => effect(name, styles, { cut: 'word', time: .6, ...options, extra: 'plate', place }, move ?? ((p, c) => ({ o: smooth(clamp(p * 3 - 1)) })));
plate('marker', 'LTH', { over: 1 }, p => ({ inset: `.5em ${pc(1.02 * (1 - quint(p)))} .02em -.06em`, o: .8 }), p => ({ o: smooth(clamp(p * 2)) }));
plate('on a label', 'LTH', { dark: 1, time: .5 }, (p, c) => ({ inset: `-.02em ${pc(1.04 * (1 - quint(p)))} -.02em -.12em`, r: -2 }), p => ({ o: p > .35 ? 1 : 0, x: -.2 * (1 - quint(clamp(p * 1.5 - .5))) }));
plate('block passes over', 'LHTC', { over: 2, time: .8, front: 1 }, p => p < .5 ? { inset: `-.02em ${pc(1.04 * (1 - quint(p * 2)))} -.02em -.04em` } : { inset: `-.02em -.04em -.02em ${pc(1.04 * quint(p * 2 - 1))}` }, p => ({ o: p > .5 ? 1 : 0 }));
plate('block goes up', 'HLT', { front: 1, time: .7 }, p => p < .5 ? { inset: `${pc(1.04 * (1 - quint(p * 2)))} -.05em -.02em -.05em` } : { inset: `-.02em -.05em ${pc(1.04 * quint(p * 2 - 1))} -.05em` }, p => ({ o: p > .5 ? 1 : 0 }));
plate('tape', 'TLH', { dark: 1, time: .35 }, (p, c) => ({ inset: '.02em -.25em', s: 1.4 - .4 * out(p), r: (c.a - .5) * 10, o: p > 0 ? 1 : 0, torn: 1 }), (p, c) => ({ s: 1.4 - .4 * out(p), r: (c.a - .5) * 10, o: p > 0 ? 1 : 0 }));
plate('sun disc', 'TSCD', { time: .9 }, p => ({ disc: 1.5 * back(p, 1.1), o: .85 }), p => ({ y: .3 * (1 - cube(p)), o: smooth(clamp(p * 2 - .6)) }));
plate('soft glow behind', 'DSC', { time: 1.4, live: 1 }, (p, c, t) => ({ disc: 3.4, soft: 1, o: smooth(p) * (.5 + .08 * Math.sin(t * 1.5)) }), p => ({ o: smooth(p), s: .97 + .03 * p }));
plate('stage light', 'TCD', { time: .9 }, p => ({ beam: 1, o: smooth(clamp(p * 1.6)) * .55 }), p => ({ o: smooth(clamp(p * 2 - .7)) }));
plate('pill', 'L', { dark: 1, time: .55 }, p => ({ inset: `-.02em ${pc(.5 * (1 - back(p, 1.2)))}`, round: 1 }), p => ({ o: smooth(clamp(p * 3 - 1.4)), s: .8 + .2 * back(p) }));
plate('ticket', 'T', { dark: 1, time: .6 }, p => ({ inset: '-.08em -.3em', punched: 1, r: -3 + 12 * (1 - back(p)), s: Math.max(.01, back(p, 1.2)) }), p => ({ r: -3 + 12 * (1 - back(p)), s: Math.max(.01, back(p, 1.2)), o: quick(p) }));

// ---- after some 900 lyric edits looked at in December 2026: what was still missing (ideas only)
// letters
effect('double helix', 'CDSL', { time: .9, gap: .05, many: 1, live: (t, c) => ({ sy: 1 - .28 * (.5 + .5 * Math.sin(t * 2.2 - c.i * .75)) }) }, (p, c) => ({ sy: Math.max(.02, Math.abs(Math.cos((1 - p) * 4.7))), o: smooth(clamp(p * 2)) }));
effect('bubbles along an arc', 'DL', { time: .8, gap: .07, many: 1 }, (p, c) => ({ y: -(1 - c.k * c.k) * 1.1 * Math.sin(p * Math.PI), s: Math.max(.01, back(p, 2.2)), r: c.k * 30 * (1 - p), o: quick(p) }));
effect('uneven light', 'CDST', { time: 1.1, gap: .01, order: 'rand', many: 1 }, (p, c) => ({ o: p >= 1 ? 1 : (.15 + .85 * p) * (.55 + .45 * c.any.r(Math.floor(p * 5))) }));
effect('smoke between the letters', 'DCT', { time: 1.1, gap: .04, order: 'mid', many: 1 }, (p, c) => ({ x: c.k * 1.1 * (1 - cube(p)), y: (c.i % 2 ? .35 : -.35) * (1 - cube(p)), sx: 1 + 1.6 * (1 - cube(p)), b: soften(p), o: smooth(p) }));
effect('counter', 'HLTP', { chars: 1, time: .7, gap: .05, order: 'rtl' }, (p, c) => ({ o: p > 0 ? 1 : 0, ch: p < 1 ? String(Math.floor(c.any.r(Math.floor(cube(p) * 9)) * 10)) : null, y: p < 1 ? -.12 * (1 - (cube(p) * 9) % 1) : 0 }));
effect('pale, then sung', 'CDLS', { time: .45, gap: .06, idle: 1, many: 1 }, p => ({ o: .2 + .8 * smooth(p) }));
effect('dashes first', 'TLH', { chars: 1, time: .35, gap: .05, order: 'rand', idle: 1 }, p => ({ ch: p > 0 ? null : '\u2013', o: p > 0 ? 1 : .6, y: p > 0 ? -.25 * (1 - ball(p)) : 0 }));
effect('letters change places', 'LDTP', { time: .8, gap: .03, many: 1 }, (p, c) => { const q = 1 - smooth(p), way = c.i % 2 ? -1 : 1; return { x: way * .55 * q, y: way * -.5 * Math.sin(p * Math.PI), o: quick(p) }; });
effect('dripping', 'HTD', { time: .5, gap: .04, at: '50% 0', order: 'rand', live: (t, c) => ({ sy: 1 + Math.max(0, c.a - .45) * .5 * smooth(clamp(t / 3)) }) }, p => ({ sy: Math.max(.01, cube(p)), o: quick(p) }));
effect('lanterns rise', 'DCS', { time: 1.5, gap: .09, order: 'rand', glow: 1, live: (t, c) => ({ y: .04 * Math.sin(t * 1.1 + c.a * 6) }) }, (p, c) => ({ y: (1.2 + c.a) * (1 - cube(p)), x: .25 * Math.sin(p * 5 + c.b * 6) * (1 - p), o: smooth(p) }));
effect('around a pillar', 'SDH', { time: 1.1, gap: 0, many: 1 }, (p, c) => { const a = c.k * .95 + (1 - cube(p)) * -2.6, R = c.wide / 2 / .95, on = smooth(clamp(p * 3 - 2)); return { x: (R * Math.sin(a) - c.k * c.wide / 2 * .86) * (1 - on), z: R * (Math.cos(a) - 1) * (1 - on), ry: a * 57 * (1 - on), o: Math.cos(a) > -.1 ? quick(p) : 0 }; });
effect('seen through a drop', 'DHS', { time: .9, gap: 0, many: 1, live: (t, c) => { const f = Math.cos(clamp(c.k - Math.sin(t * .9) * .9, -1, 1) * 1.57); return { s: 1 + .2 * f, y: -.03 * f }; } }, p => ({ o: smooth(p), s: .8 + .2 * cube(p) }));
effect('steps down to its place', 'LHTP', { time: .6, gap: 0, many: 1 }, (p, c) => ({ y: c.k * 1.6 * (1 - quint(p)), x: -c.k * .3 * (1 - quint(p)), o: quick(p) }));
effect('seaweed', 'DCP', { time: 1.1, gap: .05, at: '50% 100%', live: (t, c) => ({ kx: 7 * Math.sin(t * 1.4 - c.i * .5) }) }, p => ({ kx: 35 * Math.sin((1 - p) * 5) * (1 - p), sy: .6 + .4 * cube(p), o: smooth(p) }));
effect('letters slowly part', 'CDSP', { time: 1, gap: 0, many: 1, live: (t, c) => ({ x: c.k * c.n * .016 * Math.min(t, 7) }) }, (p, c) => ({ o: smooth(p), x: -c.k * .35 * (1 - cube(p)) }));
effect('light passes through', 'DSC', { time: .8, gap: .04, live: (t, c) => ({ o: .62 + .38 * Math.pow(.5 + .5 * Math.sin(t * 2.4 - c.i * .55), 2) }) }, p => ({ o: smooth(p) }));
effect('jump to the beat', 'HP', { time: .3, gap: .03, live: (t, c) => ({ y: -.16 * c.beat * (.4 + c.a), r: (c.b - .5) * 14 * c.beat }) }, p => ({ y: .8 * (1 - back(p)), o: quick(p) }));
effect('flying newspaper', 'HTSP', { cut: 'word', time: .7 }, p => ({ r: -900 * (1 - quint(p)), s: Math.max(.01, quint(p)), o: quick(p) }));
effect('typed, then pressed', 'LTCP', { time: .3, gap: .05, order: 'ltr' }, p => ({ z: 1.4 * (1 - ball(p)), rx: -24 * (1 - p), o: quick(p) }));
// the whole word
effect('see-saw', 'LHTCP', { cut: 'word', time: 1 }, p => ({ r: 17 * Math.pow(1 - p, 1.6) * Math.cos(p * 15), o: quick(p * 2) }));
effect('turns upright', 'HTLP', { cut: 'word', time: .55, at: '0 100%' }, p => ({ r: -90 * (1 - back(p, 1.2)), o: quick(p) }));
effect('squeezed and let go', 'HLP', { cut: 'word', time: .8 }, p => ({ sx: p < .3 ? 1.7 : 1 + .7 * (1 - spring((p - .3) / .7)), sy: p < .3 ? .18 + .1 * p : 1 - .75 * (1 - spring((p - .3) / .7)), o: quick(p) }));
effect('stutter', 'HTP', { cut: 'word', time: .4 }, p => p < .22 ? { x: -.9, o: 1 } : p < .44 ? { x: .7, y: -.12, s: 1.12, o: 1 } : p < .62 ? { x: -.25, s: 1.3, o: 1 } : { s: 1 + .1 * (1 - out((p - .62) / .38)), o: 1 });
effect('slow turn in space', 'SDC', { cut: 'word', time: 1.3, live: t => ({ ry: 15 * Math.sin(t * .6), rx: 5 * Math.sin(t * .43) }) }, p => ({ ry: -70 * (1 - cube(p)), z: -5 * (1 - cube(p)), o: smooth(p) }));
effect('weightless', 'SD', { cut: 'word', time: 1.4, live: t => ({ r: 4 * Math.sin(t * .5), x: .08 * Math.sin(t * .37), y: .07 * Math.sin(t * .61) }) }, p => ({ r: 12 * (1 - cube(p)), y: .5 * (1 - cube(p)), o: smooth(p) }));
effect('drifts by', 'DCSP', { cut: 'word', time: 1.2, live: t => ({ X: .55 * Math.min(t, 8) }) }, p => ({ X: -5 * (1 - cube(p)), o: smooth(p) }));
// in pieces
effect('piece by piece, softly', 'DCS', { cut: [8, 3], time: .8, gap: .03, order: 'rand' }, p => ({ o: smooth(p) }));
effect('soft strips', 'DCT', { cut: [1, 7], time: 1, gap: .06 }, (p, c) => ({ x: (c.i % 2 ? .3 : -.3) * (1 - cube(p)), o: smooth(p) }));
effect('columns of light', 'DSC', { cut: [10, 1], time: .9, gap: .06, order: 'mid' }, p => ({ sy: 1 + 1.4 * (1 - cube(p)), o: smooth(p) }));
effect('stardust', 'SD', { cut: [12, 4], time: 1.4, gap: .008, order: 'rand' }, (p, c) => { const q = 1 - cube(p), a = c.a * TAU + q * 3; return { x: Math.cos(a) * 2.6 * q, y: Math.sin(a) * 1.7 * q, s: 1 - .75 * q, o: smooth(p) }; });
effect('opened card', 'TDLP', { cut: [1, 2], time: .9, gap: 0 }, (p, c) => c.i ? { rx: 175 * (1 - cube(p)), at: '50% 50%', o: p > .28 ? 1 : 0 } : { o: quick(p) });
effect('opened book', 'TDC', { cut: [2, 1], time: .9, gap: 0 }, (p, c) => ({ ry: (c.i ? -88 : 88) * (1 - cube(p)), at: '50% 50%', o: smooth(clamp(p * 2)) }));
effect('dealt like cards', 'HTLP', { cut: [6, 1], time: .5, gap: .07 }, (p, c) => ({ X: 34 * (1 - quint(p)), Y: 40 * (1 - quint(p)), r: 70 * (1 - quint(p)), o: quick(p) }));
effect('shuffled strips', 'HLSP', { cut: [7, 1], time: .9, gap: 0, order: 'ltr' }, (p, c) => { const to = Math.floor(c.a * 7), q = 1 - smooth(clamp(p * 1.7 - .7)); return { x: (to - c.i) * c.wide / 7 * q, y: Math.sin(p * Math.PI) * (c.i % 2 ? .3 : -.3), o: quick(p) }; });
// uncovered
wipe('eyelids', 'DCT', { time: 1.1 }, p => { const h = p < .3 ? .16 * smooth(p / .3) : p < .45 ? .16 - .1 * (p - .3) / .15 : .06 + .95 * smooth((p - .45) / .55); return ring(a => [.5 + Math.cos(a) * .95, .5 + Math.sin(a) * h]); });
wipe('hexagon', 'HSLP', { time: .6 }, p => { const q = 1.35 * smooth(p); return `polygon(${Array.from({ length: 6 }, (_, i) => `${pc(.5 + Math.cos(i * TAU / 6 + p) * q)} ${pc(.5 + Math.sin(i * TAU / 6 + p) * q * 1.6)}`).join()})`; });
wipe('stairs', 'LTHP', { time: .55, way: 1 }, p => `polygon(-10% -30%,${Array.from({ length: 6 }, (_, i) => { const x = pc(clamp(1.7 * smooth(p) - i * .12, -.1, 1.1)); return `${x} ${pc(-.3 + i * .27)},${x} ${pc(-.03 + i * .27)}`; }).join()},-10% 130%)`);
veil('doors of light', 'LTD', { time: .9 }, p => `linear-gradient(90deg,#000 ${pc(.75 * p - .2)},#0000 ${pc(.75 * p)},#0000 ${pc(1 - .75 * p)},#000 ${pc(1.2 - .75 * p)})`);
veil('breath on glass', 'DC', { time: 1.5 }, (p, c) => [[.15, .4], [.38, .7], [.55, .25], [.76, .6], [.95, .35]].map(([x, y], i) => `radial-gradient(circle at ${pc(x)} ${pc(y)},#000 ${(1.15 * smooth(clamp(p * 1.5 - i * .1))).toFixed(3)}em,#0000 ${(1.7 * smooth(clamp(p * 1.5 - i * .1)) + .01).toFixed(3)}em)`).join());
veil('soft bars', 'DCS', { time: 1.2 }, p => `repeating-linear-gradient(90deg,rgba(0,0,0,${smooth(p).toFixed(2)}) 0,rgba(0,0,0,${smooth(clamp(p * 2 - 1)).toFixed(2)}) .45em,rgba(0,0,0,${smooth(p).toFixed(2)}) .9em)`);
veil('ripples', 'DSC', { time: 1.4 }, p => `repeating-radial-gradient(circle at 50% 50%,rgba(0,0,0,${smooth(clamp(p * 1.6)).toFixed(2)}) 0,rgba(0,0,0,${smooth(clamp(p * 1.6 - .6)).toFixed(2)}) ${(.2 + .25 * p).toFixed(3)}em,rgba(0,0,0,${smooth(clamp(p * 1.6)).toFixed(2)}) ${(.4 + .5 * p).toFixed(3)}em)`);
veil('light from a corner', 'CDT', { time: 1.2 }, p => `radial-gradient(circle at 0 0,#000 ${pc(1.5 * p - .4)},#0000 ${pc(1.5 * p)})`);
veil('light climbs', 'CDS', { time: 1.1 }, p => `linear-gradient(0deg,#000 ${pc(1.5 * p - .5)},#0000 ${pc(1.5 * p)})`);
veil('chalk', 'TCD', { time: .9, way: 1 }, p => `linear-gradient(100deg,#000 ${pc(1.35 * p - .35)},#0000 ${pc(1.35 * p)}),repeating-linear-gradient(62deg,#000b 0 .02em,#0000 .03em .06em) 0 0/${pc(clamp(1.6 * p))} 100% no-repeat`);
veil('checkerboard', 'HTLP', { time: .7 }, p => { const a = `rgba(0,0,0,${smooth(clamp(p * 2)).toFixed(2)})`, b = `rgba(0,0,0,${smooth(clamp(p * 2 - 1)).toFixed(2)})`; return `conic-gradient(${a} 25%,${b} 0 50%,${a} 0 75%,${b} 0) 0 0/.36em .36em`; });
// filled
const filled = (name, styles, options, paint, move) => effect(name, styles, { cut: 'word', time: .8, stay: 1, live: () => ({}), ...options }, (p, c) => ({ o: smooth(clamp(p * 1.6)), ...move?.(p, c), paint: paint(p, c, c.age) }));
filled('sky in the letters', 'DSL', { live: undefined }, (p, c) => `linear-gradient(#fff,${c.lead} 45%,${c.hot} 120%)`, p => ({ y: .2 * (1 - cube(p)) }));
filled('northern lights', 'SD', {}, (p, c, t) => `linear-gradient(${(95 + 14 * Math.sin(t * .7)).toFixed(1)}deg,#8fffd2,#7fd8ff ${pc(.3 + .12 * Math.sin(t * .9))},#c9a6ff ${pc(.65 + .12 * Math.cos(t * .6))},#a6ffe0)`);
filled('gold leaf', 'CT', {}, (p, c, t) => { const x = (t * .28) % 1.8 - .4; return `linear-gradient(105deg,#0000 ${pc(x - .12)},#fffbe8 ${pc(x)},#0000 ${pc(x + .12)}),linear-gradient(#fff1b8,#e0ab4a 48%,#a86d1c 52%,#f3d27d)`; });
filled('chrome', 'HS', { live: undefined }, () => 'linear-gradient(#e9f4ff,#9fc3e6 44%,#2a4a72 50%,#c98a5a 56%,#fff0dc 80%)', p => ({ z: 2.5 * (1 - quint(p)) }));
filled('stars in the letters', 'SD', {}, (p, c, t) => `radial-gradient(circle,#fff 12%,#0000 16%) ${(t * .03).toFixed(3)}em 0/.31em .37em,radial-gradient(circle,#fff 9%,#0000 13%) ${(-t * .05).toFixed(3)}em .1em/.23em .29em,linear-gradient(#b9c8ff,#8aa2ff)`);
filled('moving stripes', 'HL', {}, (p, c, t) => `repeating-linear-gradient(115deg,${c.lead} 0 ${(.16).toFixed(2)}em,${c.hot} 0 .24em) ${(t * .2 % 1).toFixed(3)}em 0/200% 100%`, p => ({ s: 1.2 - .2 * quint(p) }));
filled('newspaper print', 'HTC', { live: undefined }, (p, c) => `radial-gradient(circle,#0000 38%,${c.lead} 44%) 0 0/.055em .055em,linear-gradient(#0000 20%,${c.lead} 90%)`, p => ({ s: 1.15 - .15 * quint(p) }));
filled('developed like a photo', 'CDT', { time: 1.5, live: undefined, stay: undefined }, (p, c) => `linear-gradient(${(120 + 40 * p).toFixed(0)}deg,color-mix(in srgb,${c.lead} ${pc(smooth(clamp(p * 1.8)))},#3a2f28),color-mix(in srgb,${c.lead} ${pc(smooth(clamp(p * 1.8 - .8)))},#241d1a))`, p => ({ o: smooth(clamp(p * 3)) }));
// copies
copies('rings of the word', 'HSD', { n: 3, hollow: 1, live: 1 }, (p, k, c, t) => ({ r: (k + 1) * 30 * quint(p) + t * 5 * (k % 2 ? -1 : 1), s: 1 + .1 * k, o: p * (.4 - .1 * k) }));
copies('small ones around it', 'DSL', { n: 5, live: 1, time: 1.2, main: p => ({ o: smooth(p) }) }, (p, k, c, t) => ({ x: Math.cos(k * 2.4) * c.wide * .6 + .1 * Math.sin(t + k), y: Math.sin(k * 2.4) * 1.15 + .08 * Math.sin(t * .8 + k * 2), s: .14 + .05 * (k % 3), o: .55 * smooth(clamp(p * 2 - k * .2)) }));
copies('steam', 'DCT', { n: 3, live: 1, time: 1.2, main: p => ({ o: smooth(p) }) }, (p, k, c, t) => { const q = (t * .22 + k / 3) % 1; return { y: -.75 * q, x: .07 * Math.sin(q * 6 + k), sy: 1 + .3 * q, o: smooth(p) * .3 * Math.sin(q * Math.PI) }; });
copies('evening shadow', 'CTD', { n: 1, time: 1.4, main: p => ({ o: smooth(p) }) }, p => ({ y: .55, x: .28 * cube(p), sy: .55, kx: -48 * cube(p), at: '50% 60%', col: '#000', o: .42 * smooth(p) }));
copies('cut off above and below', 'HTC', { n: 2, main: p => ({ s: .62 + .38 * quint(p), o: quick(p) }) }, (p, k) => ({ y: (k ? 1 : -1) * 2.05, s: 2, X: (k ? 1 : -1) * 8 * (1 - quint(p)), o: .22 * p }));
copies('outline beside it', 'LTC', { n: 1, hollow: 1, time: .8 }, p => ({ x: -.07 * back(p), y: -.07 * back(p), o: p }));
copies('long exposure', 'DCS', { n: 4, live: 1, time: 1.3, main: p => ({ o: smooth(p) }) }, (p, k, c, t) => ({ x: (k + 1) * -.13 * (1.1 - cube(p) + .25 * Math.sin(t * .8)), o: smooth(p) * (.26 - .05 * k) }));
// drawn
sketch('afloat', 'DSC', { time: 1.3, live: 1, cut: 'word' }, (d, p, t) => { for (let k = 0; k < 3; k++) { const q = (t * .25 + k / 3) % 1; d.ellipse(.5, 1.12, (.25 + .5 * q), (.03 + .07 * q), p * (1 - q) * .8); } }, p => ({ y: .3 * (1 - cube(p)) + .05 * Math.sin(p * 6), o: smooth(p) }));
sketch('constellation', 'SDC', { time: 1.3 }, (d, p) => { const at = [[-.1, .3], [.08, -.22], [.3, -.1], [.52, -.34], [.74, -.08], [.93, -.26], [1.1, .22]], f = p * 6; at.forEach(([x, y], i) => { const q = clamp(f - i + 1); if (q) d.dot(x, y, .022 + .02 * (i % 2), q); if (i && q) { const [a, b] = at[i - 1]; d.line(a, b, a + (x - a) * q, b + (y - b) * q, 1, .5, .012); } }); });
sketch('comet', 'SDC', { time: 1.1, way: 1 }, (d, p) => { const x = -.12 + 1.3 * smooth(p), o = 1 - smooth(clamp(p * 5 - 4)); d.dot(x, .5 - .5 * Math.sin(p * 2.6), .06, o); d.line(x, .5 - .5 * Math.sin(p * 2.6), x - .22, .5 - .5 * Math.sin(Math.max(0, p - .16) * 2.6), 1, o * .5, .025); }, p => ({ o: p > 0 ? 1 : 0, mask: p < 1 ? `linear-gradient(90deg,#000 ${pc(1.3 * smooth(p) - .22)},#0000 ${pc(1.3 * smooth(p) - .08)})` : 'none' }));
sketch('ring behind', 'DST', { time: 1.5 }, (d, p) => { const r = .9 * d.h / d.w * 1.15; d.path('M' + Array.from({ length: 61 }, (_, i) => { const a = -1.57 + i / 60 * TAU; return `${(.5 + Math.cos(a) * r).toFixed(4)} ${(.5 + Math.sin(a) * 1.03).toFixed(4)}`; }).join('L'), smooth(p), .75, .028); });
sketch('heart beside it', 'DTL', { time: 1 }, (d, p) => { const k = d.h / d.w, x = 1.03, f = (a, b) => `${(x + a * k).toFixed(4)} ${(.02 + b).toFixed(4)}`; d.path(`M${f(.25, .5)}C${f(-.15, .2)} ${f(.05, -.1)} ${f(.25, .1)}C${f(.45, -.1)} ${f(.65, .2)} ${f(.25, .5)}`, p); });
sketch('little stars', 'DSTL', { time: .9, live: 1 }, (d, p, t) => { const k = d.h / d.w; [[-.04, -.05, .16], [.3, -.24, .1], [.71, 1.2, .12], [1.05, .02, .19], [.12, 1.16, .08]].forEach(([x, y, s], i) => { const q = s * back(clamp(p * 2 - i * .2), 2) * (.8 + .2 * Math.sin(t * 3 + i * 2)); if (q > 0) d.path(`M${x} ${y - q}C${x} ${y} ${x} ${y} ${x + q * k} ${y}C${x} ${y} ${x} ${y} ${x} ${y + q}C${x} ${y} ${x} ${y} ${x - q * k} ${y}C${x} ${y} ${x} ${y} ${x} ${y - q}Z`, 1, 1, .02); }); });
sketch('bubbles', 'DL', { time: 1, live: 1 }, (d, p, t) => { for (let k = 0; k < 7; k++) { const q = (t * (.2 + .03 * k) + k * .37) % 1; d.ellipse(k / 6 + .03 * Math.sin(t * 2 + k), 1.25 - 1.7 * q, (.06 + .02 * (k % 3)) * d.h / d.w, .06 + .02 * (k % 3), p * Math.sin(q * Math.PI) * .7); } });
sketch('vine', 'DC', { time: 1.5 }, (d, p) => { d.path('M-.03 1.12C.12 .98 .2 1.24 .35 1.1S.6 1 .72 1.12.95 1.18 1.03 1.02', p); [.15, .33, .52, .7, .88].forEach((x, i) => { const q = clamp(p * 1.8 - x), y = 1.1, k = d.h / d.w * (i % 2 ? 1 : -1); if (q) d.path(`M${x} ${y}C${x + .02 * k} ${y - .12 * q} ${x + .1 * k} ${y - .14 * q} ${x + .13 * k * q} ${y - .16 * q}C${x + .12 * k} ${y - .02} ${x + .05 * k} ${y} ${x} ${y}`, 1, 1, .02); }); });
sketch('birds fly off', 'CD', { time: 1.4, live: 1 }, (d, p, t) => { const k = d.h / d.w; for (let i = 0; i < 4; i++) { const x = .55 + .13 * i + .035 * t * (1 + i * .2), y = -.05 - .1 * (i % 3) - .06 * t, f = .06 * Math.sin(t * 9 + i * 2), o = p * clamp(1 - t / 4); d.path(`M${x - .09 * k} ${y - f}C${x - .04 * k} ${y - .05} ${x - .02 * k} ${y - .02} ${x} ${y}C${x + .02 * k} ${y - .02} ${x + .04 * k} ${y - .05} ${x + .09 * k} ${y - f}`, 1, o, .026); } });
sketch('rain around it', 'CTD', { time: .8, live: 1 }, (d, p, t) => { for (let k = 0; k < 14; k++) { const q = (t * (1.1 + .07 * (k % 5)) + k * .618) % 1, x = -.08 + 1.16 * ((k * .381) % 1); d.line(x, -.6 + 2 * q, x - .004, -.42 + 2 * q, 1, p * .5 * Math.sin(q * Math.PI), .02); } });
sketch('film scratches', 'TC', { time: .3, live: 1 }, (d, p, t) => { const f = random(Math.floor(t * 12) * 131 + 7); for (let k = 0; k < 3; k++) { const x = f() * 1.2 - .1; if (f() < .6) d.line(x, -.5, x + .004, 1.6, 1, .3 + .4 * f(), .014); } for (let k = 0; k < 3; k++) d.dot(f() * 1.1 - .05, f() * 1.4 - .2, .01 + .02 * f(), .6); }, p => ({ o: stair(p, 3) }));
sketch('arrow', 'LT', { time: .8 }, (d, p) => { d.path('M-.02 1.1C.3 1.2 .7 1.18 1.06 1.02', clamp(p * 1.4)); if (p > .7) d.path('M1 .96L1.07 1.015L1.03 1.13', clamp(p * 3.3 - 2.3)); });
sketch('eclipse', 'ST', { time: 1.3, live: 1 }, (d, p, t) => { for (let k = 0; k < 4; k++) d.ellipse(.5, .5, (1.05 + .03 * k) * d.h / d.w, 1.05 + .03 * k, p * (.8 - .2 * k)); const a = -2.2 + smooth(p) * 1.6 + t * .06; d.dot(.5 + Math.cos(a) * 1.05 * d.h / d.w, .5 + Math.sin(a) * 1.05, .07, smooth(p)); });
sketch('radar', 'SHL', { time: .8, live: 1 }, (d, p, t) => { const k = d.h / d.w; d.ellipse(.5, .5, 1.1 * k * cube(p), 1.1 * cube(p), .45); d.ellipse(.5, .5, .65 * k * cube(p), .65 * cube(p), .3); for (let i = 0; i < 6; i++) { const a = t * 2.2 - i * .07; d.line(.5, .5, .5 + Math.cos(a) * 1.1 * k, .5 + Math.sin(a) * 1.1, 1, p * (.6 - .1 * i), .015); } });
sketch('measured', 'LS', { time: .8 }, (d, p) => { const q = .5 * quint(p); d.line(.5 - q, 1.14, .5 + q, 1.14, 1, .9, .014); for (const x of [.5 - q, .5 + q]) d.line(x, 1.06, x, 1.22, 1, .9, .014); for (let k = 1; k < 10; k++) if (Math.abs(k / 10 - .5) < q) d.line(k / 10, 1.11, k / 10, 1.17, 1, .5, .01); });
sketch('grid to the horizon', 'HS', { time: .8, live: 1 }, (d, p, t) => { for (let k = -6; k <= 6; k++) d.line(.5 + k * .05, 1.1, .5 + k * .26, 1.75, p, .5, .012); for (let k = 0; k < 6; k++) { const q = ((k + t * .8) / 6) % 1; d.line(-.7 + .4 * (1 - q), 1.1 + .65 * q * q, 1.7 - .4 * (1 - q), 1.1 + .65 * q * q, 1, p * q * .7, .012); } }, p => ({ y: .5 * (1 - quint(p)), sy: Math.max(.05, quint(p)), o: quick(p) }));
sketch('over the horizon', 'CDST', { time: 1.3 }, (d, p) => { const w = .62 * quint(clamp(p * 1.6)); d.line(.5 - w, 1.0, .5 + w, 1.0, 1, .9, .02); }, p => { const q = 1 - cube(clamp(p * 1.35 - .35)); return { y: 1.05 * q, clip: `inset(-30% -10% ${pc(.0 + 1.05 * q)})`, o: p > .2 ? 1 : 0 }; });
sketch('on a string', 'TLD', { time: 1.5, at: '50% -180%', live: t => ({ r: 1.6 * Math.sin(t * 1.7) }) }, (d, p) => { const a = d.h / d.w; d.line(.5 - .1 * a, -3, .22, -.02, 1, .7 * quick(p), .012); d.line(.5 + .1 * a, -3, .78, -.02, 1, .7 * quick(p), .012); }, p => ({ r: 15 * Math.pow(1 - p, 1.5) * Math.cos(p * 10), y: -2.4 * (1 - quint(clamp(p * 2.4))), o: quick(p) }));
sketch('loading', 'LH', { time: .9 }, (d, p) => { d.line(0, 1.14, 1, 1.14, 1, .25, .05); d.line(0, 1.14, stair(smooth(p), 9) || .001, 1.14, 1, 1, .05); }, p => ({ o: .25 + .75 * (p >= 1 ? 1 : 0), idle: 1 }));
// planes
plate('typed in a box', 'LT', { cut: 'letter', time: .01, gap: .06, cursor: 1, dark: 1, chars: 0 }, () => ({ inset: '-.08em -.28em', round: 1 }), p => ({ o: p > 0 ? 1 : 0 }));
plate('speech bubble', 'L', { dark: 1, time: .5 }, p => ({ inset: '-.1em -.3em', bubble: 1, s: Math.max(.01, back(p, 2)) }), p => ({ o: p > .4 ? 1 : 0, y: .1 * (1 - cube(p)) }));
plate('blacked out, then read', 'THC', { front: 1, time: .9, inky: 1 }, p => ({ inset: `-.02em ${pc(1.04 * stair(clamp(p * 2 - 1), 5))} .04em -.03em` }), p => ({ o: p > .45 ? 1 : 0 }));
plate('moon behind', 'DSC', { time: 1.6, live: 1 }, (p, c, t) => ({ disc: 2.1, shade: 1, o: .5 * smooth(p), r: 8 * Math.sin(t * .2) }), p => ({ o: smooth(clamp(p * 1.6 - .5)) }));
plate('band of light', 'DSC', { time: 1.2, live: 1 }, (p, c, t) => ({ inset: '.18em -2.2em', bg: `linear-gradient(90deg,#0000,${c.lead}55 ${pc(.35 + .1 * Math.sin(t * .8))},${c.lead}77 50%,${c.lead}44 70%,#0000)`, o: smooth(p)}));
plate('light leak', 'DTC', { time: 1.6, live: 1 }, (p, c, t) => ({ inset: '-1.1em -2em', bg: `radial-gradient(closest-side at ${pc(clamp(-.1 + .42 * t, -.1, 1.3))} 50%,${c.hot}66,${c.hot}22 55%,#0000)`, o: smooth(clamp(p * 2)) }), p => ({ o: smooth(p) }));

// ---- playing them
/** Only these in the calm version: nothing flies, turns or shakes. */
const Calm = new Set(['rise', 'sink', 'fade in any order', 'fade from the middle', 'focus', 'focus from the edges', 'written along', 'letterbox opens', 'iris', 'rising water', 'ink spreads', 'out of the mist', 'light from the middle', 'filled like a glass', 'glow up', 'mirror below', 'underlined', 'hand-drawn underline', 'circled', 'framed', 'soft glow behind', 'marker', 'curtain', 'open sideways']);
/** How words go, when there is time for it. */
const Exits = [
  ['fall', 'CHT', (q, c) => ({ y: 2.2 * q * q, r: (c.a - .5) * 90 * q, o: 1 - fast(q) })], ['float up', 'CDS', (q, c) => ({ y: -.7 * q * (.6 + c.a), o: 1 - q })], ['out of focus', 'CDST', q => ({ b: Math.ceil(q * 3), o: 1 - q })],
  ['blown away', 'CD', (q, c) => ({ x: 2.4 * q * q * (.5 + c.a), y: -.8 * q * c.b, r: 70 * q * (c.d - .3), o: 1 - q })], ['shut', 'HLT', q => ({ sy: Math.max(.001, 1 - q * q) })], ['away to the left', 'HL', q => ({ X: -70 * fast(q), kx: 20 * q })], ['into the distance', 'SH', q => ({ z: -24 * q * q, o: 1 - fast(q) })],
  ['past the camera', 'SHC', q => ({ s: 1 + 2.4 * fast(q), o: 1 - q * q })], ['sink into a slot', 'LT', q => ({ y: 1.15 * q * q, o: q < .9 ? 1 : 0 })], ['turn away', 'LTC', q => ({ rx: 95 * q * q, o: 1 - fast(q) })], ['letter by letter', 'LTHD', (q, c) => ({ o: q > .9 * c.a ? 0 : 1 })],
  ['pulled apart', 'CSD', (q, c) => ({ x: c.k * c.n * .22 * q * q, o: 1 - q })], ['shrink', 'LH', (q, c) => ({ s: Math.max(.001, 1 - back(q, 1.2)) })], ['drawn into the middle', 'SH', (q, c) => ({ x: -c.k * c.n * .27 * q * q, s: 1 - .9 * q * q, o: 1 - fast(q) })], ['evaporate', 'CDS', (q, c) => { const p = clamp(q * 1.6 - .6 * c.a); return { y: -.3 * p, sy: 1 + .9 * p, b: Math.ceil(p * 3), o: 1 - p }; }], ['spun away', 'HT', q => ({ r: 170 * q * q, s: 1 - .5 * q, b: Math.ceil(q * 2), o: 1 - q * q })], ['melt', 'HTD', (q, c) => ({ sy: 1 + 1.7 * q * q * (.4 + c.a), y: .5 * q * q, o: 1 - fast(q) })], ['dissolve', 'DSC', (q, c) => ({ o: clamp(1.6 * (1 - q) - .6 * c.b) })],
];
const Blurs = [0, 4, 8, 16]; // the browser keeps the memory of every size
/** Puts a state on an element. */
// nearer than 3.2 em a blurred word is a picture many times the size of the screen (150 MB for one)
function pose(e, s, at) {
  const deep = s.z || s.rx || s.ry, f = x => +x.toFixed(4); let m = deep ? 'perspective(5.5em)' : '';
  if (s.X || s.Y) m += `translate(${f(s.X ?? 0)}vw,${f(s.Y ?? 0)}vh)`; if (s.x || s.y || s.z) m += deep ? `translate3d(${f(s.x ?? 0)}em,${f(s.y ?? 0)}em,${f(Math.min(3.2, s.z ?? 0))}em)` : `translate(${f(s.x ?? 0)}em,${f(s.y ?? 0)}em)`;
  if (s.r) m += `rotate(${f(s.r)}deg)`; if (s.rx) m += `rotateX(${f(s.rx)}deg)`; if (s.ry) m += `rotateY(${f(s.ry)}deg)`; if (s.kx) m += `skewX(${f(s.kx)}deg)`;
  const sx = (s.s ?? 1) * (s.sx ?? 1), sy = (s.s ?? 1) * (s.sy ?? 1); if (sx !== 1 || sy !== 1) m += `scale(${f(sx)},${f(sy)})`;
  const y = e.style, set = (k, v) => { if (e['_' + k] !== v) { e['_' + k] = v; y[k] = v; } };
  set('transform', m || 'none'); set('transformOrigin', s.at ?? at ?? '50% 50%'); set('opacity', f(clamp(s.o ?? 1))); set('visibility', s.hidden ? 'hidden' : 'visible'); set('filter', s.b ? `blur(${Blurs[Math.min(3, s.b)]}px)` : 'none');
  set('color', s.col ?? ''); set('textShadow', s.paint ? 'none' : s.shadow ?? ''); set('backgroundColor', s.bg ?? ''); if (s.clip !== undefined || e._clipPath) set('clipPath', s.clip ?? 'none');
  if (s.mask !== undefined || e._mask) { const v = s.mask ?? 'none'; if (e._mask !== v) { e._mask = v; y.webkitMask = v; } }
  if (s.paint !== undefined || e._paint) { const v = s.paint ?? ''; if (e._paint !== v) { e._paint = v; y.background = v || 'none'; y.webkitBackgroundClip = v ? 'text' : ''; y.webkitTextFillColor = v ? 'transparent' : ''; } }
  if (s.stroke || e._stroke) { const v = s.stroke ? '.012em currentColor' : ''; e._stroke = v; if (y.webkitTextStroke !== v) y.webkitTextStroke = v; if (s.stroke && s.col === '#0000') { y.webkitTextFillColor = 'transparent'; set('color', ''); } else if (!s.paint) y.webkitTextFillColor = ''; }
}
const added = (a, b) => { if (!b) return a; const o = { ...a, ...b }; for (const k of ['X', 'Y', 'x', 'y', 'z', 'r', 'rx', 'ry', 'kx']) if (a[k] || b[k]) o[k] = (a[k] ?? 0) + (b[k] ?? 0); for (const k of ['s', 'sx', 'sy', 'o']) if (a[k] !== undefined || b[k] !== undefined) o[k] = (a[k] ?? 1) * (b[k] ?? 1); if (a.shadow && !b.shadow) o.shadow = a.shadow; return o; };

/** Lines around a word, 0 to 1 across its box. */
class Pen {
  constructor(box, w, h, em, color) { const ns = 'http://www.w3.org/2000/svg'; Object.assign(this, { w, h, em, color, ns, pool: [], n: 0, k: h / w, ink: null, notes: [], m: 0 }); this.svg = document.createElementNS(ns, 'svg'); this.svg.setAttribute('class', 'pen'); this.svg.setAttribute('viewBox', `0 0 ${w} ${h}`); box.append(this.svg); }
  shape(d, p, o, wide, fill) {
    let e = this.pool[this.n]; if (!e) { e = document.createElementNS(this.ns, 'path'); e.setAttribute('pathLength', 1); e.setAttribute('stroke-linecap', 'round'); this.svg.append(e); this.pool[this.n] = e; } this.n++;
    e.setAttribute('d', d); const ink = this.ink ?? this.color; e.setAttribute('fill', fill ? ink : 'none'); e.setAttribute('stroke', fill ? 'none' : ink); e.setAttribute('stroke-width', this.em * wide); e.setAttribute('stroke-dasharray', p >= 1 ? 'none' : `${clamp(p)} 2`); e.style.opacity = p <= 0 ? 0 : o;
  }
  path(text, p, o = 1, wide = .035, fill = false) { let k = 0, c = ''; this.shape(text.replace(/[A-Z]|-?\d*\.?\d+/g, v => { if (/[A-Z]/.test(v)) { c = v; k = 0; return v; } const across = c === 'H' || c !== 'V' && k++ % 2 === 0; return (v * (across ? this.w : this.h)).toFixed(1) + ' '; }), p, o, wide, fill); }
  line(a, b, c, d, p, o = 1, wide = .035) { this.path(`M${a.toFixed(4)} ${b.toFixed(4)}L${c.toFixed(4)} ${d.toFixed(4)}`, p, o, wide); }
  ellipse(x, y, rx, ry, o, fill, wide = .024) { const a = rx * this.w, b = fill ? a : ry * this.h, X = x * this.w, Y = y * this.h; this.shape(`M${(X - a).toFixed(1)} ${Y.toFixed(1)}a${a.toFixed(1)} ${b.toFixed(1)} 0 1 0 ${(2 * a).toFixed(1)} 0a${a.toFixed(1)} ${b.toFixed(1)} 0 1 0 ${(-2 * a).toFixed(1)} 0`, 1, o, wide, fill); }
  /** Filled, and a circle with r in heights of the word. */
  area(text, o = 1) { this.path(text, 1, o, 0, true); }
  round(x, y, r, o = 1, fill = false, wide = .024) { this.ellipse(x, y, Math.max(0, r) * this.k, Math.max(0, r), o, fill, wide); }
  /** Digits and signs only: anything else would have to be in the song's language. */
  say(text, x, y, size, o = 1) { let e = this.notes[this.m]; if (!e) { e = document.createElementNS(this.ns, 'text'); e.setAttribute('text-anchor', 'middle'); e.setAttribute('font-family', 'Consolas,monospace'); this.svg.append(e); this.notes[this.m] = e; } this.m++; e.textContent = text; e.setAttribute('x', x * this.w); e.setAttribute('y', y * this.h); e.setAttribute('font-size', size * this.em); e.setAttribute('fill', this.ink ?? this.color); e.style.opacity = o; }
  dot(x, y, size, o) { this.ellipse(x, y, size * this.em / this.w, 0, o, true); }
}

const Ranks = {
  ltr: (i, n) => i, rtl: (i, n) => n - 1 - i, mid: (i, n) => Math.abs(i - (n - 1) / 2), edge: (i, n) => (n - 1) / 2 - Math.abs(i - (n - 1) / 2), diag: (i, n, c) => c.col + c.row * 1.5, up: (i, n, c) => (c.rows - 1 - c.row) * c.cols * .6 + c.a * c.cols, rand: (i, n, c) => c.a * (n - 1),
};
const heavy = E => !!E.extra || !!E.copies || Array.isArray(E.cut) || E.cut === 'halves' || !!E.glow;
const lasts = (E, n) => E.time + E.gap * Math.max(0, (Array.isArray(E.cut) ? E.cut[0] * E.cut[1] : E.cut === 'letter' ? n : 1) - 1);

// ---- readable when it's sung
/** A word can be read this long after its time, at the latest. The player draws everything a tenth of a second early (LEAD), so that is as it is sung. */
const Readable = .12;
/** Whether a unit can be read in this state: there, sharp, near its place and not on its side. A whole word may be further off than a letter, the strips of a torn one hardly at all. */
const clear = (s, c, E) => {
  const one = E.cut === 'word', torn = Array.isArray(E.cut) || E.cut === 'halves', far = one ? 1.6 : torn ? .07 : .5, turn = torn ? 6 : 25, most = torn ? 1.25 : 1.8, near = 5.5 / (5.5 - Math.min(3.2, s.z ?? 0)), sx = Math.abs((s.s ?? 1) * (s.sx ?? 1) * near), sy = Math.abs((s.s ?? 1) * (s.sy ?? 1) * near), v = k => Math.abs(s[k] ?? 0);
  if (s.hidden || (s.o ?? 1) < .6 || v('b') > 1 || v('x') > far || v('y') > far || v('X') > (one ? 8 : torn ? .3 : 2.5) || v('Y') > (one ? 8 : torn ? .3 : 2.5) || v('r') > turn || v('rx') > 55 || v('ry') > 55 || v('kx') > 30 || sx < 1 / most || sx > most || sy < 1 / most || sy > most) return false;
  if (s.ch && s.ch !== c.own) return false;
  const cut = /^inset\(([^)]*)\)/.exec(s.clip ?? ''); if (!cut) return true;
  const n = cut[1].split(' ').filter(x => x.endsWith('%')).map(parseFloat), [a, b = a, d = a, e = b] = n; return Math.max(0, a) + Math.max(0, d) < 35 && Math.max(0, b) + Math.max(0, e) < 25;
};
const Covers = new Set(['block passes over', 'block goes up', 'blacked out, then read', 'curtain drawn aside']); // something in front of the word goes away
/** How far a unit has to be (0 to 1) until it can be read, and stays so. */
function reads(E, units) {
  let far = 0; for (const c of units) {
    let p = 1; while (p > 0) { const s = p > .02 ? E.move(p - .04, c) : { hidden: true }; if (!clear(s, c, E)) break; if (s.mask && s.mask !== 'none' ? p <= .8 : /^(poly|circ|elli)/.test(s.clip ?? '') && p <= .76) break; p -= .04; }
    far = Math.max(far, p);
  }
  return Math.min(1, Covers.has(E.name) ? Math.max(.85, far) : far);
}
/**
 * When an effect does what. What comes before the word can be read starts before its time, if there is room (head), and goes faster if that isn't
 * enough; what comes after goes on at its own pace. at(t) is the effect's own clock.
 */
function timing(E, units, word, length, head, ready = reads(E, units)) {
  const n = units.length, total = E.time + E.gap * Math.max(0, n - 1) || .01, speed = total / clamp(Math.min(total, length), .12, 3), gap = E.gap / speed, time = E.time / speed, most = Math.max(...units.map(c => c.rank)) || 1, spread = gap * (n - 1) / most;
  const last = most * spread * (n > 1 ? 1 : 0) + ready * time, early = clamp(last - Readable, Math.min(.06, time * .2, head + .06), Math.max(.06, head)), from = word - early, room = Readable + early, late = last > room ? last / room : 1;
  return { time, spread, total, speed, from, end: from + spread * most + time, last, at: t => { const d = t - from; return d <= 0 || late === 1 ? t : from + (d < room ? d * late : last + d - room); } };
}

/** One word with an effect: e is its element, already set in its size. Returns what to do for a moment t. */
function act(e, word, E, o) { // o: { head, until, seed, colors, swap, calm, exit }
  const r = random(o.seed), text = word.text, em = parseFloat(getComputedStyle(e).fontSize) || 100, single = E.cut === 'letter' && separable(text), make = (to, cls, value) => { const x = document.createElement('span'); x.className = cls; if (value !== undefined) x.textContent = value; to.append(x); return x; };
  e.textContent = ''; e.classList.add('act'); const behind = make(e, 'behind'), core = make(e, 'core'), ahead = make(e, 'behind'); let parts;
  if (single) { parts = [...text].map(ch => { const slot = make(core, 'l slot', E.window ? undefined : ch); return E.window ? make(slot, 'l', ch) : slot; }); } else { parts = [make(core, 'l', text)]; if (E.cut === 'word') Object.assign(parts[0].style, { padding: '.22em .12em', margin: '-.22em -.12em' }); } // masks and fills end at the box, and a g goes below it
  const w = core.offsetWidth || 1, h = core.offsetHeight || 1, whole = parts[0]; let tiles = null, cols = parts.length, rows = 1;
  if (Array.isArray(E.cut) || E.cut === 'halves') {
    [cols, rows] = E.cut === 'halves' ? [2, 1] : E.cut; tiles = make(e, 'tiles'); parts = [];
    for (let b = 0; b < rows; b++) for (let a = 0; a < cols; a++) {
      const slot = E.window ? make(tiles, 'tile') : tiles, x = make(slot, 'tile', text), l = a / cols * 100, u = b / rows * 100, edge = (v, at) => at ? v - .15 : -25, clip = E.cut === 'halves' ? (a ? 'polygon(62% -30%,130% -30%,130% 130%,38% 130%)' : 'polygon(-30% -30%,62.2% -30%,38.2% 130%,-30% 130%)') : `inset(${edge(u, b).toFixed(2)}% ${edge(100 - l - 100 / cols, a < cols - 1).toFixed(2)}% ${edge(100 - u - 100 / rows, b < rows - 1).toFixed(2)}% ${edge(l, a).toFixed(2)}%)`;
      if (E.window) { slot.style.clipPath = clip; } else { x.cell = clip; x.style.clipPath = clip; } x.mid = `${(l + 50 / cols).toFixed(1)}% ${(u + 50 / rows).toFixed(1)}%`; parts.push(x);
    }
  }
  const n = parts.length, colors = o.colors, pool = latin(text) ? 'abcdefghijklmnopqrstuvwxyz' : [...(o.line ?? text)].filter(c => /\p{L}/u.test(c)).join('') || text, letterOf = i => { const s = o.seed + i * 977, at = k => random(s + k * 7919)(), f = k => { const list = [...pool]; return list[Math.floor(at(k) * list.length)]; }; f.r = at; return f; };
  const units = parts.map((x, i) => { const col = i % cols, row = Math.floor(i / cols), c = { i, n, col, row, cols, rows, k: n > 1 ? i / (n - 1) * 2 - 1 : 0, a: r(), b: r(), d: r(), any: letterOf(i), wide: w / em, lead: colors.lead, hot: colors.hot, second: colors.second, ink2: colors.lead + '66', pop: o.swap ? colors.lead : colors.hot, dark: o.swap ? colors.paper : colors.ink, paper: colors.paper, beat: 0, age: 0 }; c.rank = Ranks[E.order](i, n, c); c.x = x; c.own = x.textContent; return c; });
  if (E.chars && single) for (const c of units) { const x = c.x.parentElement === core ? c.x : c.x.parentElement; x.style.width = x.offsetWidth / em + 'em'; x.style.textAlign = 'center'; }
  if (E.note) for (const c of units) { const dark = c.a < .5; Object.assign(c.x.style, { background: dark ? colors.ink : colors.paper, fontFamily: ['Georgia', 'Impact', '"Courier New"', 'Fat', 'Bahnschrift'][Math.floor(c.b * 5)], textShadow: 'none' }); c.dye = dark ? colors.paper : colors.ink; }
  if (E.paper) for (const c of units) c.lift = `${(.02 + .02 * c.a).toFixed(3)}em .035em 0 #0007`;
  if (E.cell) { for (const c of units) Object.assign(c.x.style, E.cell(c)); const now = core.offsetWidth; if (now > w) core.style.fontSize = w / now + 'em'; } // a box for each letter (a key, a card), in the same width
  // Copies of the whole word, a plane, or lines.
  const c0 = units[0], clones = [], count = E.extra === 'copies' ? E.n : E.copies ?? 0; for (let k = 0; k < count; k++) { const x = make(behind, 'tile', text); if (E.hollow) { x.style.webkitTextStroke = '.012em ' + colors.lead; x.style.webkitTextFillColor = 'transparent'; } clones.push(x); }
  let plane = null, pen = null; if (E.extra === 'plate' || E.back) { plane = make(E.front ? ahead : behind, 'plate'); plane.style.background = E.dark ? o.swap ? colors.ink : colors.lead : colors.hot; if (E.inky) plane.style.background = o.swap ? colors.paper : colors.ink; if (E.over === 1 && !o.swap) plane.style.background = colors.hot; if (E.name === 'marker' && !o.swap) plane.style.background = `color-mix(in srgb,${colors.hot} 58%,${colors.ink})`; if (E.dark) { core.style.color = o.swap ? colors.paper : colors.ink; core.style.textShadow = 'none'; } }
  if (E.extra === 'svg') pen = new Pen(E.under ? behind : ahead, w, h, em, colors.line);
  const base = timing(E, units, word.at, o.length, o.head ?? 0), { time, spread, total, speed, at: own } = base, room = Math.max(.2, o.until - word.at);
  // Syllables: letters come with their own syllable. A word that moves as a whole comes in one piece, and its syllables light up in it.
  const list = syllables(word), lit = [], runs = [], dim = o.dim ?? .34, painted = list && [.3, .6, 1].some(p => E.move(p, units[0]).paint); let { from, end } = base, bands = null;
  if (list && single) { for (const s of list) { const its = units.slice(s.from, s.from + s.n), low = Math.min(...its.map(c => c.rank)), i = list.indexOf(s); for (const c of its) c.rank -= low; const T = timing(E, its, s.at, clamp((s.until - s.at) * .85, .12, 1.3), i ? clamp(s.at - list[i - 1].at, 0, .25) : o.head ?? 0); for (const c of its) c.T = T; runs.push(T); } from = runs[0].from; }
  else if (list && !E.chars) for (const c of units) { c.x.textContent = ''; const marks = [...text]; list.forEach((s, i) => { const x = make(c.x, 'syl', marks.slice(s.from, s.from + s.n).join('')); if (i || painted) lit.push([x, s]); }); if (!separable(text)) c.pieces = [...c.x.childNodes]; }
  if (painted && lit.length) { // a word filled with a picture or gradient ignores how light its syllables are, so a mask dims them
    const x = c0.x, wide = x.offsetWidth || 1; bands = lit.map(([y, s]) => { const l = y.offsetLeft - (y.offsetParent === x ? 0 : x.offsetLeft); return [l / wide * 100, (l + y.offsetWidth) / wide * 100, s]; }).sort((a, b) => a[0] - b[0]); bands[0][0] = 0; bands.at(-1)[1] = 100; lit.length = 0; x.textContent = text; for (const c of units) c.pieces = null;
  }
  const ended = (t, real) => runs.length ? runs.every(T => T.at(real) >= T.end) : t >= end && (!lit.length && !bands || real >= list.at(-1).at + Readable);
  const glow = E.glow ? `0 0 .08em ${colors.paper}88,0 0 .3em ${colors.lead},0 0 .8em ${colors.lead}88` : undefined, live = o.calm ? null : typeof E.live === 'function' ? E.live : null, moving = !!live || !!E.live && !o.calm, X = o.exit, gone = X ? Math.min(.34, room * .3, Math.max(.06, (o.until - (syllables(word)?.at(-1).at ?? -9)) * .35)) : 0; let still = null;
  const place = (x, s, p) => { const st = x.style; if (s.disc) { const d = s.disc; st.inset = 'auto'; st.left = `calc(50% - ${d / 2}em)`; st.top = `calc(50% - ${d / 2}em)`; st.width = st.height = Math.max(0, d) + 'em'; st.borderRadius = '50%'; if (s.bg) st.background = s.bg; if (s.shade) st.background = `radial-gradient(circle at 35% 32%,${colors.paper},${colors.lead}aa 55%,${colors.lead}33)`; if (s.soft) st.background = `radial-gradient(closest-side,${colors.lead}77,${colors.lead}22 55%,#0000)`; } else if (s.beam) { st.inset = '-60vh -.6em -.15em'; st.background = `linear-gradient(#fff0,${colors.paper}77)`; st.clipPath = 'polygon(46% 0,54% 0,100% 100%,0 100%)'; } else { st.inset = s.inset; if (s.bg) st.background = s.bg; if (s.bubble) st.borderRadius = '.42em .42em .42em .06em'; if (s.round) st.borderRadius = '9em'; if (s.torn) st.clipPath = 'polygon(0 0,1% 20%,0 35%,1.2% 55%,0 75%,1% 100%,100% 100%,99% 80%,100% 60%,98.8% 40%,100% 20%,99% 0)'; if (s.punched) st.webkitMask = 'radial-gradient(circle at 0 50%,#0000 .13em,#000 .14em) 0 0/51% 100% no-repeat,radial-gradient(circle at 100% 50%,#0000 .13em,#000 .14em) 100% 0/51% 100% no-repeat'; } if (s.clip) st.clipPath = s.clip; if (s.mask) st.webkitMask = s.mask; st.opacity = p <= 0 ? 0 : s.o ?? 1; st.transform = `rotate(${s.r ?? 0}deg) scale(${s.s ?? 1})`; };
  return (real, beat = 0, force = false) => {
    const t = own(real), age = t - word.at, q = gone ? clamp((real - (o.until - gone)) / gone) : 0, over = ended(t, real), phase = (runs.length ? runs[0].at(real) : t) < from ? 0 : !over || q || moving || force ? 1 : 2; if (phase !== 1 && still === phase) return; still = phase; const layer = phase === 1 ? '' : 'auto'; if (e._layer !== layer) { e._layer = layer; for (const c of units) c.x.style.willChange = layer; } // a layer for each letter only while it moves: they hold memory
    const done = over, gathered = done && (!live || q > 0); if (tiles) { tiles.style.display = gathered ? 'none' : ''; core.style.visibility = gathered ? 'visible' : 'hidden'; }
    let newest = null; for (const c of units) {
      const T = c.T, since = T ? T.at(real) - T.from - c.rank * T.spread : t - from - c.rank * spread, p = clamp(since / (T ?? base).time); c.beat = beat; c.age = Math.max(0, age); let s = p <= 0 && !E.idle || (T ? since : t - from) < 0 ? { hidden: true } : E.move(p, c); if (p > 0) newest = c;
      if (live && p > 0) { const l = live(Math.max(0, since), c), k = smooth(p), eased = { ...l }; for (const j in eased) if (typeof eased[j] === 'number') eased[j] = 's sx sy o'.split(' ').includes(j) ? 1 + (eased[j] - 1) * k : eased[j] * k; s = added(s, eased); }
      if (q && !s.hidden && !tiles && X) s = added(s, X[2](q, c)); if (glow && !s.hidden) s.shadow = glow; if (c.lift) s.shadow = c.lift; if (c.dye) s.col = c.dye; if (E.stay === undefined && p >= 1) delete s.paint;
      if (E.chars) { const v = single && s.ch ? s.ch : c.own; if (c.now !== v) c.now = c.x.textContent = v; }
      if (c.x.cell && s.clip === undefined) s.clip = c.x.cell; pose(c.x, s, E.at ?? c.x.mid);
    }
    for (const [x, s] of lit) { const k = smooth(part(real, s.at + Readable - .16, .16)); if (x.k !== k) { x.k = k; const low = s.more ? 0 : dim; x.style.opacity = k >= 1 ? '' : low + (1 - low) * k; } } // the letters of a long note aren't there before it goes on
    for (const c of units) if (c.pieces) { const all = lit.every(l => l[0].k >= 1 || !c.pieces.includes(l[0])); if (c.all !== all) { c.all = all; if (all) c.x.textContent = text; else c.x.replaceChildren(...c.pieces); } } // sung, joined letters are one piece again: a seam showed between them
    if (bands) { const all = real >= list.at(-1).at + Readable, v = all ? '' : `linear-gradient(90deg,${bands.map(([a, b, s]) => { const low = s.more ? 0 : dim, k = s === list[0] ? 1 : low + (1 - low) * smooth(part(real, s.at + Readable - .16, .16)); return `rgba(0,0,0,${k.toFixed(3)}) ${a.toFixed(2)}% ${b.toFixed(2)}%`; }).join()})`; if (bands.v !== v) { bands.v = v; c0.x.style.webkitMask = v; } }
    if (tiles && q && X) pose(core, X[2](q, c0)); else if (tiles && core._transform) pose(core, gathered ? {} : { hidden: true });
    if (E.window && single) for (const c of units) c.x.parentElement.style.clipPath = done && !q ? 'none' : 'inset(-9% -12%)'; if (E.cursor) for (const c of units) c.x.style.boxShadow = c === newest && age < total / speed + .6 ? `.09em 0 0 -.02em ${colors.lead}` : 'none';
    clones.forEach((x, k) => { if (E.extra === 'copies') { const p = clamp((t - from) / time); pose(x, p <= 0 ? { hidden: true } : { ...E.place(p, k, c0, Math.max(0, age)), ...q && { o: (E.place(p, k, c0, Math.max(0, age)).o ?? 1) * (1 - q) } }); } else { const p = clamp((t - from - (k + 1) * E.late) / time), s = p <= 0 || done && p >= 1 ? { hidden: true } : E.move(p, c0); if (!s.hidden) s.o = (s.o ?? 1) * .5 * (1 - k / count) * (1 - fast(p)); pose(x, s, E.at); } });
    const p = clamp((t - from) / time); if (plane) { place(plane, (E.back ?? E.place)(p, c0, Math.max(0, age)), p); if (q) plane.style.opacity *= 1 - q; } if (pen) { pen.n = pen.m = 0; if (p > 0) { pen.ink = null; E.draw(pen, p, Math.max(0, age), c0); } for (let k = pen.m; k < pen.notes.length; k++) pen.notes[k].style.opacity = 0; for (let k = pen.n; k < pen.pool.length; k++) pen.pool[k].style.opacity = 0; pen.svg.style.opacity = 1 - q; }
  };
}

/** Effects that show what a word means. The things are found by Services/SceneWords, so this works in every language it knows. */
const Means = Object.entries({
  'sea ocean wave river lake water beach island boat ship': ['rising water', 'reflection in water', 'wave', 'mirror below', 'filled like a glass', 'balloons'],
  'rain storm crying tear': ['rain from the top', 'falling bricks', 'reflection in water', 'sink', 'rising water', 'blinds'], 'snow winter ice': ['feather', 'dust to word', 'swarm', 'fade in any order', 'leaves'],
  'autumn leaf tree forest wind': ['leaves', 'tumble', 'smoke sideways', 'feather', 'dust to word'], 'spring flower rose garden field butterfly sunflower summer': ['leaves', 'balloons', 'ink spreads', 'arch', 'star opens'],
  'fire flame candle lantern': ['embers', 'neon switch', 'soft glow behind', 'glow up'], 'lightning thunder': ['signal lost', 'diagonal cut', 'neon switch', 'zigzag'], 'light party': ['searchlight', 'bulbs, one by one', 'neon switch', 'shine', 'stage light', 'light from the middle'],
  'sun sunrise sunset morning': ['sun rays', 'sun disc', 'glow up', 'light from the middle', 'soft glow behind', 'shine'], 'moon night evening darkness': ['searchlight', 'soft glow behind', 'out of the mist', 'fade in any order', 'light passes through', 'glow up'], 'star angel': ['star opens', 'orbit rings', 'sun rays', 'orbit home', 'shine', 'swarm'],
  'sky cloud bird wing flight airplane balloon rainbow': ['balloons', 'up from the ground', 'no gravity', 'feather', 'arch', 'out of the mist'], 'mountain hill': ['up from the ground', 'grow from the line', 'long letters', 'solid block'], 'desert sand': ['dust to word', 'smoke sideways', 'swarm', 'out of the mist'],
  'city street bridge': ['columns up and down', 'neon switch', 'wall of words', 'grow from the line', 'framed'], 'road car train travel': ['from the side of the screen', 'italic brake', 'trail to the right', 'departure board', 'whole word flies in', 'roll in'],
  'window bed house home': ['swing doors', 'curtain', 'letterbox opens', 'page turn', 'shutter', 'framed', 'underlined'], 'dance': ['jelly', 'jump over', 'hang and swing', 'spin in', 'equaliser', 'carousel'], 'music song': ['musical staff', 'sound wave', 'equaliser', 'wave'],
  'kiss love heart': ['heartbeat', 'circled', 'hand-drawn underline', 'two halves meet', 'halves drift, then lock', 'both sides meet', 'breath'], 'dream sleep': ['breath', 'double vision', 'ghosts drift apart', 'no gravity', 'rack focus', 'focus from the edges'], 'umbrella': ['fan', 'flap up', 'pop'],
}).reduce((map, [things, names]) => { for (const t of things.split(' ')) map[t] = names; return map; }, {});

/** What an effect is like, from how it moves: how lively it is, and which kind of movement it mostly is. */
function traits(E) {
  if (E.traits) return E.traits; const c = { i: 1, n: 5, k: -.5, a: .8, b: .3, d: .65, col: 1, row: 0, cols: 5, rows: 1, wide: 4, lead: '#fff', hot: '#fff', second: '#fff', ink2: '#fff', beat: 0, age: 0, any: Object.assign(() => 'a', { r: () => .5 }) }, sum = {}; let was = null;
  for (let p = 0; p <= 1.001; p += .05) { const s = E.move(Math.min(1, p), c), v = { fly: (s.X ?? 0) / 14 + (s.Y ?? 0) / 14, move: (s.x ?? 0) + (s.y ?? 0), turn: (s.r ?? 0) / 90, deep: (s.rx ?? 0) / 90 + (s.ry ?? 0) / 90 + (s.z ?? 0) / 8, size: Math.log(Math.max(.05, (s.s ?? 1) * (s.sx ?? 1) * (s.sy ?? 1))), light: (s.o ?? 1) * .3 + (s.b ?? 0) * .15 }; if (was) for (const k in v) sum[k] = (sum[k] ?? 0) + Math.abs(v[k] - was[k]); was = v; }
  const cut = Array.isArray(E.cut) || E.cut === 'halves' ? 'pieces' : E.cut, [kind] = Object.entries(sum).sort((a, b) => b[1] - a[1])[0], total = Object.values(sum).reduce((a, b) => a + b, 0);
  return E.traits = { lively: total / (.15 + E.time) + (cut === 'pieces' ? 1.5 : 0) + (E.chars ? 3 : 0) + (E.copies ? 1.5 : 0), kind: E.extra ?? (E.chars ? 'chars' : cut === 'pieces' ? 'pieces' : E.paper || E.note ? 'paper' : kind) };
}

/** A bright field behind the word: light words beside it couldn't be read on it. */
const Bright = new Set(['a door opens', 'light from a window', 'follow spot', 'two spots cross', 'late sunbeam', 'swinging lamp']);
/** Which effect each shot has. Every effect gets points for every shot: what the words name, how strong the song and its words are there, how much time the word has, how long it is, how large it is set, and what was seen just before.
 *  Follows from the song alone. strength: 0 to 1 over the song. */
function cast(song, strength = () => .5) {
  const { shots, scenes, style, calm } = song.montage, letter = { Cinematic: 'C', Hype: 'H', Clean: 'L', Dreamy: 'D', Theatre: 'T', Cosmos: 'S', Collage: 'P' }[style] ?? 'C', mine = Effects.filter(E => E.styles.includes(letter) && (!calm || Calm.has(E.name))), r = random((shots[0]?.seed ?? 1) ^ 0x5e1f), exits = Exits.filter(x => x[1].includes(letter)), map = new Map(), used = new Map(), before = [], hook = new Map();
  const order = [...mine].sort((a, b) => traits(a).lively - traits(b).lively), rank = new Map(order.map((E, i) => [E, order.length < 2 ? .5 : i / (order.length - 1)]));
  const sung = shots.filter(s => s.line >= 0), named = new Map(sung.map(s => [s.at, s.names ?? []])), levels = sung.map(s => strength(s.at)).sort((a, b) => a - b), level = s => levels.length < 4 ? .5 : levels.indexOf(strength(s.at)) / (levels.length - 1) * .5 + levels.lastIndexOf(strength(s.at)) / (levels.length - 1) * .5; let lastExit = null; // the strongest parts of a quiet song count as strong, too
  let own = 0; const known = new Set(mine.map(E => E.name)), crowded = ['Split', 'Poster', 'Block', 'Drift', 'Line', 'Quiet', 'Sheet'];
  sung.forEach((s, n) => {
    const line = song.lines[s.line], words = line?.words?.slice(s.from, s.from + s.count), at = clamp(s.lead - s.from, 0, (words?.length || 1) - 1), w = words?.[at], text = (w?.text ?? line?.text ?? '').trim(), many = [...text].length, next = words?.[at + 1]?.at ?? s.until, time = w ? clamp(Math.min(next, s.until) - w.at, .2, 4) * .8 : Math.min(1.4, (s.until - s.at) * .5), joined = !separable(text), rtl = /[\u0590-\u08FF]/.test(text);
    const want = s.impact == null ? level(s) : .3 * level(s) + .7 * s.impact, things = named.get(s.at) ?? [], fitting = things.flatMap(t => (Means[t] ?? []).filter(x => known.has(x))), key = `${text.toLowerCase()}/${s.from}/${line?.text}`, small = s.layout === 'Drift' || s.layout === 'Line' || s.layout === 'Quiet'; let best = null, most = -Infinity;
    for (const E of mine) {
      if (joined && (E.many || E.chars) || rtl && E.way) continue; const { kind } = traits(E), long = lasts(E, joined ? 1 : Math.min(12, many)), uses = used.get(E) ?? 0, ago = before.lastIndexOf(E) < 0 ? 999 : n - before.lastIndexOf(E);
      let points = r() * 1.6 - 4 * Math.abs(rank.get(E) - want) - 3.4 * clamp(long / time - 1, 0, 3) - 3.2 * uses;
      const meant = fitting.indexOf(E.name); if (meant >= 0) points += 5.5 - .3 * Math.min(meant, 9);
      if (w) points -= 1.3 * clamp((soon(E, joined ? 1 : Math.min(12, many)) / Math.max(1, long / Math.min(long, Math.max(.16, time))) - Readable - (s.layout === 'Slam' || s.layout === 'Flight' ? 0 : Math.min(.35, w.at - s.at))) / .3, 0, 3); // it would have to rush, to be read in time
      if (E.styles.length === 1) points += 1.1 + 3.5 * (.58 - (n ? own / n : .58)); // what no other style has makes this one itself: a bit more than half of the words
      if (time > 1.3 && (E.live || long > .8)) points += .9; // a long note wants something that goes on
      if (many < 3 && (E.many || E.cut === 'letter')) points -= 1.5; if (many < 4 && E.extra === 'svg') points -= 2; if (many > 7 && E.cut === 'letter' && !joined) points += .4; // letters need letters
      if (small && heavy(E) && s.count > 3) points -= 1.2; if (s.layout === 'Flight' && (kind === 'fly' || E.extra === 'plate')) points -= 2.5; if (s.layout === 'Block' && E.extra) points -= 1.5; if (s.layout === 'Slam' && (E.cut === 'word' || rank.get(E) > .6)) points += .8;
      if (s.count > 1 && crowded.includes(s.layout)) points -= E.dark ? 6 : E.cell ? 3 : 0; if (s.count > 1 && Bright.has(E.name)) points -= 5; if (s.count > 1 && s.layout === 'Lead' && E.extra === 'svg') points -= 1; // drawings reach into the small words // a label would cover its neighbour
      if (s.effects.includes('Swap') && ['embers', 'liquid colour', 'soft glow behind', 'stage light'].includes(E.name)) points -= 4; // nothing glows on a bright plane
      if (ago < 24) points -= 7 * (1 - ago / 30); for (let k = 1; k <= 3; k++) { const o = before[n - k]; if (o && traits(o).kind === kind) points -= 2.2 / k; }
      if (hook.get(key) === E && ago > 6) points += 9; // the line everybody knows looks the same every time
      if (points > most) { most = points; best = E; }
    }
    if (!best) return; used.set(best, (used.get(best) ?? 0) + 1); before[n] = best; if (best.styles.length === 1) own++; if (!hook.has(key)) hook.set(key, best);
    const rest = s.until - (words?.at(-1)?.at ?? s.at), list = exits.filter(x => x !== lastExit); let exit = null; if (!calm && rest >= .8 && !(s.enter === 'Fade' && style === 'Cinematic')) lastExit = exit = list[Math.floor(r() * list.length)];
    map.set(s, { E: best, exit, meant: fitting.includes(best.name) });
  });
  return map;
}
const Soon = new Map();
/** Seconds until a word of n letters can be read, at the effect's own pace. */
function soon(E, n) {
  if (!Soon.has(E)) Soon.set(E, reads(E, [.15, .5, .85].map((v, k) => ({ i: k * 2, n: 5, k: k - 1, a: v, b: 1 - v, d: .5, col: k, row: 0, cols: 3, rows: 1, rank: k, wide: 4, age: 0, beat: 0, own: 'a', any: Object.assign(() => 'b', { r: () => .5 }) }))));
  return Soon.get(E) * E.time + lasts(E, n) - E.time;
}
/** For the words left beside the one that has the effect. */
const Plain = { name: 'plain', cut: 'word', order: 'ltr', time: .28, gap: 0, move: p => ({ y: .12 * (1 - cube(p)), o: smooth(p) }) };
