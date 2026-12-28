// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// What is behind the words: whole photos (tools/scenes/photos.py; Photos, in photos.js, lists them), moved slowly like
// a camera would, with their own clouds, water and leaves moving in them (tools/scenes/motion.py says where). Many come in layers that move apart: the photo, the words, what stands in front of them, and something
// out of focus right before the camera. Then the drawn backgrounds, from one shader.

const moving = `
precision highp float;
uniform sampler2D photo, map, oldPhoto, oldMap, grain, beams, oldBeams; uniform vec2 size; uniform float time, blown, way, much, mixed, strong, free;
uniform vec2 info, oldInfo; // where the water begins; 1: what sways is fire
uniform vec3 hot, sun, oldSun; // where the beams come from, and how strong
uniform vec4 mist, oldMist; // its colour, and how much
uniform vec4 duo; uniform float gain, oldGain, twinkle; // everything in one colour, and how much; what makes the photo's lights white; stars glitter
float noise(vec2 p){ vec2 i = floor(p), f = p - i; f = f * f * (3. - 2. * f); return texture2D(grain, (mod(i, 64.) + f + .5) / 64.).r; } // from a small picture: working it out took a third more of the GPU
vec3 moved(sampler2D photo, sampler2D map, vec2 uv, vec2 info, vec3 sun){
  vec3 m = texture2D(map, uv).rgb * much; if (m.r + m.g + m.b < .02) return texture2D(photo, uv).rgb;
  vec2 d = vec2(0); float shine = 1.;
  if (m.b > .01) {
    if (info.y > .5) { d += m.b * vec2(noise(uv * vec2(16., 7.) + vec2(0., time * 2.6)) - .5, (noise(uv * vec2(20., 8.) + vec2(5., time * 3.4)) - .5) * 1.6) * .022; shine += m.b * .35 * (noise(vec2(time * 5., 3.)) - .5); }
    else { float slow = noise(uv * vec2(4., 3.) - vec2(blown * .45 * way, 0.)) - .5, fast = noise(uv * vec2(15., 12.) - vec2(blown * 1.2 * way, time * .2)) - .5; d += m.b * vec2(slow * .017 + fast * .0045, slow * .004 + fast * .003); }
  }
  if (m.g > .01) { // flat water: the farther away, the closer together the waves
    float near = clamp((uv.y - info.x) / (1.02 - info.x), 0., 1.), far = 7. / (near + .16), n = noise(vec2(uv.x * 7. + time * .12 * way, far * 1.5));
    d += m.g * vec2(.35, 1.) * (.0009 + .0052 * near) * (sin(far * 3.2 + time * 1.9 + n * 5.) + .6 * sin(far * 5.1 + time * 2.7 - n * 7.));
    if (sun.z > .01) shine += m.g * 2.2 * smoothstep(.74, .92, noise(vec2(uv.x * 88. + n * 4., far * 11. - time * 1.7))) * smoothstep(.34, .0, abs(uv.x - sun.x)); // the sun glitters on the waves below it
    shine += m.g * .5 * (noise(vec2(uv.x * 46. + n * 3., far * 7. + time * 1.5)) - .46) * smoothstep(.12, .5, texture2D(photo, uv).g);
  }
  vec3 c = texture2D(photo, uv + d).rgb;
  if (m.r > .01) { // two copies that take turns, so it can go on for ever
    vec2 v = vec2(-way * (.5 + .8 * (1. - uv.y)), .12 * (uv.x - .5)) * .042 * m.r; float p = fract(blown / 15. + noise(uv * 2.5) * .35), q = fract(p + .5);
    c = mix(texture2D(photo, uv + d + v * (p - .5)).rgb, texture2D(photo, uv + d + v * (q - .5)).rgb, abs(2. * p - 1.));
  }
  return c * shine;
}
/** Mist between the camera and the view: clouds that come nearer and pass by, two layers taking turns so it can go on for ever. */
vec3 misty(vec3 c, vec2 uv, vec4 mist){
  if (mist.a < .01) return c; vec2 from = uv - vec2(.5, .46); float all = 0.;
  for (int i = 0; i < 2; i++) {
    float p = fract(blown / 26. + float(i) * .5), near = mix(1.5, .5, p); vec2 q = from * vec2(1.78, 1.25) * near * 3. + vec2(blown * .035 * way + float(i) * 23., float(i) * 11.);
    float n = noise(q) * .56 + noise(q * 2.1 + 7.) * .27 + noise(q * 4.3 + 3.) * .12 + noise(q * 8.7 + 5.) * .05; all += smoothstep(.26, 1., n) * sin(p * 3.1416);
  }
  return mix(c, mist.rgb * (.9 + .5 * strong), .6 * (1. - exp(-1.5 * all * mist.a * (.45 + .55 * smoothstep(.12, .75, uv.y))))); // thinner in the sky, where the words are; never a hard limit, which leaves flat patches with edges
}
vec3 beam(sampler2D beams, vec2 uv, vec3 sun){ // light in the air: it flickers slowly around its source, as if clouds or leaves passed before it
  if (sun.z < .01) return vec3(0); vec2 d = (uv - sun.xy) * vec2(1.78, 1.); vec2 a = d / max(length(d), .001); // not the angle, which jumps at one side
  float gaps = .35 + 1.3 * noise(a * 7. + vec2(40., 20. + blown * .07)) * noise(a * 3.1 + vec2(9. - blown * .05, 13.)) * 2.; return texture2D(beams, uv).rgb * mix(1., gaps, smoothstep(.03, .22, length(d))) * sun.z * (1. - .75 * smoothstep(0., .18, d.y));
}
void main(){
  vec2 uv = vec2(gl_FragCoord.x / size.x, 1. - gl_FragCoord.y / size.y); vec3 c = moved(photo, map, uv, info, sun);
  if (free > .03) { vec2 d = (vec2(.5, .44) - uv) * .085 * free; for (int i = 1; i < 6; i++) c += texture2D(photo, uv + d * float(i) / 5.).rgb; c /= 6.; } // rushing forward: everything streaks outwards
  c = misty(c, uv, mist);
  if (mixed < 1.) { float l = dot(c, vec3(.3, .6, .1)); c = mix(misty(moved(oldPhoto, oldMap, uv, oldInfo, oldSun), uv, oldMist), c, smoothstep(0., 1., clamp(mixed * 1.7 - .7 * (1. - l), 0., 1.))); } // light comes through first
  if (twinkle > .01 && free <= .03) { vec2 e = vec2(.0042, .0075); vec3 around = (texture2D(photo, uv + e).rgb + texture2D(photo, uv - e).rgb + texture2D(photo, uv + vec2(e.x, -e.y)).rgb + texture2D(photo, uv + vec2(-e.x, e.y)).rgb) * .25; float star = smoothstep(.1, .34, dot(texture2D(photo, uv).rgb - around, vec3(.3, .59, .11))) * smoothstep(.75, 1., mixed); c *= 1. + twinkle * star * (noise(uv * vec2(60., 34.) + vec2(time * 1.1, -time * .8)) - .42) * 1.9; } // only what is small and bright, in the photo itself: over whole areas it showed as blocks, and compared with a picture that has moved or is still melting in, whole areas counted as stars
  float l = dot(c, vec3(.3, .59, .11)); if (duo.a > .01) { float k = clamp(l * mix(oldGain, gain, mixed) * (.9 + .2 * strong), 0., 1.); k = smoothstep(.06, .95, k); c = mix(c, mix(duo.rgb * 1.5 * k, vec3(1), .75 * smoothstep(.6, 1.15, k)), duo.a); gl_FragColor = vec4(c + (texture2D(grain, gl_FragCoord.xy / 64.).r - .5) / 60., 1); return; }
  c = mix(vec3(l), c, .62 + .34 * strong) * (.82 + .2 * strong + .24 * free); // quieter parts are paler and darker
  vec3 air = beam(beams, uv, sun); float still = mixed < 1. ? smoothstep(0., 1., mixed) : 1.; if (mixed < 1.) air = mix(beam(oldBeams, uv, oldSun), air, still);
  c += air * (1. - .6 * c) * (.2 + .3 * strong + .4 * free);
  c = mix(c, c * (vec3(.9, .98, 1.12) + .1 * (hot - .5)), (1. - smoothstep(0., .45, l)) * .55) * mix(vec3(1), vec3(1.05, 1.01, .94), smoothstep(.35, .9, l) * (.3 + .7 * strong)); // graded: cool shadows, warm lights
  c += hot * (.05 * strong + .12 * free) * l * smoothstep(1.1, .1, length((uv - vec2(.5, .35)) * vec2(1.2, 1.)));
  gl_FragColor = vec4(c + (texture2D(grain, gl_FragCoord.xy / 64.).r - .5) / 255., 1);
}`;

