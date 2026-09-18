// SPDX-License-Identifier: Apache-2.0
// #5869 / #5855 — does the serif Cyrillic now carry the same visual WEIGHT as the Latin beside it?
//
// `--serif` renders Latin from Zen Old Mincho and Cyrillic from Spectral under the same family name.
// Spectral's weight axis is steeper, so equal nominal weights do not produce equal colour, and the
// remap serves each slot from a deliberately LIGHTER Spectral file to compensate. This probe measures
// whether that worked, on the tree as it stands — the original evidence was taken before #5862,
// #5856 and #5859 merged, and a number measured on a tree that no longer exists is not evidence about
// the tree that does.
//
// WHAT IS MEASURED, and why it is not the advance width. Width tells you which font rendered; it says
// nothing about how HEAVY it looks. The letterform E/Е is identical in both scripts, so its vertical
// stem thickness relative to its own cap height is directly comparable across the two fonts — a pure
// colour measurement with the size difference divided out.
//
// THE INSTRUMENT HAD TO BE FIXED BEFORE IT COULD BE BELIEVED, and the fix is the reason for the median
// below. Taking the MINIMUM leftmost dark run over the whole glyph catches the tapering serif TIP, not
// the stem: it reported Mincho's stem SHRINKING from .1448 to .0966 as weight rose, which is
// impossible. An identical-input control passed straight through that error, because it measures the
// same artifact twice. A median over the glyph's middle band is what fixed it — E has three arms, but
// they are a minority of rows, so the median lands on the stem while the mean and the minimum do not.
//
// AND THE SAME TRAP BIT A SECOND TIME, one layer down. A first version of this probe rendered at 200px
// and counted whole thresholded pixels: the stem is then ~17px, so ONE pixel of quantization is ~6%,
// the same order as the effect being measured. It reported Latin 600 as THICKER than Latin 700 —
// impossible, and the giveaway, exactly as the shrinking stem was. Fixed by rendering at 600px and
// summing ALPHA coverage rather than counting thresholded pixels, which uses the antialiasing to
// recover sub-pixel width. Both controls passed under the broken version; neither would have caught
// it. The internal contradiction did.
const { connect, setup, nav, evaluate, sleep } = require('./_cdp.js');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const WEIGHTS = [400, 500, 600, 700];

