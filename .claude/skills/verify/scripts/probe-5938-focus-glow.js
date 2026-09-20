// SPDX-License-Identifier: Apache-2.0
//
// #5938 — conceptual overlay v2. Three changes on top of probe-5938-day-bands.js:
//
//   1. THE BAND LOSES ITS RADIUS. v1 gave it border-radius:14px and that made it a CARD — the exact
//      thing §6a refuses ("lines and tone, not cards"), whose only exceptions are button groups. A
//      day is a ZONE: a full-bleed tone step with no corner and no edge.
//   2. THE NUMERAL MOVES LEFT. In v1 it sat behind the right column, under the time and the chevron —
//      the busiest part of the row. It belongs where nothing else is.
//   3. THE FOCUS ROW IS LIT FROM BELOW, by the line that already lights it. fd-line at its 50% mark
//      already carries `box-shadow: 0 0 9px var(--take-glow)`; this raises that glow into the row, so
//      the row reads as lit BY the line rather than merely adjacent to it.
//
// The glow is a BACKGROUND GRADIENT, never a box-shadow. §2 forbids "box-shadow for depth" and in the
// same breath permits auras as "tonal gradients, never strokes" — a gradient is on the permitted side
// of that distinction by construction, rather than by an argument about intent.
//
// It also assigns green NO new meaning: the focus line is already green and already means "this is
// the row at зараз". The glow extends that one meaning. It is deliberately NOT the "needs action"
// marker — green in this product already means done/paid/attended/booked, so using it for "do this"
// would invert it (owner, 2026-09-19).
//
// Usage: node probe-5938-focus-glow.js <cdpPort> <base> <email> <pass> <outDir> <WxH> <group> [theme]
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
  // A missing drum has several causes that look identical in a one-word error — still on the sign-in
  // door, sat on the disciplines gate, or simply not rendered yet. Say which.
  if (!fd) return JSON.stringify({
    error: 'no .fd',
    href: location.href,
    onSignInDoor: !!document.querySelector('input[name="PhoneNumber"], .auth-sheet'),
    onDisciplinesGate: !!document.querySelector('.disc-gate'),
    bodyStart: document.body.innerText.trim().slice(0, 120),
  });

  let kf = null;
  for (const sheet of document.styleSheets) {
    let rules; try { rules = sheet.cssRules; } catch { continue; }
    for (const r of rules || []) {
      if (r.type === CSSRule.KEYFRAMES_RULE && r.name.startsWith('fd-depth')) { kf = r.name; break; }
    }
    if (kf) break;
  }

  // The glow rides the ROW's own view timeline, so it peaks exactly where fd-line lights — one
  // progress for row, line and glow, which is why fd-item declares --fd-row in the first place.
  const glowKf = 'p-glow';
  const css = document.createElement('style');
  css.textContent = [
    '.fd-day { display: none !important; }',
    // A day is a zone: tone step, full bleed, no corner, no stroke.
    '.p-band { position: relative; display: flex; flex-direction: column; gap: var(--space-2);',
    '          padding: 10px 0 14px; }',
    '.p-band--alt { background: var(--paper-1); }',
    // Numeral on the ground, at the LEFT gutter where no row content sits.
    '.p-band::before { content: attr(data-day); position: absolute; left: 4px; top: 0;',
    '                  font: 700 58px/1 var(--sans); color: var(--sumi);',
    '                  opacity: .05; pointer-events: none; z-index: 0; }',
    '.p-band > * { position: relative; z-index: 1; }',
    // v3 (owner): the CARD TEXT lights, not the plane. v2 put the day-band tone and the focus glow
    // both on the PLANE, so the two jobs shared one channel again — the very thing this whole
    // direction is trying to stop. Ink for focus, plane for the day.
    '@keyframes ' + glowKf + ' {',
    '  0%,40%   { text-shadow: 0 0 0 rgba(0,0,0,0); }',
    '  50%      { text-shadow: 0 0 10px var(--take-glow); }',
    '  60%,100% { text-shadow: 0 0 0 rgba(0,0,0,0); }',
    '}',
    // Specificity, not creativity: Blazor scoped CSS emits .fd-item[b-HASH] at (0,2,0), so a plain
    // .fd-item rule at (0,1,0) LOSES and the second animation silently never runs — measured
    // rowsCarryingGlow:0 while everything else reported success. .fd .p-band .fd-item is (0,3,0).
    // (No backticks anywhere in this string: it is a template literal.)
    '.fd .p-band .fd-item { animation: ' + kf + ' linear both;',
    '           animation-timeline: --fd-row; animation-range: cover 0% cover 100%; }',
    // The glow rides the ROW's timeline but is declared on the TITLE, so the ink lights and the
    // plane is left entirely to the day band.
    '.fd .p-band .fd-item .fc-title { animation: ' + glowKf + ' linear both;',
    '           animation-timeline: --fd-row; animation-range: cover 0% cover 100%; }',
  ].join('\\n');
  document.head.appendChild(css);

  const kids = [...fd.children];
  const groups = []; let cur = null;
  for (const el of kids) {
    if (el.classList.contains('fd-day')) { cur = { day: el.textContent.trim(), rows: [] }; groups.push(cur); }
    else if (el.classList.contains('fd-item')) {
      if (!cur) { cur = { day: '', rows: [] }; groups.push(cur); }
      cur.rows.push(el);
    }
  }
  let banded = 0;
  groups.forEach((g, i) => {
    if (!g.rows.length) return;
    const band = document.createElement('div');
    band.className = 'p-band' + (i % 2 ? ' p-band--alt' : '');
    band.setAttribute('data-day', (g.day.match(/\\d+/) || [''])[0]);
    g.rows[0].parentNode.insertBefore(band, g.rows[0]);
    g.rows.forEach(r => band.appendChild(r));
    banded++;
  });

  return JSON.stringify({ bands: banded, depthKeyframe: kf, glowKeyframe: glowKf });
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
  await new Promise(r => setTimeout(r, 900));

  // Controls. A glow that never lights and a glow that lights everywhere look the same in a summary,
  // so measure BOTH that some row carries it and that not every row does.
  console.log('GLOW ' + await evaluate(send, `(() => {
    const rows=[...document.querySelectorAll('.fd-item')];
    const ts = r => { const t=r.querySelector('.fc-title'); return t?getComputedStyle(t).textShadow:'none'; };
    const lit = rows.filter(r => ts(r) !== 'none' && !/ 0px 0px 0px /.test(ts(r)) && !/rgba\\(0, 0, 0, 0\\)/.test(ts(r)));
    const radius = document.querySelector('.p-band');
    return JSON.stringify({
      rows: rows.length,
      rowsCarryingGlow: lit.length,
      glowIsSelective: lit.length > 0 && lit.length < rows.length,
      sampleGlow: lit[0] ? ts(lit[0]).slice(0, 90) : null,
      bandBorderRadius: radius ? getComputedStyle(radius).borderRadius : null,
      usesBoxShadow: rows.some(r => getComputedStyle(r).boxShadow !== 'none'),
      plainesLeftToTheDay: rows.every(r => getComputedStyle(r).backgroundImage === 'none'),
    });
  })()`));

  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  const out = path.join(outDir, `glow-${group}-${W}-${theme}.png`);
  fs.writeFileSync(out, Buffer.from(data, 'base64'));
  console.log('captured ' + out);
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
