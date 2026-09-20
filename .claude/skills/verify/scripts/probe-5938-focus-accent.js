// SPDX-License-Identifier: Apache-2.0
//
// #5938 v5 (owner, 2026-09-19) — the discipline gradient marks the row IN FOCUS, not every row.
//
// Why this is better than v4's paint-everything, measured rather than argued: in the studio cell all
// 6 rows resolve to the SAME element (one class, one teacher, one name hash), so a per-row accent
// produced one colour six times and differentiated nothing. Tinting only the focused row makes the
// accent independent of whether the cell's rows happen to share a discipline.
//
// It also replaces v3's text glow, which was measured invisible in BOTH themes: a halo has no
// contrast to work with around a glyph, whereas a wash on the plane does.
//
// The alpha rides --fd-row, the row's own view timeline, so the accent peaks exactly where fd-line
// lights. One progress for row, line and accent — no second notion of "focused".
//
// Day bands are deliberately OFF here: one variable at a time. Whether the plane can carry BOTH the
// day zone and the focus accent is an open question for the owner, not something to smuggle in.
//
// Usage: node probe-5938-focus-accent.js <cdpPort> <base> <email> <pass> <outDir> <WxH> <group> [theme]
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
  const rules = [];
  // Each element class contributes only its HUE; the focus animation owns the alpha.
  for (const e of els) rules.push('.fd .fc-card--' + e + ' { --el-accent: var(--' + e + '); }');
  // No discipline on the item -> the system tone. A hashed stand-in would make the UI assert a
  // discipline the data never stated, which is invisible only while nothing paints it.
  rules.push('.fd .fc-card--default { --el-accent: var(--sumi); }');

  // Keyframe text proven live before being trusted: a diagnostic run confirmed animationName,
  // animationTimeline and --el-accent all resolve with exactly this shape. Both endpoints are written
  // as rgba(0,0,0,0) rather than the transparent keyword so the two gradients interpolate as the
  // same value type. (No backticks in this file: every comment here sits inside a template literal,
  // and this is the fourth time that has bitten.)
  rules.push('@keyframes p-accent {' +
    '  0%,40%   { background-image: linear-gradient(to right, rgba(0,0,0,0) 0%, rgba(0,0,0,0) 56%); }' +
    '  50%      { background-image: linear-gradient(to right, color-mix(in srgb, var(--el-accent) 30%, transparent) 0%, rgba(0,0,0,0) 56%); }' +
    '  60%,100% { background-image: linear-gradient(to right, rgba(0,0,0,0) 0%, rgba(0,0,0,0) 56%); }' +
    '}');
  // Specificity: Blazor scoped CSS emits .fd-item[b-HASH] at (0,2,0), so .fd .fd-item (0,2,0) ties and
  // later-in-document wins; .fd .fd-item .fc-card is unambiguous. (Learned the hard way in v2, where a
  // (0,1,0) rule lost silently and the measurement read as "the idea does not work".)
  rules.push('.fd .fd-item .fc-card { animation: p-accent linear both;' +
    ' animation-timeline: --fd-row; animation-range: cover 0% cover 100%; }');

  const css = document.createElement('style');
  css.textContent = rules.join('\\n');
  document.head.appendChild(css);
  return JSON.stringify({ rulesAdded: rules.length });
})()`;

const MEASURE = `(() => {
  const cards = [...document.querySelectorAll('.fd .fc-card')];
  const alpha = c => {
    const b = getComputedStyle(c).backgroundImage;
    if (!b || b === 'none') return 0;
    const first = (b.match(/rgba?\\([^)]*\\)/) || [''])[0];
    const nums = first.match(/[\\d.]+/g) || [];
    return nums.length === 4 ? parseFloat(nums[3]) : (nums.length === 3 ? 1 : 0);
  };
  const a = cards.map(alpha);
  const tinted = a.filter(v => v > 0.02);
  return JSON.stringify({
    cards: cards.length,
    perCardAlpha: a.map(v => +v.toFixed(3)),
    tintedCards: tinted.length,
    maxAlpha: a.length ? +Math.max(...a).toFixed(3) : null,
    selective: tinted.length > 0 && tinted.length < cards.length,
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
  await new Promise(r => setTimeout(r, 800));
  console.log('AFTER  ' + await evaluate(send, MEASURE));

  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  const out = path.join(outDir, `focus-accent-${group}-${W}-${theme}.png`);
  fs.writeFileSync(out, Buffer.from(data, 'base64'));
  console.log('captured ' + out);
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
