// FlowOS#5597 — does the «Відбулося» past-mark still land on rows that are not events in time?
//
// A screenshot alone cannot settle this: "no mark" looks identical whether the rule works or the cell
// simply rendered no rows at all. So every cell below is read as a PAIR — how many rows the cell has,
// and how many of them carry .fc-past-label — and the run carries a POSITIVE control (a cell whose rows
// ARE classes, where a finished one must still be marked). Without that control, a card that renders no
// mark under any circumstances would pass every assertion here.
//
// Usage: node probe-5597-past-mark.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base] = process.argv.slice(2);

// s8.host, not s7.host: the S7 tenant has no clients and no orders, so a first run there read zero rows
// in every cell below and its PASS proved nothing (the probe said so itself). S8 owns 3 crm.clients and
// 8 payments.orders. The «Оплати» cell needed one more thing the demo seed writes nowhere — a rent
// charge, the exact row #5615 left behind — so one is inserted into the LOCAL dev DB before this runs:
//   insert into leasing.rent_charges (id, tenant_id, lease_id, occurrence_ref, amount_kopecks, status,
//     recorded_at, payer_id, payer_kind)
//   values (gen_random_uuid(), '<s8 tenant>', gen_random_uuid(), 'probe-5597', 120000, 0,
//     now() - interval '3 hours', gen_random_uuid(), 'Practitioner');
const SUBJECT = { email: 's8.host@demo.flowos.ua', pass: 'Demo!S8#2026' };
// The control runs under a DIFFERENT account on purpose: no single demo tenant has both the record-shaped
// rows above and a finished class. S8 has the clients/payments/notifications; S7 has the past slots. Same
// browser, same build, same run — so "no mark on S8" and "mark on S7" are one measurement, not two
// sessions compared from memory.
const CONTROL_ACCOUNT = { email: 's7.host@demo.flowos.ua', pass: 'Demo!S7#2026' };

// The cells whose subject is NOT an event in time — none of their rows may carry the mark.
const NO_MARK = ['payments', 'clients', 'orders', 'achievements', 'notifications', 'memberships', 'content'];
// The control: a cell of real class rows. A finished class here MUST still be marked, or "no mark
// anywhere" is proving nothing.
const CONTROL = ['schedule', 'studio', 'slots'];

async function readCell(send, group) {
  await nav(send, `${base}/me/feed?group=${group}`, 3500);
  await sleep(2200);
  const rows = await evaluate(send, `document.querySelectorAll('.fd .fd-item').length`);
  const marks = await evaluate(send, `document.querySelectorAll('.fd .fd-item .fc-past-label').length`);
  const past = await evaluate(send, `document.querySelectorAll('.fd .fd-item .fc-card--past').length`);
  return { group, rows, marks, past };
}

async function login(send, acc) {
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log(`login ${acc.email}: ${await fillAndSubmitLogin(send, acc.email, acc.pass)}`);
  await sleep(3000);

  if (await isDisciplinesGateActive(send)) {
    await passDisciplinesGate(send);
    await sleep(2500);
    console.log(`gate still active after pass: ${await isDisciplinesGateActive(send)}`);
  }
}

async function run(send) {
  await login(send, SUBJECT);

  console.log('\n--- cells whose subject is NOT an event in time (expect marks=0, rows>0) ---');
  const subject = [];
  for (const g of NO_MARK) subject.push(await readCell(send, g));
  for (const c of subject) console.log(`  ${c.group.padEnd(14)} rows=${c.rows}  marks=${c.marks}  greyed=${c.past}`);

  console.log('\n--- control: class cells (a finished class must still be marked) ---');
  await login(send, CONTROL_ACCOUNT);
  const control = [];
  for (const g of CONTROL) control.push(await readCell(send, g));
  for (const c of control) console.log(`  ${c.group.padEnd(14)} rows=${c.rows}  marks=${c.marks}  greyed=${c.past}`);

  console.log('\n--- verdict ---');
  const populated = subject.filter(c => c.rows > 0);
  const offenders = populated.filter(c => c.marks > 0);
  const empty = subject.filter(c => c.rows === 0).map(c => c.group);
  console.log(`cells actually populated: ${populated.map(c => c.group).join(', ') || '(none)'}`);
  if (empty.length) console.log(`NOT MEASURED (no rows in the demo seed): ${empty.join(', ')}`);
  console.log(offenders.length
    ? `FAIL — mark still on: ${offenders.map(c => `${c.group}(${c.marks})`).join(', ')}`
    : `PASS — no mark on any populated non-event cell`);

  const controlMarks = control.reduce((n, c) => n + c.marks, 0);
  const controlRows = control.reduce((n, c) => n + c.rows, 0);
  console.log(controlMarks > 0
    ? `CONTROL OK — ${controlMarks} mark(s) on ${controlRows} class row(s): the card CAN render the mark`
    : `CONTROL INCONCLUSIVE — ${controlRows} class row(s) and no mark; if there is no FINISHED class in the seed window the PASS above proves nothing`);
}

(async () => {
  const { send } = await connect(port);
  await setup(send);
  // Viewports only, no theme loop. This probe counts DOM nodes, and no theme changes whether
  // .fc-past-label is in the tree — looping themes here would imply a coverage it cannot provide. The
  // "both themes" half of the DoD belongs to cdpshot.js --theme=, which ASSERTS the theme took effect
  // before it captures. Width does matter: cells render different row sets at 390 and 1440.
  for (const [w, h] of [[390, 844], [1440, 900]]) {
    console.log(`\n================ ${w}x${h} ================`);
    await setDeviceMetrics(send, w, h);
    await run(send);
  }
})().catch(e => { console.error(e); process.exit(1); });
