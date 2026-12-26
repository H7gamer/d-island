// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.
'use strict';

// What is behind the words: whole photos (tools/scenes/photos.py; Photos, in photos.js, lists them), moved slowly like
// a camera would. Many come in layers that move apart: the photo, the words, what stands in front of them, and something
// out of focus right before the camera. Then the drawn backgrounds, from one shader.

/** The photos. Each is coloured towards the song once, and then only moved, which costs next to nothing. */
class Pictures {
  constructor(back, front, air) {
    this.back = back; this.front = front; this.air = air; this.images = {}; this.ready = new Map(); this.shown = null; this.asked = new Map(); this.worker = new Worker('painter.js');
    this.worker.onmessage = e => { this.asked.get(e.data.id)?.(e.data); this.asked.delete(e.data.id); }; this.worker.onerror = e => send('error', 'painter: ' + e.message);
  }
  /** Fetches every picture of a montage, still packed; they're inside the exe. Unpacked, one takes 8 MB. */
  async load(montage, colors) {
    const turns = {}; this.files = new Map(); // a scene that comes back shows its next photo
    for (const s of montage.scenes) if (Photos[s.background]) { const sides = Photos[s.background], k = turns[s.background] = (turns[s.background] ?? s.seed) + 1; this.files.set(s, { file: `${s.background.toLowerCase()}_${k % sides.length}`, ...sides[k % sides.length] }); }
    await Promise.all([...new Set([...this.files.values()].flatMap(f => [f.file, ...f.near ? [f.file + '_near', f.file + '_fill'] : []]))].filter(f => !this.images[f]).map(async f => { this.images[f] = await (await fetch(f + '.webp')).blob(); }));
    this.clear(); this.montage = montage; this.colors = colors; this.one = montage.scenes.length > 0 && montage.scenes[0].seed % 3 === 0; // every third cut in one colour
  }
  later = new Map(); // pictures for the scene on screen
  clear() { for (const [s, picture] of this.later) if (this.files.has(s)) this.files.set(s, picture); this.later.clear(); this.back.textContent = this.front.textContent = ''; for (const s of [...this.ready.keys()]) this.drop(s); this.shown = this.now = null; }
  drop(scene) { const { layer, smear, near } = this.ready.get(scene); for (const c of [layer, smear, near]) if (c) { c.getContext('bitmaprenderer').transferFromImageBitmap(null); c.width = c.height = 1; } this.ready.delete(scene); } // at once, not when the browser gets to it
  /** Where a scene's photo has room for words: l, c or r. */
  side(scene) { return this.files?.get(scene)?.side; }
  /** How much of a box (parts of the screen) is behind what is near: as a whole, and where it's most. */
  covered(scene, x, y, w, h) {
    const near = this.files?.get(scene)?.near; if (!near) return [0, 0]; let sum = 0, most = 0, n = 0;
    const x1 = Math.max(0, Math.floor(x * 32)), x2 = Math.min(31, Math.ceil((x + w) * 32) - 1), y1 = Math.max(0, Math.floor(y * 18)), y2 = Math.min(17, Math.ceil((y + h) * 18) - 1);
    for (let i = x1; i <= x2; i++) { let c = 0; for (let j = y1; j <= y2; j++) c += near[j * 32 + i] / 9; c /= y2 - y1 + 1; sum += c; n++; most = Math.max(most, c); }
    return [sum / n, most];
  }
  /** Has a scene's photo painted, by the worker; true once it's there. Asked for ahead of the scene. */
  make(scene) {
    const photo = this.files.get(scene); if (!photo) return true;
    let made = this.ready.get(scene);
    if (!made) {
      for (const old of [...this.ready.keys()]) if (old !== this.shown) this.drop(old); // only this scene and the next
      this.ready.set(scene, made = {});
      const id = this.next = (this.next ?? 0) + 1, width = Math.round(Math.min(1920, innerWidth * devicePixelRatio * 1.05));
      made.done = new Promise(done => this.asked.set(id, ({ layer, smear, near }) => {
        const canvas = b => { const c = document.createElement('canvas'); c.width = b.width; c.height = b.height; c.getContext('bitmaprenderer').transferFromImageBitmap(b); return c; };
        if (this.ready.get(scene) !== made) { layer.close(); smear.close(); near?.close(); } // no longer wanted
        else { made.layer = canvas(layer); made.smear = canvas(smear); if (near) made.near = canvas(near); }
        done();
      }));
      this.worker.postMessage({ id, blob: this.images[photo.file], near: photo.near && this.images[photo.file + '_near'], fill: photo.near && this.images[photo.file + '_fill'], width, height: Math.round(width * 9 / 16), side: photo.side, tint: this.colors.hot, one: this.one });
    }
    return !!made.layer;
  }
  /** A picture made for this song takes the photo's place, unless the scene is on screen: then from its next time. */
  async still({ at, file, side }) {
    const montage = this.montage, scene = montage?.scenes.find(s => Math.abs(s.at - at) < .001 && this.files.has(s)); if (!scene) return;
    if (!this.images[file]) { const answer = await fetch('ai/' + file); if (!answer.ok) return; const blob = await answer.blob(); (await createImageBitmap(blob)).close(); this.images[file] = blob; } // throws if it's broken
    if (montage !== this.montage) return; // another song came meanwhile
    if (scene === this.shown) { this.later.set(scene, { file, side }); return; } // its words are still placed around the photo
    this.files.set(scene, { file, side }); if (this.ready.has(scene)) this.drop(scene);
  }
  until(scene) { const list = this.montage.scenes, next = list[list.indexOf(scene) + 1]; return next ? next.at : scene.at + 16; }
  show(scene) {
    if (this.shown === scene || !this.make(scene)) return; // after a jump, the last picture stays for a moment
    const old = this.shown; this.back.textContent = this.front.textContent = ''; this.shown = scene; if (old && this.ready.has(old)) this.drop(old); if (this.later.has(old)) { this.files.set(old, this.later.get(old)); this.later.delete(old); } if (!this.files.has(scene)) { this.now = null; return; }
    const { layer, smear } = this.now = this.ready.get(scene), r = random(scene.seed); layer.className = 'layer'; smear.className = 'smear'; this.back.append(layer);
    this.lit = { Fire: 'radial-gradient(55vw 60vh at 50% 82%,#ff7a2050,#ff7a2000)', Stage: `radial-gradient(90vw 80vh at 50% 100%,${this.colors.hot}60,${this.colors.hot}00)` }[scene.background];
    if (this.lit) { this.glow ??= Object.assign(document.createElement('div'), { className: 'glow' }); this.glow.style.background = this.lit; this.back.append(this.glow); }
    this.back.append(smear); this.way = r() < .5 ? -1 : 1; this.closer = r() < .6;
    if (this.now.near) { this.now.near.className = 'near'; this.front.append(this.now.near); }
    this.close(scene, r);
  }
  /** Something out of focus in a corner, right before the camera: at the side of the words, below them; leaves hang on the other side. */
  close(scene, r) {
    const { close, side } = this.files.get(scene); this.ahead = null; if (!close) return;
    const e = this.ahead = new Image(), words = side === 'c' ? r() < .5 : side === 'l', left = close === 'flower' ? words : !words; // a flower below the words, the rest across from them
    e.className = 'close'; e.src = `close_${close}.webp`; e.down = close !== 'leaves'; e.flip = left && close !== 'flower' && close !== 'hands' ? -1 : 1; // cut at their right edge, so that goes off the screen
    e.style.cssText = close === 'hands' ? 'left:-8vw;width:116vw;bottom:-36vh' : `${left ? 'left' : 'right'}:` + { leaves: '-9vw;top:-9vh;width:46vw', pine: '-7vw;bottom:-12vh;width:32vw', flower: '-3vw;bottom:-20vh;width:22vw' }[close];
    e.style.filter = `brightness(${close === 'flower' ? .7 : .55})`; this.front.append(e);
  }
  /** 0: sharp, 1: only the smear, for a fast pan. */
  rush(much) { this.front.style.opacity = 1 - much; const s = this.now?.smear; if (s) { s.style.opacity = much; s.style.visibility = much ? 'visible' : 'hidden'; } }
  /** A slow push in or out with a little drift: a still, filmed. */
  move(scene, t, level, calm) {
    if (!this.now || this.shown !== scene) return;
    const length = Math.max(8, this.until(scene) - scene.at), p = clamp((t - scene.at) / length), much = Math.min(1, length / 12) * (calm ? .35 : 1), near = this.closer ? p : 1 - p;
    // In layers, each moves more the nearer it is, and they come up from below one after the other.
    const deep = !!this.now.near, x = (p - .5) * this.way * much, come = calm ? 0 : Math.pow(1 - clamp((t - scene.at) / 1.4), 3);
    this.now.layer.style.transform = `translate(${(x * (deep ? .7 : 1.6)).toFixed(3)}vw,0) scale(${(1.03 + (deep ? .035 : .07) * much * near + level * .008).toFixed(4)})`;
    if (deep) this.now.near.style.transform = `translate(${(x * 1.3).toFixed(3)}vw,${(come * 5).toFixed(3)}vh) scale(${(1.032 + .06 * much * near + level * .012).toFixed(4)})`;
    if (this.ahead) { const e = this.ahead, sway = calm ? 0 : Math.sin(t * .9 + scene.seed % 7) * .5; e.style.transform = `translate(${(x * 7 + sway).toFixed(3)}vw,${((e.down ? 1 : -1) * come * 16 + sway * .4).toFixed(3)}vh) scale(${(e.flip * (1 + .16 * much * near)).toFixed(4)},${(1 + .16 * much * near + level * .03).toFixed(4)})`; }
    if (scene.background === 'Fire') this.glow.style.opacity = .5 + .25 * Math.sin(t * 7.3) * Math.sin(t * 3.1) + .15 * Math.sin(t * 12.7); else if (this.lit) this.glow.style.opacity = calm ? .1 : level * .6;
  }
  /** Falling snow and rain; each flake's place follows from the time alone. */
  breathe(scene, t, calm) {
    const c = this.air, rain = scene.background === 'Rain' || scene.background === 'Umbrella', on = rain || scene.background === 'Snow'; c.style.visibility = on ? 'visible' : 'hidden'; if (!on) return;
    const w = Math.round(innerWidth * .6), h = Math.round(innerHeight * .6), g = c.getContext('2d'); if (c.width !== w || c.height !== h) { c.width = w; c.height = h; } else g.clearRect(0, 0, w, h);
    const frac = x => x - Math.floor(x), r = random(scene.seed ^ 77), time = calm ? t * .6 : t;
    if (rain) { // near drops are longer, faster and out of focus
      g.lineCap = 'round';
      for (let i = 0; i < 150; i++) { const a = r(), b = r(), d = .25 + .75 * r() ** 2, y = frac(b + time * (.7 + d)) * 1.3 - .2, x = frac(a - y * .05); g.strokeStyle = `rgba(215,228,245,${(.1 + .2 * d) * (calm ? .7 : 1)})`; g.lineWidth = .5 + 1.3 * d; g.beginPath(); g.moveTo(x * w, y * h); g.lineTo((x - .006 * d) * w, (y + .1 * d) * h); g.stroke(); }
      return;
    }
    for (let i = 0; i < 130; i++) {
      const a = r(), b = r(), d = .3 + .7 * r(), e = r(), y = frac(b + time * .05 * (.6 + d * 1.6)) * 1.06 - .03, x = frac(a + Math.sin(time * (.6 + e) + i) * .012 + time * .006 * d);
      g.fillStyle = `rgba(235,240,250,${.2 + .4 * d * e})`; g.beginPath(); g.arc(x * w, y * h, .7 + d * d * 3.2 * (e > .9 ? 1.8 : 1), 0, 7); g.fill();
    }
  }
}

