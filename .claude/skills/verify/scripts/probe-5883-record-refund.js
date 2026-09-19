// SPDX-License-Identifier: Apache-2.0
// #5883 — CreditDetail «Записати повернення»: the real click, against a real database.
// Usage: node probe-5883-record-refund.js <cdpPort> <baseUrl> <email> <password> <outDir>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate,
        isDisciplinesGateActive, setDeviceMetrics } = require('./_cdp.js');
const fs = require('fs');

const [, , port, base, email, password, out] = process.argv;

const center = text => `(() => {
  const els = [...document.querySelectorAll('button,a,[role=button],span,div,.dk,.dock *')]
    .filter(e => e.offsetParent !== null && e.textContent.trim() === ${JSON.stringify(text)});
  const e = els[els.length - 1]; if (!e) return null;
  const r = e.getBoundingClientRect(); return JSON.stringify({x: r.x + r.width/2, y: r.y + r.height/2});
})()`;

async function realClick(cdp, expr) {
  const c = await evaluate(cdp, expr);
  if (!c) return false;
  const { x, y } = JSON.parse(c);
  for (const type of ['mousePressed', 'mouseReleased'])
    await cdp('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
  return true;
}

const shot = async (cdp, name) => fs.writeFileSync(`${out}/${name}.png`,
  Buffer.from((await cdp('Page.captureScreenshot', { format: 'png' })).data, 'base64'));

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);
  await setDeviceMetrics(cdp, 390, 844);
  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);
  await nav(cdp, `${base}/me/feed`, 4000);

  console.log('opened Гроші:', await realClick(cdp, center('Гроші')));
  await sleep(7000);
  console.log((await evaluate(cdp, `document.body.innerText`)).slice(0,400));
  const rows = await evaluate(cdp, `document.body.innerText.includes('Переплата') || document.body.innerText.includes('ПЕРЕПЛАТА')`);
  console.log('credit row visible before:', rows);
  await shot(cdp, 'before');

  console.log('opened row:', await realClick(cdp, `(() => { const e=[...document.querySelectorAll('.fc-open')].find(x=>x.closest('.fd-item')?.innerText.match(/ереплата/i)); if(!e) return null; const r=e.getBoundingClientRect(); return JSON.stringify({x:r.x+r.width/2,y:r.y+r.height/2}); })()`));
  await sleep(1500);
  console.log('sheet has key:', !!(await evaluate(cdp, center('Записати повернення'))));
  await shot(cdp, 'sheet');

  console.log('clicked key:', await realClick(cdp, center('Записати повернення')));
  await sleep(2500);
  await shot(cdp, 'after');
  console.log('credit row visible after:', await evaluate(cdp, `/ереплата/i.test(document.body.innerText)`));
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
