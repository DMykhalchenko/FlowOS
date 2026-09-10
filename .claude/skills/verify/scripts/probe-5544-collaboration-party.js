// SPDX-License-Identifier: Apache-2.0
// #5544 — the DoD's "real action, live database" half for DEC-129.
//
// A screenshot proves the right keys are RENDERED; it cannot prove the aggregate refuses the wrong
// party, because the refusal's whole point is that it holds when the UI is bypassed. So this drives
// the HTTP endpoints directly from the signed-in practitioner's own session — the exact surface that
// took the collaboration id as the whole credential before this change — and reports each verdict.
//
// The acts, in an order where a refusal cannot be confused with a page that simply does nothing:
//   1. withdraw an invitation the STUDIO sent  → refused, not_the_initiator
//   2. accept  an invitation THEY sent         → refused, not_the_addressee
//   3. grant   poruka on their own active row  → refused, not_the_studio
//   4. resume  a pause the STUDIO took         → refused, not_the_pausing_party
//   5. withdraw THEIR OWN invitation           → ACCEPTED (the positive control: without it, every
//      refusal above passes for a session that was never signed in, or a route that 404s)
//
// Usage: node probe-5544-collaboration-party.js <cdpPort> <baseUrl> <email> <password>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate, isDisciplinesGateActive } =
  require('./_cdp.js');

const [, , port, base, email, password] = process.argv;

const STUDIO_SENT_INVITE = 'aaaa1111-0000-4000-8000-000000000002';
const OWN_REQUEST        = 'aaaa1111-0000-4000-8000-000000000003';
const OWN_ACTIVE         = 'aaaa1111-0000-4000-8000-000000000001';
const STUDIO_PAUSED      = 'aaaa1111-0000-4000-8000-000000000004';

// Fetch from inside the page, so the request carries the session cookie the browser holds.
const post = (id, verb, body) => `(async () => {
  const r = await fetch('/api/practitioner/collaborations/${id}/${verb}', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: ${body ? JSON.stringify(JSON.stringify(body)) : 'undefined'},
  });
  const text = await r.text();
  return JSON.stringify({ status: r.status, body: text.slice(0, 400) });
})()`;

const CASES = [
  ['withdraw an invitation the STUDIO sent', STUDIO_SENT_INVITE, 'withdraw', null, 'not_the_initiator'],
  ['accept an invitation THEY sent',         OWN_REQUEST,        'accept',   null, 'not_the_addressee'],
  ['grant poruka on their own active row',   OWN_ACTIVE,         'poruka',   { isEmergingTalent: false }, 'not_the_studio'],
  ['resume a pause the STUDIO took',         STUDIO_PAUSED,      'resume',   null, 'not_the_pausing_party'],
];

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);

  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);
  await nav(cdp, `${base}/practitioner/collaborations`);
  await sleep(800);

  let failures = 0;
  for (const [label, id, verb, body, expected] of CASES) {
    const raw = await evaluate(cdp, post(id, verb, body), { awaitPromise: true });
    const { status, body: text } = JSON.parse(raw);
    const refused = status >= 400 && text.includes(expected);
    if (!refused) failures++;
    console.log(`${refused ? 'REFUSED ✓' : 'NOT REFUSED ✗'}  ${label}  → HTTP ${status}  ${text.replace(/\s+/g, ' ').slice(0, 160)}`);
  }

  // The positive control. Every line above is an ABSENCE claim — "the server said no" — and an absence
  // passes for a session that never signed in or a route that does not exist. This one act must SUCCEED
  // through the same fetch, from the same session, or none of the refusals above mean anything.
  const raw = await evaluate(cdp, post(OWN_REQUEST, 'withdraw', null), { awaitPromise: true });
  const { status, body: text } = JSON.parse(raw);
  const ok = status === 200 && text.includes('Withdrawn');
  if (!ok) failures++;
  console.log(`${ok ? 'ACCEPTED ✓' : 'NOT ACCEPTED ✗'}  withdraw THEIR OWN invitation (control)  → HTTP ${status}  ${text.replace(/\s+/g, ' ').slice(0, 160)}`);

  console.log(failures === 0 ? '\nALL VERDICTS AS RULED' : `\n${failures} VERDICT(S) WRONG`);
  process.exit(failures === 0 ? 0 : 2);
})().catch((e) => { console.error(e); process.exit(1); });