const Backgrounds = ['Haze', 'Contours', 'Rays', 'Rings', 'Planes'];

const shader = `
precision highp float;
uniform vec2 size; uniform float time, seed, level, calm;
uniform vec3 ink, hot, second;
float hash(vec2 p){ p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p){ vec2 i = floor(p), f = fract(p); f = f * f * (3. - 2. * f);
  return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
float fbm(vec2 p){ float v = 0., a = .5; for (int i = 0; i < 4; i++) { v += a * noise(p); p = mat2(1.6, 1.2, -1.2, 1.6) * p; a *= .5; } return v; }
vec3 light(vec3 c, float l){ return c * l / max(dot(c, vec3(.2126, .7152, .0722)), .02); } // the same hue, this bright
vec3 cap(vec3 c, float l){ float y = dot(c, vec3(.2126, .7152, .0722)); return y > l ? c * l / y : c; }
void main(){
  vec2 uv = gl_FragCoord.xy / size, p = vec2(uv.x * size.x / size.y, uv.y), m = (gl_FragCoord.xy * 2. - size) / size.y;
  float t = time * mix(1., .4, calm); vec3 c = ink;
  if (kind == 0) { float f = fbm(m * .9 + vec2(t * .05, seed) + 1.4 * fbm(m * 1.1 - t * .04 + seed)); c = mix(ink, light(hot, .1), smoothstep(.35, .8, f)); c = mix(c, light(second, .08), smoothstep(.5, .9, fbm(m + 9. + seed - t * .03))); }
  else if (kind == 1) { float f = fbm(m * .8 + seed + t * .02) * 14. + t * .12, d = abs(fract(f) - .5) / 14.; float w = smoothstep(.0045, .0015, d * 1.2 / (.35 + fwidthless(f))); c = ink + light(second, .012); c = mix(c, light(mix(hot, second, step(.5, fract(floor(f) * .5))), .16), w); }
  else if (kind == 2) { float a = atan(m.y + .25, m.x) / 6.28318 * 18. + t * .28; float r = smoothstep(.48, .52, abs(fract(a) - .5) * 2.); c = mix(light(hot, .035), light(hot, .11), r) * (1. - .35 * length(m) + level * .25); }
  else if (kind == 3) { float r = length(m) + .02 * sin(atan(m.y, m.x) * 3. + t); float f = fract(r * 2.4 - t * .22 - level * .08); c = mix(light(second, .02), light(hot, .12), smoothstep(.0, .02, f) * smoothstep(.34, .32, f)); c *= smoothstep(.05, .7, r); }
  else { float a = seed * 1.7 + t * .06; float d = dot(m, vec2(cos(a), sin(a))); c = d > .25 * sin(t * .35 + seed) ? light(hot, .11) : light(second, .05); c = mix(c, ink, step(.85, d)); }
  c *= 1. - .22 * dot(uv - .5, uv - .5) * 2.;
  c = pow(clamp(c, 0., 1.), vec3(1. / 2.2)); c += (hash(gl_FragCoord.xy) - .5) / 255.; // no bands in the slow gradients
  gl_FragColor = vec4(c, 1);
}`.replace('(.35 + fwidthless(f))', '.6');

