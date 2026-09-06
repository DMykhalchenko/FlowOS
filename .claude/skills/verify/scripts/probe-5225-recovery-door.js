// SPDX-License-Identifier: Apache-2.0
// #5225 / DEC-120 — the widened "cannot get in" door: three states × two widths × two themes.
//
// Anonymous throughout: this door exists precisely for someone who cannot sign in, so a shooter that
// logs in first would be photographing a page no real visitor to it has ever seen.
//
// Each shot carries its own POSITIVE assertion of the state it claims to be — the field that only
// that state renders. Without it "I photographed the code step" passes for a run that silently landed
// back on the email step (a dropped query param, a redirect), and the PNG would look plausible.
//
// Usage: node probe-5225-recovery-door.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp');

const STATES = [
  { label: 'email', query: '', mustHave: 'input[name="Email"]', mustNotHave: 'input[name="Code"]' },
  { label: 'phone', query: '?method=phone', mustHave: 'input[name="PhoneNumber"]', mustNotHave: 'input[name="Email"]' },
  {
    label: 'code',
    query: '?method=phone&phase=code&phone=%2B380671234567',
    mustHave: 'input[name="Code"]',
    mustNotHave: 'input[name="Email"]',
  },
];

const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];

const THEMES = ['light', 'dark'];

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-5225-recovery-door.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  await setup(send, {});

  let failures = 0;

  for (const theme of THEMES) {
    await setTheme(send, baseUrl, theme);
    for (const vp of VIEWPORTS) {
      await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });
      for (const state of STATES) {
        const url = `${baseUrl}/account/forgot-password${state.query}`;
        await nav(send, url, 2200);

        // The theme actually carried, read off the document rather than assumed from what we set.
        const carried = await evaluate(send, `document.documentElement.getAttribute('data-theme')
          || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark(system)' : 'light(system)')`);

        const present = await evaluate(send, `!!document.querySelector('${state.mustHave}')`);
        const absent = await evaluate(send, `!document.querySelector('${state.mustNotHave}')`);
        // The dock must be there in every state — the shared control that proves the page rendered at
        // all, so a false "the field is missing" cannot be confused with a blank page.
        const dock = await evaluate(send, `!!document.querySelector('.adk-confirm')`);

        const name = `5225-${state.label}-${vp.label}-${theme}.png`;
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        if (!shot?.data) {
          console.log(`✗ ${name} — no image data returned`);
          failures++;
          continue;
        }
        fs.writeFileSync(path.join(outDir, name), Buffer.from(shot.data, 'base64'));

        const ok = present && absent && dock && carried.startsWith(theme);
        if (!ok) failures++;
        console.log(
          `${ok ? '✓' : '✗'} ${name}  theme=${carried}  ${state.mustHave}=${present}  ` +
          `no-${state.mustNotHave}=${absent}  dock=${dock}`);
      }
    }
  }

  ws.close();
  console.log(failures ? `\n${failures} shot(s) failed their own assertion` : '\nall shots asserted their state');
  process.exit(failures ? 2 : 0);
})().catch((e) => {
  console.error(e);
  process.exit(1);
});
