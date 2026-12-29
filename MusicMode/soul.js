// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// What makes a montage more than words on pictures: it knows how strong the song is at any moment, one wind blows through
// everything, and a small companion flies through the song. All of it follows from the position alone, like the rest.

const wave = (t, a, b, c) => Math.sin(t * a) * .5 + Math.sin(t * b + 1.7) * .3 + Math.sin(t * c + 4.1) * .2; // never quite repeats

class Soul {
  constructor(song) {
    const { scenes, shots } = this.montage = song.montage, key = i => (song.lines[i]?.text ?? '').toLowerCase().replace(/[^\p{L}\p{N}]+/gu, ' ').trim(), times = {};
    this.song = song; this.calm = song.calm; this.end = shots.at(-1)?.until ?? 0; this.way = (scenes[0]?.seed ?? 0) % 2 ? 1 : -1;
    const sung = new Set(shots.filter(s => s.line >= 0).map(s => s.line)); for (const i of sung) times[key(i)] = (times[key(i)] ?? 0) + 1;
    const chorus = s => s.line >= 0 && key(s.line).length > 3 && times[key(s.line)] > 1;
    // How strong the song is, twice a second: fast singing, long notes and what comes back, over what's around them.
    const pace = s => (s.count || (song.lines[s.line]?.text ?? '').split(/\s+/).length) / Math.max(.4, s.until - s.at), all = shots.filter(s => s.line >= 0).map(pace).sort((a, b) => a - b), usual = all[all.length >> 1] || 1;
    const n = Math.ceil(this.end * 2) + 2; let grid = new Float32Array(n), k = 0;
    for (let i = 0; i < n; i++) {
      const t = i / 2; while (k + 1 < shots.length && shots[k + 1].at <= t) k++; const s = shots[k];
      grid[i] = !all.length ? .5 + .18 * wave(t, .11, .19, .31) : !s || s.line < 0 ? .22 : (.42 + .22 * clamp(pace(s) / usual - 1, -1, 1) + (chorus(s) ? .28 : 0)) * (.86 + .14 * t / this.end);
    }
    for (const r of [3, 2]) grid = grid.map((_, i) => { let sum = 0, m = 0; for (let j = Math.max(0, i - r); j <= Math.min(n - 1, i + r); j++) { sum += grid[j]; m++; } return sum / m; });
    const most = Math.max(...grid, .3); this.grid = all.length ? grid.map(x => x / most) : grid;
    // Where it opens up: the first line of each chorus. Everything draws in before it, and lets go on it.
    this.opens = []; let before = null; for (const s of shots) { if (s.line < 0) continue; if (chorus(s) && !(before && chorus(before)) && s.at - (this.opens.at(-1) ?? -99) > 15 && s.at > 5) this.opens.push(s.at); before = s; }
    this.hits = shots.filter(s => s.line >= 0).map(s => s.at);
    this.visits = this.calm ? [] : this.plan(shots, scenes);
  }
  /** 0 to 1. */
  strength(t) { const x = clamp(t * 2, 0, this.grid.length - 1.001), i = Math.floor(x); return this.grid[i] + (this.grid[i + 1] - this.grid[i]) * (x - i); }
  /** Holding its breath before the chorus (held) and letting go (free), both 0 to 1. */
  breath(t) { let held = 0, free = 0; if (!this.calm) for (const o of this.opens) { if (t < o && t > o - 1.1) held = smooth((t - o + 1.1) / 1.1); else if (t >= o && t < o + 3) free = Math.exp(-(t - o) * 1.5) * smooth(part(t, o, .1)); } return { held: free ? 0 : held, free }; }
  /** How far the wind has blown since the song began; it comes in gusts, but never turns. */
  blown(t) { return this.calm ? t * .5 : t + 1.2 * Math.sin(t * .37) + .5 * Math.sin(t * .83 + 1); }
  gust(t) { return 1 + .444 * Math.cos(t * .37) + .415 * Math.cos(t * .83 + 1); }
  /** Someone holds the camera: x and y in parts of the screen, and how close it is. More of everything the stronger the song. */
  camera(t) {
    if (this.calm) return { x: 0, y: 0, turn: 0, close: 0 }; const much = .35 + .65 * this.strength(t), { held, free } = this.breath(t);
    return { x: .007 * much * wave(t, .43, .71, 1.13), y: .006 * much * wave(t + 40, .37, .67, 1.21), turn: .35 * much * wave(t + 80, .29, .53, .97), close: .02 * free - .012 * held + .036 * much * this.hit(t) };
  }
  /** 1 as a new shot begins, then falling: the camera gives a little push with it. */
  hit(t) { let a = 0, b = this.hits.length; while (a < b) { const m = a + b >> 1; if (this.hits[m] <= t) a = m + 1; else b = m; } const from = this.hits[a - 1]; return from === undefined ? 0 : smooth(part(t, from, .09)) * Math.exp(-(t - from) * 2.6); }
  /** Light things that end: letters go with the wind. */
  loose(q, i, t) { return `${(this.way * q * q * (.35 + .25 * Math.sin(i * 2.4))).toFixed(3)}em ${(-q * (.1 + .16 * Math.sin(i * 1.7 + 1))).toFixed(3)}em`; }

