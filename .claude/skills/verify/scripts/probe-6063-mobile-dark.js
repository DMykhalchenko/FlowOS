// SPDX-License-Identifier: Apache-2.0
// #6063 — mobile (390px) + dark-theme pass over the two new detail-page entry points, on an existing
// subject that already carries one confirmed and one pending invoice (left by the desktop probe run).
// Usage: node probe-6063-mobile-dark.js <cdpPort> <baseUrl> <email> <password> <subjectId> <outDir>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp.js');
const fs = require('fs');

const [, , port, base, email, password, subjectId, out] = process.argv;

const center = text => `(() => {
  const els = [...document.querySelectorAll('button,a,[role=button]')]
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
  const effective = await setTheme(cdp, base, 'dark');
  await nav(cdp, `${base}/account/sign-in`);
  console.log('login:', await fillAndSubmitLogin(cdp, email, password));
  await sleep(1200);
  console.log('theme effective:', await effective());

  await nav(cdp, `${base}/platform/subscriptions/practitioner/${subjectId}`, 2500);
  await shot(cdp, '09-mobile-dark-detail');

  const clickedConfirm = await realClick(cdp, center('Підтвердити'));
  console.log('opened confirm-settlement sheet at 390px/dark:', clickedConfirm);
  await sleep(700);
  await shot(cdp, '10-mobile-dark-confirm-sheet');
  console.log('sheet has no reason field:', await evaluate(cdp, `!document.querySelector('#sas-reason')`));

  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
