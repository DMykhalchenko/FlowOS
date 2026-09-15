// SPDX-License-Identifier: Apache-2.0
// #5618 — the Telegram confirm key's label was too long ("Confirm in Telegram"/
// "Підтвердити в Telegram") and the sheet-toggle key was named «Соцмережі»/"Socials" though the
// sheet behind it also holds email/password and the passkey row, neither a social network.
//
// Checks both the new copy AND that the dock actually fits at 390px (the DoD's own words) — a label
// change that still overflows would pass a naive text-only check.
//
// Usage: node probe-5618-door-labels.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics, clickSelector } = require('./_cdp');

const THEMES = ['light', 'dark'];
const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-5618-door-labels.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  await setup(send, {});

  let failures = 0;
  const fail = (msg) => { failures++; console.log(`FAIL ${msg}`); };

  for (const vp of VIEWPORTS) {
  await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });

  for (const theme of THEMES) {
    await setTheme(send, baseUrl, theme);
    await nav(send, `${baseUrl}/account/sign-in`, 2200);

    const confirmLabel = await evaluate(send,
      `(document.querySelector('.adk-confirm span')||{}).textContent || null`);
    const otherWaysLabel = await evaluate(send,
      `(document.querySelector('.auth-dock .adk:not(.adk-confirm) span')||{}).textContent || null`);
    const otherWaysAria = await evaluate(send,
      `document.querySelector('.auth-dock .adk:not(.adk-confirm)')?.getAttribute('aria-label') || null`);
    // Positive half of the absence claim: confirms the dock itself rendered, not just that our
    // selectors matched nothing.
    const dockRect = await evaluate(send,
      `JSON.stringify((document.querySelector('.auth-dock')||{}).getBoundingClientRect?.() || null)`);
    const rect = JSON.parse(dockRect);
    const viewportWidth = await evaluate(send, 'window.innerWidth');

    const OLD_STRINGS = /Соцмережі|Socials|Confirm in Telegram|Підтвердити в Telegram/i;
    const otherWaysOk = ['Other ways', 'Інші способи'].includes(otherWaysLabel?.trim());
    const labelsOk = confirmLabel?.trim() === 'Telegram'
      && otherWaysOk
      && otherWaysAria === otherWaysLabel?.trim()
      && !OLD_STRINGS.test(confirmLabel || '')
      && !OLD_STRINGS.test(otherWaysLabel || '');
    const fitsOk = !!rect && rect.right <= viewportWidth && rect.left >= 0;

    if (labelsOk) {
      console.log(`ok   labels ${vp.label} ${theme} — confirm=«${confirmLabel.trim()}» other=«${otherWaysLabel.trim()}» aria=«${otherWaysAria}»`);
    } else {
      fail(`labels ${vp.label} ${theme} — confirm=${confirmLabel} other=${otherWaysLabel} aria=${otherWaysAria}`);
    }

    if (fitsOk) {
      console.log(`ok   fits  ${vp.label} ${theme} — dock [${rect.left.toFixed(1)}, ${rect.right.toFixed(1)}] within [0, ${viewportWidth}]`);
    } else {
      fail(`fits  ${vp.label} ${theme} — dock rect=${dockRect} viewport=${viewportWidth}`);
    }

    const file = path.join(outDir, `5618-door-${vp.label}-${theme}.png`);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));

    // The sheet the renamed key actually opens — same aria-label, and it must still list the
    // reserve authenticators (email/passkey row present) rather than only social providers.
    await clickSelector(send, '.auth-dock .adk:not(.adk-confirm)');
    await new Promise(r => setTimeout(r, 400));
    const sheetAria = await evaluate(send,
      `document.querySelector('.auth-sheet')?.getAttribute('aria-label') || null`);
    const hasEmailRow = await evaluate(send,
      `Array.from(document.querySelectorAll('.auth-sheet .auth-prov span')).some(s => /email/i.test(s.textContent))`);

    if (['Other ways', 'Інші способи'].includes(sheetAria) && hasEmailRow) {
      console.log(`ok   sheet ${vp.label} ${theme} — aria=«${sheetAria}», email row present`);
    } else {
      fail(`sheet ${vp.label} ${theme} — aria=${sheetAria} hasEmailRow=${hasEmailRow}`);
    }

    const sheetFile = path.join(outDir, `5618-sheet-${vp.label}-${theme}.png`);
    const sheetShot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(sheetFile, Buffer.from(sheetShot.data, 'base64'));
  }
  }

  ws.close();
  process.exit(failures ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
