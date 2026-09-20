// FlowOS#5953 — a practitioner offered a hall is never told. Does the fix actually work end to end?
//
// A screenshot cannot answer this. Four of the DoD's six bullets are about things that HAPPEN: a badge
// resolved from a count, a notification a consumer wrote, and an Accept that must transition the lease in
// the database. So this probe drives the real thing in one run, in the order a person lives it:
//
//   1 HOST proposes a lease through the real form (/practitioner/host-leases/new) — the real command, the
//     real domain event, and therefore the real outbox message the new consumer subscribes to.
//   2 GRANTEE opens /me/feed: the «Оренда залів» cell exists, carries the offer, and its ring cell shows
//     the badge — the number, not just the label.
//   3 GRANTEE's notification centre holds the lease.proposed record the handler requested.
//   4 GRANTEE clicks «Прийняти» on the sheet — a REAL CDP mouse event, because a synthetic el.click() is
//     ignored by Blazor Server handlers — and the caller then reads the lease's own status back.
//
// The caller checks the database after step 4; this probe prints what the SCREEN did.
//
// Usage: node probe-5953-leased-halls.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base] = process.argv.slice(2);

const HOST = { email: 's7.host@demo.flowos.ua', pass: 'Demo!S7#2026' };
const GRANTEE = { email: 's6.teacher@demo.flowos.ua', pass: 'Demo!S6#2026' };

async function signIn(send, acc) {
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  const login = await fillAndSubmitLogin(send, acc.email, acc.pass);
  console.log(`login(${acc.email}): ${login}`);
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) {
    await passDisciplinesGate(send);
    await sleep(2500);
  }
}

async function proposeAsHost(send) {
  console.log('\n=== 1 · HOST proposes a lease through the real form ===');
  await signIn(send, HOST);
  await nav(send, `${base}/practitioner/host-leases/new`, 3500);
  await sleep(1500);

  const where = await evaluate(send, 'location.pathname');
  const fields = await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('form select, form input')].map(e => e.name || e.id).filter(Boolean))`);
  console.log(`at: ${where}`);
  console.log(`fields: ${fields}`);

  // The grantee picker is an OptionPicker, not a <select>: its field shows a static value and a
  // «Змінити» link that opens a Sheet of options. So the choice is two REAL mouse events, and a
  // synthetic el.click() would be ignored by the Blazor Server handlers either way.
  // «Змінити» turns the static field into an inline radiogroup of `.opt-chip` options — the chip is the
  // choice, so this is TWO real mouse events. Both must be real: a synthetic el.click() lands on the
  // element and reports success while the Blazor Server handler never fires, which is indistinguishable
  // from a dead control (measured 2026-08-28).
  const openedPicker = await clickSelector(send, '.op-row .op-field .op-static-link', 0);
  console.log(`grantee picker opened: ${openedPicker}`);
  await sleep(1500);

  const chips = await evaluate(send, `JSON.stringify(
    [...document.querySelectorAll('.op-row .opt-chip')].map(e => (e.innerText || '').trim()))`);
  console.log(`candidate chips: ${chips}`);

  console.log(`chip click: ${await clickSelector(send, '.op-row .opt-chip', 0)}`);
  await sleep(1500);
  console.log(`grantee chosen: ${await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('.op-row .opt-chip[aria-checked=true], .op-row .op-static-value')].map(e => (e.innerText || '').trim()))`)}`);

  // The dates and the rate ARE plain inputs — value + both events, the @bind rule.
  const filled = await evaluate(send, `(() => {
    const set = (el, v) => {
      if (!el) return 'missing';
      Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(el, v);
      el.dispatchEvent(new Event('input', { bubbles: true }));
      el.dispatchEvent(new Event('change', { bubbles: true }));
      return 'ok';
    };
    const pad = n => String(n).padStart(2, '0');
    const d = o => { const x = new Date(Date.now() + o * 864e5); return x.getFullYear() + '-' + pad(x.getMonth() + 1) + '-' + pad(x.getDate()); };
    return JSON.stringify({
      from: set(document.querySelector('input[name=lease-from]'), d(1)),
      to: set(document.querySelector('input[name=lease-to]'), d(30)),
      rate: set(document.querySelector('input[name=lease-rate]'), '600'),
    });
  })()`);
  console.log(`filled: ${filled}`);
  await sleep(800);

  // The SAVE key by its own class — «Запропонувати». A bare `.dk-act` match is «Скасувати», which
  // navigates to the cell and looks exactly like a successful submit (it did, on the first run of this
  // probe: redirect to ?group=host-leases with no lease in the database).
  const submitted = await clickSelector(send, '.dk-act--save');
  console.log(`submit click: ${submitted}`);
  await sleep(3500);
  console.log(`after submit, at: ${await evaluate(send, 'location.pathname + location.search')}`);
}

