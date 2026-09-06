// SPDX-License-Identifier: Apache-2.0
// #5236 / DEC-121 — the ONE door: two states × two widths × two themes.
//
// Anonymous throughout, like the door itself. Each shot carries its own POSITIVE assertion of the
// state it claims to be — and, for the code step, the negative one that actually matters: the fields
// phase one collected are NOT here, in any form. A hidden copy of the password would look identical
// in a PNG, which is the whole reason this is an assertion and not an eyeball.
//
// Usage: node probe-5236-register-code-step.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp');

const STATES = [
  {
    label: 'number',
    query: '',
    mustHave: 'input[name="PhoneNumber"]',
    // DEC-121 — the door asks for the number and NOTHING else. Email, password and name are reserve
    // authenticators behind the sheet, and asserting their absence is the visible half of that ruling.
    mustNotHave: 'input[name="Code"], input[name="Email"], input[name="Password"], input[name="FullName"]',
  },
  {
    label: 'code',
    query: '?phase=code&phone=%2B380681115236',
    mustHave: 'input[name="Code"]',
    // Step one's payload rides a sealed HttpOnly cookie, and step two reads THAT — so nothing from it
    // may appear on this page in any shape, hidden fields included.
    mustNotHave: 'input[name="Email"], input[name="Password"], input[name="FullName"], input[name="PhoneNumber"]',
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
    console.error('usage: probe-5236-register-code-step.js <cdpPort> <baseUrl> <outDir>');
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
        const url = `${baseUrl}/account/sign-in${state.query}`;
        await nav(send, url, 2200);

        const carried = await evaluate(send, `document.documentElement.getAttribute('data-theme')
          || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark(system)' : 'light(system)')`);

        const present = await evaluate(send, `!!document.querySelector('${state.mustHave}')`);
        const absent = await evaluate(send, `!document.querySelector('${state.mustNotHave}')`);
        // The code step drops both left-hand dock keys — leaving either one there abandons a
        // registration in flight, silently. Asserted only where it is a claim.
        const dockOk = state.label !== 'code'
          || await evaluate(send, `document.querySelectorAll('.adk').length === 1`);

        const ok = present && absent && dockOk;
        if (!ok) failures++;
        console.log(`${ok ? 'ok  ' : 'FAIL'} ${state.label} ${vp.label} ${theme} (carried ${carried})`
          + `${present ? '' : ` — missing ${state.mustHave}`}`
          + `${absent ? '' : ` — leaked ${state.mustNotHave}`}`
          + `${dockOk ? '' : ' — dock still offers mode/socials'}`);

        const file = path.join(outDir, `5236-${state.label}-${vp.label}-${theme}.png`);
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
      }
    }
  }

  ws.close();
  process.exit(failures ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
