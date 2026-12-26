// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.
'use strict';

// Paints the photo of a scene in the song's colours. In a worker, so the page never waits, and on the CPU: otherwise
// the GPU process kept a copy of every picture drawn from, 600 MB after five scenes.
const context = canvas => canvas.getContext('2d', { willReadFrequently: true });
onmessage = async e => {
  const { id, blob, near, fill, width, height, side, tint, one } = e.data, image = await createImageBitmap(blob), canvas = new OffscreenCanvas(width, height), g = context(canvas);
  g.drawImage(image, 0, 0, width, height); image.close();
  const over = (mode, fill, alpha) => { g.globalCompositeOperation = mode; g.globalAlpha = alpha; g.fillStyle = fill; g.fillRect(0, 0, width, height); };
  over('soft-light', tint, .1); if (one) over('color', tint, .8); // the whole song in one colour
  // Light words have to stand out: darker as a whole if it's bright where they go, and a little more just there.
  const dark = 1 - dim(canvas, side); if (dark > 0) over('multiply', '#05060a', dark);
  const x = { l: .3, c: .5, r: .7 }[side] * width, shade = g.createRadialGradient(x, height * .4, 0, x, height * .4, width * .5); shade.addColorStop(0, 'rgba(0,0,0,.34)'); shade.addColorStop(1, 'rgba(0,0,0,0)'); over('source-over', shade, 1);
  const smear = smeared(canvas); if (!near) { const layer = canvas.transferToImageBitmap(); return postMessage({ id, layer, smear }, [layer, smear]); }
  // What is near becomes a picture of its own; behind it, the photo is filled in, a little wider than its shape, as the two move apart.
  const [shape, filling] = await Promise.all([near, fill].map(b => createImageBitmap(b))), front = new OffscreenCanvas(width, height), f = context(front);
  f.drawImage(canvas, 0, 0); f.globalCompositeOperation = 'destination-in'; f.drawImage(shape, 0, 0, width, height);
  const patch = new OffscreenCanvas(width / 4 | 0, height / 4 | 0), h = context(patch), w4 = patch.width, h4 = patch.height;
  for (const [x, y] of [[0, 0], [3, 0], [-3, 0], [0, 3], [0, -3], [2, 2], [-2, 2], [2, -2], [-2, -2], [-3, -3], [3, -3]]) h.drawImage(shape, x, y, w4, h4);
  h.globalCompositeOperation = 'source-in'; h.drawImage(filling, 0, 0, w4, h4); h.globalCompositeOperation = 'source-atop';
  const again = (mode, style, alpha) => { h.globalCompositeOperation = mode; h.globalAlpha = alpha; h.fillStyle = style; h.fillRect(0, 0, w4, h4); };
  if (one) again('color', tint, .8); h.globalCompositeOperation = 'source-atop'; if (dark > 0) again('source-atop', '#05060a', dark); h.setTransform(.25, 0, 0, .25, 0, 0); h.globalCompositeOperation = 'source-atop'; h.globalAlpha = 1; h.fillStyle = shade; h.fillRect(0, 0, width, height);
  g.globalCompositeOperation = 'source-over'; g.globalAlpha = 1; g.drawImage(patch, 0, 0, width, height); shape.close(); filling.close();
  const layer = canvas.transferToImageBitmap(), ahead = front.transferToImageBitmap(); postMessage({ id, layer, smear, near: ahead }, [layer, smear, ahead]);
};
/** How much of its brightness the photo keeps. */
function dim(from, side) {
  const c = new OffscreenCanvas(32, 18), g = context(c), light = []; g.drawImage(from, 0, 0, 32, 18);
  const d = g.getImageData({ l: 2, c: 6, r: 10 }[side], 1, 20, 12).data; for (let i = 0; i < d.length; i += 4) light.push(.2126 * (d[i] / 255) ** 2.2 + .7152 * (d[i + 1] / 255) ** 2.2 + .0722 * (d[i + 2] / 255) ** 2.2);
  light.sort((a, b) => a - b); return Math.min(1, (.2 / Math.max(.001, light[Math.floor(light.length * .8)])) ** (1 / 2.2));
}
/** The scene as a fast camera sees it: drawn over itself sideways. So small that it's blurred when enlarged. */
function smeared(from) {
  const small = new OffscreenCanvas(160, 90), c = new OffscreenCanvas(160, 90), g = context(c); context(small).drawImage(from, 0, 0, 160, 90);
  for (let i = 0; i < 24; i++) { g.globalAlpha = 1 / (i + 1); g.drawImage(small, (i % 2 ? 1 : -1) * Math.ceil(i / 2) * 2 - 26, -2, 212, 94); }
  return c.transferToImageBitmap();
}
