// SPDX-License-Identifier: Apache-2.0
//
// #5938 — demonstrate the proposals against the CURRENT build, on the SAME data, before asking for
// any canon change. This is §0a's own procedure (owner ruling 2026-09-17): a named exception was
// ratified because someone MEASURED that the law produced a worse outcome, not because the argument
// read well. These proposals need the same evidence, and until they have it they are opinions.
//
// Applied here as a live overlay (CSS + one DOM pass) rather than a source edit, deliberately: the
// overlay cannot be mistaken for a shipped change, it is reversible within the page, and it measures
// the RENDERED outcome rather than the intent.
//
//   P2-C  a divider that groups fewer than two rows groups nothing  → hide it
//   P2-B  the divider stops being a line, and recedes with the drum → drop ::after, add depth
//   P1-B  a tier constant across the loaded set is not row data     → hide the eyebrow
//
// Usage: node probe-5938-proposal-demo.js <cdpPort> <base> <email> <pass> <outDir> <WxH> <group> [theme]
const path = require('path');
const fs = require('fs');
const {
  connect, setup, nav, evaluate, setTheme, setDeviceMetrics,
  fillAndSubmitLogin, clickSelector, isDisciplinesGateActive, passDisciplinesGate,
} = require('./_cdp');

const [, , port, base, email, pass, outDir, vp, group, theme = 'light'] = process.argv;
const [W, H] = (vp || '390x844').split('x').map(Number);

const MEASURE = `(() => {
  const rows = [...document.querySelectorAll('.fd-item')];
  const days = [...document.querySelectorAll('.fd-day')].filter(d => d.offsetParent !== null);
  const op = el => Number(getComputedStyle(el).opacity);
  // How many DISTINCT line languages are visibly drawn: the row projection line, the lit «зараз»
  // line, and the divider rule. Counted from computed style, not from the stylesheet.
  const langs = new Set();
  rows.forEach(r => {
    const a = getComputedStyle(r, '::after');
    if (a.content !== 'none' && parseFloat(a.width) > 0) langs.add(a.backgroundColor + '|' + a.height);
  });
  days.forEach(d => {
    const a = getComputedStyle(d, '::after');
    if (a.content !== 'none' && parseFloat(a.width) > 0) langs.add('day:' + a.backgroundColor + '|' + a.height);
  });
  // «зараз» is supposed to light EXACTLY ONE row ("the drum lights whichever row centres as зараз").
  // Counting it is how a change to row HEIGHT gets caught: fd-line's lit state sits at the 50% mark
  // of each row's own view timeline, so shortening rows can put two rows near their mark at once.
  //
  // Measured by COLOUR, not by height. The first cut of this counter used height >= 1.5px and
  // reported 1 both before and after, while the after-capture plainly showed two green lines: the
  // fd-line keyframes interpolate background as well as height, so a row adjacent to the focus
  // renders a PARTIAL blend toward --take at a height still under 1.5px. The eye reads that blend
  // as "lit"; the height criterion did not. Count anything visibly off-neutral.
  const tinted = el => {
    const m = getComputedStyle(el, '::after').backgroundColor.match(/[\\d.]+/g);
    if (!m) return false;
    const [r_, g_, b_] = m.map(Number);
    return g_ - (r_ + b_) / 2 > 6;   // green lifted above the neutral hairline
  };
  const lit = rows.filter(tinted).length;
  const eyebrows = [...document.querySelectorAll('.fc-studio')].filter(e => e.offsetParent !== null);
  const eyebrowTexts = new Set(eyebrows.map(e => e.textContent.trim()));
  return JSON.stringify({
    rows: rows.length,
    dividersVisible: days.length,
    ratio: rows.length ? +(days.length / rows.length).toFixed(2) : null,
    dividerOpacityMax: days.length ? +Math.max(...days.map(op)).toFixed(3) : null,
    dividerOpacityMin: days.length ? +Math.min(...days.map(op)).toFixed(3) : null,
    dividerRecedes: days.length ? days.some(d => op(d) < 0.99) : null,
    dividerAnimation: days.length ? getComputedStyle(days[0]).animationName : null,
    rowOpacityMin: rows.length ? +Math.min(...rows.map(op)).toFixed(3) : null,
    lineLanguages: langs.size,
    litFocusRows: lit,
    eyebrowsRendered: eyebrows.length,
    eyebrowDistinctValues: eyebrowTexts.size,
  });
})()`;

