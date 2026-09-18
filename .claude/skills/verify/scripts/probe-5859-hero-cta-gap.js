// SPDX-License-Identifier: Apache-2.0
// #5859 — are the hero's key action and its alternative far enough apart to read as a choice?
//
// The assertion is NOT on the CSS `gap` value. A declared gap can be correct and the rendered
// distance still wrong — the pair wraps, an element has its own margin, the shorthand was silently
// invalidated. So the probe measures the actual pixel distance between the two rendered boxes, and
// distinguishes the two cases it must never confuse:
//
//   - **side by side** → the horizontal distance is the thing under test and must land in 32–40px;
//   - **wrapped onto two lines** → they are already unmistakably sequential, and the vertical
//     distance must stay SMALL, because widening it only pushes the second key out of thumb reach.
//
// This matters because of how the first draft failed. `gap: 12px var(--sp-8)` names a token removed
// in #1731; an undefined custom property invalidates the whole shorthand, so the rule would have
// dropped the gap to zero — silently, with no console error. A probe asserting "the stylesheet says
// 32px" would have been satisfied by the very line that broke it.
//
// Control: the same measurement is taken on the FINAL block's CTA pair, which reuses the identical
// class. If the hero moved and the final did not, the change did not land where it was claimed to.
const { connect, setup, nav, evaluate, sleep, setDeviceMetrics } = require('./_cdp.js');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const VIEWPORTS = [[1440, 900], [768, 900], [390, 844]];

const MEASURE = sel => `(() => {
  const box = document.querySelector(${JSON.stringify(sel)});
  if (!box) return null;
  const keys = [...box.querySelectorAll('.lp-btn')];
  if (keys.length < 2) return { keys: keys.length };
  const a = keys[0].getBoundingClientRect(), b = keys[1].getBoundingClientRect();
  const wrapped = b.top >= a.bottom - 1;
  return {
    keys: keys.length,
    wrapped,
    // the real distance between the two boxes, on whichever axis they are separated
    distance: +(wrapped ? b.top - a.bottom : b.left - a.right).toFixed(2),
    columnGap: getComputedStyle(box).columnGap,
    rowGap: getComputedStyle(box).rowGap,
  };
})()`;

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send, {});
    let failed = 0;

    for (const [w, h] of VIEWPORTS) {
      await setDeviceMetrics(send, w, h);
      await nav(send, BASE + '/', 3000);
      await evaluate(send, 'document.fonts.ready.then(()=>1)', { awaitPromise: true });
      await sleep(400);

      const hero = await evaluate(send, MEASURE('.lp-hero .lp-hero-cta'));
      const final = await evaluate(send, MEASURE('.lp-final .lp-hero-cta'));

      console.log(`\n── ${w}px ──`);
      for (const [name, m] of [['hero', hero], ['final', final]]) {
        console.log(m && m.distance !== undefined
          ? `  ${name.padEnd(5)} ${m.wrapped ? 'WRAPPED  vertical' : 'side-by-side  horizontal'} distance ${m.distance}px   (column-gap ${m.columnGap}, row-gap ${m.rowGap})`
          : `  ${name.padEnd(5)} NOT MEASURABLE (${m ? m.keys + ' keys found' : 'no container'})`);
      }

      const checks = [
        ['control: both CTA pairs were found with two keys each',
          !!hero && hero.keys === 2 && !!final && final.keys === 2],
        ['control: the computed column-gap is a real length, not a dropped declaration',
          !!hero && /^\d+(\.\d+)?px$/.test(hero.columnGap) && parseFloat(hero.columnGap) > 0],
        [hero && hero.wrapped
          ? 'wrapped: the vertical distance stays tight (≤16px) — the second key stays in thumb reach'
          : 'side by side: the rendered horizontal distance is 32–40px, so the two read as a choice',
          !!hero && (hero.wrapped ? hero.distance <= 16 : hero.distance >= 32 && hero.distance <= 40)],
        ['control: the FINAL block moved with the hero — same class, same rendered distance',
          !!hero && !!final && hero.wrapped === final.wrapped && Math.abs(hero.distance - final.distance) < 1],
      ];
      for (const [label, ok] of checks) { console.log((ok ? '  PASS  ' : '  FAIL  ') + label); if (!ok) failed++; }
    }

    console.log(failed ? `\n${failed} check(s) FAILED` : '\nall checks passed at every viewport');
    process.exitCode = failed ? 2 : 0;
  } finally {
    ws.close();
  }
})();