class Scenery {
  constructor(canvas) {
    this.canvas = canvas; this.programs = {};
    const gl = this.gl = canvas.getContext('webgl', { alpha: false, antialias: false, powerPreference: 'low-power' });
    if (!gl) return; // no graphics: the words play on the plain dark colour
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
  }
  // One program per background: together they take the graphics driver seconds to compile.
  program(kind) {
    if (this.programs[kind]) return this.programs[kind];
    const gl = this.gl, make = (type, source) => { const s = gl.createShader(type); gl.shaderSource(s, source); gl.compileShader(s); return s; };
    const id = gl.createProgram(), pixel = make(gl.FRAGMENT_SHADER, `#define kind ${kind}\n${shader}`);
    gl.attachShader(id, make(gl.VERTEX_SHADER, 'attribute vec2 p; void main(){ gl_Position = vec4(p, 0, 1); }')); gl.attachShader(id, pixel);
    gl.bindAttribLocation(id, 0, 'p'); gl.linkProgram(id);
    if (!gl.getProgramParameter(id, gl.LINK_STATUS)) throw new Error(Backgrounds[kind] + ': ' + (gl.getShaderInfoLog(pixel) || gl.getProgramInfoLog(id)));
    const at = {}; for (const n of ['size', 'time', 'seed', 'level', 'calm', 'ink', 'hot', 'second']) at[n] = gl.getUniformLocation(id, n);
    return this.programs[kind] = { id, at };
  }
  prepare(scenes) { if (this.gl) for (const s of scenes) { const k = Backgrounds.indexOf(s.background); if (k >= 0) this.program(k); } }
  colors(c, calm) { this.calm = calm ? 1 : 0; this.rgb = {}; for (const n of ['ink', 'hot', 'second']) this.rgb[n] = [1, 3, 5].map(i => Math.pow(parseInt(c[n].slice(i, i + 2), 16) / 255, 2.2)); }
  draw(scene, time, level, scale) {
    if (!this.gl) return; const kind = Backgrounds.indexOf(scene.background), gl = this.gl;
    const hidden = kind < 0; this.canvas.style.visibility = hidden ? 'hidden' : 'visible'; if (hidden) return;
    const w = Math.round(innerWidth * devicePixelRatio * scale), h = Math.round(innerHeight * devicePixelRatio * scale);
    if (this.canvas.width !== w || this.canvas.height !== h) { this.canvas.width = w; this.canvas.height = h; gl.viewport(0, 0, w, h); }
    const { id, at } = this.program(kind); gl.useProgram(id); gl.uniform2f(at.size, w, h); gl.uniform1f(at.calm, this.calm);
    for (const n of ['ink', 'hot', 'second']) gl.uniform3fv(at[n], this.rgb[n]);
    gl.uniform1f(at.seed, scene.seed % 97); gl.uniform1f(at.time, time); gl.uniform1f(at.level, level); gl.drawArrays(gl.TRIANGLES, 0, 3);
  }
}
