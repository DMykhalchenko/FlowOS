// SPDX-License-Identifier: Apache-2.0
// #7170 — event create form: group captions in order, Pro lock on online format, add teacher/space in a sheet
// without leaving the form, time kept when the date changes. Real mouse clicks; shots 390/1440 × light/dark.
// Usage: node probe-7170-event-form.js 9222 <base> <email> <pass> <outDir>
const fs = require('fs');
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, setTheme, setDeviceMetrics, clickSelector, captureFullPage } = require('./_cdp.js');
const [port, base, email, pass, outDir] = process.argv.slice(2);
const URL = '/admin/schedule/new';
const state = `JSON.stringify({
  path: location.pathname,
  groups: [...document.querySelectorAll('.ffg')].map(g => g.textContent.trim()),
  locked: [...document.querySelectorAll('.seg-locked')].map(b => ({ t: b.textContent.trim().replace(/\\s+/g, ' '), disabled: b.disabled })),
  addBtns: [...document.querySelectorAll('.op-add, .op-static-link')].map(b => b.textContent.trim().replace(/\\s+/g, ' ')),
  sheet: !!document.querySelector('[role=dialog] .qa-sheet, .fsh-sheet .qa-sheet'),
  sheetTitle: document.querySelector('.qa-title')?.textContent.trim() ?? null,
  instructor: [...document.querySelectorAll('.op-field')].map(f => f.textContent.trim().replace(/\\s+/g,' ').slice(0, 90)).filter(t => /Викладач/.test(t))[0] ?? null,
  hscroll: document.documentElement.scrollWidth > innerWidth
})`;
(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await nav(send, base + URL); await sleep(4500);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  console.log('initial   ', await evaluate(send, state));
  const shot = async (name) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(r.data, 'base64')); console.log('captured', name); };
  // add a teacher through the sheet — the page must not change
  if (await evaluate(send, `!!document.querySelector('.op-add, a.op-static-link')`)) {
    await evaluate(send, "document.querySelector('.op-add').scrollIntoView({block:'center'})"); await sleep(500);
    await clickSelector(send, '.op-add'); await sleep(1200);
    console.log('sheet open', await evaluate(send, state));
    await shot('add-teacher-sheet-390');
    await evaluate(send, `(() => { const i = document.querySelector('[name=quick-instructor-name]') || document.querySelector('#quick-instructor-name'); if (!i) return 'no-input'; i.focus(); i.value = 'Проба Викладач ' + Date.now()%1000; i.dispatchEvent(new Event('input', {bubbles:true})); i.dispatchEvent(new Event('change', {bubbles:true})); i.blur(); return 'ok'; })()`);
    await sleep(500);
    await clickSelector(send, '.qa-btn'); await sleep(2500);
    console.log('after add ', await evaluate(send, state));
  } else console.log('no add affordance found');
  for (const vp of [[390, 844], [1440, 900]]) for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme); await setDeviceMetrics(send, vp[0], vp[1], { mobile: vp[0] < 700 });
    await nav(send, base + URL); await sleep(4000);
    const data = await captureFullPage(send, vp[0], vp[1]);
    fs.writeFileSync(`${outDir}/event-form-${vp[0]}-${theme}.png`, Buffer.from(data, 'base64')); console.log('captured', vp[0], theme);
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
