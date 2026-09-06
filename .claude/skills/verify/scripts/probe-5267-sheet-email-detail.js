// SPDX-License-Identifier: Apache-2.0
// #5267 — the sign-in sheet's email detail. Three claims, driven with REAL clicks rather than read
// off a screenshot, because all three defects are invisible in a PNG:
//
//   1. SWAPPED, not appended — the email+password fields live INSIDE .auth-sheet, and the provider
//      rows are gone while they are shown. A screenshot of the broken build looks like a form; only
//      asking which ELEMENT contains the field tells you it is the sheet's detail and not a second
//      credential block sitting under the phone field (the surface DEC-121 removed).
//   2. CLICKABLE — document.elementFromPoint at the email field's own centre must resolve to that
//      field. Before the fix the scrim (z-index 40) sat over a page-level form, so the hit test
//      landed on .auth-scrim, whose @onclick closes the sheet: the fields vanished as you reached
//      for them. A click that "succeeds" and does nothing is exactly what a screenshot cannot show.
//   3. SUBMITTABLE — the dock's confirm key is the email detail's only submit (spec.md line 92), and
//      .auth-dock is z-index 30 against that same scrim. Hit-test its centre too, and assert its
//      form target has actually switched to #af-email.
//
// Anonymous throughout — this is the door.
//
// Usage: node probe-5267-sheet-email-detail.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics, clickSelector } = require('./_cdp');

const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];

const THEMES = ['light', 'dark'];

// Resolve what the browser would actually hit at the centre of `selector`, and say whether that hit
// is the element itself (or something inside it). Returns a description either way, so a failure
// names the thing that intercepted rather than only reporting false.
const hitTest = (selector) => `(() => {
  const el = document.querySelector(${JSON.stringify(selector)});
  if (!el) return 'NO-ELEMENT';
  const r = el.getBoundingClientRect();
  if (r.width === 0 || r.height === 0) return 'ZERO-SIZE';
  const hit = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
  if (!hit) return 'NOTHING';
  if (hit === el || el.contains(hit) || hit.contains(el)) return 'SELF';
  return hit.className || hit.tagName;
})()`;

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-5267-sheet-email-detail.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  await setup(send, {});

  let failures = 0;
  let failedHere = 0;
  const fail = (msg) => { failures++; failedHere++; console.log(`FAIL ${msg}`); };

  for (const theme of THEMES) {
    await setTheme(send, baseUrl, theme);
    for (const vp of VIEWPORTS) {
      await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });
      const tag = `${vp.label}/${theme}`;
      failedHere = 0;

      await nav(send, `${baseUrl}/account/sign-in`, 2200);

      // The control for every assertion below: the door itself, before anything is opened. If this
      // is not true the page never loaded and the rest would pass or fail for the wrong reason.
      const doorOk = await evaluate(send, `!!document.querySelector('input[name="PhoneNumber"]')
        && !document.querySelector('.auth-sheet')`);
      if (!doorOk) { fail(`${tag} door — no phone field, or the sheet is open before anyone opened it`); continue; }

      // --- open the sheet with a real click on the dock's left key ---------------------------------
      await clickSelector(send, '.adk:not(.adk-confirm)');
      await new Promise(r => setTimeout(r, 400));

      const listOk = await evaluate(send, `!!document.querySelector('.auth-sheet .auth-prov')
        && !document.querySelector('#af-email')`);
      if (!listOk) { fail(`${tag} sheet list — provider rows missing, or the email detail is open already`); continue; }

      // The dock must be reachable the moment the scrim exists — this is the z-index claim, and it is
      // true or false independently of which sheet state we are in.
      const dockHitList = await evaluate(send, hitTest('.adk-confirm'));
      if (dockHitList !== 'SELF') fail(`${tag} dock covered while the sheet list is open — hit ${dockHitList}`);

      // --- pick email: the rows must SWAP, not gain an appendix -----------------------------------
      await clickSelector(send, '.auth-sheet .auth-prov');
      await new Promise(r => setTimeout(r, 400));

      const emailInSheet = await evaluate(send,
        `!!document.querySelector('.auth-sheet #af-email input[name="Email"]')`);
      if (!emailInSheet) fail(`${tag} the email field is not inside .auth-sheet — the detail rendered outside it`);

      const rowsGone = await evaluate(send, `!document.querySelector('.auth-sheet .auth-prov')`);
      if (!rowsGone) fail(`${tag} provider rows still shown beside the email fields — appended, not swapped`);

      // The negative that names the reported symptom: no credential field anywhere OUTSIDE the sheet,
      // i.e. nothing sitting under the phone field. Paired with emailInSheet above so an absence here
      // cannot pass by the fields simply not existing.
      const nothingLoose = await evaluate(send, `(() => {
        const sheet = document.querySelector('.auth-sheet');
        return [...document.querySelectorAll('input[name="Email"], input[name="Password"]')]
          .every(i => sheet && sheet.contains(i));
      })()`);
      if (!nothingLoose) fail(`${tag} credential fields render outside the sheet — under the phone field`);

      // --- the two hit tests that a screenshot cannot make ----------------------------------------
      const emailHit = await evaluate(send, hitTest('#af-email input[name="Email"]'));
      if (emailHit !== 'SELF') fail(`${tag} the email field is not clickable — hit ${emailHit}`);

      const passHit = await evaluate(send, hitTest('#af-email input[name="Password"]'));
      if (passHit !== 'SELF') fail(`${tag} the password field is not clickable — hit ${passHit}`);

      const dockHit = await evaluate(send, hitTest('.adk-confirm'));
      if (dockHit !== 'SELF') fail(`${tag} the confirm key is not clickable — hit ${dockHit}`);

      // spec.md line 92 — the dock's confirm posts the SHEET's form from this state.
      const formTarget = await evaluate(send, `document.querySelector('.adk-confirm')?.getAttribute('form')`);
      if (formTarget !== 'af-email') fail(`${tag} confirm still submits '${formTarget}', not the email form`);

      // --- and a real click on the field must NOT close the sheet ---------------------------------
      // This is the reported symptom stated as an action: reach for the field, and see whether what
      // you were reaching for is still there afterwards.
      await clickSelector(send, '#af-email input[name="Email"]');
      await new Promise(r => setTimeout(r, 300));
      const survived = await evaluate(send,
        `!!document.querySelector('.auth-sheet #af-email input[name="Email"]')`);
      if (!survived) fail(`${tag} clicking the email field closed the sheet`);

      const focused = await evaluate(send, `document.activeElement?.name || document.activeElement?.tagName`);
      if (focused !== 'Email') fail(`${tag} the click did not focus the email field — focus is on ${focused}`);

      console.log(failedHere
        ? `    ${tag} — ${failedHere} claim(s) above failed`
        : `ok  ${tag} — email detail inside the sheet, fields and confirm reachable`);

      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(path.join(outDir, `5267-email-detail-${vp.label}-${theme}.png`),
        Buffer.from(shot.data, 'base64'));
    }
  }

  ws.close();
  console.log(failures ? `\n${failures} failure(s)` : '\nall claims hold');
  process.exit(failures ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
