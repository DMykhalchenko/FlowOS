// SPDX-License-Identifier: Apache-2.0
// #7060 — «Профіль простору» driven for real: group order, ONE address field, no help captions, no disciplines,
// a typed address that persists, the map pin opened and confirmed with real mouse events, shots 390/1440 × themes.
// Usage: node probe-7060-space-profile.js 9222 <base> <email> <pass> <outDir>
const fs = require('fs');
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, setTheme, setDeviceMetrics, clickSelector } = require('./_cdp.js');
const [port, base, email, pass, outDir] = process.argv.slice(2);
const ADDR = `input[name='street-address']`;
const set = (sel, v) => `(() => { const el = document.querySelector(${JSON.stringify(sel)}); const s = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; s.call(el, ${JSON.stringify(v)}); el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); })()`;
const state = `JSON.stringify({
  heads: [...document.querySelectorAll('.ssb-grp-head .lbl')].map(e => e.textContent.trim()),
  address: document.querySelector("${ADDR}")?.value ?? null,
  cityField: document.querySelectorAll("input[name='address-locality']").length,
  captions: document.querySelectorAll('.ssb-grp-sub').length,
  disciplines: document.querySelectorAll('.dms-trigger').length,
  pin: document.querySelectorAll('.lf-trailing .amp-trigger--icon').length,
  saved: document.querySelector('.flow-inline-message-success')?.textContent ?? null,
  note: document.querySelector('.ssb-msg--note')?.textContent ?? null,
  feed: [...document.querySelectorAll('.pcf-grp-head .lbl')].map(e => e.textContent.trim()) })`;
(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  const open = async () => { await nav(send, base + '/settings?active=space-profile'); await sleep(4000); };
  await setDeviceMetrics(send, 1440, 900, { mobile: false });
  await open();
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  console.log('initial ', await evaluate(send, state));
  await evaluate(send, `document.querySelector("${ADDR}").scrollIntoView({block:'center'})`);
  await evaluate(send, set(ADDR, 'вул. Сумська, 12, Харків')); await sleep(1500);
  console.log('typed   ', await evaluate(send, state));
  await open();
  console.log('reloaded', await evaluate(send, state));
  await evaluate(send, `document.querySelector("${ADDR}").scrollIntoView({block:'center'})`); await sleep(300);
  await clickSelector(send, '.lf-trailing .amp-trigger--icon'); await sleep(3500);
  console.log('sheet   ', await evaluate(send, `JSON.stringify({ map: !!document.querySelector('.amp-map .leaflet-container'), tiles: document.querySelectorAll('.amp-map .leaflet-tile').length, confirm: !!document.querySelector('.amp-confirm') })`));
  const sh = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/space-profile-mapsheet.png`, Buffer.from(sh.data, 'base64'));
  await clickSelector(send, '.amp-confirm'); await sleep(4000);
  console.log('picked  ', await evaluate(send, state));
  for (const vp of [[390, 844], [1440, 900]]) for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme); await setDeviceMetrics(send, vp[0], vp[1], { mobile: vp[0] < 700 });
    await open();
    const r = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false });
    const path = `${outDir}/space-profile-${vp[0]}-${theme}.png`;
    fs.writeFileSync(path, Buffer.from(r.data, 'base64')); console.log('captured', path);
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
