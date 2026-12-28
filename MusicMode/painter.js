// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// Paints the photo of a scene in the song's colours. In a worker, so the page never waits, and on the CPU: otherwise
// the GPU process kept a copy of every picture drawn from, 600 MB after five scenes.
const context = canvas => canvas.getContext('2d', { willReadFrequently: true });
onmessage = e => (e.data.print ? printed : paint)(e.data).catch(error => postMessage({ id: e.data.id, error: String(error) }));
async function paint(data) {
  const { id, blob, near, fill, move, width, height, side, sunny, tint, one } = data, image = await createImageBitmap(blob), canvas = new OffscreenCanvas(width, height), g = context(canvas);
  g.drawImage(image, 0, 0, width, height); image.close(); const map = move && await createImageBitmap(move), shore = map ? shoreOf(map) : 0;
  const over = (mode, fill, alpha) => { g.globalCompositeOperation = mode; g.globalAlpha = alpha; g.fillStyle = fill; g.fillRect(0, 0, width, height); };
  over('soft-light', tint, .1); if (one) over('color', tint, .55); // the whole song in one colour
  const beams = sunny ? beamsOf(canvas) : null;
  // Light words have to stand out: darker as a whole if it's bright where they go, and a little more just there.
  const dark = 1 - dim(canvas, side); if (dark > 0) over('multiply', '#05060a', dark);
  const x = { l: .3, c: .5, r: .7 }[side] * width, shade = g.createRadialGradient(x, height * .4, 0, x, height * .4, width * .5); shade.addColorStop(0, 'rgba(0,0,0,.34)'); shade.addColorStop(1, 'rgba(0,0,0,0)'); over('source-over', shade, 1);
  const air = airOf(canvas), smear = smeared(canvas); if (!near) { const layer = canvas.transferToImageBitmap(); return postMessage({ id, layer, smear, map, shore, beams, air }, [layer, smear, ...map ? [map] : [], ...beams ? [beams.image] : []]); }
  // What is near becomes a picture of its own; behind it, the photo is filled in, a little wider than its shape, as the two move apart.
  const [shape, filling] = await Promise.all([near, fill].map(b => createImageBitmap(b))), front = new OffscreenCanvas(width, height), f = context(front);
  f.drawImage(canvas, 0, 0); f.globalCompositeOperation = 'destination-in'; f.drawImage(shape, 0, 0, width, height);
  const w4 = width / 4 | 0, h4 = height / 4 | 0, patch = new OffscreenCanvas(w4, h4), h = context(patch), wider = new OffscreenCanvas(w4, h4), s = context(wider);
  const again = (mode, style, alpha) => { h.globalCompositeOperation = mode; h.globalAlpha = alpha; h.fillStyle = style; h.fillRect(0, 0, w4, h4); };
  h.drawImage(filling, 0, 0, w4, h4); again('soft-light', tint, .1); if (one) again('color', tint, .55); if (dark > 0) again('multiply', '#05060a', dark); // the same as the photo, and only then cut out: these would paint the empty parts too
  h.setTransform(.25, 0, 0, .25, 0, 0); h.globalCompositeOperation = 'source-over'; h.globalAlpha = 1; h.fillStyle = shade; h.fillRect(0, 0, width, height); h.resetTransform();
  for (const [x, y] of [[0, 0], [4, 0], [-4, 0], [0, 4], [0, -4], [3, 3], [-3, 3], [3, -3], [-3, -3], [-5, -5], [5, -5]]) s.drawImage(shape, x, y, w4, h4);
  h.globalCompositeOperation = 'destination-in'; h.drawImage(wider, 0, 0);
  g.globalCompositeOperation = 'source-over'; g.globalAlpha = 1; g.drawImage(patch, 0, 0, width, height); shape.close(); filling.close();
  const layer = canvas.transferToImageBitmap(), ahead = front.transferToImageBitmap(); postMessage({ id, layer, smear, near: ahead, map, shore, beams, air }, [layer, smear, ahead, ...map ? [map] : [], ...beams ? [beams.image] : []]);
}
/** Where the water begins, from the top: waves are smaller the nearer they are to it. */
function shoreOf(map) {
  const c = new OffscreenCanvas(8, 54), g = context(c); g.drawImage(map, 0, 0, 8, 54); const d = g.getImageData(0, 0, 8, 54).data;
  for (let y = 0; y < 54; y++) for (let x = 0; x < 8; x++) if (d[(y * 8 + x) * 4 + 1] > 110) return y / 54; return 1;
}
/** The light in the air: the photo's brightest place (a sun, a lamp, a gap in the clouds) drawn outwards into beams, from the photo itself.
 * None if there's no such place: an evenly bright sky or a snowfield doesn't throw any. Small, as beams are soft. */
