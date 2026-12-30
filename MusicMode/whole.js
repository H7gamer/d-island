// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
'use strict';

// Once a part of the page didn't arrive, and it stayed black for the whole song. Then it's loaded again, three times at most.
addEventListener('DOMContentLoaded', () => {
  const all = [typeof Photos, typeof Pictures, typeof Soul, typeof act, typeof Keepsakes, typeof Tricks, typeof Objects, typeof Drawn, typeof Layouts, typeof World, typeof Collage].every(x => x !== 'undefined'), n = +sessionStorage.again || 0;
  sessionStorage.again = all ? 0 : n + 1; if (all || n >= 3) return; window.again = true; setTimeout(() => location.reload(), 150);
});
