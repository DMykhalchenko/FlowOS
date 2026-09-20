// SPDX-License-Identifier: Apache-2.0
//
// #5938 v7 (owner, 2026-09-19) — the accent is built from the row's own HORIZONTAL MIDLINE and decays
// to the right, instead of being a vertical edge at the left margin.
//
// One gradient replaces v6's two layers (vertical edge + separate wash): an ellipse anchored at
// left-center is brightest on the midline at the left margin and falls off both rightward and away
// from that line. That is the shape the owner described, and it removes the last thing in this
// treatment that still read as an edge — v6 was a tapered bar, this has no bar at all.
//
// Canon: this is unambiguously "auras = tonal gradients, never strokes" (0.2). It terminates nowhere,
// so 6a-edge's rule about hard ends cannot be violated by construction — unlike v6, which needed its
// ends tapered by hand after the first cut squared them off.
//
// Intensity rides --fd-row, the row's own view timeline, so it peaks exactly where fd-line lights.
// No second notion of "focused" is introduced anywhere.
//
// No backticks in this file: the CSS lives inside template literals and that has bitten repeatedly.
const path = require('path');
const fs = require('fs');
const {
  connect, setup, nav, evaluate, setTheme, setDeviceMetrics,
  fillAndSubmitLogin, clickSelector,
} = require('./_cdp');

const [, , port, base, email, pass, outDir, vp, group, theme = 'light'] = process.argv;
const [W, H] = (vp || '390x844').split('x').map(Number);

const APPLY = `(() => {
  if (!document.querySelector('.fd')) return JSON.stringify({ error: 'no .fd', href: location.href });
  const els = ['wood', 'fire', 'water', 'earth', 'metal'];
  const r = [];
  for (const e of els) r.push('.fd .fc-card--' + e + ' { --el-accent: var(--' + e + '); }');
  r.push('.fd .fc-card--default { --el-accent: var(--sumi); }');

  // REACH AND ALPHA, measured not guessed. The first cut used 38-58% radius at 10-34% alpha and the
  // pixel profile showed it dying by x=8% of the row width — visually identical to the v6 bar, which
  // is exactly what the owner reported seeing. The decay has to carry most of the way across the row
  // for "fades toward the right edge" to be a true description, so the radius is now most of the
  // width and the falloff stop is pushed to the rim.
  const ell = (pct, reach) =>
    'radial-gradient(ellipse ' + reach + ' 150% at left center,' +
    ' color-mix(in srgb, var(--el-accent) ' + pct + '%, transparent) 0%,' +
    ' color-mix(in srgb, var(--el-accent) ' + Math.round(pct/3) + '%, transparent) 45%,' +
    ' rgba(0,0,0,0) 100%)';

  // At rest the axis is barely there; approaching focus it strengthens and reaches further right.
  // The marks are fd-depth's own (19/40/50/60/81), so row, line and accent share one progress.
  r.push('@keyframes p-axis {' +
    ' 0%,19%   { background-image: ' + ell(16, '75%') + '; }' +
    ' 40%      { background-image: ' + ell(30, '88%') + '; }' +
    ' 50%      { background-image: ' + ell(48, '100%') + '; }' +
    ' 60%      { background-image: ' + ell(30, '88%') + '; }' +
    ' 81%,100% { background-image: ' + ell(16, '75%') + '; }' +
    '}');
  r.push('.fd .fd-item .fc-card { padding-left: 10px; background-repeat: no-repeat;' +
         ' animation: p-axis linear both; animation-timeline: --fd-row;' +
         ' animation-range: cover 0% cover 100%; }');

  const s = document.createElement('style');
  s.textContent = r.join('\\n');
  document.head.appendChild(s);
  return JSON.stringify({ rulesAdded: r.length });
})()`;

// Reads the STRONGEST stop of the layer, never the first: with a soft gradient the first stop can be
// the faint tip, and a first-stop reader then returns ~0 for a perfectly visible accent — which is
// indistinguishable from "it is not rendering". v6's reader had exactly that defect.
const MEASURE = `(() => {
  const cards = [...document.querySelectorAll('.fd .fc-card')];
  const read = c => {
    const b = getComputedStyle(c).backgroundImage || '';
    if (b === 'none') return { alpha: 0, radial: false };
    const stops = b.match(/rgba?\\([^)]*\\)/g) || [];
    let a = 0;
    for (const st of stops) {
      const n = st.match(/[\\d.]+/g) || [];
      const v = n.length === 4 ? parseFloat(n[3]) : (n.length === 3 ? 1 : 0);
      if (v > a) a = v;
    }
    return { alpha: a, radial: /radial-gradient/.test(b) };
  };
  const all = cards.map(read);
  const strong = all.filter(x => x.alpha > 0.02);
  return JSON.stringify({
    cards: cards.length,
    perCardAlpha: all.map(x => +x.alpha.toFixed(3)),
    radialLayers: all.filter(x => x.radial).length,
    peakAlpha: all.length ? +Math.max(...all.map(x => x.alpha)).toFixed(3) : null,
    accentVaries: new Set(all.map(x => +x.alpha.toFixed(3))).size > 1,
    strongCards: strong.length,
  });
})()`;

(async () => {
  const { send, ws } = await connect(Number(port));
  await setup(send, {});
  await setDeviceMetrics(send, W, H);
  await setTheme(send, base, theme);
  await nav(send, base + '/account/sign-in');
  await fillAndSubmitLogin(send, email, pass);
  await nav(send, `${base}/me/feed?group=${group}`, 3500);
  await clickSelector(send, '[data-cc-accept-all]').catch(() => {});
  await new Promise(r => setTimeout(r, 900));
  fs.mkdirSync(outDir, { recursive: true });

  console.log('BEFORE ' + await evaluate(send, MEASURE));
  console.log('APPLIED ' + await evaluate(send, APPLY));
  await new Promise(r => setTimeout(r, 900));
  console.log('AFTER  ' + await evaluate(send, MEASURE));

  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  const out = path.join(outDir, `axis-${group}-${W}-${theme}.png`);
  fs.writeFileSync(out, Buffer.from(data, 'base64'));
  console.log('captured ' + out);
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
