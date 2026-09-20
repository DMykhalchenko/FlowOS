// SPDX-License-Identifier: Apache-2.0
//
// #5938 — conceptual overlay: the day stops being a LINE and becomes GROUND.
//
//   · each day is a zone, separated from its neighbour by one quiet tone step (§0.2: "Zones/planes
//     are separated by a quiet step of tone, never by a divider line, frame, or drop-shadow")
//   · the day's number renders large and faint ON the ground, behind the rows — legal as DECORATION
//     (§2: "decoration may dissolve"), and it is decoration because the row already states its own
//     date (#2481's own finding: the scroll-back was never ambiguous per row, it lacked STRUCTURE)
//   · .fd-day's rule is deleted outright — not dimmed, not receded: it stops existing
//
// Three channels, three jobs, none carrying two: line = next row · tone = next day · opacity = distance.
//
// The ACTION-TONE half is a visual placeholder and is labelled as one at runtime: there is no
// "needs action" predicate in the product yet — that is the domain taxonomy this issue proposes, not
// something this overlay can honestly infer. Rows are picked by position purely to show the effect.
//
// Usage: node probe-5938-day-bands.js <cdpPort> <base> <email> <pass> <outDir> <WxH> <group> [theme]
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
  if (!fd) return JSON.stringify({ error: 'no .fd' });

  const css = document.createElement('style');
  css.textContent = [
    // The divider stops existing — label and rule both.
    '.fd-day { display: none !important; }',
    // A day is a ZONE: one quiet tone step against its neighbour, no stroke anywhere.
    '.p-band { position: relative; display: flex; flex-direction: column; gap: var(--space-2);',
    '          padding: 10px 0 14px; border-radius: 14px; }',
    '.p-band--alt { background: var(--paper-1); }',
    // The numeral sits on the ground, behind every row, and never intercepts a tap.
    '.p-band::before { content: attr(data-day); position: absolute; right: 10px; top: 2px;',
    '                  font: 700 64px/1 var(--sans); color: var(--sumi);',
    '                  opacity: .05; pointer-events: none; z-index: 0; }',
    '.p-band > * { position: relative; z-index: 1; }',
    // Placeholder only — see the header comment. Not a predicate.
    '.p-act .fc-title { color: var(--take) !important; }',
  ].join('\\n');
  document.head.appendChild(css);

  // Group consecutive rows by the day their own .fd-day announced, then wrap each group in a band.
  const kids = [...fd.children];
  const groups = [];
  let cur = null;
  for (const el of kids) {
    if (el.classList.contains('fd-day')) {
      cur = { day: el.textContent.trim(), rows: [] };
      groups.push(cur);
    } else if (el.classList.contains('fd-item')) {
      if (!cur) { cur = { day: '', rows: [] }; groups.push(cur); }
      cur.rows.push(el);
    }
  }

  let banded = 0;
  groups.forEach((g, i) => {
    if (!g.rows.length) return;
    const band = document.createElement('div');
    band.className = 'p-band' + (i % 2 ? ' p-band--alt' : '');
    // The numeral is the day-of-month alone: "18 вересня" -> "18".
    band.setAttribute('data-day', (g.day.match(/\\d+/) || [''])[0]);
    g.rows[0].parentNode.insertBefore(band, g.rows[0]);
    g.rows.forEach(r => band.appendChild(r));
    banded++;
  });

  // Visual placeholder for "this one needs you" — position-picked, NOT derived from any state.
  const rows = [...document.querySelectorAll('.fd-item')];
  [2, 9].forEach(i => rows[i] && rows[i].classList.add('p-act'));

  return JSON.stringify({
    bands: banded,
    dividersRemaining: [...document.querySelectorAll('.fd-day')].filter(d => d.offsetParent !== null).length,
    actionToneRows: document.querySelectorAll('.p-act').length,
    actionTonePredicate: 'PLACEHOLDER — picked by position, no domain state exists yet',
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
  console.log('APPLIED ' + await evaluate(send, APPLY));
  await new Promise(r => setTimeout(r, 800));

  // The worst case for the watermark is a RECEDED row sitting on the toned band: row opacity and
  // band tone stack. Measure it rather than assume it — #3572 is the precedent for what assuming costs.
  console.log('CONTRAST ' + await evaluate(send, `(() => {
    const rows=[...document.querySelectorAll('.fd-item')];
    const op=el=>Number(getComputedStyle(el).opacity);
    const dim=rows.filter(r=>op(r)<=0.7);
    const onAlt=dim.filter(r=>r.closest('.p-band--alt'));
    const t=onAlt[0]&&onAlt[0].querySelector('.fc-title');
    return JSON.stringify({
      recededRows:dim.length, recededOnTonedBand:onAlt.length,
      worstRowOpacity: rows.length?+Math.min(...rows.map(op)).toFixed(3):null,
      sampleTitleColor: t?getComputedStyle(t).color:null,
      bandBg: onAlt[0]?getComputedStyle(onAlt[0].closest('.p-band--alt')).backgroundColor:null,
    });
  })()`));

  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(path.join(outDir, `bands-${group}-${W}-${theme}.png`), Buffer.from(data, 'base64'));
  console.log('captured ' + path.join(outDir, `bands-${group}-${W}-${theme}.png`));
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
