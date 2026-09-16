// FlowOS#5655 — does the «Запити» feed cell actually carry a sent collaboration request, and does its
// one dock key actually withdraw it?
//
// A screenshot cannot answer either half: an empty cell and a cell whose source never bound look the
// same, and a dock key that renders proves nothing about the transition behind it. So this probe SENDS a
// request through the find-space surface (real CDP clicks), reads the cell, drives the withdraw key, and
// reads the row count back.
//
// Usage: node probe-5655-requests-cell.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base] = process.argv.slice(2);
const ACC = { email: 's6.teacher@demo.flowos.ua', pass: 'Demo!S6#2026' };

(async () => {
  const { send, ws } = await connect(port);
  const close = async () => ws.close();
  await setup(send);
  await setDeviceMetrics(send, 390, 844);

  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log(`login: ${await fillAndSubmitLogin(send, ACC.email, ACC.pass)}`);
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) { await passDisciplinesGate(send); await sleep(2500); }

  // --- 1. send a request from find-space (the only writer this cell has) --------------------------
  await nav(send, `${base}/practitioner/find-space`, 3500);
  await sleep(2500);
  const tiles = await evaluate(send, `document.querySelectorAll('.fsp-tile:not(.fsp-tile--skeleton)').length`);
  console.log(`find-space tiles: ${tiles}`);
  if (tiles === 0) { console.log('RESULT: NO TILES — cannot send a request; seed a welcoming studio first'); await close(); return; }

  console.log(`tile selected: ${await clickSelector(send, '.fsp-tile')}`);
  await sleep(1500);
  console.log(`dock keys on find-space: ${await evaluate(send, `JSON.stringify([...document.querySelectorAll('.dock .dk-act')].map(e => e.innerText.trim()))`)}`);

  // The tile may ALREADY be in the sent state from an earlier run — the request survives a reload, which
  // is exactly what #5609 fixed. Then the primary key is WITHDRAW, and pressing it blind would clear the
  // row this probe is here to create, reporting «cell empty» as if the source had never bound (measured:
  // that is precisely how this probe lied on its second run). So: read the state, clear it, then send.
  if (await evaluate(send, `document.querySelector('.fsp-link--sent') !== null`)) {
    console.log('tile already in the sent state — withdrawing first so the send below is a real send');
    await clickSelector(send, '.dock .dk-act--save');
    await sleep(3000);
    await clickSelector(send, '.fsp-tile');
    await sleep(1500);
  }

  // The primary key is the propose one; drive it by its own class rather than by label text.
  console.log(`propose pressed: ${await clickSelector(send, '.dock .dk-act--save')}`);
  await sleep(3000);
  console.log(`tile after propose: ${await evaluate(send, `(document.querySelector('.fsp-link--sent') || {}).innerText || '(no sent line)'`)}`);

  // --- 2. read the cell ---------------------------------------------------------------------------
  await nav(send, `${base}/me/feed?group=collaboration-requests`, 3500);
  await sleep(2500);
  console.log(`at: ${await evaluate(send, 'location.pathname + location.search')}`);
  console.log(`active tab: ${await evaluate(send, `(document.querySelector('.fr-cell--active, .fr-item--active') || {}).innerText || '(unknown)'`)}`);
  const rows = await evaluate(send, `document.querySelectorAll('.fd-ct .fd-item').length`);
  const first = await evaluate(send, `(document.querySelector('.fd-ct .fd-item') || {}).innerText || ''`);
  console.log(`rows: ${rows}`);
  console.log(`first row text: ${JSON.stringify(first)}`);
  // A row that renders a clock would be the defect this cell's shape exists to avoid.
  console.log(`clock glyphs in cell: ${await evaluate(send, `document.querySelectorAll('.fd-ct .fd-item .fc-time').length`)}`);

  if (rows === 0) { console.log('RESULT: CELL EMPTY after a successful send — the source did not bind'); await close(); return; }

  // --- 3. drive the withdraw key ------------------------------------------------------------------
  console.log(`row opened: ${await clickSelector(send, '.fd-ct .fd-item .fc-card')}`);
  await sleep(2000);
  console.log(`sheet focus: ${await evaluate(send, `(document.querySelector('.crd-hero-title') || {}).innerText || '(no sheet)'`)}`);
  console.log(`sheet sub: ${await evaluate(send, `(document.querySelector('.crd-hero-sub') || {}).innerText || ''`)}`);
  console.log(`sheet dock keys: ${await evaluate(send, `JSON.stringify([...document.querySelectorAll('.dock .dk-act')].map(e => e.innerText.trim()))`)}`);

  console.log(`withdraw pressed: ${await clickSelector(send, '.dock .dk-act--save')}`);
  await sleep(3500);
  const after = await evaluate(send, `document.querySelectorAll('.fd-ct .fd-item').length`);
  // An emptied cell must offer the act it is about: the §6a assist barrel's find-space card, which is
  // this cell's ONLY route there (it has no create trigger). A bare "nothing here" would be a dead end.
  const assist = await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('a')].map(a => a.getAttribute('href')).filter(h => h && h.includes('find-space')))`);
  console.log(`rows after withdraw: ${after}   find-space links on the empty cell: ${assist}`);
  console.log(after < rows ? 'RESULT: WITHDRAW TOOK EFFECT — the row is gone' : 'RESULT: ROW STILL THERE — withdraw did not act');

  await close();
})().catch(e => { console.error(e); process.exit(1); });
