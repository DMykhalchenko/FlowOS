// SPDX-License-Identifier: Apache-2.0
// #5858 — do the landing's three uppercase labels now agree with each other and with canon?
//
// The measurement that matters here is not "does the stylesheet say 500". It is what the browser
// RESOLVES, because this issue exists precisely because a declared weight and a rendered weight had
// come apart: Zen Kaku Gothic Antique declares 400/500/700 only, so the eyebrow's `600` and the
// instrument label's `700` were both resolving to the 700 face and rendering IDENTICALLY. Two
// components that looked different in the stylesheet were the same on screen, and a check on the
// declared values would have called that a two-tier hierarchy.
//
// So every assertion below reads a computed style off a live element, and the weight assertion is
// paired with a RENDERED one: the two label tiers must differ in advance width at equal size, which
// is the thing a reader can actually see and which `font-weight: 500 vs 700` in a stylesheet does not
// guarantee.
const { connect, setup, nav, evaluate, sleep, setDeviceMetrics } = require('./_cdp.js');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';

const PROBE = `(async () => {
  const sansOf = () => getComputedStyle(document.documentElement).getPropertyValue('--sans').trim();
  let sans = sansOf();
  for (let i = 0; i < 40 && !sans; i++) { await new Promise(r => setTimeout(r, 100)); sans = sansOf(); }
  if (!sans) return { error: '--sans never resolved — the page stylesheet was not applied' };
  await document.fonts.ready;

  const read = sel => [...document.querySelectorAll(sel)].map(e => {
    const cs = getComputedStyle(e);
    return {
      family: cs.fontFamily, size: parseFloat(cs.fontSize), weight: cs.fontWeight,
      tracking: cs.letterSpacing, transform: cs.textTransform, color: cs.color,
      text: (e.textContent || '').trim().slice(0, 18),
    };
  });

  // The rendered discriminator: same string, same size, the two tiers' resolved weights. If the
  // stylesheet's 500 is silently rounding somewhere, these widths come out equal.
  const el = document.createElement('span');
  el.style.cssText = 'position:absolute;left:-9999px;top:0;font-size:40px;white-space:nowrap;text-transform:uppercase;letter-spacing:.08em';
  el.style.fontFamily = getComputedStyle(document.documentElement).getPropertyValue('--num').trim();
  document.body.appendChild(el);
  const widthAt = w => { el.style.fontWeight = w; el.textContent = 'НАВІЩО ЦЕ ІСНУЄ'; return +el.getBoundingClientRect().width.toFixed(2); };
  const rendered = { w400: widthAt(400), w500: widthAt(500), w600: widthAt(600), w700: widthAt(700) };
  el.remove();

  return {
    section: read('.lp-label--section'),
    card: read('.lp-label--card'),
    navLabel: read('.lp-label--nav'),
    stale: {
      eyebrow: document.querySelectorAll('.lp-eyebrow').length,
      instrument: document.querySelectorAll('.lp-instrument-label').length,
      footerTitle: document.querySelectorAll('.lp-footer-group-title').length,
    },
    instrumentH3: read('.lp-instrument h3').map(h => h.size),
    numToken: getComputedStyle(document.documentElement).getPropertyValue('--num').trim(),
    rendered,
  };
})()`;

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send, {});
    await setDeviceMetrics(send, 1440, 900);
    await nav(send, BASE + '/', 3500);
    await evaluate(send, 'document.fonts.ready.then(()=>1)', { awaitPromise: true });
    await sleep(500);

    const r = await evaluate(send, PROBE, { awaitPromise: true });
    if (r.error) { console.log('ABORTED —', r.error); process.exitCode = 2; return; }

    const show = (name, rows) => rows.forEach(x =>
      console.log(`  ${name.padEnd(8)} ${String(x.size).padStart(4)}px  w${x.weight}  ${x.tracking.padEnd(7)} ${x.transform.padEnd(9)} ${x.color.padEnd(18)} «${x.text}»`));
    show('section', r.section);
    show('card', r.card);
    show('nav', r.navLabel);
    console.log(`  --num = ${r.numToken}`);
    console.log(`  instrument h3 sizes: ${r.instrumentH3.join(', ')}`);
    console.log(`  rendered width of one label string by weight: ${JSON.stringify(r.rendered)}`);
    console.log(`  stale classes still in the DOM: ${JSON.stringify(r.stale)}`);

    const all = [...r.section, ...r.card, ...r.navLabel];
    const isNum = f => f.includes('Zen Kaku Gothic Antique');
    const checks = [
      ['control: all three label tiers were found (3 section, 3 card, 4 nav)',
        r.section.length === 3 && r.card.length === 3 && r.navLabel.length === 4],
      ['control: the weight axis is measurable — 400 and 700 render different widths',
        r.rendered.w400 !== r.rendered.w700],
      ['no stale label class is left rendering anywhere on the page',
        r.stale.eyebrow === 0 && r.stale.instrument === 0 && r.stale.footerTitle === 0],
      ['OWNER RULING: every label resolves to --num, none to serif',
        all.every(x => isNum(x.family))],
      ['every label is uppercase with POSITIVE tracking (the global -0.01em would invert it)',
        all.every(x => x.transform === 'uppercase' && parseFloat(x.tracking) > 0)],
      ['weight is 500 everywhere — one answer, not 600 here and 700 there',
        all.every(x => x.weight === '500')],
      ['RENDERED: 500 is genuinely lighter than 700, so the weight choice reaches the screen',
        r.rendered.w500 !== r.rendered.w700],
      ['two tiers, not one: section 13px, card and nav 12px',
        r.section.every(x => x.size === 13) && r.card.every(x => x.size === 12) && r.navLabel.every(x => x.size === 12)],
      ['the smaller tier carries the wider 0.10em tracking',
        [...r.card, ...r.navLabel].every(x => Math.abs(parseFloat(x.tracking) - 1.2) < 0.05)],
      ['the card label sits at ~0.71 of its h3 — the h3 moved to 17px with it',
        r.instrumentH3.length === 3 && r.instrumentH3.every(s => s === 17)],
      ['the nav label stays muted rather than take-coloured',
        r.navLabel.every(x => x.color !== r.section[0].color)],
    ];

    let failed = 0;
    for (const [label, ok] of checks) { console.log((ok ? 'PASS  ' : 'FAIL  ') + label); if (!ok) failed++; }
    console.log(failed ? `\n${failed} check(s) FAILED` : '\nall checks passed');
    process.exitCode = failed ? 2 : 0;
  } finally {
    ws.close();
  }
})();