  // ---- the companion
  /** It comes with the first words, with each chorus, in the breaks and with the last words, and else only now and then: often would be nothing special. */
  plan(shots, scenes) {
    const about = {}; for (const s of scenes) { const k = Companions[s.background]; if (k) about[k] = (about[k] ?? 0) + 1; }
    this.kind = Object.entries(about).sort((a, b) => b[1] - a[1])[0]?.[0] ?? 'butterfly'; if (!['Cinematic', 'Dreamy'].includes(this.song.style)) return [];
    const wet = s => ['Rain', 'Umbrella'].includes(last(scenes, s.at)?.background) && this.kind !== 'leaf', good = s => s && s.line >= 0 && s.until - s.at > 1.4 && !wet(s), list = [];
    const ask = (s, free) => { if (s && !list.some(v => Math.abs(v.shot.at - s.at) < 11)) list.push({ shot: s, free }); };
    ask(shots.find(good)); for (const o of this.opens) ask(shots.find(s => s.at >= o && s.at < o + 7 && good(s))); ask(shots.findLast(good));
    for (const s of shots) if (s.line < 0 && s.until - s.at > 5 && !wet(s)) ask(s, true);
    for (const s of shots) if (good(s) && !list.some(v => Math.abs(v.shot.at - s.at) < 26)) ask(s);
    return list.sort((a, b) => a.shot.at - b.shot.at);
  }
  /** Where it goes: along the big word as it is written, if there's time a rest on it, and off with it. */
  path(visit, box) {
    const W = innerWidth, H = innerHeight, { shot } = visit, r = random(shot.seed ^ 0x5bd1), from = box?.rtl ? 1 : -1, P = [];
    if (visit.free || !box) { const go = this.way, a = shot.at + .3, d = Math.min(9, shot.until - a), x = i => go > 0 ? i : 1 - i; for (const [i, px, py] of [[0, -.12, .5 + .2 * r()], [.3, .24, .22 + .15 * r()], [.55, .47, .42 + .12 * r()], [.78, .72, .2 + .12 * r()], [1, 1.12, .1 + .3 * r()]]) P.push([a + d * i, x(px) * W, py * H * (visit.free ? 1 : .55)]); return { points: P, rest: null }; }
    const start = from < 0 ? box.x : box.x + box.w, x = i => start - from * box.w * i, top = box.y + box.h * .1, done = Math.max(box.done, box.at + .5), leave = Math.max(shot.until - .25, done + .4), rest = leave - done > 1.3 ? [done + .55, leave] : null;
    P.push([box.at - 1.5, from < 0 ? -.1 * W : 1.1 * W, H * (.55 + .25 * r())], [box.at - .55, start + from * W * .05, top + box.h * .75], [box.at, x(.02), top + box.h * .3], [(box.at + done) / 2, x(.5), top - box.h * .02], [done, x(1.02), top + box.h * .16]);
    if (rest) P.push([rest[0], x(.8), top], [rest[1], x(.8), top]);
    P.push([leave + .5, x(1) - from * W * .08, top - H * .13], [leave + 1.5, from < 0 ? 1.12 * W : -.12 * W, H * (.02 + .2 * r())]);
    return { points: P, rest };
  }
  /** Draws it, if it's there. measure tells where a shot's words will be. */
  fly(t, holder, measure) {
    let visit = null; for (const v of this.visits) if (t > v.shot.at - 1.6 && t < v.shot.until + 1.6) visit = !visit || t > v.shot.at - 1.6 ? v : visit;
    if (visit && !visit.path) visit.path = this.path(visit, visit.free ? null : measure(visit.shot));
    const points = visit?.path.points, on = !!points && t > points[0][0] && t < points.at(-1)[0]; holder.style.visibility = on ? 'visible' : 'hidden'; if (!on) return;
    if (this.made !== holder.firstChild || !this.made) { holder.textContent = ''; this.made = friend(this.kind); holder.append(this.made); }
    const { rest } = visit.path, H = innerHeight, sits = rest ? smooth(clamp(Math.min((t - rest[0] + .2) / .3, (rest[1] - t) / .15))) : 0, air = 1 - sits, at = along(points, t), then = along(points, t + .05), vx = (then[0] - at[0]) / .05 / H, vy = (then[1] - at[1]) / .05 / H, seed = visit.shot.seed % 50;
    const x = at[0] + air * H * .012 * wave(t + seed, 9.1, 14.3, 5.7), y = at[1] + air * H * .02 * wave(t + seed + 9, 11.3, 6.1, 16.7), much = 1 + .16 * air * wave(t + seed, .9, 1.7, 2.3);
    let turn;
    if (this.kind === 'leaf') turn = `rotateX(${(55 * Math.sin(t * 1.9 + seed) * (.25 + .75 * air)).toFixed(1)}deg) rotateY(${(60 * Math.sin(t * 1.3 + seed) * (.2 + .8 * air)).toFixed(1)}deg) rotateZ(${(40 * wave(t + seed, .8, 1.3, 2.1) + 30).toFixed(1)}deg)`;
    else if (this.kind === 'spark') turn = '';
    else {
      turn = `rotateX(${(20 + 24 * air).toFixed(1)}deg) rotateZ(${(clamp(Math.atan2(vx, Math.max(.12, -vy + .25)) * 50, -72, 72) * air + 22 * this.way * sits).toFixed(1)}deg)`;
      const beats = rest ? 8 * Math.min(t, rest[0]) + .45 * clamp(t - rest[0], 0, rest[1] - rest[0]) + 8 * Math.max(0, t - rest[1]) : 8 * t, up = 34 + 38 * Math.sin(beats * Math.PI * 2); // quick in the air, slowly open and shut on a word
      this.made.wings[0].style.transform = `rotateY(${up.toFixed(1)}deg)`; this.made.wings[1].style.transform = `rotateY(${(180 - up).toFixed(1)}deg)`;
    }
    if (this.kind === 'spark') this.made.style.opacity = .75 + .25 * Math.sin(t * 5 + seed) * Math.sin(t * 2.3);
    holder.style.transform = `translate(${x.toFixed(1)}px,${y.toFixed(1)}px)`; this.made.style.transform = `perspective(${H}px) scale(${much.toFixed(3)}) ${turn}`;
  }
}

