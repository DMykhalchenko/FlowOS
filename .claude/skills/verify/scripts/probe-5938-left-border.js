// SPDX-License-Identifier: Apache-2.0
//
// #5938 v6 (owner, 2026-09-19) — a pale discipline-coloured LEFT BORDER at rest, brightening with a
// light gradient on the focused/active row.
//
// CANON CONFLICT, stated here so it cannot be mistaken for an oversight:
//   · FlowCard.razor.css / TRC-FEED-VOCAB-001 says, in these words, "No left colour bar."
//   · component-canon 0.2 forbids strokes generally: zones are separated by "a quiet step of tone,
//     never by a divider line, frame, or drop-shadow", and "the only permitted decorative line is
//     the focus underline".
// A left border is therefore a named amendment for the owner to ratify in 0a's form (named, dated,
// narrowly scoped), not something this overlay may introduce as styling. The overlay exists so the
// decision can be made against pixels.
//
// No backticks anywhere in this file: the CSS lives inside template literals and that has bitten
// four times already.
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

  // Owner refinement: the left edge CONVERGES and fades exactly as the bottom line does (fd-line:
  // width 55%->86%, opacity .5->1). That is what moves this inside canon rather than against it —
  // 0.2 forbids a static frame or divider, and permits the line that EXPRESSES FOCUS. A left edge
  // with the same behaviour is that same device on another side, not a second one.
  //
  // Rendered as a vertical GRADIENT whose length animates, never as border-left: a border cannot be
  // partial-height, and "auras = tonal gradients, never strokes" is the clause this has to satisfy.
  //
  // Both ENDS taper (0% -> 18% -> 82% -> 100%). 6a-edge requires it and the first cut of this probe
  // broke it: "a plate ending in a hard straight edge is a stroke drawn in tone, which 0.2 forbids",
  // and for a hairline, "fade its ends rather than running it full-width into the gutter". A squared
  // -off edge is the very stroke this whole treatment exists to avoid.
  r.push('.fd .fd-item .fc-card { padding-left: 10px; background-repeat: no-repeat;' +
         ' background-position: left center, left center; }');

  r.push('@keyframes p-edge {' +
    ' 0%,19% { background-image: linear-gradient(to bottom, rgba(0,0,0,0) 0%, color-mix(in srgb, var(--el-accent) 26%, transparent) 18%, color-mix(in srgb, var(--el-accent) 26%, transparent) 82%, rgba(0,0,0,0) 100%), linear-gradient(to right, rgba(0,0,0,0) 0%, rgba(0,0,0,0) 56%);' +
    '          background-size: 3px 55%, 100% 100%; }' +
    ' 40% { background-image: linear-gradient(to bottom, rgba(0,0,0,0) 0%, color-mix(in srgb, var(--el-accent) 55%, transparent) 18%, color-mix(in srgb, var(--el-accent) 55%, transparent) 82%, rgba(0,0,0,0) 100%), linear-gradient(to right, rgba(0,0,0,0) 0%, rgba(0,0,0,0) 56%);' +
    '       background-size: 3px 75%, 100% 100%; }' +
    ' 50% { background-image: linear-gradient(to bottom, rgba(0,0,0,0) 0%, var(--el-accent) 18%, var(--el-accent) 82%, rgba(0,0,0,0) 100%), linear-gradient(to right, color-mix(in srgb, var(--el-accent) 16%, transparent) 0%, rgba(0,0,0,0) 56%);' +
    '       background-size: 3px 86%, 100% 100%; }' +
    ' 60% { background-image: linear-gradient(to bottom, rgba(0,0,0,0) 0%, color-mix(in srgb, var(--el-accent) 55%, transparent) 18%, color-mix(in srgb, var(--el-accent) 55%, transparent) 82%, rgba(0,0,0,0) 100%), linear-gradient(to right, rgba(0,0,0,0) 0%, rgba(0,0,0,0) 56%);' +
    '       background-size: 3px 75%, 100% 100%; }' +
    ' 81%,100% { background-image: linear-gradient(to bottom, rgba(0,0,0,0) 0%, color-mix(in srgb, var(--el-accent) 26%, transparent) 18%, color-mix(in srgb, var(--el-accent) 26%, transparent) 82%, rgba(0,0,0,0) 100%), linear-gradient(to right, rgba(0,0,0,0) 0%, rgba(0,0,0,0) 56%);' +
    '            background-size: 3px 55%, 100% 100%; }' +
    '}');
  r.push('.fd .fd-item .fc-card { animation: p-edge linear both;' +
         ' animation-timeline: --fd-row; animation-range: cover 0% cover 100%; }');

  const s = document.createElement('style');
  s.textContent = r.join('\\n');
  document.head.appendChild(s);
  return JSON.stringify({ rulesAdded: r.length });
})()`;

const MEASURE = `(() => {
  const cards = [...document.querySelectorAll('.fd .fc-card')];
  const read = c => {
    const cs = getComputedStyle(c);
    const sizes = (cs.backgroundSize || '').split(',').map(x => x.trim());
    const imgs = (cs.backgroundImage || '').split(/,(?![^(]*\\))/);
    const edge = sizes[0] || '';
    const edgeLen = parseFloat((edge.split(' ')[1] || '0').replace('%', '')) || 0;
    // Read the STRONGEST stop, not the first. Since the ends taper (6a-edge), the first stop is the
    // transparent tip, so a first-stop reader returns 0 for a perfectly visible edge — which is
    // indistinguishable from "the edge is not rendering".
    const stops = (imgs[0] || '').match(/rgba?\\([^)]*\\)/g) || [];
    let edgeAlpha = 0;
    for (const st of stops) {
      const n = st.match(/[\\d.]+/g) || [];
      const a = n.length === 4 ? parseFloat(n[3]) : (n.length === 3 ? 1 : 0);
      if (a > edgeAlpha) edgeAlpha = a;
    }
    const washImg = imgs[1] || '';
    const wm = washImg.match(/rgba?\\([^)]*\\)/);
    let wash = 0;
    if (wm) { const n = wm[0].match(/[\\d.]+/g) || []; wash = n.length === 4 ? parseFloat(n[3]) : 1; }
    return { edgeLen, edgeAlpha: +edgeAlpha.toFixed(3), wash: +wash.toFixed(3) };
  };
  const all = cards.map(read);
  const washed = all.filter(x => x.wash > 0.02);
  return JSON.stringify({
    cards: cards.length,
    edgeLengths: all.map(x => x.edgeLen),
    edgeAlphas: all.map(x => x.edgeAlpha),
    edgeConverges: new Set(all.map(x => x.edgeLen)).size > 1,
    washedCards: all.filter(x => x.wash > 0.02).length,
    washSelective: all.filter(x => x.wash > 0.02).length > 0 && all.filter(x => x.wash > 0.02).length < cards.length,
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
  const out = path.join(outDir, `left-border-${group}-${W}-${theme}.png`);
  fs.writeFileSync(out, Buffer.from(data, 'base64'));
  console.log('captured ' + out);
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
