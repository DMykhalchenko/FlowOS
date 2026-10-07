// SPDX-License-Identifier: Apache-2.0
// #7074 — real in-app navigation: Rooms card → ?edit= opens the sheet; a ?edit= change on the MOUNTED page opens it;
// closing the sheet removes ?edit= from the URL. Usage: node probe-7074-venues-edit.js 9222 <base> <email> <pass> <hallId> <width> <height>
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, setDeviceMetrics } = require('./_cdp.js');
const [port, base, email, pass, hallId, w, h] = process.argv.slice(2);
const state = `JSON.stringify({ path: location.pathname + location.search, sheet: !!document.querySelector('.ven-sheet'), name: document.querySelector('.ven-sheet input.ven-input')?.value ?? null, err: !!document.querySelector('.fer'), empty: !!document.querySelector('.ven-empty') })`;
(async () => {
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, Number(w), Number(h));
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  // 1) click the real card on the Rooms settings category
  await nav(send, base + '/settings?active=rooms'); await sleep(3000);
  console.log('cards   ', await evaluate(send, `document.querySelectorAll('.rm-card').length`));
  await evaluate(send, `document.querySelector('.rm-card').click()`); await sleep(2500);
  console.log('1 card→ ', await evaluate(send, state));
  // 2) close via the scrim → ?edit= must disappear
  await evaluate(send, `document.querySelector('.fsh-scrim').click()`); await sleep(1500);
  console.log('2 closed', await evaluate(send, state));
  // 3) mounted page, ?edit= changes in-app
  await evaluate(send, `Blazor.navigateTo('/practitioner/venues?edit=${hallId}')`); await sleep(2000);
  console.log('3 mount ', await evaluate(send, state));
  await evaluate(send, `document.querySelector('.fsh-scrim').click()`); await sleep(1500);
  console.log('4 closed', await evaluate(send, state));
  // 4) reload must NOT reopen
  await nav(send, base + '/practitioner/venues'); await sleep(3000);
  console.log('5 reload', await evaluate(send, state));
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