/** How much mist hangs in a scene: smoke at a concert, dust in the desert, none in a room. */
const Mist = { Clouds: .9, Mountains: .85, Forest: .8, Sea: .5, Boat: .55, Ship: .6, Road: .6, Field: .45, Tree: .5, Autumn: .5, Birds: .5, Balloon: .5, Plane: .8, Rain: .5, Snow: .6, Night: .4, Moon: .55, City: .4, Desert: .5, Person: .5, Stage: .7, Dancers: .55, Train: .5, House: .4, Couple: .3 };

/** Draws a photo with what moves in it, and one photo melting into the next. */
class Living {
  constructor() {
    const c = this.canvas = document.createElement('canvas'); c.className = 'layer'; const gl = this.gl = c.getContext('webgl', { alpha: false, antialias: false, depth: false, powerPreference: 'low-power' }); if (!gl) return;
    c.addEventListener('webglcontextlost', e => e.preventDefault()); this.begin(); // Windows takes it away when the graphics driver restarts, and then gives it back empty
  }
  begin() {
    const gl = this.gl;
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    const make = (type, source) => { const s = gl.createShader(type); gl.shaderSource(s, source); gl.compileShader(s); return s; }, id = gl.createProgram(), pixel = make(gl.FRAGMENT_SHADER, moving);
    gl.attachShader(id, make(gl.VERTEX_SHADER, 'attribute vec2 p; void main(){ gl_Position = vec4(p, 0, 1); }')); gl.attachShader(id, pixel); gl.bindAttribLocation(id, 0, 'p'); gl.linkProgram(id);
    if (!gl.getProgramParameter(id, gl.LINK_STATUS)) throw new Error('moving: ' + (gl.getShaderInfoLog(pixel) || gl.getProgramInfoLog(id)));
    gl.useProgram(id); this.at = {}; for (const n of ['size', 'time', 'blown', 'way', 'much', 'mixed', 'strong', 'free', 'info', 'oldInfo', 'hot', 'sun', 'oldSun', 'mist', 'oldMist', 'duo', 'gain', 'oldGain', 'twinkle']) this.at[n] = gl.getUniformLocation(id, n);
    ['photo', 'map', 'oldPhoto', 'oldMap', 'grain', 'beams', 'oldBeams'].forEach((n, i) => gl.uniform1i(gl.getUniformLocation(id, n), i)); this.still = this.texture(new ImageData(1, 1));
    const r = random(7), grain = this.texture(new ImageData(new Uint8ClampedArray(64 * 64 * 4).map(() => r() * 256), 64)); gl.activeTexture(gl.TEXTURE4); gl.bindTexture(gl.TEXTURE_2D, grain); for (const k of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, k, gl.REPEAT);
  }
  texture(image) {
    const gl = this.gl, t = gl.createTexture(); gl.activeTexture(gl.TEXTURE7); gl.bindTexture(gl.TEXTURE_2D, t); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB, gl.RGB, gl.UNSIGNED_BYTE, image); image.close?.();
    for (const [k, v] of [[gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE], [gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR]]) gl.texParameteri(gl.TEXTURE_2D, k, v); return t;
  }
  free({ photo, map, beams }) { for (const t of [photo, map, beams?.image]) if (t) this.gl.deleteTexture(t); }
  draw(now, old, mixed, { t, soul, hot, scale, duo, twinkle }) {
    const { gl, at, canvas } = this, w = Math.round(now.width * scale), h = Math.round(now.height * scale); if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; gl.viewport(0, 0, w, h); }
    [now.photo, now.map ?? this.still, (old ?? now).photo, (old ?? now).map ?? this.still, null, now.beams?.image ?? this.still, (old ?? now).beams?.image ?? this.still].forEach((x, i) => { if (!x) return; gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(gl.TEXTURE_2D, x); });
    gl.uniform2f(at.size, w, h); gl.uniform1f(at.time, t % 1000); gl.uniform1f(at.blown, soul.blown(t) % 1500); gl.uniform1f(at.way, soul.way); gl.uniform1f(at.much, soul.calm ? .4 : 1); gl.uniform1f(at.mixed, old ? mixed : 1); gl.uniform1f(at.strong, soul.strength(t)); gl.uniform1f(at.free, soul.breath(t).free);
    gl.uniform2f(at.info, now.shore, now.fire); gl.uniform2f(at.oldInfo, (old ?? now).shore, (old ?? now).fire); gl.uniform3fv(at.hot, hot); for (const [to, b] of [[at.sun, now.beams], [at.oldSun, (old ?? now).beams]]) gl.uniform3f(to, b?.x ?? 0, b?.y ?? 0, b ? 1 : 0); for (const [to, m] of [[at.mist, now.mist], [at.oldMist, (old ?? now).mist]]) gl.uniform4f(to, ...m.slice(0, 3), soul.calm ? 0 : m[3]); gl.uniform4f(at.duo, ...duo ?? [0, 0, 0, 0]); for (const [to, m] of [[at.gain, now.mist], [at.oldGain, (old ?? now).mist]]) gl.uniform1f(to, .68 / Math.max(.12, m[0], m[1], m[2])); gl.uniform1f(at.twinkle, twinkle ? soul.calm ? .4 : 1 : 0); gl.drawArrays(gl.TRIANGLES, 0, 3);
  }
}

