// SPDX-License-Identifier: Apache-2.0
// #5827 — the DoD's "real click, live database" half for the student's SocialMediaLink field.
//
// Two acts against a live dev server + Postgres, on /me/settings (Personal info category):
//   1. commit a bare, scheme-less domain link ("instagram.com/e2e-probe-5827") — must be ACCEPTED
//      and read back normalized to https://, not rejected as before.
//   2. commit a bare handle with no domain ("@e2e-probe-5827") — must still be REJECTED with the
//      inline error, since there is no network to resolve a handle against.
//
// Usage: node probe-5827-social-media-link.js <cdpPort> <baseUrl> <email> <password>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate, isDisciplinesGateActive } =
  require('./_cdp.js');

const [, , port, base, email, password] = process.argv;

const FIELD = 'input[name="SocialMediaLink"]';

// A Blazor-bound input: assigning .value alone leaves the DOM and the component disagreeing, and a
// synthetic key event never reaches the binding at all. Set the value, then dispatch input AND change,
// then blur — PersonalInfoSettingsBody commits OnSocialMediaLinkChangedAsync on the change that leaves it.
const commit = (value) => `(() => {
  const el = document.querySelector('${FIELD}');
  if (!el) return 'NO FIELD';
  el.value = ${JSON.stringify(value)};
  el.dispatchEvent(new Event('input', { bubbles: true }));
  el.dispatchEvent(new Event('change', { bubbles: true }));
  el.blur();
  return 'ok';
})()`;

// Blazor Server's own always-in-DOM reconnect-UI paragraphs also carry .flow-inline-message /
// .flow-inline-message-error classes (components-reconnect-*), so the real save message must be
// found by excluding those rather than by class alone.
const readState = `(() => {
  const msg = [...document.querySelectorAll('.flow-inline-message')]
    .find(e => !e.className.includes('components-reconnect'));
  return {
    fieldValue: document.querySelector('${FIELD}')?.value ?? null,
    message: msg?.textContent?.trim() ?? null,
    isError: !!msg?.classList.contains('flow-inline-message-error'),
  };
})()`;

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);

  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);

  await nav(cdp, `${base}/me/settings?active=personalInfo`);
  await sleep(1500);

  const loaded = JSON.parse(await evaluate(cdp, `JSON.stringify(${readState})`));
  console.log(`field present: ${loaded.fieldValue !== null}`);
  if (loaded.fieldValue === null) { console.log('FAIL — no SocialMediaLink field on the page'); process.exit(2); }

  // ── Act 0 — a bare, scheme-less domain link. Must be ACCEPTED and normalized to https:// in place.
  console.log(await evaluate(cdp, commit('instagram.com/e2e-probe-5827')));
  await sleep(1500);
  const afterDomain = JSON.parse(await evaluate(cdp, `JSON.stringify(${readState})`));
  console.log(`after bare domain: value="${afterDomain.fieldValue}" isError=${afterDomain.isError} message="${afterDomain.message}"`);
  if (afterDomain.isError || afterDomain.fieldValue !== 'https://instagram.com/e2e-probe-5827') {
    console.log('FAIL — bare domain was not accepted/normalized in place');
    process.exit(2);
  }

  // Reload to confirm the normalized value round-tripped through the real database, not just the DOM.
  await nav(cdp, `${base}/me/settings?active=personalInfo`);
  await sleep(1500);
  const reloaded = JSON.parse(await evaluate(cdp, `JSON.stringify(${readState})`));
  console.log(`after reload: value="${reloaded.fieldValue}"`);
  if (reloaded.fieldValue !== 'https://instagram.com/e2e-probe-5827') {
    console.log('FAIL — normalized value did not persist to the database');
    process.exit(2);
  }

  // ── Act 1 — a bare handle with no domain. Must still be REJECTED (no network to resolve against).
  console.log(await evaluate(cdp, commit('@e2e-probe-5827')));
  await sleep(1500);
  const afterHandle = JSON.parse(await evaluate(cdp, `JSON.stringify(${readState})`));
  console.log(`after bare handle: value="${afterHandle.fieldValue}" isError=${afterHandle.isError} message="${afterHandle.message}"`);
  if (!afterHandle.isError) {
    console.log('FAIL — a bare handle with no domain was accepted; it should still be rejected');
    process.exit(2);
  }

  console.log('PASS — bare domain accepted+normalized+persisted; bare handle still rejected');
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
