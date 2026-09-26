// FlowOS#6294 — does the Teacher facet's «Бронювання» show the bookings of the teacher's OWN classes,
// including a venue-less one, and nobody else's?
//
// The booking is made by a real API call as a student (POST /venueless-events/{id}/book — the only door
// a venue-less booking has today), then read back through each facet's cell. The positive half of every
// absence is in the same run: the teacher's cell must also carry a class they LEAD, and the host's cell
// must render rows at all, or "the park class is not there" proves nothing.
//
// Usage: node probe-6294-teacher-bookings.js <wsPort> <baseUrl> <venuelessSlotId>
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base, slotId] = process.argv.slice(2);
const PARK = 'Йога у парку #6294';

async function signIn(send, email, pass) {
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log(`login ${email}: ${await fillAndSubmitLogin(send, email, pass)}`);
  await sleep(2500);
  if (await isDisciplinesGateActive(send)) { await passDisciplinesGate(send); await sleep(2000); }
}

async function readCell(send) {
  await nav(send, `${base}/me/feed?group=bookings`, 3500);
  await sleep(3000);
  const where = await evaluate(send, 'location.pathname + location.search');
  const rows = JSON.parse(await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('.fd .fd-item')].map(e => e.innerText.replace(/\\s+/g, ' ').trim().slice(0, 90)))`));
  console.log(`at: ${where}  rows: ${rows.length}`);
  rows.slice(0, 8).forEach(r => console.log(`  · ${r}`));
  return rows;
}

async function dockLabels(send) {
  return JSON.parse(await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('button')].filter(b => b.closest('[class*="dock"], [class*="adk"], [class*="dk-"]')).map(b => (b.getAttribute('aria-label') || b.innerText || '').trim()).filter(Boolean))`));
}

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);

  console.log('\n=== STUDENT books the venue-less class ===');
  await signIn(send, 's2.student@demo.flowos.ua', 'Demo!S2#2026');
  const booked = await evaluate(send,
    `fetch('/venueless-events/${slotId}/book', { method: 'POST', credentials: 'same-origin' }).then(async r => r.status + ' ' + (await r.text()).slice(0, 200))`,
    { awaitPromise: true });
  console.log(`POST book → ${booked}`);

  console.log('\n=== TEACHER s5 (Teacher facet) ===');
  await signIn(send, 's5.teacher@demo.flowos.ua', 'Demo!S5#2026');
  const teacherRows = await readCell(send);
  const parkRow = teacherRows.findIndex(r => r.includes(PARK));
  const hasLed = teacherRows.some(r => !r.includes(PARK));
  console.log(`park row present: ${parkRow >= 0}  a led-class row present: ${hasLed}`);
  if (parkRow >= 0) {
    await clickSelector(send, '.fd .fd-item .fc-card', parkRow);
    await sleep(2500);
    const sheet = await evaluate(send, `((document.querySelector('.bkd-shell') || {}).innerText || '').replace(/\\s+/g, ' ').slice(0, 160)`);
    console.log(`sheet: ${sheet}`);
    console.log(`dock (park row): ${JSON.stringify(await dockLabels(send))}`);
  }
  if (hasLed) {
    await nav(send, `${base}/me/feed?group=bookings`, 3500);
    await sleep(2500);
    const ledIdx = (await readCell(send)).findIndex(r => !r.includes(PARK));
    await clickSelector(send, '.fd .fd-item .fc-card', ledIdx);
    await sleep(2500);
    console.log(`dock (led row): ${JSON.stringify(await dockLabels(send))}`);
  }

  console.log('\n=== HOST s5.host (the studio of the led class) ===');
  await signIn(send, 's5.host@demo.flowos.ua', 'Demo!S5#2026');
  const hostRows = await readCell(send);
  console.log(`host rows: ${hostRows.length}  park row present: ${hostRows.some(r => r.includes(PARK))}`);

  ws.close();
}

main().catch(e => { console.error(e); process.exit(1); });