const APPLY = `(() => {
  // P2-C — a divider that groups fewer than two rows groups nothing.
  const kids = [...document.querySelector('.fd').children];
  let hidden = 0;
  kids.forEach((el, i) => {
    if (!el.classList.contains('fd-day')) return;
    let n = 0;
    for (let j = i + 1; j < kids.length && !kids[j].classList.contains('fd-day'); j++) {
      if (kids[j].classList.contains('fd-item')) n++;
    }
    if (n < 2) { el.style.display = 'none'; hidden++; }
  });

  // P1-B — a tier whose value is constant across the LOADED set is not row data.
  const eyebrows = [...document.querySelectorAll('.fc-studio')];
  const distinct = new Set(eyebrows.map(e => e.textContent.trim()));
  let hoisted = null;
  if (eyebrows.length > 1 && distinct.size === 1) {
    hoisted = [...distinct][0];
    eyebrows.forEach(e => { e.style.display = 'none'; });
  }

  // P2-B — the divider stops being a line, and recedes with the drum.
  //
  // Blazor SCOPED CSS RENAMES keyframes: fd-depth ships as fd-depth-b-HASH, and the hash is a
  // build artifact. An injected rule naming the authored fd-depth resolves to an UNDEFINED
  // animation — it applies cleanly, changes nothing, and reports no error. The first cut of this
  // probe did exactly that and measured dividerRecedes:false, which reads identically to "the
  // proposal does not work". So the real name is discovered from the live stylesheets rather than
  // assumed or pasted. (No backticks in this comment: it lives inside a template literal.)
  let kf = null;
  for (const sheet of document.styleSheets) {
    let rules; try { rules = sheet.cssRules; } catch { continue; }
    for (const r of rules || []) {
      if (r.type === CSSRule.KEYFRAMES_RULE && r.name.startsWith('fd-depth')) { kf = r.name; break; }
    }
    if (kf) break;
  }
  const css = document.createElement('style');
  css.id = 'p5938';
  css.textContent = \`
    .fd-day::after { display: none !important; }
    .fd-day {
      view-timeline: --fd-day block;
      animation: \${kf} linear both;
      animation-timeline: --fd-day;
      animation-range: cover 0% cover 100%;
    }\`;
  document.head.appendChild(css);
  return JSON.stringify({ dividersHiddenByDensity: hidden, hoistedEyebrow: hoisted, keyframeResolved: kf });
})()`;

(async () => {
  const { send, ws } = await connect(Number(port));
  await setup(send, {});
  await setDeviceMetrics(send, W, H);
  await setTheme(send, base, theme);

  await nav(send, base + '/account/sign-in');
  await fillAndSubmitLogin(send, email, pass);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await nav(send, `${base}/me/feed?group=${group}`, 3500);
  await clickSelector(send, '[data-cc-accept-all]').catch(() => {});
  await new Promise(r => setTimeout(r, 900));

  fs.mkdirSync(outDir, { recursive: true });
  console.log('BEFORE ' + await evaluate(send, MEASURE));
  let d = (await send('Page.captureScreenshot', { format: 'png' })).data;
  fs.writeFileSync(path.join(outDir, `before-${group}-${W}-${theme}.png`), Buffer.from(d, 'base64'));

  console.log('APPLIED ' + await evaluate(send, APPLY));
  await new Promise(r => setTimeout(r, 700));

  console.log('AFTER  ' + await evaluate(send, MEASURE));
  d = (await send('Page.captureScreenshot', { format: 'png' })).data;
  fs.writeFileSync(path.join(outDir, `after-${group}-${W}-${theme}.png`), Buffer.from(d, 'base64'));
  console.log('captured before/after in ' + outDir);
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
