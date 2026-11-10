// SPDX-License-Identifier: Apache-2.0
// Claims — the practitioner profile: nebula, public avatar, the gallery. Split out of claims.js (#10046); the runner and the claim shapes are documented there.

module.exports = [
  {
    // #2490 — an ambient field has no boundary you can point at. Measured, because "looks soft" is not
    // a verdict: the aura was capped to the content column and faded on one edge only.
    id: 'profile-nebula-is-full-bleed-and-edge-free',
    kind: 'component',
    description: 'The profile nebula spans the window and dissolves on every open edge',
    route: '/practitioner/profile',
    account: 'teacher',
    type: 'single',
    async run(ctx) {
      const v = await ctx.evaluate(`(() => {
        const n = document.querySelector('.pf-nebula');
        if (!n) return '';
        const r = n.getBoundingClientRect(), cs = getComputedStyle(n);
        const mask = (cs.maskImage || cs.webkitMaskImage || '');
        return JSON.stringify({
          w: Math.round(r.width), vw: window.innerWidth,
          gradients: (mask.match(/linear-gradient/g) || []).length,
        });
      })()`);
      if (!v) return { verdict: 'INCONCLUSIVE', evidence: 'No .pf-nebula on this profile — cannot observe.' };
      const { w, vw, gradients } = JSON.parse(v);
      const fullBleed = w >= vw - 2;
      const edgeFree = gradients >= 2; // bottom AND sides
      return fullBleed && edgeFree
        ? { verdict: 'PASS', evidence: `Nebula ${w}px of a ${vw}px viewport, ${gradients} mask gradients (bottom + sides).` }
        : { verdict: 'FAIL', evidence: `Nebula ${w}px of ${vw}px (full-bleed: ${fullBleed}), ${gradients} mask gradient(s) — a field you can see the end of is a box, not an aura.` };
    },
  },
  {
    // #3866 — .pub-av-img is an absolutely-positioned REPLACED element (an <img>) sized only via
    // `inset: 14px`. Inset alone does not size a replaced element (its width/height fall back to
    // intrinsic size), so the photo rendered at its own upload resolution and got clipped down to a
    // sliver by .pub-hero's overflow:hidden — invisible under the placeholder ring. Guards that the
    // avatar image is constrained to the 68px circle (96px wrap minus 2×14px inset), not its
    // intrinsic size.
    id: 'public-profile-avatar-is-cropped-to-the-ring-not-its-intrinsic-size',
    kind: 'component',
    description: 'The public profile avatar photo is sized into the 68px ring, not left at its raw upload resolution',
    route: '/p/marharyta-mykhalchenko',
    account: 'public',
    type: 'single',
    async run(ctx) {
      const v = await ctx.evaluate(`(() => {
        const img = document.querySelector('.pub-av-img');
        if (!img) return '';
        const r = img.getBoundingClientRect();
        return JSON.stringify({
          w: Math.round(r.width), h: Math.round(r.height),
          naturalW: img.naturalWidth, naturalH: img.naturalHeight,
        });
      })()`);
      if (!v) return { verdict: 'INCONCLUSIVE', evidence: 'No .pub-av-img on this profile — cannot observe (no avatar set?).' };
      const { w, h, naturalW, naturalH } = JSON.parse(v);
      const croppedToRing = w > 0 && w <= 70 && h > 0 && h <= 70;
      return croppedToRing
        ? { verdict: 'PASS', evidence: `Rendered ${w}x${h}px (intrinsic ${naturalW}x${naturalH}) — cropped into the ring.` }
        : { verdict: 'FAIL', evidence: `Rendered ${w}x${h}px against a 96px wrap — expected ~68x68px; intrinsic ${naturalW}x${naturalH} suggests the image is unconstrained and clipped by an ancestor instead of sized into the circle.` };
    },
  },
  {
    // #3303 — the horizontal photo drum must open landed on its FOCUS tile (the cell marked
    // data-gallery-focus, today the middle one — owner ruling: NOT the first), its neighbours peeking to
    // either side, the same resting-focus logic the feed drum (data-fd-now) and FlowRing follow. Its
    // 42%-of-width side padding only lands a tile dead-centre at one exact viewport width, and no browser
    // performs an initial scroll-snap — so before #3303 the drum opened at scrollLeft=0, flush-left. This
    // measures the MARKED focus tile, not the first, and guards the exact thing a screenshot pass keeps
    // re-reporting as "не отцентрована".
    id: 'gallery-drum-opens-on-focus',
    kind: 'component',
    description: 'The profile photo drum opens landed on its focus tile (the middle one), not flush-left',
    route: '/practitioner/profile',
    account: 'teacher',
    type: 'single',
    themes: ['light'], // centring is theme-independent — one theme is enough, halves the runs
    async run(ctx) {
      const v = await ctx.evaluate(`(() => {
        const g = document.querySelector('.gallery');
        if (!g) return '';
        const cells = g.querySelectorAll('.gallery-cell');
        const focus = g.querySelector('.gallery-cell[data-gallery-focus]');
        if (!focus) return JSON.stringify({ unmarked: true, cells: cells.length });
        // The focus tile's centre, in scrollport coordinates, vs the scrollport's own centre.
        const delta = (focus.offsetLeft + focus.offsetWidth / 2 - g.scrollLeft) - g.clientWidth / 2;
        const idx = [...cells].indexOf(focus);
        return JSON.stringify({
          delta: Math.round(delta),
          scrollLeft: Math.round(g.scrollLeft),
          cells: cells.length,
          focusIndex: idx,
        });
      })()`);
      if (!v)
        return { verdict: 'INCONCLUSIVE', evidence: 'No .gallery / .gallery-cell on this profile — the drum has no photos to centre.' };
      const p = JSON.parse(v);
      if (p.unmarked)
        return { verdict: 'FAIL', evidence: `Drum of ${p.cells} tiles has no [data-gallery-focus] cell — nothing tells app.js which tile to land on.` };
      const { delta, scrollLeft, cells, focusIndex } = p;
      const expectedIndex = Math.floor((cells - 1) / 2); // must match Gallery.FocusIndex
      if (focusIndex !== expectedIndex)
        return { verdict: 'FAIL', evidence: `Focus is tile ${focusIndex} of ${cells} — expected the middle (${expectedIndex}); the drum would open on the wrong photo.` };
      // js/app.js lands the EXACT centre; then `scroll-snap-type: x mandatory` re-snaps by up to ~half
      // the 12px inter-tile gap (a Chromium flex-gap + snap-align:center quirk), so the rest sits within
      // ~6px of dead-centre. The guard's job is "landed ON the focus tile", not sub-pixel: a whole tile
      // is ~130px away and flush-left (the #3303 bug) is the tile's full offset (~160px), both far past 10.
      return Math.abs(delta) <= 10
        ? { verdict: 'PASS', evidence: `Middle tile (${focusIndex} of ${cells}) is centred (Δ=${delta}px within snap tolerance, scrollLeft=${scrollLeft}).` }
        : { verdict: 'FAIL', evidence: `Focus tile ${focusIndex} is ${delta}px off-centre (scrollLeft=${scrollLeft}) — the drum did not land on its resting tile.` };
    },
  },

  // #3381 — `.gallery` (Gallery.razor) uses overflow-x:auto with NO visible scrollbar
  // (.scroll-chrome-none, #3355 — the drum's edge mask would be cut by scrollbar chrome). Before this
  // fix that was the drum's ONLY mouse-reachable affordance: a plain desktop mouse has no horizontal
  // wheel and app.js carried no wheel/drag handler, only the centring logic — so a mouse-only desktop
  // user had no way at all to move the drum. A trackpad's own horizontal swipe (deltaX) was unaffected,
  // which is exactly why this went unnoticed until reported against a real desktop mouse. This claim
  // dispatches a real (untrusted-but-listener-visible) vertical wheel event — the shape a plain mouse
  // actually produces — and asserts scrollLeft moves.
  {
    id: 'gallery-scrolls-on-vertical-wheel',
    kind: 'component',
    description: 'The practitioner gallery drum scrolls horizontally on a plain vertical mouse-wheel gesture (no trackpad, no visible scrollbar)',
    route: '/practitioner/profile',
    account: 'teacher',
    type: 'single',
    viewports: ['desktop'],
    async run(ctx) {
      if (!await ctx.waitFor(`!!document.querySelector('.gallery')`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: 'No .gallery rendered for this account — s6.teacher needs at least one gallery photo in the demo seed to exercise this claim.' };

      const overflowing = await ctx.evaluate(`(() => {
        const g = document.querySelector('.gallery');
        return g.scrollWidth > g.clientWidth;
      })()`);
      if (!overflowing)
        return { verdict: 'INCONCLUSIVE', evidence: 'The gallery has too few photos to overflow its scrollport — nothing to scroll, so this claim cannot observe anything.' };

      const before = await ctx.evaluate(`document.querySelector('.gallery').scrollLeft`);
      await ctx.evaluate(`(() => {
        const g = document.querySelector('.gallery');
        g.dispatchEvent(new WheelEvent('wheel', { deltaX: 0, deltaY: 300, bubbles: true, cancelable: true }));
      })()`);
      const after = await ctx.waitFor(`document.querySelector('.gallery').scrollLeft !== ${before}`, 2000)
        ? await ctx.evaluate(`document.querySelector('.gallery').scrollLeft`)
        : before;

      return after !== before
        ? { verdict: 'PASS', evidence: `A vertical wheel gesture moved the gallery from scrollLeft ${before} to ${after}.` }
        : { verdict: 'FAIL', evidence: `A vertical wheel gesture over the gallery did not move it (scrollLeft stayed ${before}) — a plain desktop mouse has no way to scroll this drum (#3381).` };
    },
  },
];
