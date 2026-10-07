// SPDX-License-Identifier: Apache-2.0
// #7064 PR2 — «Налаштування платежів»: free block + paid accordion. Shots 390/1440 × light/dark, accordion toggled for real.
// Usage: node probe-7064-payments-shots.js 9222 <base> <email> <pass> <outDir> [settingsId=space-payments]
const fs = require('fs');
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, setTheme, setDeviceMetrics, clickSelector } = require('./_cdp.js');
const [port, base, email, pass, outDir, id = 'space-payments'] = process.argv.slice(2);
const state = `JSON.stringify({ accordion: document.querySelectorAll('.fac').length, open: document.querySelector('.fac')?.classList.contains('fac-open') ?? null, aria: document.querySelector('.fac-head')?.getAttribute('aria-expanded') ?? null, body: !!document.querySelector('.fac-body'), label: document.querySelector('.fac-label')?.textContent ?? null, groups: [...document.querySelectorAll('section.ps-grp')].map(s => s.getAttribute('aria-label') + (s.closest('.fac') ? '(in accordion)' : '')), intros: document.querySelectorAll('.ps-intro').length, lock: !!document.querySelector('.fac a.asr') })`;
(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await setDeviceMetrics(send, 1440, 900, { mobile: false });
  const open = async () => { await nav(send, `${base}/settings?active=${id}`); await sleep(3500); };
  await open();
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  console.log('initial  ', await evaluate(send, state));
  await clickSelector(send, '.fac-head'); await sleep(2000);
  console.log('collapsed', await evaluate(send, state));
  await clickSelector(send, '.fac-head'); await sleep(2000);
  console.log('reopened ', await evaluate(send, state));
  for (const vp of [[390, 844], [1440, 900]]) for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme); await setDeviceMetrics(send, vp[0], vp[1], { mobile: vp[0] < 700 });
    await open();
    const r = await send('Page.captureScreenshot', { format: 'png' });
    const path = `${outDir}/payments-${id}-${vp[0]}-${theme}.png`;
    fs.writeFileSync(path, Buffer.from(r.data, 'base64')); console.log('captured', path);
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
