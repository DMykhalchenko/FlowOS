// SPDX-License-Identifier: Apache-2.0
// #5862 — at font-weight 600 on --sans, do Latin and Cyrillic round the SAME way?
//
// The defect was invisible to a screenshot: both scripts render, just at different weights, and
// "slightly bolder Latin" is not something an eye reliably catches in a mixed string. So the
// measurement is a rounding-parity test, not a look.
//
// Latin has static faces at 400/500/700 only, so a request for 600 rounds UP to 700 — that half was
// never in doubt. The question is whether the Cyrillic face does the same. Rendered advance width of
// the same string at the same px size is the discriminator: two weights that resolve to the SAME
// face lay out to identical widths, two that resolve to different faces do not.
//
// Measured through DOM LAYOUT, not canvas measureText. Canvas was the first instrument here and it
// had to be thrown away: it does not trigger a font fetch and quietly measures whatever happens to
// be loaded, so repeated runs disagreed — including on the LATIN widths, which this change cannot
// touch. A measurement that moves when the thing it measures did not is not evidence of anything.
// Layout resolves against the real font pipeline once document.fonts.ready has settled.
//
// Two controls, because a test that only ever says YES is not a test:
//   - a bogus family MUST fall to the generic sans; if it instead matches the real one, canvas is
//     ignoring font-family and none of the other numbers mean anything;
//   - 400 vs 700 MUST differ for both scripts. That is the instrument demonstrating it can say NO —
//     without it, "600 equals 700" is also what you would get from a measurement that is blind.
const { connect, setup, nav, evaluate, sleep } = require('./_cdp.js');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';

const UK = 'Знання передається ґєї';   // exercises the Ukrainian-specific ґ є ї
const LAT = 'FlowOS delivers';

