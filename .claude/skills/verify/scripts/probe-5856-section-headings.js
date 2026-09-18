// SPDX-License-Identifier: Apache-2.0
// #5856 — do all six landing section headings get a deliberate size, and does the barrier stay left?
//
// Both halves have to be measured together, because the fix trades one selector for two and the
// risk is that the alignment half quietly widens: a descendant combinator would start matching
// lp-barrier's heading and centre it, breaking a two-column grid in a way a size assertion alone
// would pass straight through. So every heading is read for BOTH computed font-size and computed
// text-align, and the barrier's left alignment is asserted as loudly as the sizes.
//
// The control that makes an absence meaningful: a heading that is missing from the page reads as
// "no defect" to a size check that only looks at what it finds. The probe therefore asserts the
// expected COUNT first and fails if any id did not resolve.
const { connect, setup, nav, evaluate, sleep, setDeviceMetrics } = require('./_cdp.js');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';

// Both widths, because the size is a clamp() on vw: a rule that is correct at one viewport can
// still leave a heading at the UA default at another.
const VIEWPORTS = [[1440, 900], [390, 844]];
const HEADINGS = ['lp-b3-title', 'lp-barrier-title', 'lp-scope-title', 'lp-steps-title', 'lp-faq-title', 'lp-final-title'];

const PROBE = `(async () => {
  const sansOf = () => getComputedStyle(document.documentElement).getPropertyValue('--sans').trim();
  let sans = sansOf();
  for (let i = 0; i < 40 && !sans; i++) { await new Promise(r => setTimeout(r, 100)); sans = sansOf(); }
  if (!sans) return { error: '--sans never resolved — the page stylesheet was not applied' };
  const ids = ${JSON.stringify(HEADINGS)};
  const out = {};
  for (const id of ids) {
    const el = document.getElementById(id);
    if (!el) { out[id] = null; continue; }
    const cs = getComputedStyle(el);
    out[id] = { size: parseFloat(cs.fontSize), weight: cs.fontWeight, align: cs.textAlign, text: el.textContent.trim().slice(0, 34) };
  }
  return { headings: out, width: innerWidth };
})()`;

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send, {});
    let failed = 0;
    for (const [vw, vh] of VIEWPORTS) {
    await setDeviceMetrics(send, vw, vh);
    await nav(send, BASE + '/', 3500);
    await evaluate(send, 'document.fonts.ready.then(()=>1)', { awaitPromise: true });
    await sleep(500);

    const r = await evaluate(send, PROBE, { awaitPromise: true });
    if (r.error) { console.log('ABORTED —', r.error); process.exitCode = 2; return; }

    console.log(`viewport ${r.width}px`);
    for (const id of HEADINGS) {
      const h = r.headings[id];
      console.log(h ? `  ${id.padEnd(18)} ${String(h.size).padStart(6)}px  w${h.weight}  ${h.align.padEnd(7)} «${h.text}»`
                    : `  ${id.padEnd(18)} MISSING`);
    }

    const found = HEADINGS.filter(id => r.headings[id]);
    const sizes = found.map(id => r.headings[id].size);
    const checks = [
      ['control: all six headings resolved (an absent one cannot pass a size check)', found.length === HEADINGS.length],
      ['no heading is left on the UA default 21px', sizes.every(s => s !== 21)],
      ['every heading is at least 26px — the bottom of the section clamp', sizes.every(s => s >= 26)],
      ['the barrier thesis is not smaller than the showcase line it follows',
        r.headings['lp-barrier-title'] && r.headings['lp-b3-title'] &&
        r.headings['lp-barrier-title'].size >= r.headings['lp-b3-title'].size],
      // Computed text-align reports the INITIAL value as `start`, not `left` — an assertion on
      // 'left' fails on a heading that is correctly left-aligned and never had a rule at all.
      ['ALIGNMENT: the barrier heading stays LEFT (its grid depends on it)',
        r.headings['lp-barrier-title'] && ['left', 'start'].includes(r.headings['lp-barrier-title'].align)],
      ['alignment unchanged elsewhere: b3, steps, scope, faq, final all centred',
        ['lp-b3-title', 'lp-steps-title', 'lp-scope-title', 'lp-faq-title', 'lp-final-title']
          .every(id => r.headings[id] && r.headings[id].align === 'center')],
    ];

    for (const [label, ok] of checks) { console.log((ok ? '  PASS  ' : '  FAIL  ') + label); if (!ok) failed++; }
    }
    console.log(failed ? `\n${failed} check(s) FAILED` : '\nall checks passed at every viewport');
    process.exitCode = failed ? 2 : 0;
  } finally {
    ws.close();
  }
})();