/** Who fits a scene; the whole song has one. */
const Companions = { Autumn: 'leaf', Tree: 'leaf', Forest: 'leaf', Rain: 'leaf', Umbrella: 'leaf', Road: 'leaf', Snow: 'spark', Night: 'spark', Moon: 'spark', Lanterns: 'spark', Fire: 'spark', City: 'spark', Room: 'spark', Stage: 'spark', House: 'spark', Field: 'butterfly', Blossom: 'butterfly', Butterflies: 'butterfly', Couple: 'butterfly', Clouds: 'butterfly', Mountains: 'butterfly', Sea: 'butterfly', Dancers: 'butterfly', Person: 'butterfly', Haze: 'butterfly' };

function friend(kind) {
  const e = document.createElement('div'); e.className = 'friend ' + kind;
  const image = (name, cls) => { const i = new Image(); i.src = `thing_${name}.webp`; i.className = cls; e.append(i); return i; };
  if (kind === 'leaf') image('leaf', 'leaf'); else if (kind === 'butterfly') { e.wings = [image('wing', 'wing'), image('wing', 'wing')]; image('body', 'body'); }
  return e;
}

/** A smooth way through points with times, without jumps in speed; it never swings past a point where it rests. */
function along(P, t) {
  let i = 0; while (i < P.length - 2 && P[i + 1][0] <= t) i++;
  const a = P[Math.max(0, i - 1)], b = P[i], c = P[i + 1], d = P[Math.min(P.length - 1, i + 2)], h = c[0] - b[0], u = clamp((t - b[0]) / h), u2 = u * u, u3 = u2 * u;
  return [1, 2].map(k => {
    const same = (p, q) => p[1] === q[1] && p[2] === q[2], m1 = same(a, b) || same(b, c) ? 0 : (c[k] - a[k]) / Math.max(.01, c[0] - a[0]), m2 = same(c, d) || same(b, c) ? 0 : (d[k] - b[k]) / Math.max(.01, d[0] - b[0]);
    return (2 * u3 - 3 * u2 + 1) * b[k] + (u3 - 2 * u2 + u) * h * m1 + (3 * u2 - 2 * u3) * c[k] + (u3 - u2) * h * m2;
  });
}