const PROBE = `(async () => {
  const serif = getComputedStyle(document.documentElement).getPropertyValue('--serif').trim();
  if (!serif) return { error: '--serif never resolved — the page stylesheet was not applied' };

  // Canvas does not fetch fonts; it measures whatever is loaded. Load every face explicitly, for both
  // scripts, and report what the browser says it has before trusting a single pixel.
  await Promise.all(${JSON.stringify(WEIGHTS)}.flatMap(w =>
    ['E', 'Е'].map(ch => document.fonts.load(w + ' 200px "Zen Old Mincho"', ch).catch(() => null))));
  await document.fonts.ready;

  const PX = 600;
  const c = document.createElement('canvas');
  c.width = 1200; c.height = 1200;
  const g = c.getContext('2d', { willReadFrequently: true });

  // Returns { stem, cap } in pixels for one glyph at one weight, or null if nothing was drawn.
  const measure = (ch, weight) => {
    g.clearRect(0, 0, c.width, c.height);
    g.fillStyle = '#000';
    g.textBaseline = 'alphabetic';
    g.font = weight + ' ' + PX + 'px ' + serif;
    g.fillText(ch, 120, 900);
    const d = g.getImageData(0, 0, c.width, c.height).data;
    const alpha = (x, y) => d[(y * c.width + x) * 4 + 3] / 255;
    const dark = (x, y) => alpha(x, y) > 0.5;

    let top = -1, bottom = -1;
    for (let y = 0; y < c.height; y++) {
      let any = false;
      for (let x = 0; x < c.width && !any; x++) any = dark(x, y);
      if (any) { if (top < 0) top = y; bottom = y; }
    }
    if (top < 0) return null;
    const cap = bottom - top + 1;

    // The middle band only: the top and bottom 15% hold the serif flares, where the leftmost run is
    // the tip rather than the stem.
    const runs = [];
    for (let y = top + Math.round(cap * 0.15); y <= bottom - Math.round(cap * 0.15); y++) {
      let x = 0;
      while (x < c.width && alpha(x, y) < 0.02) x++;
      if (x >= c.width) continue;
      // Sum alpha across the run instead of counting pixels: a 0.4-covered edge pixel contributes
      // 0.4, which is what makes this sub-pixel rather than quantised to whole columns.
      let w = 0, q = x;
      while (q < c.width && alpha(q, y) >= 0.02) { w += alpha(q, y); q++; }
      runs.push(w);
    }
    if (runs.length < 10) return null;
    runs.sort((a, b) => a - b);
    // Median, NOT min and NOT mean: E's three arms merge with the stem on their own rows and would
    // drag a mean upward, while the min lands on the serif taper.
    const stem = runs[Math.floor(runs.length / 2)];
    return { stem, cap, stemPerCap: +(stem / cap).toFixed(4) };
  };

  const rows = ${JSON.stringify(WEIGHTS)}.map(w => {
    const lat = measure('E', w), cyr = measure('Е', w);
    return {
      weight: w,
      lat: lat && lat.stemPerCap, cyr: cyr && cyr.stemPerCap,
      latCap: lat && lat.cap, cyrCap: cyr && cyr.cap,
      ratio: lat && cyr ? +(cyr.stemPerCap / lat.stemPerCap).toFixed(3) : null,
    };
  });

  // Controls.
  const a = measure('E', 400), b = measure('E', 400);
  const identical = a && b ? +(a.stemPerCap / b.stemPerCap).toFixed(4) : null;
  const m400 = measure('E', 400), m700 = measure('E', 700);
  const weightSpread = m400 && m700 ? +(m700.stemPerCap / m400.stemPerCap).toFixed(3) : null;

  return {
    serifToken: serif,
    rows,
    identical,
    weightSpread,
    fontsCheck: {
      lat: document.fonts.check('700 16px "Zen Old Mincho"', 'E'),
      cyr: document.fonts.check('700 16px "Zen Old Mincho"', 'Е'),
    },
    spectralFetched: performance.getEntriesByType('resource')
      .map(r => r.name.split('/').pop()).filter(n => n.startsWith('spectral-')),
  };
})()`;

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send, {});
    await nav(send, BASE + '/', 3500);
    await evaluate(send, 'document.fonts.ready.then(()=>1)', { awaitPromise: true });
    await sleep(600);

    const r = await evaluate(send, PROBE, { awaitPromise: true });
    if (r.error) { console.log('ABORTED —', r.error); process.exitCode = 2; return; }

    console.log(`--serif = ${r.serifToken}`);
    console.log(`fonts.check 700 — latin ${r.fontsCheck.lat} · cyrillic ${r.fontsCheck.cyr}`);
    console.log(`spectral files fetched: ${[...new Set(r.spectralFetched)].join(', ') || '(none)'}`);
    console.log('\n  wt   latin stem/cap   cyr stem/cap   ratio cyr/lat   (before the remap)');
    const before = { 400: 1.130, 500: 1.183, 600: 1.308, 700: 1.249 };
    for (const x of r.rows) {
      console.log(`  ${x.weight}      ${String(x.lat).padEnd(10)}     ${String(x.cyr).padEnd(10)}     ${String(x.ratio).padEnd(8)}        ${before[x.weight]}`);
    }
    console.log(`\n  control — identical input measured twice: ${r.identical}`);
    console.log(`  control — Mincho 700 / Mincho 400 stem: ${r.weightSpread}`);

    const measured = r.rows.filter(x => x.ratio !== null);
    const worst = measured.length ? Math.max(...measured.map(x => Math.abs(x.ratio - 1))) : null;

    const checks = [
      ['control: every weight produced a measurement (a null reads as "no defect")',
        measured.length === WEIGHTS.length],
      ['control: the same input measured twice gives exactly 1.0000 — the instrument is deterministic',
        r.identical === 1],
      // The contradiction that caught the quantised version: stem thickness must rise monotonically
      // with nominal weight within ONE font. If it does not, the instrument is wrong and nothing it
      // says about the cross-script ratio means anything.
      ['control: Latin stem rises monotonically 400 < 500 < 600 < 700 within Mincho itself',
        measured.every((x, i) => i === 0 || x.lat > measured[i - 1].lat)],
      ['control: the instrument can SEE weight — Mincho 700 is thicker than Mincho 400',
        r.weightSpread !== null && r.weightSpread > 1.05],
      ['control: the browser has both scripts of the family at weight 700',
        r.fontsCheck.lat === true && r.fontsCheck.cyr === true],
      ['control: the remap is what is being measured — spectral-600 is NOT fetched',
        !r.spectralFetched.includes('spectral-600-cyrillic.woff2')],
      ['PARITY: every slot is within 10% of equal colour (was 13%-31% before the remap)',
        worst !== null && worst <= 0.10],
      ['every slot improved on its pre-remap ratio',
        measured.every(x => Math.abs(x.ratio - 1) < Math.abs(before[x.weight] - 1))],
    ];

    let failed = 0;
    for (const [label, ok] of checks) { console.log((ok ? 'PASS  ' : 'FAIL  ') + label); if (!ok) failed++; }
    console.log(failed ? `\n${failed} check(s) FAILED` : `\nall checks passed — worst case ${(worst * 100).toFixed(1)}% off parity`);
    process.exitCode = failed ? 2 : 0;
  } finally {
    ws.close();
  }
})();
