// FlowOS#5797 — does opening the debt-detail sheet for an order with a NULL client_display_name
// (simulating one provisioned before #5739 shipped) now name the client instead of the «Клієнт»
// fallback?
//
// Usage: node probe-5797-debt-detail-backfill.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics } = require('./_cdp');

const [port, base] = process.argv.slice(2);
const HOST = { email: 's8.host@demo.flowos.ua', pass: 'Demo!S8#2026' };

(async () => {
  const { send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);

  await nav(send, `${base}/me/feed`);
  await sleep(1500);
  console.log(`login ${HOST.email}: ${await fillAndSubmitLogin(send, HOST.email, HOST.pass)}`);
  await sleep(3500);
  if (await isDisciplinesGateActive(send)) {
    await passDisciplinesGate(send);
    await sleep(2500);
  }

  await nav(send, `${base}/me/feed?group=payments`, 4000);
  await sleep(3000);

  const rows = await evaluate(send, `document.querySelectorAll('.fd .fd-item').length`);
  console.log(`CONTROL — payments feed rows=${rows}`);
  if (rows === 0) {
    console.log('CONTROL INCONCLUSIVE — no rows at all; cannot measure the fix from here');
    process.exit(1);
  }

  // A real CDP click on the repro row's clickable card (the newest unpaid row), not a synthetic
  // navigation — the DoD's "actual action taken" half.
  const clicked = await clickSelector(send, '.fd-item .fc-card--clickable', 0);
  console.log(`clicked debt row: ${clicked}`);
  await sleep(2500);

  const headerText = await evaluate(send,
    `document.querySelector('.dd-hero-ctx') ? document.querySelector('.dd-hero-ctx').textContent.trim() : null`);
  console.log(`debt-detail header: ${JSON.stringify(headerText)}`);
  console.log(headerText && headerText !== 'Клієнт'
    ? 'PASS — header names the client instead of the fallback'
    : 'FAIL — header still reads the generic fallback');
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
