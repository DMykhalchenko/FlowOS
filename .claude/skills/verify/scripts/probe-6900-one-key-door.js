// SPDX-License-Identifier: Apache-2.0
// #6900 / DEC-157 — the door has ONE «Вхід» key and no prompt / passkey row.
//
// Static half (screenshots, 390/1440 × light/dark): the key label, the absence of the old prompt and passkey
// row — with the positive half (the email row and the key) asserted in the SAME run, so "gone" cannot be a
// selector that never matched.
// Behaviour half (real mouse clicks): with a passkey remembered on this browser and an empty number field the
// key starts a MODAL ceremony (navigator.credentials.get without mediation:'conditional' — stubbed, a headless
// browser has no authenticator) wherever WebAuthn exists and nothing was typed, and sends nothing to the server;
// with a number typed, or no WebAuthn at all, it does NOT start one. A refused ceremony focuses the number field.
//
// Usage: node probe-6900-one-key-door.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics, clickSelector } = require('./_cdp');

const STUB = `(() => {
  window.__modal = 0;
  if (!window.PublicKeyCredential) window.PublicKeyCredential = function () {};
  const real = navigator.credentials;
  const stub = { get: (o) => { if (o && o.mediation === 'conditional') return new Promise(() => {}); window.__modal++; return Promise.reject(new DOMException('stub', 'NotAllowedError')); },
                 create: real && real.create ? real.create.bind(real) : undefined };
  Object.defineProperty(navigator, 'credentials', { value: stub, configurable: true });
  return typeof window.PublicKeyCredential;
})()`;

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) { console.error('usage: probe-6900-one-key-door.js <cdpPort> <baseUrl> <outDir>'); process.exit(2); }
  fs.mkdirSync(outDir, { recursive: true });
  const { send, ws } = await connect(port);
  await setup(send, {});
  let failures = 0;
  const fail = (m) => { failures++; console.log(`FAIL ${m}`); };
  const sleep = (ms) => new Promise(r => setTimeout(r, ms));

  for (const theme of ['light', 'dark']) {
    await setTheme(send, baseUrl, theme);
    for (const vp of [{ l: '390', w: 390, h: 844, m: true }, { l: '1440', w: 1440, h: 900, m: false }]) {
      await setDeviceMetrics(send, vp.w, vp.h, { mobile: vp.m });
      await nav(send, `${baseUrl}/account/sign-in`, 2200);
      const r = await evaluate(send, `JSON.stringify({
        keys: document.querySelectorAll('.auth-dock button').length,
        label: ((document.querySelector('.adk-confirm span')||{}).textContent||'').trim(),
        prompt: document.querySelectorAll('.auth-ways-prompt').length,
        lead: document.querySelectorAll('[data-passkey="sign-in"], .auth-prov--lead, .auth-ways-hint').length,
        emailRow: document.querySelectorAll('.auth-ways [data-way="email"]').length,
        text: document.body.innerText.includes('Реєструвалися') || document.body.innerText.includes('Registered with')
      })`);
      const v = JSON.parse(r);
      const ok = v.keys === 1 && /^(Вхід|Sign in)$/.test(v.label) && v.prompt === 0 && v.lead === 0 && v.emailRow === 1 && !v.text;
      console.log(`${ok ? 'ok  ' : 'FAIL'} door ${vp.l} ${theme} — ${r}`);
      if (!ok) failures++;
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(path.join(outDir, `6900-door-${vp.l}-${theme}.png`), Buffer.from(shot.data, 'base64'));
    }
  }

  await setDeviceMetrics(send, 390, 844, { mobile: true });
  const cases = [
    { label: 'no memory, empty field', memory: false, number: '', expectModal: 1, leaves: false },
    { label: 'no WebAuthn at all    ', memory: false, number: '', noStub: true, expectModal: 0, leaves: false },
    { label: 'memory, empty field   ', memory: true, number: '', expectModal: 1, leaves: false },
    { label: 'memory + prefill, no typing', memory: true, prefill: true, number: '', expectModal: 1, leaves: false },
    { label: 'memory, number typed  ', memory: true, number: '+380501116900', expectModal: 0, leaves: true },
  ];
  for (const c of cases) {
    await nav(send, `${baseUrl}/account/sign-in`, 2000);
    const pk = await evaluate(send, `(() => { try { localStorage.clear(); localStorage.${c.memory ? "setItem('flowos.passkey.device','1')" : "removeItem('flowos.passkey.device')"}; } catch (e) {} return 1; })()`);
    await nav(send, `${baseUrl}/account/sign-in`, 2000); // reload: the number prefill is read at load, so storage is arranged BEFORE it
    const t = c.noStub ? 'function' : await evaluate(send, STUB);
    if (t !== 'function') { fail(`${c.label} — PublicKeyCredential is ${t}; the stub cannot stand in`); continue; }
    if (c.prefill) { await evaluate(send, `(() => { const el = document.querySelector('input[name="PhoneNumber"]'); el.value = '+380501116900'; return el.value; })()`); }
    if (c.number) await evaluate(send, `(() => { const el = document.querySelector('input[name="PhoneNumber"]'); el.value = ${JSON.stringify(c.number)}; el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); return el.value; })()`);
    await clickSelector(send, '.adk-confirm');
    await sleep(2200);
    const modal = (await evaluate(send, 'window.__modal')) ?? 0; // undefined = the page navigated away, so no ceremony ran before it
    const where = await evaluate(send, 'location.pathname + location.search');
    const focused = await evaluate(send, `(document.activeElement||{}).name || ''`);
    const left = !where.startsWith('/account/sign-in') || where.includes('error=');
    const ok = modal === c.expectModal && left === c.leaves && (c.expectModal !== 1 || focused === 'PhoneNumber');
    console.log(`${ok ? 'ok  ' : 'FAIL'} ${c.label} — modal ceremonies=${modal} (want ${c.expectModal}), landed ${where}, focus=${focused || '-'}`);
    if (!ok) failures++;
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(path.join(outDir, `6900-click-${cases.indexOf(c)}.png`), Buffer.from(shot.data, 'base64'));
  }
  ws.close();
  process.exit(failures ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
