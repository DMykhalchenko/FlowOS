// SPDX-License-Identifier: Apache-2.0
// #6963 — mobile detail sheet: does it scroll internally while it could still grow? Opens a day on /calendar at 390px
// and reports the sheet's geometry. Usage: node probe-6963-sheet-scroll.js 9222 <base> <email> <pass> [outPng]
const fs = require('fs');
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, clickSelector, setDeviceMetrics } = require('./_cdp.js');
const [port, base, email, pass, out] = process.argv.slice(2);
const geo = `(() => { const d = document.querySelector('.fcal-panel, .fsh-sheet'); if (!d) return 'NO SHEET';
  const r = d.getBoundingClientRect(); const cs = getComputedStyle(d);
  return JSON.stringify({ cls: d.className, top: Math.round(r.top), height: Math.round(r.height), vh: innerHeight,
    scrollH: d.scrollHeight, clientH: d.clientHeight, scrolls: d.scrollHeight > d.clientHeight + 1, overflowY: cs.overflowY }); })()`;
(async () => {
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await nav(send, base + '/calendar'); await sleep(3500);
  const n = await evaluate(send, `document.querySelectorAll('.fcal-cell:not(.fcal-cell--skel)').length`);
  console.log('cells', n);
  const withEv = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.fcal-cell')].map((c,i)=>[i,c.querySelectorAll('.fcal-line').length]).filter(x=>x[1]>0).slice(0,5))`);
  console.log('cells with events', withEv);
  const idx = JSON.parse(withEv)[0]?.[0];
  if (idx === undefined) { console.log('no day with events'); ws.close(); return; }
  await clickSelector(send, '.fcal-cell', idx); await sleep(2000);
  console.log('panel', await evaluate(send, geo));
  if (out) { const { data } = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(out, Buffer.from(data, 'base64')); }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