async function readCellAsGrantee(send) {
  console.log('\n=== 2 · GRANTEE — the cell, its rows, and the ring badge ===');
  await signIn(send, GRANTEE);
  await nav(send, `${base}/me/feed?group=leased-halls`, 4000);
  await sleep(3000);

  console.log(`at: ${await evaluate(send, 'location.pathname + location.search')}`);

  // The POSITIVE half: the cell is the ACTIVE one and its rows rendered. An empty row list and a cell
  // that never bound look identical without this.
  const active = await evaluate(send,
    `((document.querySelector('.fr-cell--active, .fr-center') || {}).innerText || '').trim()`);
  const rows = await evaluate(send, `document.querySelectorAll('.fd-ct .fd-item').length`);
  const firstRow = await evaluate(send,
    `((document.querySelector('.fd-ct .fd-item') || {}).innerText || '').replace(/\\n/g, ' | ').trim()`);
  console.log(`active ring cell: «${active}»`);
  console.log(`rows: ${rows}`);
  console.log(`first row: ${firstRow}`);

  // The badge — the number, not the label. §6a draws it only on Count > 0, so its presence IS the claim.
  const badges = await evaluate(send, `JSON.stringify(
    [...document.querySelectorAll('.fr-cell, .fr-item, .fr-label, .fr-track *')]
      .map(e => (e.className || '') + '=' + (e.innerText || '').replace(/\\n/g, ' ').trim())
      .filter(s => /\\d/.test(s)).slice(0, 12))`);
  console.log(`ring text carrying a digit: ${badges}`);
}

async function readNotification(send) {
  console.log('\n=== 3 · GRANTEE — the notification centre ===');
  await nav(send, `${base}/me/notifications`, 3500);
  await sleep(2000);
  const at = await evaluate(send, 'location.pathname');
  const text = await evaluate(send,
    `(document.body.innerText || '').replace(/\\n+/g, ' | ').slice(0, 600)`);
  console.log(`at: ${at}`);
  console.log(`inbox: ${text}`);
}

async function acceptTheOffer(send) {
  console.log('\n=== 4 · GRANTEE — open the row and press «Прийняти» for real ===');
  await nav(send, `${base}/me/feed?group=leased-halls`, 4000);
  await sleep(3000);

  const opened = await clickSelector(send, '.fd-ct .fd-item .fc, .fd-ct .fd-item');
  console.log(`row click: ${opened}`);
  await sleep(2500);

  const sheet = await evaluate(send,
    `((document.querySelector('.hld-shell') || {}).innerText || '').replace(/\\n/g, ' | ').trim()`);
  console.log(`sheet: ${sheet}`);

  const keys = await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('.dk-act, .fdock button, .dk button')].map(e => (e.innerText || '').trim()).filter(Boolean))`);
  console.log(`dock keys: ${keys}`);

  // Find the primary («Прийняти») key by its own text and click it with a REAL mouse event.
  const idx = await evaluate(send, `(() => {
    const keys = [...document.querySelectorAll('.dk-act, .fdock button, .dk button')];
    return keys.findIndex(e => /Прийняти|Accept/i.test(e.innerText || ''));
  })()`);
  console.log(`accept key index: ${idx}`);
  if (idx >= 0) {
    const clicked = await clickSelector(send, '.dk-act, .fdock button, .dk button', idx);
    console.log(`accept click: ${clicked}`);
    await sleep(3500);
  }

  const after = await evaluate(send,
    `((document.querySelector('.fd-ct') || {}).innerText || '').replace(/\\n/g, ' | ').slice(0, 400)`);
  console.log(`cell after the answer: ${after}`);

  // The BADGE, read WITHOUT reloading: answering is the only mutation this cell has, and the badge's one
  // job is «something here needs you». The row is replaced in place rather than reloading the cell, so the
  // count is re-read by the sheet's own resolved-handler — if that call goes missing the number survives
  // its own reason to exist, and only a read taken right here can tell.
  const badgeAfter = await evaluate(send,
    `((document.querySelector('.fr-active, .fr-center') || {}).innerText || '').replace(/\\n/g, ' ').trim()`);
  console.log(`ring cell after the answer: «${badgeAfter}»`);
}

(async () => {
  const { ws, send } = await connect(Number(port));
  try {
    await setup(send, {});
    await setDeviceMetrics(send, 390, 844, { mobile: true });
    await proposeAsHost(send);
    await readCellAsGrantee(send);
    await readNotification(send);
    await acceptTheOffer(send);
  } finally {
    ws.close();
  }
})();