/** A photo's motion map: built in, or its own file in a pack. */
const mapOf = photo => typeof photo.move === 'string' ? photo.move : photo.file + '_move';

/** The photos. Each is coloured towards the song once, and then only moved, which costs next to nothing. */
class Pictures {
  constructor(back, front, air) {
    this.back = back; this.front = front; this.air = air; this.images = {}; this.ready = new Map(); this.shown = null; this.asked = new Map(); this.worker = new Worker('painter.js'); this.living = new Living(); // without WebGL, the photos stand still
    this.living.canvas.addEventListener('webglcontextrestored', () => { if (this.files) this.clear(); this.living.begin(); });
    this.worker.onmessage = e => { this.asked.get(e.data.id)?.(e.data); this.asked.delete(e.data.id); }; this.worker.onerror = e => send('error', 'painter: ' + e.message);
  }
  /** Asks the worker for something of its own. */
  ask(what) { return new Promise(done => { const id = 'own' + (this.count = (this.count ?? 0) + 1); this.asked.set(id, done); this.worker.postMessage({ id, ...what }); }); }
  /** Fetches every picture of a montage, still packed; they're inside the exe. Unpacked, one takes 8 MB. */
  async load(montage, colors) {
    const turns = {}, built = new Map(), files = new Map(), turn = this.turn = (this.turn ?? 0) + 1; // until all is there, the last song keeps its own. A scene that comes back shows its next photo
    for (const s of montage.scenes) if (Photos[s.background]) { const sides = Photos[s.background], k = World[montage.style] ? s.seed : turns[s.background] = (turns[s.background] ?? s.seed) + 1, one = sides[k % sides.length]; built.set(s, { file: one.name ?? `${s.background.toLowerCase()}_${k % sides.length}`, ...one }); const pack = f => 'pack/' + f.split('/').map(encodeURIComponent).join('/'); files.set(s, s.photo ? { file: pack(s.photo.file), side: s.photo.side, move: s.photo.move && pack(s.photo.move), dull: !s.photo.sunny } : built.get(s)); }
    const get = async files => Promise.all([...new Set([...files].flatMap(f => [f.file, ...f.near ? [f.file + '_near', f.file + '_fill'] : [], ...f.move ? [mapOf(f)] : []]))].filter(f => !this.images[f]).map(async f => { const answer = await fetch(f.startsWith('pack/') ? f : f + '.webp'); if (answer.ok) this.images[f] = await answer.blob(); else send('error', 'missing: ' + f); }));
    await get(files.values()); if (turn !== this.turn) return; const gone = [...files].filter(([, f]) => f.file.startsWith('pack/') && !this.images[f.file]); for (const [s] of gone) files.set(s, built.get(s)); if (gone.length) await get(files.values()); if (turn !== this.turn) return; // the pack was taken away
    for (const f of Object.keys(this.images)) if (f.startsWith('pack/') && ![...files.values()].some(x => x.file === f || x.move === f)) delete this.images[f]; // another song's
    this.files = files; for (const f of files.values()) { if (!this.images[f.file + '_near'] || !this.images[f.file + '_fill']) delete f.near; if (f.move && !this.images[mapOf(f)]) delete f.move; }
    this.clear(); this.montage = montage; this.colors = colors; this.one = montage.scenes.length > 0 && montage.scenes[0].seed % 3 === 0 && !colors.plain && !World[montage.style]; // every third cut in one colour, if the song has one
  }
  later = new Map(); // pictures for the scene on screen
  clear() { for (const [s, picture] of this.later) if (this.files.has(s)) this.files.set(s, picture); this.later.clear(); this.back.textContent = this.front.textContent = ''; for (const s of [...this.ready.keys()]) this.drop(s); this.shown = this.now = this.old = null; }
  drop(scene) { const { layer, smear, near, live } = this.ready.get(scene); if (live) this.living.free(live); if (this.old?.scene === scene) { this.old.made.near?.remove(); this.old = null; } for (const c of [layer, smear, near]) if (c) { c.getContext('bitmaprenderer').transferFromImageBitmap(null); c.width = c.height = 1; } this.ready.delete(scene); } // at once, not when the browser gets to it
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
      for (const old of [...this.ready.keys()]) if (old !== this.shown && old !== this.old?.scene) this.drop(old); // only this scene and the next
      this.ready.set(scene, made = {});
      const id = this.next = (this.next ?? 0) + 1, width = Math.round(Math.min(1920, innerWidth * devicePixelRatio * 1.05));
      made.done = new Promise(done => this.asked.set(id, ({ layer, smear, near, map, shore, beams, air, error }) => {
        if (error) { send('error', `${photo.file}: ${error}`); if (this.files.get(scene) === photo) this.files.delete(scene); this.ready.delete(scene); return done(); } // the words go on without it
        const canvas = b => { const c = document.createElement('canvas'); c.width = b.width; c.height = b.height; c.getContext('bitmaprenderer').transferFromImageBitmap(b); return c; };
        if (this.ready.get(scene) !== made) { layer.close(); smear.close(); near?.close(); map?.close(); beams?.image.close(); } // no longer wanted
        else { if (this.living.gl) made.live = { width: layer.width, height: layer.height, photo: this.living.texture(layer), map: map && this.living.texture(map), beams: beams && { ...beams, image: this.living.texture(beams.image) }, shore, fire: scene.background === 'Fire' ? 1 : 0, mist: [...air, (Mist[scene.background] ?? 0) * (near ? .6 : 1)] }; else made.layer = canvas(layer); made.smear = canvas(smear); if (near) made.near = canvas(near); }
        done();
      }));
      this.worker.postMessage({ id, blob: this.images[photo.file], near: photo.near && this.images[photo.file + '_near'], fill: photo.near && this.images[photo.file + '_fill'], move: photo.move && this.images[mapOf(photo)], width, height: Math.round(width * 9 / 16), side: photo.side, sunny: !photo.dull && !(World[this.montage.style] && scene.background !== 'Earth') && !['Butterflies', 'Blossom', 'Rain', 'Umbrella', 'Snow', 'Room', 'Lanterns', 'Fire'].includes(scene.background), tint: this.colors.hot, one: this.one });
    }
    return !!made.smear;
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
  /** soft: the last photo melts into this one instead of a cut. */
  show(scene, soft) {
    if (this.shown === scene || !this.make(scene)) return; // after a jump, the last picture stays for a moment
    const old = this.shown, before = old && this.ready.get(old); if (this.old) this.drop(this.old.scene); this.back.textContent = this.front.textContent = ''; this.shown = scene;
    if (soft && before?.live && this.files.has(scene)) { this.old = { scene: old, made: before, way: this.way, closer: this.closer }; if (before.near) this.front.append(before.near); } else if (before) this.drop(old);
    if (this.later.has(old)) { this.files.set(old, this.later.get(old)); this.later.delete(old); } if (!this.files.has(scene)) { this.now = null; return; }
    const { smear, live } = this.now = this.ready.get(scene), layer = this.now.layer ??= this.living.canvas, r = random(scene.seed); if (live) this.now.layer = null; this.layer = layer; layer.className = 'layer'; smear.className = 'smear'; this.back.append(layer);
    this.lit = { Fire: 'radial-gradient(55vw 60vh at 50% 82%,#ff7a2050,#ff7a2000)', Stage: `radial-gradient(90vw 80vh at 50% 100%,${this.colors.hot}60,${this.colors.hot}00)` }[scene.background];
    if (this.lit) { this.glow ??= Object.assign(document.createElement('div'), { className: 'glow' }); this.glow.style.background = this.lit; this.back.append(this.glow); }
    this.back.append(smear); this.way = r() < .5 ? -1 : 1; this.closer = r() < .6;
    if (this.now.near) { this.now.near.className = 'near'; this.front.append(this.now.near); }
    this.close(scene, r);
  }
  /** What moves in the photo; soul: how strong the song is, and the wind. */
  live(scene, t, soul, scale, world) {
    if (!this.now?.live || this.shown !== scene) return; const mixed = this.old ? part(t, scene.at, 1.5) : 1; if (this.old && (mixed >= 1 || t < scene.at)) this.drop(this.old.scene);
    if (this.old?.made.near) this.old.made.near.style.opacity = 1 - smooth(mixed); if (this.now.near) this.now.near.style.opacity = smooth(this.old ? part(mixed, .1, .7) : 1);
    this.hot ??= {}; const hot = this.hot[this.colors.hot] ??= [1, 3, 5].map(i => parseInt(this.colors.hot.slice(i, i + 2), 16) / 255); this.living.draw(this.now.live, this.old?.made.live, mixed, { t, soul, hot, scale, ...world });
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
  /** Where the slow camera of a scene is. */
  pose(scene, t, way, closer, deep, calm) {
    const length = Math.max(8, this.until(scene) - scene.at), p = Math.min(1.3, Math.max(0, (t - scene.at) / length)), much = Math.min(1, length / 12) * (calm ? .35 : 1), near = closer ? p : 1 - p, x = (p - .5) * way * much;
    return { much, near, x, shift: x * (deep ? 1.2 : 2.6), scale: 1.045 + (deep ? .06 : .13) * much * near };
  }
  /** A slow push in or out with a little drift: a still, filmed. */
  move(scene, t, level, calm) {
    if (!this.now || this.shown !== scene) return;
    // In layers, each moves more the nearer it is, and they come up from below one after the other.
    const deep = !!this.now.near, come = calm || this.old ? 0 : Math.pow(1 - clamp((t - scene.at) / 1.4), 3), { much, near, x, shift, scale } = this.pose(scene, t, this.way, this.closer, deep, calm), o = this.old, before = o && this.pose(o.scene, t, o.way, o.closer, !!o.made.near, calm), q = o ? smooth(part(t, scene.at, 1.5)) : 1; // one camera goes on through a melt
    this.layer.style.transform = `translate(${(before ? before.shift + (shift - before.shift) * q : shift).toFixed(3)}vw,0) scale(${((before ? before.scale + (scale - before.scale) * q : scale) + level * .008).toFixed(4)})`;
    if (deep) this.now.near.style.transform = `translate(${(x * 1.75).toFixed(3)}vw,${(come * 5).toFixed(3)}vh) scale(${(1.047 + .08 * much * near + level * .012).toFixed(4)})`;
    if (this.ahead) { const e = this.ahead, sway = calm ? 0 : wave(t + scene.seed % 7, .9, 1.4, .5) * (e.down ? .5 : .9); e.style.transform = `translate(${(x * 7 + sway).toFixed(3)}vw,${((e.down ? 1 : -1) * come * 16 + sway * .4).toFixed(3)}vh) scale(${(e.flip * (1 + .16 * much * near)).toFixed(4)},${(1 + .16 * much * near + level * .03).toFixed(4)})`; }
    if (scene.background === 'Fire') this.glow.style.opacity = .5 + .25 * Math.sin(t * 7.3) * Math.sin(t * 3.1) + .15 * Math.sin(t * 12.7); else if (this.lit) this.glow.style.opacity = calm ? .1 : level * .6;
  }
}