function beamsOf(from) {
  const w = 192, h = 108, c = new OffscreenCanvas(w, h), g = context(c); g.drawImage(from, 0, 0, w, h);
  const image = g.getImageData(0, 0, w, h), d = image.data, light = new Float32Array(w * h); let sum = 0, most = 0;
  for (let i = 0; i < w * h; i++) { const l = light[i] = (.3 * d[i * 4] + .59 * d[i * 4 + 1] + .11 * d[i * 4 + 2]) / 255; sum += l; most = Math.max(most, l); }
  const mean = sum / (w * h), bright = Math.max(mean + .28, most * .82); if (most < mean + .3) return null;
  let n = 0, x = 0, y = 0; for (let i = 0; i < w * h; i++) if (light[i] > bright) { n++; x += i % w; y += i / w | 0; }
  if (n < 6 || n > w * h * .1) return null; x /= n; y /= n; let wide = 0; for (let i = 0; i < w * h; i++) if (light[i] > bright) wide += Math.hypot(i % w - x, (i / w | 0) - y) / n;
  if (wide > w * .16 || y > h * .66) return null; // many lights all over, or one on the ground
  for (let i = 0; i < w * h; i++) { const k = Math.min(1, Math.max(0, (light[i] - mean - .12) / .3)); for (let j = 0; j < 3; j++) d[i * 4 + j] *= k; } g.putImageData(image, 0, 0);
  let a = c; for (const step of [1.035, 1.11, 1.36]) { // each pass multiplies the length of the last
    const b = new OffscreenCanvas(w, h), f = context(b); for (let i = 0; i < 9; i++) { const s = 1 + (step - 1) * i; f.globalAlpha = 1 / (i + 1); f.drawImage(a, x - x * s, y - y * s, w * s, h * s); } a = b;
  }
  return { image: a.transferToImageBitmap(), x: x / w, y: y / h };
}
/** For the Collage: a photo as print, one dark ink on coloured paper, its shadows in dots. */
async function printed({ id, blob, width: w, height: h, cell, side, ink, paper, dark, patches = [] }) {
  const image = await createImageBitmap(blob), k = Math.max(w / image.width, h / image.height), sw = w / k, sh = h / k, from = [side === 'l' ? image.width - sw : side === 'r' ? 0 : (image.width - sw) / 2, (image.height - sh) / 2, sw, sh], c = new OffscreenCanvas(w, h), g = context(c), cols = Math.round(w / cell), rows = Math.round(h / cell), small = new OffscreenCanvas(cols, rows), q = context(small);
  g.drawImage(image, ...from, 0, 0, w, h); q.drawImage(image, ...from, 0, 0, cols, rows); image.close(); const grey = (d, i) => .2126 * d[i] + .7152 * d[i + 1] + .0722 * d[i + 2], few = q.getImageData(0, 0, cols, rows).data, tones = Float32Array.from({ length: cols * rows }, (_, i) => grey(few, i * 4)), seen = tones.slice().sort(), at = f => seen[Math.floor(seen.length * f)], low = at(.02), mid = at(.5), high = at(.97), limit = (x, a, b) => Math.min(b, Math.max(a, x));
  const lift = limit(118 / Math.max(1, mid * .6 + high * .25), .85, 2.6), bow = limit(Math.log(.5) / Math.log(limit((mid - low) / Math.max(1, high - low), .12, .8)), .4, 1.2), hex = x => [1, 3, 5].map(i => parseInt(x.slice(i, i + 2), 16)), I = hex(ink); // dark photos become as light as the others
  const all = g.getImageData(0, 0, w, h), d = all.data, light = new Uint8ClampedArray(w * h); for (let i = 0; i < w * h; i++) light[i] = (grey(d, i * 4) * lift - 128) * 1.25 + 128;
  for (const [x0, y0, x1, y1, color] of [[0, 0, 1, 1, paper], ...patches]) { const P = hex(color); for (let y = Math.round(y0 * h); y < Math.round(y1 * h); y++) for (let i = y * w + Math.round(x0 * w), end = y * w + Math.round(x1 * w); i < end; i++) for (let j = 0; j < 3; j++) { const x = Math.max(I[j], P[j] * light[i] / 255); d[i * 4 + j] = x + (I[j] - x) * dark; } } // a few fields in another colour
  g.putImageData(all, 0, 0);
  g.fillStyle = ink; g.globalAlpha = .55; g.beginPath(); for (let b = 0; b < rows; b++) for (let a = b % 2; a < cols; a += 2) { const e = cell * 1.15 * Math.sqrt(1 - limit((tones[b * cols + a] - low) / Math.max(1, high - low), 0, 1) ** bow); if (e > cell * .25) { g.moveTo(a * cell + e, b * cell); g.arc(a * cell, b * cell, e, 0, 7); } } g.fill();
  const layer = c.transferToImageBitmap(); postMessage({ id, layer }, [layer]);
}
/** The colour mist has here: that of the lighter parts. */
function airOf(from) {
  const c = new OffscreenCanvas(32, 18), g = context(c); g.drawImage(from, 0, 0, 32, 18); const d = g.getImageData(0, 0, 32, 18).data, all = [];
  for (let i = 0; i < d.length; i += 4) all.push([d[i] / 255, d[i + 1] / 255, d[i + 2] / 255]); all.sort((a, b) => a[1] - b[1]);
  const light = all.slice(all.length * .7 | 0, all.length * .95 | 0); return [0, 1, 2].map(k => light.reduce((s, x) => s + x[k], 0) / light.length);
}
/** How much of its brightness the photo keeps. */
function dim(from, side) {
  const c = new OffscreenCanvas(32, 18), g = context(c), light = []; g.drawImage(from, 0, 0, 32, 18);
  const d = g.getImageData({ l: 2, c: 6, r: 10 }[side], 1, 20, 12).data; for (let i = 0; i < d.length; i += 4) light.push(.2126 * (d[i] / 255) ** 2.2 + .7152 * (d[i + 1] / 255) ** 2.2 + .0722 * (d[i + 2] / 255) ** 2.2);
  light.sort((a, b) => a - b); return Math.min(1, (.13 / Math.max(.001, light[Math.floor(light.length * .8)])) ** (1 / 2.2));
}
/** The scene as a fast camera sees it: drawn over itself sideways. So small that it's blurred when enlarged. */
function smeared(from) {
  const small = new OffscreenCanvas(160, 90), c = new OffscreenCanvas(160, 90), g = context(c); context(small).drawImage(from, 0, 0, 160, 90);
  for (let i = 0; i < 24; i++) { g.globalAlpha = 1 / (i + 1); g.drawImage(small, (i % 2 ? 1 : -1) * Math.ceil(i / 2) * 2 - 26, -2, 212, 94); }
  return c.transferToImageBitmap();
}
