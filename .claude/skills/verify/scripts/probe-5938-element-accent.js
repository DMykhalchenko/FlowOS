// SPDX-License-Identifier: Apache-2.0
//
// #5938 v4 — wire the discipline-element accent that the canon already specifies and the code never
// implemented.
//
// FlowCard computes _elementClass = "fc-card--{element}" and renders it on every row. A broad search
// of every .css/.razor/.scss under src/Web finds NO rule for .fc-card--wood|fire|water|earth|metal|
// default — the class styles nothing. FlowCard.razor.css's own header describes it as live:
// "Discipline element accent: gradient -20% (rgba fixed-stop, 0 to 56%) per TRC-FEED-VOCAB-001.
// No left colour bar." So this overlay implements the SPECIFIED thing rather than inventing one,
// and the canon's "no left colour bar" is why it is a soft horizontal gradient and not a stripe.
//
// Dropped at the owner's instruction (2026-09-19): the background day-numeral and the text glow.
// Kept: the day as a tone zone.
//
// Colours come from the five theme-aware element tokens via color-mix, never a hardcoded hex (#2458).
//
// Usage: node probe-5938-element-accent.js <cdpPort> <base> <email> <pass> <outDir> <WxH> <group> [theme]
const path = require('path');
const fs = require('fs');
const {
  connect, setup, nav, evaluate, setTheme, setDeviceMetrics,
  fillAndSubmitLogin, clickSelector,
} = require('./_cdp');

const [, , port, base, email, pass, outDir, vp, group, theme = 'light'] = process.argv;
const [W, H] = (vp || '390x844').split('x').map(Number);

const APPLY = `(() => {
  const fd = document.querySelector('.fd');
  if (!fd) return JSON.stringify({ error: 'no .fd', href: location.href });

  const els = ['wood', 'fire', 'water', 'earth', 'metal'];
  const rules = [
    '.fd-day { display: none !important; }',
    '.p-band { position: relative; display: flex; flex-direction: column; gap: var(--space-2); padding: 10px 0 14px; }',
    '.p-band--alt { background: var(--paper-1); }',
  ];
  // The accent is a gradient FROM THE LEFT that dies out by 56%, per TRC-FEED-VOCAB-001. It is not a
  // bar: a hard-edged strip would be a stroke, which canon 0.2 refuses ("Curved edges/auras = tonal
  // gradients, never strokes").
  for (const e of els) {
    rules.push('.fd .fc-card--' + e + ' { background-image: linear-gradient(to right,' +
      ' color-mix(in srgb, var(--' + e + ') 22%, transparent) 0%,' +
      ' color-mix(in srgb, var(--' + e + ') 0%, transparent) 56%); }');
  }
  // No discipline -> the SYSTEM tone, not a colour that would claim one.
  rules.push('.fd .fc-card--default { background-image: linear-gradient(to right,' +
    ' color-mix(in srgb, var(--sumi) 7%, transparent) 0%,' +
    ' color-mix(in srgb, var(--sumi) 0%, transparent) 56%); }');

  const css = document.createElement('style');
  css.textContent = rules.join('\\n');
  document.head.appendChild(css);

  const kids = [...fd.children];
  const groups = []; let cur = null;
  for (const el of kids) {
    if (el.classList.contains('fd-day')) { cur = { rows: [] }; groups.push(cur); }
    else if (el.classList.contains('fd-item')) {
      if (!cur) { cur = { rows: [] }; groups.push(cur); }
      cur.rows.push(el);
    }
  }
  let banded = 0;
  groups.forEach((g, i) => {
    if (!g.rows.length) return;
    const band = document.createElement('div');
    band.className = 'p-band' + (i % 2 ? ' p-band--alt' : '');
    g.rows[0].parentNode.insertBefore(band, g.rows[0]);
    g.rows.forEach(r => band.appendChild(r));
    banded++;
  });
  return JSON.stringify({ bands: banded });
})()`;

const MEASURE = `(() => {
  const cards = [...document.querySelectorAll('.fd .fc-card')];
  const cls = {}; const painted = {};
  cards.forEach(c => {
    const m = (c.className.match(/fc-card--(wood|fire|water|earth|metal|default)/) || [])[1] || 'NONE';
    cls[m] = (cls[m] || 0) + 1;
    const bg = getComputedStyle(c).backgroundImage;
    if (bg && bg !== 'none') painted[m] = (painted[m] || 0) + 1;
  });
  return JSON.stringify({
    cards: cards.length,
    elementClassesOnRows: cls,          // proves the class IS emitted
    rowsActuallyPainted: painted,       // proves the rule now matches it
    distinctElements: Object.keys(cls).length,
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
  // BEFORE: the classes are already there and nothing paints them. This is the control that makes the
  // after-state meaningful — and it is the finding itself.
  console.log('BEFORE ' + await evaluate(send, MEASURE));
  let d = (await send('Page.captureScreenshot', { format: 'png' })).data;
  fs.writeFileSync(path.join(outDir, `before-${group}-${W}-${theme}.png`), Buffer.from(d, 'base64'));

  console.log('APPLIED ' + await evaluate(send, APPLY));
  await new Promise(r => setTimeout(r, 700));
  console.log('AFTER  ' + await evaluate(send, MEASURE));
  d = (await send('Page.captureScreenshot', { format: 'png' })).data;
  fs.writeFileSync(path.join(outDir, `after-${group}-${W}-${theme}.png`), Buffer.from(d, 'base64'));
  console.log('captured ' + outDir);
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