const Backgrounds = ['Haze', 'Contours', 'Rays', 'Rings', 'Planes', 'Orbs', 'Seats'];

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
  else if (kind >= 5) { // Theatre's sky: the stars leave their paths, one shoots now and then
    vec2 q = m - vec2(.1, kind == 6 ? .1 : .3); float r = length(q), ring = floor(r * 34.), h = hash(vec2(ring, 3.)), a = fract(atan(q.y, q.x) / 6.28318 + h + t * .004 * (h - .3)), on = hash(vec2(ring, 9.)) * .22;
    c = hot * mix(1.2, .16, smoothstep(0., 1.75, r)) + hot * .09 * (fbm(m * 1.3 + seed) - .5); float line = smoothstep(.16, .03, abs(fract(r * 34.) - .5)) * smoothstep(0., .02, a) * smoothstep(on, on - .06, a) * step(.45, h); c += line * (.1 + .2 * h) * smoothstep(.1, .5, r);
    float when = t / 3.1 + seed, n = floor(when), f = fract(when) * 3.1; vec2 from = vec2(hash(vec2(n, 1.)) * 3. - 1.2, .55 + .4 * hash(vec2(n, 2.))), way = normalize(vec2(-1., -.75)), d = m - from - way * f * 1.6; float along = dot(d, -way), off = abs(dot(d, vec2(way.y, -way.x))); c += step(f, 1.1) * smoothstep(.004, .0, off) * smoothstep(0., .01, along) * smoothstep(.42, 0., along) * .8;
    c += step(.9985, hash(floor(m * 210.))) * .22; }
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
  /** tone: the colour of the moment, for Theatre's sky. */
  draw(scene, time, level, scale, tone) {
    if (!this.gl) return; const kind = Backgrounds.indexOf(scene.background), gl = this.gl;
    const hidden = kind < 0; this.canvas.style.visibility = hidden ? 'hidden' : 'visible'; if (hidden) return;
    const w = Math.round(innerWidth * devicePixelRatio * scale), h = Math.round(innerHeight * devicePixelRatio * scale);
    if (this.canvas.width !== w || this.canvas.height !== h) { this.canvas.width = w; this.canvas.height = h; gl.viewport(0, 0, w, h); }
    const { id, at } = this.program(kind); gl.useProgram(id); gl.uniform2f(at.size, w, h); gl.uniform1f(at.calm, this.calm);
    for (const n of ['ink', 'hot', 'second']) gl.uniform3fv(at[n], n === 'hot' && tone && kind >= 5 ? tone.map(x => Math.pow(x, 2.2)) : this.rgb[n]);
    gl.uniform1f(at.seed, scene.seed % 97); gl.uniform1f(at.time, time); gl.uniform1f(at.level, level); gl.drawArrays(gl.TRIANGLES, 0, 3);
  }
}
