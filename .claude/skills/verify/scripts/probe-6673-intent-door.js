// SPDX-License-Identifier: Apache-2.0
// #6673 — the door keeps the CTA's promise: one line per intent, two widths × two themes, in Ukrainian.
//
// Each shot asserts its own state. The control (no intent) is in the SAME run and must render no line,
// so a selector that matched nothing anywhere cannot pass the positive cases (verify gate 3).
//
// Usage: node probe-6673-intent-door.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp');

const STATES = [
  { label: 'teach', query: '?mode=register&intent=teach', line: 'Створимо вашу практику' },
  { label: 'host', query: '?mode=register&intent=host', line: 'Відкриємо ваш простір' },
  { label: 'learn', query: '?mode=register&intent=learn', line: 'Знайдемо, у кого вчитися' },
  { label: 'none', query: '?mode=register', line: null },
];

const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];

const THEMES = ['light', 'dark'];

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-6673-intent-door.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  await setup(send, {});
  const host = new URL(baseUrl).hostname;

  let failures = 0;

  for (const theme of THEMES) {
    await setTheme(send, baseUrl, theme);
    for (const vp of VIEWPORTS) {
      await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });
      for (const state of STATES) {
        // A fresh browser per state: the intent cookie the previous state wrote must not paint this one.
        await send('Network.clearBrowserCookies');
        await send('Network.setCookie', { name: '.AspNetCore.Culture', value: 'c=uk|uic=uk', domain: host, path: '/' });
        await send('Network.setCookie', { name: 'flowos-theme', value: theme, domain: host, path: '/' });
        await nav(send, `${baseUrl}/account/sign-in${state.query}`, 2200);

        const line = await evaluate(send, `(document.querySelector('.auth-context') || {}).textContent || ''`);
        const door = await evaluate(send, `!!document.querySelector('input[name="PhoneNumber"]')`);
        const ok = door && (state.line === null ? line.trim() === '' : line.trim() === state.line);
        if (!ok) failures++;
        console.log(`${ok ? 'ok  ' : 'FAIL'} ${state.label} ${vp.label} ${theme} — line «${line.trim()}»${door ? '' : ' — no door'}`);

        const shot = await send('Page.captureScreenshot', { format: 'png' });
        fs.writeFileSync(path.join(outDir, `6673-${state.label}-${vp.label}-${theme}.png`), Buffer.from(shot.data, 'base64'));
      }
    }
  }

  ws.close();
  console.log(failures === 0 ? 'ALL OK' : `${failures} FAILED`);
  process.exit(failures === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1); });
