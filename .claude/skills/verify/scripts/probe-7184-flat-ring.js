// SPDX-License-Identifier: Apache-2.0
// #7184 — the Стрічка ring is ONE flat ring. Per role: how many cells does it resolve to, is any section /
// descend / return cell rendered, does a ?group= deep link land on that cell, and does a real peek click move
// the ring. Usage: node probe-7184-flat-ring.js 9222 <base> <email> <pass> [deepLinkGroup] [shotPrefix]
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, clickSelector } = require('./_cdp.js');
const [port, base, email, pass, group, shotPrefix] = process.argv.slice(2);

// Cells are read from the position dots (one per ring cell, #2904) and from the ring's own roles: the dots are
// the only complete inventory, because the ring itself shows three cells at a time.
const read = `JSON.stringify({
  cells: document.querySelectorAll('.fgb-dot').length,
  active: document.querySelector('.fr-active-label')?.textContent?.trim(),
  prev: document.querySelector('.fr-prev .fr-peek-label')?.textContent?.trim(),
  next: document.querySelector('.fr-next .fr-peek-label')?.textContent?.trim(),
  chevrons: document.querySelectorAll('.fr-nav').length,
  sectionButtons: document.querySelectorAll('.fr-active--sec').length,
  url: location.pathname + location.search
})`;

(async () => {
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await nav(send, base + '/me/feed'); await sleep(3500);
  console.log('entry   ', await evaluate(send, read));
  await sleep(2500); await clickSelector(send, '.fr-next'); await sleep(3000);
  console.log('afterNxt', await evaluate(send, read));
  if (group) {
    await nav(send, base + `/me/feed?group=${group}`); await sleep(3500);
    console.log('deeplink', await evaluate(send, read));
  }
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
