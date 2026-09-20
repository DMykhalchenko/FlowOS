// SPDX-License-Identifier: Apache-2.0
//
// #5938 — feed-readability baseline. Shoots a feed cell that HAS day dividers, at a realistic
// row-per-day density, and reports the two numbers the issue is actually about:
//
//   · rows on screen, and how many of them are preceded by a day divider (the divider:row ratio)
//   · the computed opacity of a receded row vs the divider sitting between two receded rows
//
// The second is the finding a screenshot alone cannot make: `.fd-day` carries no view-timeline
// animation, so it does NOT recede with the drum. At the rim the furniture is brighter than the
// content it separates. Measured, not eyeballed.
//
// Usage: node probe-5938-feed-density.js <cdpPort> <base> <email> <pass> <outDir> <WxH> <group> [theme]
const path = require('path');
const fs = require('fs');
const {
  connect, setup, nav, evaluate, setTheme, setDeviceMetrics,
  fillAndSubmitLogin, clickSelector, isDisciplinesGateActive, passDisciplinesGate,
} = require('./_cdp');

const [, , port, base, email, pass, outDir, vp, group, theme = 'light'] = process.argv;
const [W, H] = (vp || '390x844').split('x').map(Number);

(async () => {
  const { send, ws } = await connect(Number(port));
  await setup(send, {});
  await setDeviceMetrics(send, W, H);
  await setTheme(send, base, theme);

  await nav(send, base + '/account/sign-in');
  await fillAndSubmitLogin(send, email, pass);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);

  await nav(send, `${base}/me/feed?group=${group}`, 3500);

  // The consent banner is an occluder, not the subject. Dismiss it with a REAL mouse event —
  // a synthetic el.click() is ignored by the Blazor Server handler (chrome-extension-clicks…).
  const dismissed = await clickSelector(send, '[data-cc-accept-all]').catch(() => false);
  await new Promise(r => setTimeout(r, 900));

  // Measure BEFORE shooting, so the numbers describe the pixels that get captured.
  const m = await evaluate(send, `(() => {
    const rows = [...document.querySelectorAll('.fd-item')];
    const days = [...document.querySelectorAll('.fd-day')];
    const op = el => Number(getComputedStyle(el).opacity);
    const rimRows = rows.filter(r => op(r) < 0.9);
    const lineW = el => {
      const cs = getComputedStyle(el, '::after');
      return cs.width;
    };
    return JSON.stringify({
      rows: rows.length,
      dividers: days.length,
      ratio: rows.length ? +(days.length / rows.length).toFixed(2) : null,
      rowOpacityMin: rows.length ? +Math.min(...rows.map(op)).toFixed(3) : null,
      rowOpacityMax: rows.length ? +Math.max(...rows.map(op)).toFixed(3) : null,
      dividerOpacity: days.length ? +Math.max(...days.map(op)).toFixed(3) : null,
      dividerRecedes: days.length ? days.some(d => op(d) < 0.99) : null,
      rimRowCount: rimRows.length,
      sampleRowLineWidth: rows.length ? lineW(rows[0]) : null,
      sampleDividerLineWidth: days.length ? lineW(days[0]) : null,
      consentDismissed: ${JSON.stringify(!!dismissed)},
    });
  })()`);

  console.log('MEASURED ' + m);

  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(outDir, { recursive: true });
  const out = path.join(outDir, `feed-${group}-${W}-${theme}.png`);
  fs.writeFileSync(out, Buffer.from(data, 'base64'));
  console.log('captured ' + out);
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
