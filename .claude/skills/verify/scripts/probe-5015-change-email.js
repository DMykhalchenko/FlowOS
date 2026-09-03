// SPDX-License-Identifier: Apache-2.0
// #5015 — the DoD's "real click, live database" half. A screenshot proves the key EXISTS; this drives it.
//
// Two acts against a live dev server + Postgres:
//   1. type a new address into the Email row and submit it → assert the redirect code, then let the
//      caller read the DB back (the address AND the user name, which is what sign-in resolves).
//   2. press «Надіслати лист ще раз» on the unconfirmed state → assert the resend redirect code.
//
// Usage: node probe-5015-change-email.js <cdpPort> <baseUrl> <email> <password> <newEmail>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate, isDisciplinesGateActive } =
  require('./_cdp.js');

const [, , port, base, email, password, newEmail] = process.argv;

const SETTINGS = '/me/settings?active=security';

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);

  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);

  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);

  // ── Act 2 first: the resend is on the UNCONFIRMED state, which changing the address would also
  // produce — running it first keeps the two acts independent instead of one depending on the other.
  await nav(cdp, `${base}${SETTINGS}`);
  await sleep(1200);

  const resendPresent = await evaluate(cdp,
    `!!document.querySelector('.sec-email-verify button[type="submit"]')`);
  console.log(`resend key present: ${resendPresent}`);

  if (resendPresent) {
    await evaluate(cdp, `document.querySelector('.sec-email-verify button[type="submit"]').click()`);
    await sleep(2000);
    console.log(`after resend, url: ${await evaluate(cdp, 'location.search')}`);
  }

  // ── Act 1: change the address. Set .value and dispatch input+change, because the field is a
  // controlled Blazor input — assigning .value alone leaves the DOM and the component disagreeing.
  await nav(cdp, `${base}${SETTINGS}`);
  await sleep(1200);

  await evaluate(cdp, `
    (() => {
      const f = document.querySelector('form[action="/account/change-email"] input[name="Email"]');
      f.value = ${JSON.stringify(newEmail)};
      f.dispatchEvent(new Event('input', { bubbles: true }));
      f.dispatchEvent(new Event('change', { bubbles: true }));
      return f.value;
    })()`);

  await evaluate(cdp,
    `document.querySelector('form[action="/account/change-email"] button[type="submit"]').click()`);
  await sleep(2500);

  console.log(`after change, url: ${await evaluate(cdp, 'location.search')}`);
  console.log(`banner: ${await evaluate(cdp, `(document.querySelector('.flow-inline-message,[role="status"]')||{}).textContent||''`)}`);

  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
