// SPDX-License-Identifier: Apache-2.0
//
// #5947 — does the day divider obey the drum, and has it stopped being a line?
//
// Two claims, and each carries the control that stops it lying:
//
//   · RECEDES — `.fd-day` used to sit outside the ladder entirely (sibling of `.fd-item`, no
//     view-timeline, no animation), so it held opacity 1 while rows ran to .68. The naive check is
//     "is the opacity < 1", which passes for a dozen reasons. The control is the RESOLVED
//     `animation-name`: Blazor renames scoped keyframes to `fd-depth-b-<hash>`, so a rule naming the
//     authored `fd-depth` applies cleanly, animates nothing, and reports exactly what "the idea does
//     not work" reports (#5938 lost an hour to this). `none` is the instrument's negative answer and
//     must be visible in the before column for the after column to mean anything.
//
//   · NOT A LINE — `.fd-day::after` is deleted, so the feed draws one line language instead of three.
//     Counting "line languages" by hand is a judgement; this counts RENDERED horizontal rules
//     (::after boxes with a non-zero height and a visible background) and groups them by their
//     geometry signature, so the number is a measurement and not a reading.
//
// Absence has its positive half in the same run (verify gate 3): the divider ELEMENTS must still be
// present and still carry their date text — a deleted ::after and a deleted divider are the same
// picture, and only one of them is the change.
//
// Usage: node probe-5947-divider-depth.js <cdpPort> <base> <email> <pass> <outDir> <WxH> <group> [theme]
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

  // The consent banner is an occluder, not the subject. A real mouse event — a synthetic el.click()
  // is ignored by the Blazor Server handler.
  const dismissed = await clickSelector(send, '[data-cc-accept-all]').catch(() => false);
  await new Promise(r => setTimeout(r, 900));

  // Measured BEFORE the capture, so the numbers describe the pixels in the screenshot.
  const m = await evaluate(send, `(() => {
    const rows = [...document.querySelectorAll('.fd-item')];
    const days = [...document.querySelectorAll('.fd-day')];
    const op  = el => Number(getComputedStyle(el).opacity);
    const an  = el => getComputedStyle(el).animationName;

    // A rendered horizontal rule: an ::after box with height > 0 that actually paints.
    const rule = el => {
      const cs = getComputedStyle(el, '::after');
      const h = parseFloat(cs.height) || 0;
      const paints = cs.content !== 'none' && cs.backgroundColor !== 'rgba(0, 0, 0, 0)';
      if (!(h > 0 && paints)) return null;
      // Geometry signature — what makes two rules different LANGUAGES rather than two instances.
      return [cs.height, cs.backgroundColor, cs.boxShadow === 'none' ? 'flat' : 'glow'].join('|');
    };
    const langs = new Set();
    for (const el of [...rows, ...days]) { const s = rule(el); if (s) langs.add(s); }

    const dayOps = days.map(op);
    return JSON.stringify({
      // --- the surface is the one the claim is about ---
      rows: rows.length,
      dividers: days.length,
      ratio: rows.length ? +(days.length / rows.length).toFixed(2) : null,

      // --- positive half of the absence claim: the dividers still EXIST and still say a date ---
      dividersWithText: days.filter(d => (d.textContent || '').trim().length > 0).length,
      sampleDividerText: days.length ? (days[0].textContent || '').trim() : null,

      // --- claim 1: does it recede, and is the animation real? ---
      rowOpacityMin: rows.length ? +Math.min(...rows.map(op)).toFixed(3) : null,
      rowOpacityMax: rows.length ? +Math.max(...rows.map(op)).toFixed(3) : null,
      dividerOpacityMin: days.length ? +Math.min(...dayOps).toFixed(3) : null,
      dividerOpacityMax: days.length ? +Math.max(...dayOps).toFixed(3) : null,
      dividerRecedes: days.length ? dayOps.some(o => o < 0.99) : null,
      dividerAnimationName: days.length ? an(days[0]) : null,   // 'none' = the negative control
      rowAnimationName: rows.length ? an(rows[0]) : null,       // must be the same resolved keyframe

      // --- claim 2: the divider stopped drawing its own line ---
      dividerDrawsRule: days.length ? days.some(d => rule(d) !== null) : null,
      distinctLineLanguages: langs.size,

      // --- §6a-ink: inside a ladder the only legal neutral ink is --sumi ---
      dividerColor: days.length ? getComputedStyle(days[0]).color : null,
      rowTitleColor: (() => {
        const t = document.querySelector('.fd-item .fc-title');
        return t ? getComputedStyle(t).color : null;
      })(),

      consentDismissed: ${JSON.stringify(!!dismissed)},
    });
  })()`);

  console.log(`MEASURED ${W}px ${theme} ` + m);

  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(outDir, { recursive: true });
  const out = path.join(outDir, `divider-${group}-${W}-${theme}.png`);
  fs.writeFileSync(out, Buffer.from(data, 'base64'));
  console.log('captured ' + out);
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
