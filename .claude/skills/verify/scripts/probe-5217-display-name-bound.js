// SPDX-License-Identifier: Apache-2.0
// #5217 — the DoD's "real action, live database" half for the display-name bound.
//
// The settings rename does NOT go through /account/update-display-name: the component calls the
// facet clients directly, so it reaches StudentProfile/PractitionerProfile.SetDisplayName with no
// Web-layer guard in between. That makes it the honest test of where the bound now lives.
//
// Two acts, in this order so the refusal cannot be confused with a page that simply does nothing:
//   1. a name ONE character over the bound → the page shows the domain's own translated refusal and
//      the row in Postgres is unchanged (the caller reads it back).
//   2. a name exactly AT the bound → accepted, and the row is updated.
//
// Usage: node probe-5217-display-name-bound.js <cdpPort> <baseUrl> <email> <password> <maxLength>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate, isDisciplinesGateActive } =
  require('./_cdp.js');

const [, , port, base, email, password, maxArg] = process.argv;
const MAX = Number(maxArg || 200);
const SETTINGS = '/me/settings?active=security';

// The field is a controlled Blazor input: assigning .value alone leaves the DOM and the component
// disagreeing, and a key event never reaches the binding at all.
const typeName = (name) => `(() => {
  const el = document.querySelector('input[name="DisplayName"]');
  if (!el) return 'no-field';
  el.value = ${JSON.stringify(name)};
  el.dispatchEvent(new Event('input', { bubbles: true }));
  el.dispatchEvent(new Event('change', { bubbles: true }));
  return 'set:' + el.value.length + ' maxlength:' + (el.getAttribute('maxlength') || 'none');
})()`;

const readMessage = () => `(() => {
  const err = document.querySelector('.flow-inline-message-error');
  const ok = document.querySelector('.flow-inline-message-success');
  return JSON.stringify({ error: err && err.textContent.trim(), ok: ok && ok.textContent.trim() });
})()`;

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);

  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);

  await nav(cdp, `${base}${SETTINGS}`);
  await sleep(1500);

  // Act 1 — one character over.
  console.log('over: ' + await evaluate(cdp, typeName('Ж'.repeat(MAX + 1))));
  await sleep(2000);
  console.log('over message: ' + await evaluate(cdp, readMessage()));

  // Act 2 — exactly at the bound, on a freshly loaded page so act 1 cannot leak into it.
  await nav(cdp, `${base}${SETTINGS}`);
  await sleep(1500);
  console.log('at: ' + await evaluate(cdp, typeName('Ж'.repeat(MAX))));
  await sleep(2000);
  console.log('at message: ' + await evaluate(cdp, readMessage()));

  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