// ---- what is in the air of a scene
const InTheAir = { Rain: 'rain', Umbrella: 'rain', Snow: 'snow', Blossom: 'petals', Butterflies: 'petals', Dancers: 'petals', Couple: 'petals', Autumn: 'leaves', Tree: 'leaves', Fire: 'embers', Night: 'fireflies', House: 'fireflies', Lanterns: 'fireflies', Forest: 'motes', Field: 'motes', Room: 'motes', Person: 'motes', Train: 'motes', Desert: 'motes', Sea: 'birds', Boat: 'birds', Ship: 'birds', Mountains: 'birds', Clouds: 'birds', Road: 'birds', Balloon: 'birds', City: 'lights', Car: 'lights', Stage: 'lights' };

/** Every thing is a small rectangle, and one shader draws its shape. what: 0 soft light, 1 disc, 2 line, 3 petal, 4 bird, 5 line that fades, 6 to 8 leaves; more: two sizes in pixels, by shape. */
const floating = [`attribute vec2 at, spot; attribute vec4 dye; attribute vec3 shape; varying vec2 p; varying vec4 color; varying vec3 kind; void main(){ p = spot; color = dye; kind = shape; gl_Position = vec4(at, 0, 1); }`, `
precision highp float; varying vec2 p; varying vec4 color; varying vec3 kind; uniform sampler2D leaves; uniform float line;
float stroke(float d, float half_){ return clamp(d + .5, -half_, half_) - clamp(d - .5, -half_, half_); } // how much of the pixel a line covers
void main(){
  float what = kind.x, a = 0.; vec2 m = kind.yz; vec3 c = color.rgb;
  if (what < .5) { float d = length(p) / m.x; c = mix(vec3(1), c, min(1., d / .12)); a = d < .12 ? 1. : d < .35 ? mix(1., .3333, (d - .12) / .23) : .3333 * max(0., (1. - d) / .65); }
  else if (what < 1.5) a = clamp(m.x - length(p) + .5, 0., 1.) * min(1., m.x * 2.);
  else if (what < 2.5) a = stroke(length(vec2(max(abs(p.x) - m.x, 0.), p.y)), m.y);
  else if (what < 3.5) { // where its curve is at this place along the petal, and how far that is
    float x = p.x / m.x, u = clamp(x * .5 + .5, .001, .999), w, s; for (int i = 0; i < 4; i++) { w = 1. - u; s = 1.8 * w * w + 6.6 * w * u + .9 * u * u; u = clamp(u - (-w * w * w - 1.2 * w * w * u + 2.1 * w * u * u + u * u * u - x) / s, .001, .999); }
    w = 1. - u; float h = 2.7 * w * w * u + 2.4 * w * u * u + .12 * u * u * u, lean = (2.7 * w * w - .6 * w * u - 6.84 * u * u) / (1.8 * w * w + 6.6 * w * u + .9 * u * u) * m.y / m.x, y = abs(p.y);
    a = clamp((h * m.y - y) / sqrt(1. + lean * lean) + .5, 0., 1.) * clamp(m.x - abs(p.x) + .5, 0., 1.) * clamp((y - (x - .8) * .6 * m.y) / sqrt(1. + .36 * m.y * m.y / m.x / m.x) + .5, 0., 1.);
  } else if (what < 4.5) { // both wings are the same curve
    vec2 q = vec2(abs(p.x), p.y), b = vec2(m.x * .5, m.y * .75 - m.x * .22), e = m, from = vec2(0); float d = 1e6;
    for (int i = 1; i < 9; i++) { float u = float(i) / 8.; vec2 to = 2. * u * (1. - u) * b + u * u * e, l = to - from; d = min(d, length(q - from - l * clamp(dot(q - from, l) / dot(l, l), 0., 1.))); from = to; } a = stroke(d, line);
  } else if (what < 5.5) { float k = clamp(.5 - .5 * p.x / m.x, 0., 1.); c = mix(vec3(1), c, k); a = stroke(length(vec2(max(abs(p.x) - m.x, 0.), p.y)), m.y) * (1. - k); }
  else { vec4 leaf = texture2D(leaves, vec2((what - 6. + .5 + p.x / m.x * .375) / 4., .5 + p.y / m.y * .375)); gl_FragColor = leaf * color.a; return; }
  gl_FragColor = vec4(c * a * color.a, a * color.a);
}`];

