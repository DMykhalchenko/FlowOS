// SPDX-License-Identifier: Apache-2.0
// #5544 — the studio side's real act: a Порука granted by a REAL click, read back from Postgres.
//
// Порука moved to this page because the ledger entry is keyed to the STUDIO's actor (DEC-129), and
// that is exactly what a screenshot cannot show: the key existing here proves nothing about which
// actor the entry lands under. So this clicks it for real and the caller checks the row.
//
// Usage: node probe-5544-grant-poruka.js <cdpPort> <baseUrl> <email> <password>
const { connect, setup, nav, evaluate, sleep, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate } = require('./_cdp.js');

const [, , port, base, email, password] = process.argv;

const count = (sel) => `document.querySelectorAll(${JSON.stringify(sel)}).length`;
const dialogText = () => `(() => {
  const d = document.querySelector('dialog[open]');
  return d ? d.textContent.replace(/\\s+/g, ' ').trim().slice(0, 220) : 'no-open-dialog';
})()`;
const notice = () => `(() => {
  const n = document.querySelector('.ins-notice');
  return n ? n.textContent.replace(/\\s+/g, ' ').trim() : 'no-notice';
})()`;

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);

  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);
  await nav(cdp, `${base}/practitioner/instructors`);
  await sleep(1200);

  // The positive half of the absence assertion at the end: the key must be here BEFORE the click, or
  // "the key is gone" afterwards passes for a selector that never matched anything.
  const before = await evaluate(cdp, count('.ins-poruka'));
  console.log(`poruka keys on the roster BEFORE: ${before}`);
  if (before < 1) { console.log('NOTHING TO CLICK — stopping rather than reporting a false pass'); process.exit(2); }

  await clickSelector(cdp, '.ins-poruka');
  await sleep(700);
  console.log(`confirm dialog: ${await evaluate(cdp, dialogText())}`);

  await clickSelector(cdp, 'dialog[open] .ins-confirm-acts .affirmative');
  await sleep(1500);

  const after = await evaluate(cdp, count('.ins-poruka'));
  console.log(`poruka keys on the roster AFTER : ${after}`);
  console.log(`notice: ${await evaluate(cdp, notice())}`);
  console.log(after === before - 1 ? '\nKEY CONSUMED — check the ledger row next' : '\nKEY DID NOT LEAVE THE ROW');
  process.exit(after === before - 1 ? 0 : 2);
})().catch((e) => { console.error(e); process.exit(1); });
