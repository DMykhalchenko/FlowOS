// SPDX-License-Identifier: Apache-2.0
// #6882 / DEC-156 — the sign-in door shows its ways in, in the open, passkey first.
//
// Claims, each with its positive half in the same run (an absence passes for every reason it could be gone):
//   1. the door renders `.auth-ways` with the email row, and the dock has ONE key (confirm) — and the old
//      «Інші способи» key is absent
//   2. the passkey row leads when WebAuthn exists and is `hidden` otherwise; its label is «Face ID» only
//      under an iPhone user agent, «Відбиток або PIN»/«Fingerprint or PIN» elsewhere
//   3. scrolled to the end, the last row clears the dock (nothing is stranded under it)
//   4. a REAL click on the email row opens the sheet (fields present, dock = ONE confirm key — §4d, no dock
//      «Закрити»), and a REAL tap on the scrim outside the sheet closes it
//
// Usage: node probe-6882-door-ways.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics, clickSelector, sleep } = require('./_cdp');

const THEMES = ['light', 'dark'];
const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];
const IPHONE_UA = 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1';

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-6882-door-ways.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });
  const { send, ws } = await connect(port);
  await setup(send, {});

  let failures = 0;
  const fail = (m) => { failures++; console.log(`FAIL ${m}`); };
  const ok = (m) => console.log(`ok   ${m}`);
  const shoot = async (name) => {
    const s = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(path.join(outDir, name), Buffer.from(s.data, 'base64'));
  };

  for (const vp of VIEWPORTS) {
    await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });
    for (const theme of THEMES) {
      const tag = `${vp.label} ${theme}`;
      await setTheme(send, baseUrl, theme);
      await nav(send, `${baseUrl}/account/sign-in`, 2500);

      const snap = JSON.parse(await evaluate(send, `JSON.stringify({
        ways: !!document.querySelector('.auth-ways'),
        emailRow: !!document.querySelector('.auth-ways [data-way="email"]'),
        rows: Array.from(document.querySelectorAll('.auth-ways > .auth-prov')).filter(e => !e.hidden).map(e => (e.querySelector('span')||{}).textContent.trim()),
        dockKeys: document.querySelectorAll('.auth-dock .adk').length,
        confirm: !!document.querySelector('.auth-dock .adk-confirm'),
        oldKey: !!document.querySelector('.auth-dock .adk[aria-label="Інші способи"], .auth-dock .adk[aria-label="Other ways"]'),
        prompt: !!document.querySelector('.auth-ways-prompt'),
        passkeyHidden: document.querySelector('.auth-ways [data-passkey="sign-in"]')?.hidden,
        webauthn: !!window.PublicKeyCredential,
        horizOverflow: document.documentElement.scrollWidth > window.innerWidth
      })`));

      if (snap.ways && snap.emailRow && snap.prompt && snap.confirm && snap.dockKeys === 1 && !snap.oldKey && !snap.horizOverflow)
        ok(`door ${tag} — rows=[${snap.rows.join(' | ')}], dock keys=${snap.dockKeys}, no old key, no h-overflow`);
      else fail(`door ${tag} — ${JSON.stringify(snap)}`);

      // 2. passkey row: revealed iff WebAuthn exists (the browser decides, not the server).
      if (snap.passkeyHidden === !snap.webauthn) ok(`passkey ${tag} — hidden=${snap.passkeyHidden} matches webauthn=${snap.webauthn}`);
      else fail(`passkey ${tag} — hidden=${snap.passkeyHidden} webauthn=${snap.webauthn}`);
      if (snap.webauthn && snap.rows[0] && !/passkey|Face ID|PIN|Відбиток|Fingerprint/i.test(snap.rows[0]))
        fail(`passkey ${tag} — WebAuthn present but the first visible row is «${snap.rows[0]}»`);

      // 3. the last row clears the dock once scrolled to the end.
      const clear = JSON.parse(await evaluate(send, `(() => {
        const scroller = document.scrollingElement; window.scrollTo(0, scroller.scrollHeight);
        const rows = Array.from(document.querySelectorAll('.auth-ways > .auth-prov')).filter(e => !e.hidden);
        const last = rows[rows.length - 1].getBoundingClientRect();
        const dock = document.querySelector('.auth-dock').getBoundingClientRect();
        return JSON.stringify({ lastBottom: last.bottom, dockTop: dock.top, vh: window.innerHeight });
      })()`));
      if (clear.lastBottom <= clear.dockTop + 0.5) ok(`clears-dock ${tag} — last row bottom ${clear.lastBottom.toFixed(0)} <= dock top ${clear.dockTop.toFixed(0)}`);
      else fail(`clears-dock ${tag} — last row bottom ${clear.lastBottom.toFixed(0)} > dock top ${clear.dockTop.toFixed(0)} (vh ${clear.vh})`);
      await evaluate(send, 'window.scrollTo(0,0)');
      await shoot(`6882-door-${vp.label}-${theme}.png`);

      // 4. real click -> sheet; Close key -> closed.
      await clickSelector(send, '.auth-ways [data-way="email"]');
      await sleep(600);
      const open = JSON.parse(await evaluate(send, `JSON.stringify({
        email: !!document.querySelector('.auth-sheet #af-email input[name="Email"]'),
        pass: !!document.querySelector('.auth-sheet #af-email input[name="Password"]'),
        dockKeys: document.querySelectorAll('.auth-dock .adk').length,
        confirmForm: (document.querySelector('.adk-confirm')||{}).getAttribute?.('form'),
        listInSheet: document.querySelectorAll('.auth-sheet .auth-prov').length
      })`));
      if (open.email && open.pass && open.dockKeys === 1 && open.confirmForm === 'af-email' && open.listInSheet === 0)
        ok(`sheet ${tag} — email fields present, dock=one confirm key posting af-email, no list in the sheet`);
      else fail(`sheet ${tag} — ${JSON.stringify(open)}`);
      await shoot(`6882-sheet-${vp.label}-${theme}.png`);

      // A real tap on the scrim, at the top-left of the viewport — well above the sheet, which is anchored to the bottom.
      for (const type of ['mousePressed', 'mouseReleased'])
        await send('Input.dispatchMouseEvent', { type, x: 12, y: 12, button: 'left', clickCount: 1 });
      await sleep(500);
      const closed = await evaluate(send, `!document.querySelector('.auth-sheet') && !document.querySelector('.auth-scrim') && document.querySelectorAll('.auth-dock .adk').length === 1`);
      if (closed === true) ok(`close ${tag} — a tap on the scrim closed the sheet, dock still one key`);
      else fail(`close ${tag} — sheet still open after a scrim tap`);
    }
  }

  // 2b. the label is the action: Face ID under an iPhone UA, the generic one elsewhere.
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await send('Network.setUserAgentOverride', { userAgent: IPHONE_UA });
  await nav(send, `${baseUrl}/account/sign-in`, 2500);
  const iphone = await evaluate(send, `(document.querySelector('.auth-ways [data-passkey-label]')||{}).textContent || null`);
  const supported = await evaluate(send, `!!window.PublicKeyCredential`);
  if (supported && iphone?.trim() === 'Face ID') ok(`label iPhone UA — «${iphone.trim()}»`);
  else if (!supported) console.log(`skip label iPhone UA — WebAuthn absent in this browser, so the row stays hidden by design (label text «${iphone}»)`);
  else fail(`label iPhone UA — «${iphone}»`);

  ws.close();
  console.log(failures === 0 ? 'ALL CLAIMS PASSED' : `${failures} CLAIM(S) FAILED`);
  process.exit(failures === 0 ? 0 : 1);
})().catch((e) => { console.error(e); process.exit(1); });