/**
 * Drawn 30 times a second on a canvas of fewer pixels; each thing's place follows from the time alone. By WebGL and all
 * at once: an ordinary canvas costs more, however little is on it. Without WebGL the air is empty.
 */
class Air {
  constructor(canvas) {
    this.canvas = canvas; this.leaf = new Image(); this.leaf.src = 'thing_leaf.webp'; this.data = new Float32Array(200 * 66);
    this.gl = canvas.getContext('webgl', { antialias: false, depth: false, powerPreference: 'low-power' }); if (!this.gl) return;
    canvas.addEventListener('webglcontextlost', e => e.preventDefault()); canvas.addEventListener('webglcontextrestored', () => this.begin()); this.begin();
  }
  begin() {
    const gl = this.gl, id = gl.createProgram(); [gl.VERTEX_SHADER, gl.FRAGMENT_SHADER].forEach((type, i) => { const s = gl.createShader(type); gl.shaderSource(s, floating[i]); gl.compileShader(s); gl.attachShader(id, s); }); gl.linkProgram(id);
    if (!gl.getProgramParameter(id, gl.LINK_STATUS)) { if (!gl.isContextLost()) send('error', 'air: ' + gl.getAttachedShaders(id).map(s => gl.getShaderInfoLog(s)).join(' ')); return; }
    gl.useProgram(id); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, this.data.byteLength, gl.DYNAMIC_DRAW); let from = 0; for (const [name, n] of [['at', 2], ['spot', 2], ['dye', 4], ['shape', 3]]) { const at = gl.getAttribLocation(id, name); gl.enableVertexAttribArray(at); gl.vertexAttribPointer(at, n, gl.FLOAT, false, 44, from); from += 4 * n; }
    gl.enable(gl.BLEND); this.line = gl.getUniformLocation(id, 'line'); this.dry = false;
  }
  spot(color) { // a soft light, drawn once
    this.spots ??= {}; return this.spots[color] ??= (() => { const c = document.createElement('canvas'), g = c.getContext('2d'); c.width = c.height = 64; const f = g.createRadialGradient(32, 32, 0, 32, 32, 32); f.addColorStop(0, '#fff'); f.addColorStop(.12, color); f.addColorStop(.35, color + '55'); f.addColorStop(1, color + '00'); g.fillStyle = f; g.fillRect(0, 0, 64, 64); return c; })();
  }
  draw(scene, t, soul) {
    const c = this.canvas, kind = World[soul.song.style] ? soul.song.style === 'Cosmos' ? 'space' : { Crowd: 'motes', Pair: 'motes', Hall: 'motes' }[scene.background] : InTheAir[scene.background], v = kind ? 'visible' : 'hidden'; if (c.style.visibility !== v) c.style.visibility = v; if (!kind || !this.gl) return;
    const gl = this.gl, w = Math.round(innerWidth * .6), h = Math.round(innerHeight * .6); if (c.width !== w || c.height !== h) { c.width = w; c.height = h; } gl.viewport(0, 0, w, h); gl.clear(gl.COLOR_BUFFER_BIT);
    const strong = .5 + .5 * soul.strength(t) + .5 * soul.breath(t).free, first = smooth(part(t, scene.at, .8)); this.n = 0; this.w = w; this.h = h; this.glows = false;
    this[kind](w, h, soul.calm ? t * .6 : t, soul.blown(t), soul.way, random(scene.seed ^ 77), Math.min(1.2, strong) * first, scene, soul);
    if (!this.n) return; gl.blendFunc(gl.ONE, this.glows ? gl.ONE : gl.ONE_MINUS_SRC_ALPHA); gl.uniform1f(this.line, .75 * h / 648); gl.bufferSubData(gl.ARRAY_BUFFER, 0, this.data.subarray(0, this.n * 66)); gl.drawArrays(gl.TRIANGLES, 0, this.n * 6);
  }
  /** One thing: its shape and place, its half width and height, its colour (three parts and how much), how it's turned, and the shape's own two sizes. */
  put(what, x, y, wide, high, [r, g, b], much, turn = 0, m1 = wide, m2 = high) {
    if (this.n >= 200 || much <= 0) return; const cos = Math.cos(turn), sin = Math.sin(turn), d = this.data; let i = this.n++ * 66; wide += 1.5; high += 1.5;
    for (let k = 0; k < 6; k++) { const px = k === 1 || k === 2 || k === 4 ? wide : -wide, py = k === 2 || k === 4 || k === 5 ? high : -high; d[i++] = (x + px * cos - py * sin) / this.w * 2 - 1; d[i++] = 1 - (y + px * sin + py * cos) / this.h * 2; d[i++] = px; d[i++] = py; d[i++] = r; d[i++] = g; d[i++] = b; d[i++] = Math.min(1, much); d[i++] = what; d[i++] = m1; d[i++] = m2; }
  }
  /** A line with round ends. */
  stroke(x1, y1, x2, y2, width, color, much, what = 2) { const long = Math.hypot(x2 - x1, y2 - y1) / 2, half = width / 2; this.put(what, (x1 + x2) / 2, (y1 + y2) / 2, long + half, half, color, much, Math.atan2(y2 - y1, x2 - x1), Math.max(long, .01), half); }
  static frac(x) { return x - Math.floor(x); }
  static Dyes = Object.fromEntries(Object.entries({ rain: 'd7e4f5', snow: 'ebf0fa', petal: 'f0b4c0', under: 'cf8396', ember: 'ff8a3c', lantern: 'ffb060', firefly: 'e6e07a', dust: 'ffe9c4', space: 'cfe0ff', trail: 'dbe8ff', comet: '9cc4ff', lamp0: 'ffb070', lamp1: 'ff7f6a', lamp2: '7fb0ff', bird: '0a0c12' }).map(([k, v]) => [k, [0, 2, 4].map(i => parseInt(v.slice(i, i + 2), 16) / 255)]));
  rain(w, h, t, blown, way, r, much) { // near drops are longer, faster and out of focus; the wind drives them
    const lean = way * .06;
    for (let i = 0; i < 150; i++) { const a = r(), b = r(), d = .25 + .75 * r() ** 2, y = Air.frac(b + t * (.7 + d)) * 1.3 - .2, x = Air.frac(a + y * lean + blown * way * .02); this.stroke(x * w, y * h, (x + lean * .1 * d) * w, (y + .1 * d) * h, .5 + 1.3 * d, Air.Dyes.rain, (.1 + .2 * d) * much); }
  }
  snow(w, h, t, blown, way, r, much) {
    for (let i = 0; i < 130; i++) { const a = r(), b = r(), d = .3 + .7 * r(), e = r(), y = Air.frac(b + t * .05 * (.6 + d * 1.6)) * 1.06 - .03, x = Air.frac(a + Math.sin(t * (.6 + e) + i) * .012 + blown * way * .022 * d), big = .7 + d * d * 3.2 * (e > .9 ? 1.8 : 1); this.put(1, x * w, y * h, big, big, Air.Dyes.snow, (.2 + .4 * d * e) * much); }
  }
  /** Where something light is that falls and is blown along: x, y in parts of the screen. */
  falling(r, i, t, blown, way, speed) { const a = r(), b = r(), d = .35 + .65 * r(), e = r(); return { d, e, x: Air.frac(a + blown * way * (.018 + .03 * d) + Math.sin(t * (.7 + e) + i * 2) * .02) * 1.2 - .1, y: Air.frac(b + t * speed * (.5 + d) + Math.sin(t * (.9 + e * .6) + i) * .012) * 1.2 - .1 }; }
  petals(w, h, t, blown, way, r, much) {
    for (let i = 0; i < 30; i++) {
      const { d, e, x, y } = this.falling(r, i, t, blown, way, .035), big = (e > .9 ? 17 : 4 + 6 * d) * h / 648, tip = Math.cos(t * (1.2 + e * 1.4) + i * 3), turn = t * (.4 + e) * (i % 2 ? 1 : -1) + i;
      this.put(3, x * w, y * h, big, big * (.25 + .75 * Math.abs(tip)), tip > 0 ? Air.Dyes.petal : Air.Dyes.under, (e > .9 ? .28 : .5 + .35 * d) * Math.min(1, much), turn);
    }
  }
  leaves(w, h, t, blown, way, r, much) {
    if (!this.leaf.naturalWidth) return; const gl = this.gl;
    if (!this.dry) { // three colours of it, side by side
      const c = document.createElement('canvas'), q = c.getContext('2d'); c.width = 512; c.height = 128; ['sepia(.5) hue-rotate(18deg) brightness(.75)', 'sepia(.7) hue-rotate(8deg) saturate(1.4) brightness(.95)', 'brightness(.6) saturate(.8)'].forEach((f, i) => { q.filter = f; q.drawImage(this.leaf, i * 128 + 16, 16, 96, 96); });
      gl.bindTexture(gl.TEXTURE_2D, gl.createTexture()); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, c); gl.generateMipmap(gl.TEXTURE_2D); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); const more = gl.getExtension('EXT_texture_filter_anisotropic'); if (more) gl.texParameterf(gl.TEXTURE_2D, more.TEXTURE_MAX_ANISOTROPY_EXT, 4); this.dry = true; c.width = c.height = 1;
    }
    for (let i = 0; i < 15; i++) { const { d, e, x, y } = this.falling(r, i, t, blown, way, .05), big = (18 + 30 * d) * h / 648; this.put(6 + i % 3, x * w, y * h, big / 2 * (.25 + .75 * Math.abs(Math.cos(t * (1 + e) + i))), big / 2 * (.4 + .6 * Math.abs(Math.sin(t * (.8 + e) + i * 2))), Air.Dyes.rain, Math.min(1, much) * .95, t * (.5 + e) * (i % 2 ? 1 : -1) + i); }
  }
  embers(w, h, t, blown, way, r, much) {
    this.glows = true;
    for (let i = 0; i < 60; i++) { const a = r(), b = r(), d = r(), e = r(), up = Air.frac(b + t * (.08 + .14 * d)), x = .5 + (a - .5) * (.2 + .7 * up) + Math.sin(t * (1 + e * 2) + i) * .02 * up + way * up * up * .1, big = (6 + 15 * d) * (1 - .6 * up) * h / 648; this.put(0, x * w, (.85 - up * .95) * h, big, big, Air.Dyes.ember, (1 - up) * (.5 + .5 * Math.sin(t * (6 + 5 * e) + i)) * Math.min(1, much)); }
  }
  fireflies(w, h, t, blown, way, r, much, scene) {
    this.glows = true; const warm = scene.background === 'Lanterns';
    for (let i = 0; i < 24; i++) { const a = r(), b = r(), d = r(), e = r(), x = a + .05 * wave(t + i * 9, .31, .53, .87), y = (warm ? Air.frac(b - t * .012 * (1 + d)) : .5 + .48 * b) + .05 * wave(t + i * 5 + 50, .37, .61, .93), big = (4 + 12 * d * d) * (warm ? 1.7 : 1) * h / 648, lit = Math.max(0, Math.sin(t * (.7 + e) + i * 2.1)) ** 2; this.put(0, x * w, y * h, big, big, warm ? Air.Dyes.lantern : Air.Dyes.firefly, (warm ? .5 : lit) * much); }
  }
  motes(w, h, t, blown, way, r, much) { // dust and pollen in the light
    this.glows = true;
    for (let i = 0; i < 46; i++) { const a = r(), b = r(), d = r(), e = r(), x = Air.frac(a + blown * way * .008 * (.4 + d) + .015 * wave(t + i * 7, .4, .7, 1.1)), y = Air.frac(b - t * .006 * e + .02 * wave(t + i * 3, .3, .55, .8)), big = (1.4 + 5 * d ** 4) * h / 648; this.put(0, x * w, y * h, big, big, Air.Dyes.dust, (.16 + .3 * (1 - d) * (.5 + .5 * Math.sin(t * (.5 + e) + i))) * much); }
  }
  space(w, h, t, blown, way, r, much, scene, soul) { // dust that comes nearer, faster as a chorus opens; now and then a shooting star
    let far = t * .035; if (!soul.calm) for (const o of soul.opens) if (t > o) far += .55 * (1 - Math.exp(-(t - o) * 1.3)); const free = soul.breath(t).free; this.glows = true;
    for (let i = 0; i < 90; i++) { const a = r() * 6.2832, d = .12 + r() * 1.1, z = 1 - Air.frac(r() + far), k = .18 / (z + .12), x = .5 + Math.cos(a) * d * k * .9, y = .46 + Math.sin(a) * d * k * 1.4; if (x < 0 || x > 1 || y < 0 || y > 1) continue; const big = (.7 + 2.6 * (1 - z) ** 3) * h / 648, on = Math.min(1, (1 - z) * 3) * Math.min(1, z * 9) * .75 * Math.min(1, much); if (free > .05) { const k2 = .18 / (z + .12 + .16 * free); this.stroke((.5 + Math.cos(a) * d * k2 * .9) * w, (.46 + Math.sin(a) * d * k2 * 1.4) * h, x * w, y * h, big * .8, Air.Dyes.trail, on); } else this.put(0, x * w, y * h, big * 1.8, big * 1.8, Air.Dyes.space, on); }
    if (soul.calm) return; const n = Math.floor(t / 5.3), one = random(n * 7919 + 13), age = t - n * 5.3 - one() * 3, x0 = .1 + .8 * one(), y0 = .02 + .3 * one(), to = one() < .5 ? -1 : 1; if (age < 0 || age > .9) return; const p = age / .9, x = x0 + to * p * .34, y = y0 + p * .2, tail = .13 * Math.sin(p * 3.1416); this.stroke((x - to * tail) * w, (y - tail * .59) * h, x * w, y * h, 2 * h / 648, Air.Dyes.comet, Math.sin(p * 3.1416), 5);
  }
  lights(w, h, t, blown, way, r, much) { // far lights out of focus, breathing with the song
    this.glows = true;
    for (let i = 0; i < 16; i++) { const a = r(), b = r(), d = r(), e = r(), big = (12 + 34 * d) * h / 648, x = Air.frac(a + way * t * .004 * (1 + 2 * d)) * 1.1 - .05, y = .35 + .65 * b; this.put(1, x * w, y * h, big, big, Air.Dyes['lamp' + i % 3], (.05 + .08 * e) * (.6 + .4 * Math.sin(t * (.6 + e) + i)) * much); }
  }
  birds(w, h, t, blown, way, r, much, scene) { // a loose flock far away, that beats its wings and glides
    const n = 7 + Math.floor(r() * 6), y0 = .13 + .14 * r(), from = r() * .25, p = from + (t - scene.at) * .032, dark = .8 * Math.min(1, much + .3);
    for (let i = 0; i < n; i++) {
      const a = r(), b = r(), d = r(), row = Math.ceil(i / 2) * (i % 2 ? 1 : -1), x = p - Math.abs(row) * .021 - a * .018 + .006 * wave(t + i * 11, .5, .8, 1.3), y = y0 + row * .017 + b * .02 + .01 * wave(t + i * 4, .4, .75, 1.1) - .05 * Math.sin(p * 2.2), big = (6.5 + 3.5 * d) * h / 648, glide = smooth(clamp(Math.sin(t * .6 + i * 1.9) * 2 + .6)), beat = Math.sin(t * (13 + 3 * d) + i * 2) * glide + .3 * (1 - glide);
      this.put(4, (way > 0 ? x : 1 - x) * w, y * h, big + 1, big + 1, Air.Dyes.bird, dark, 0, big, -beat * big * .7);
    }
  }
}
