// FlowOS#6494 — does the top-level «Провести заняття» dock key retire to «Проведено» (inactive) once
// the occurrence is Sealed? Uses the S5 demo scenario's already-sealed class (host + teacher + both
// students present, attendance.act_occurrences.status = Sealed) — no new seeding required.
//
// Usage: node probe-6494-sealed-conduct-key.js <wsPort> <baseUrl> <sealedSlotId>
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base, slotId] = process.argv.slice(2);

async function signIn(send, email, pass) {
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log(`login ${email}: ${await fillAndSubmitLogin(send, email, pass)}`);
  await sleep(2500);
  if (await isDisciplinesGateActive(send)) { await passDisciplinesGate(send); await sleep(2000); }
}

async function dockKeys(send) {
  return JSON.parse(await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('button')].filter(b => b.closest('[class*="dock"], [class*="adk"], [class*="dk-"]')).map(b => ({label: (b.getAttribute('aria-label') || b.innerText || '').trim(), disabled: b.disabled, title: b.title || null})))`));
}

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 1440, 900);

  await signIn(send, 's5.host@demo.flowos.ua', 'Demo!S5#2026');

  await nav(send, `${base}/calendar`, 3500);
  await sleep(2500);
  console.log(`at: ${await evaluate(send, 'location.pathname')}`);
  console.log(`period: ${await evaluate(send, `(document.querySelector('.fcal-period') || {}).innerText || null`)}`);

  const dayCell = JSON.parse(await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('.fcal-cell')].findIndex(c => !c.className.includes('fcal-cell--other') && (c.querySelector('.fcal-cell-num') || {}).innerText === '5'))`));
  console.log(`day-5 cell index: ${dayCell}`);
  if (dayCell < 0) { console.log('DID NOT FIND day 5 cell — dumping visible cell numbers');
    console.log(await evaluate(send, `JSON.stringify([...document.querySelectorAll('.fcal-cell:not(.fcal-cell--other) .fcal-cell-num')].map(e=>e.innerText))`));
    ws.close(); return;
  }
  await clickSelector(send, '.fcal-cell:not(.fcal-cell--other)', dayCell);
  await sleep(1500);

  const panelItems = JSON.parse(await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('.fcal-panel-item .fc-card')].map(e => e.innerText.replace(/\\s+/g,' ').trim().slice(0,90)))`));
  console.log(`panel items: ${JSON.stringify(panelItems)}`);
  if (panelItems.length === 0) { console.log('NO PANEL ITEMS for day 5 — cannot proceed'); ws.close(); return; }

  await clickSelector(send, '.fcal-panel-item .fc-card', 0);
  await sleep(2000);

  const detailText = await evaluate(send, `((document.querySelector('.ev-detail, [class*="event-detail"], main') || {}).innerText || '').replace(/\\s+/g,' ').slice(0,200)`);
  console.log(`detail excerpt: ${detailText}`);
  console.log(`dock keys: ${JSON.stringify(await dockKeys(send), null, 2)}`);

  ws.close();
}

main().catch(e => { console.error(e); process.exit(1); });