// The element is inserted, every variant is rendered once so the faces they need are actually
// requested, and only then — after fonts.ready has settled again — are the widths read.
// --sans is read from the live stylesheet rather than hardcoded, and an unresolved custom property
// returns "" — which the CSSOM then accepts silently, leaving the element on Times New Roman. That
// is what an early read of this probe actually measured, and it looked like a font-matching result
// rather than like a page that had not finished applying its stylesheet.
const PROBE = `(async () => {
  const sansOf = () => getComputedStyle(document.documentElement).getPropertyValue('--sans').trim();
  let sans = sansOf();
  for (let i = 0; i < 40 && !sans; i++) { await new Promise(r => setTimeout(r, 100)); sans = sansOf(); }
  if (!sans) return { error: '--sans never resolved — the page stylesheet was not applied' };
  const uk = ${JSON.stringify(UK)}, lat = ${JSON.stringify(LAT)};
  const bogus = '"NoSuchFontXYZ", sans-serif';
  const el = document.createElement('span');
  el.style.cssText = 'position:absolute;left:-9999px;top:0;font-size:64px;white-space:nowrap;letter-spacing:normal';
  document.body.appendChild(el);

  const variants = [];
  for (const [famKey, fam] of [['sans', sans], ['bogus', bogus]])
    for (const [scriptKey, text] of [['cyr', uk], ['lat', lat]])
      for (const w of [400, 500, 600, 700]) variants.push({ famKey, fam, scriptKey, text, w });

  const render = v => { el.style.fontFamily = v.fam; el.style.fontWeight = v.w; el.textContent = v.text; return el.getBoundingClientRect().width; };
  const sweep = () => variants.map(v => +render(v).toFixed(4));

  // Rendering a variant is what makes the browser ASK for its face, and document.fonts.ready can
  // settle before a load that pass N itself started has registered — measured here as a 500-weight
  // width that flipped between two identical runs. So: sweep, wait, sweep again, and only accept a
  // reading that two consecutive sweeps agree on exactly. A run that never settles says so rather
  // than reporting the last (possibly fallback) numbers as if they were the answer.
  // FontFaceSet.load is the only call that actually GUARANTEES a download; rendering alone merely
  // requests it, and with font-display:swap the fallback is what gets measured until it arrives.
  const preload = () => Promise.all([400, 500, 600, 700].flatMap(w =>
    [uk, lat].map(t => document.fonts.load(w + ' 64px "Zen Kaku Gothic New"', t).catch(() => null))));

  let prev = sweep(), cur = null, settled = false;
  for (let i = 0; i < 12 && !settled; i++) {
    await preload();
    await document.fonts.ready;
    await new Promise(r => setTimeout(r, 150));
    cur = sweep();
    settled = cur.every((n, j) => n === prev[j]);
    prev = cur;
  }

  const out = { settled };
  variants.forEach((v, j) => {
    const k = v.famKey === 'sans' ? v.scriptKey : 'controlBogus' + v.scriptKey[0].toUpperCase() + v.scriptKey.slice(1);
    (out[k] ||= {})['w' + v.w] = cur[j];
  });
  el.remove();
  return Object.assign(out, {
    sansToken: sans,
    fontsCheck: {
      cyr600: document.fonts.check('600 16px "Zen Kaku Gothic New"', 'Знання'),
      lat600: document.fonts.check('600 16px "Zen Kaku Gothic New"', 'FlowOS'),
    },
    resources: performance.getEntriesByType('resource')
      .filter(r => /fonts\\//.test(r.name))
      .map(r => r.name.split('/').pop()),
  });
})()`;

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send, {});
    await nav(send, BASE + '/', 3500);
    await evaluate(send, 'document.fonts.ready.then(()=>1)', { awaitPromise: true });
    await sleep(300);

    const r = await evaluate(send, PROBE, { awaitPromise: true });
    if (r.error) { console.log('ABORTED —', r.error); process.exitCode = 2; return; }
    console.log('--sans token :', r.sansToken);
    console.log('fonts.check 600 — cyr', r.fontsCheck.cyr600, '· lat', r.fontsCheck.lat600);
    console.log('cyrillic widths:', JSON.stringify(r.cyr));
    console.log('latin    widths:', JSON.stringify(r.lat));
    console.log('bogus cyr ctrl :', JSON.stringify(r.controlBogusCyr));
    console.log('bogus lat ctrl :', JSON.stringify(r.controlBogusLat));
    console.log('font files fetched:', r.resources.join(', ') || '(none)');

    const same = (a, b) => Math.abs(a - b) < 0.01;
    const checks = [
      ['control: two consecutive sweeps agreed — the faces had finished loading', r.settled],
      ['control: bogus family does NOT match the real one',
        !same(r.controlBogusCyr.w400, r.cyr.w400)],
      ['control: cyrillic 400 differs from 700 (the instrument can say NO)',
        !same(r.cyr.w400, r.cyr.w700)],
      ['control: latin 400 differs from 700',
        !same(r.lat.w400, r.lat.w700)],
      ['latin 600 resolves to the 700 face (no 600 exists)',
        same(r.lat.w600, r.lat.w700)],
      ['latin 600 stays INSIDE the family — not dropped to the next stack entry',
        !same(r.lat.w600, r.controlBogusLat.w600)],
      ['PARITY: cyrillic 600 resolves to the 700 face, same as latin',
        same(r.cyr.w600, r.cyr.w700)],
      ['cyrillic 500 is still its own face (400/500/700 all distinct)',
        !same(r.cyr.w500, r.cyr.w400) && !same(r.cyr.w500, r.cyr.w700)],
    ];

    let failed = 0;
    for (const [label, ok] of checks) {
      console.log((ok ? 'PASS  ' : 'FAIL  ') + label);
      if (!ok) failed++;
    }
    console.log(failed ? `\n${failed} check(s) FAILED` : '\nall checks passed');
    process.exitCode = failed ? 2 : 0;
  } finally {
    ws.close();
  }
})();
