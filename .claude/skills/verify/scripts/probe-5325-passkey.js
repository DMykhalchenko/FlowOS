// SPDX-License-Identifier: Apache-2.0
//
// #5325 — passkey / Face ID, driven for real: a virtual authenticator registers a credential in
// «Безпека», the session is thrown away, and the same credential opens the door with no number typed.
//
// Why this and not a test. Everything that could be wrong here is invisible to xUnit: whether the
// browser is offered the ceremony at all, whether `navigator.credentials` is reached from the page we
// actually ship, and whether the credential the authenticator mints resolves back to the right account.
// CDP's WebAuthn domain gives a REAL authenticator — Chrome runs the whole ceremony, signs with a real
// key and verifies the signature server-side; only the fingerprint sensor is simulated.
//
// Four steps, and 1 and 4 are the controls:
//   1 no passkeys on the account            → the premise (a later "one row" is not just any row)
//   2 press «Додати ключ доступу»                 → a row appears, and the DB has the credential
//   3 clear cookies, open the door, assert  → signed in, with the number field never touched
//   4 remove the virtual authenticator, retry → the door refuses
//
// Without step 4 a green step 3 passes for every reason a browser could end up signed in, including a
// cookie that was never cleared.
const { connect, setup, nav, evaluate, sleep, clickSelector, fillAndSubmitLogin, passDisciplinesGate,
        isDisciplinesGateActive } = require('./_cdp');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const EMAIL = process.argv[4] || 's2.student@demo.flowos.ua';
const PASS = process.argv[5] || 'Demo!S2#2026';

const ADD_BUTTON = '[data-passkey="register"]';
const SIGNIN_ROW = '[data-passkey="sign-in"]';
const SHEET_KEY = '.adk:not(.adk-confirm)';
const PHONE_FIELD = 'form#af input[name="PhoneNumber"]';

// A real CDP mouse click lands at viewport coordinates, so a control BELOW the fold is clicked at a
// point where nothing is — `clickSelector` still reports true, because it found the element and
// dispatched. Scroll it under the pointer first, and assert the hit-test, or a miss reads as a dead
// button (measured: the settings «Додати ключ доступу» sits at y≈737 in an 800px viewport).
// The settings body renders from a Blazor circuit AFTER its own async load, so a fixed sleep measures
// the machine's mood rather than the product: the same run found the control at 3.5s once and missed it
// the next time. Poll for the thing itself.
async function waitFor(send, expr, ms = 15000) {
  for (let waited = 0; waited < ms; waited += 400) {
    if (await evaluate(send, expr) === true) return true;
    await sleep(400);
  }
  return false;
}

async function clickInView(send, selector) {
  const hit = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll(${JSON.stringify(selector)})].find(e => e.offsetParent !== null);
    if (!el) return 'missing';
    el.scrollIntoView({ block: 'center' });
    const r = el.getBoundingClientRect();
    // contains() rather than equality: the point lands on the button's own svg icon, which is a hit on
    // the button, not a cover over it.
    const at = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
    return at && el.contains(at) ? 'ok' : ('covered by ' + (at ? at.tagName : 'nothing'));
  })()`);
  if (hit !== 'ok') return hit;
  return (await clickSelector(send, selector)) ? 'ok' : 'missing';
}

(async () => {
  const { send } = await connect(PORT);
  await setup(send, {});
  // Tall enough that the settings body's lower rows are reachable at all.
  await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 1200, deviceScaleFactor: 1, mobile: false });

  const report = [];
  const fail = [];
  const say = (ok, line) => { report.push(`${ok ? 'PASS' : 'FAIL'}  ${line}`); if (!ok) fail.push(line); };

  // A real authenticator, minus the finger. `hasResidentKey` is what makes the credential DISCOVERABLE,
  // which is the property the door depends on — without it the browser could not offer the passkey
  // until the server named the account, i.e. until a second field asked who you are.
  await send('WebAuthn.enable', {});
  const { authenticatorId } = await send('WebAuthn.addVirtualAuthenticator', {
    options: {
      protocol: 'ctap2',
      transport: 'internal',
      hasResidentKey: true,
      hasUserVerification: true,
      isUserVerified: true,
      automaticPresenceSimulation: true,
    },
  });

  await nav(send, `${BASE}/account/sign-in`, 2500);
  const login = await fillAndSubmitLogin(send, EMAIL, PASS);
  await sleep(2500);
  if (await isDisciplinesGateActive(send)) { await passDisciplinesGate(send); await sleep(1500); }
  say(login !== 'no-form', `signed in with email+password (helper said: ${login})`);

  // 1 — the premise. A passkey from an earlier run of this probe is still on the account (they are
  // stored, which is the point), so the premise has to be MADE rather than assumed — and removing them
  // through the real control is itself the removal path being exercised.
  await nav(send, `${BASE}/me/settings?category=security`, 2000);
  const bodyLoaded = await waitFor(send, `!!document.querySelector('${ADD_BUTTON}')`);
  if (!bodyLoaded) console.log('  [settings] at ' + await evaluate(send, 'location.pathname + location.search') +
    ' gate=' + await evaluate(send, `!!document.querySelector('.disc-gate')`) +
    ' secgate=' + await evaluate(send, `!!document.querySelector('.sec-gate')`) +
    ' text=' + JSON.stringify(String(await evaluate(send, 'document.body.innerText')).slice(0, 400)));
  say(bodyLoaded, 'the Безпека body finished loading (its passkey section is on screen)');
  for (let i = 0; i < 5; i++) {
    const rows = await evaluate(send, `document.querySelectorAll('form[action="/account/passkey/remove"]').length`);
    if (rows === 0) break;
    await clickInView(send, 'form[action="/account/passkey/remove"] button');
    await sleep(2000);
    await waitFor(send, `!!document.querySelector('${ADD_BUTTON}')`);
  }
  const before = await evaluate(send, `document.querySelectorAll('form[action="/account/passkey/remove"]').length`);
  const hasAddButton = await waitFor(send, `!!document.querySelector('${ADD_BUTTON}')`);
  const addVisible = await waitFor(send,
    `(() => { const b = document.querySelector('${ADD_BUTTON}'); return !!b && !b.hasAttribute('hidden'); })()`);
  say(before === 0, `no passkey rows before (found ${before})`);
  say(hasAddButton === true, 'the «Додати ключ доступу» control is in the markup');
  say(addVisible === true, 'and passkey.js revealed it (it ships `hidden`)');

  // 2 — the real ceremony.
  const addClick = await clickInView(send, ADD_BUTTON);
  say(addClick === 'ok', `the «Додати ключ доступу» control was actually under the pointer (${addClick})`);
  await sleep(5000);
  await waitFor(send, `document.querySelectorAll('form[action="/account/passkey/remove"]').length === 1`);
  const after = await evaluate(send, `document.querySelectorAll('form[action="/account/passkey/remove"]').length`);
  say(after === 1, `one passkey row after registering (found ${after})`);

  const credentials = await send('WebAuthn.getCredentials', { authenticatorId });
  say((credentials?.credentials?.length ?? 0) === 1,
    `the authenticator holds the credential (${credentials?.credentials?.length ?? 0})`);
  say(credentials?.credentials?.[0]?.isResidentCredential === true,
    'and it is DISCOVERABLE — which is what lets the door ask for nothing');

  // 3 — a NEW session, and the door that opens itself.
  //
  // This step was written expecting to click the sheet's passkey row, and the door refused to stay on
  // screen: with a discoverable credential present, conditional mediation resolves the moment the door
  // paints and the person is signed in before they touch anything. That is not the probe failing — it
  // is the headline claim, measured: no number, no code, no key pressed. (The virtual authenticator
  // approves the gesture automatically, which is what stands in for the fingerprint.)
  await nav(send, 'about:blank', 300);
  await send('Network.clearBrowserCookies');
  await sleep(500);
  await nav(send, `${BASE}/account/sign-in`, 1500);

  const signedInByGlance = await waitFor(send, `!document.querySelector('${PHONE_FIELD}')`, 15000);
  const where = await evaluate(send, 'location.pathname');
  say(signedInByGlance, `the door signed the person in from the passkey alone — nothing typed (landed on ${where})`);

  // 3b — and the EXPLICIT row is there for every browser that will not volunteer the passkey by itself.
  // It runs the same ceremony with a different `mediation`, so what is asserted here is that it is
  // reachable: present, revealed by script, and actually under the pointer.
  await nav(send, 'about:blank', 300);
  await send('Network.clearBrowserCookies');
  await sleep(500);
  // The credential is taken off the authenticator for this step. With one present the conditional
  // ceremony signs the person in before the door can be read at all (step 3), and a race against it is
  // not a measurement. The row's visibility does not depend on holding a credential — it is revealed by
  // WebAuthn EXISTING, which is the only thing the browser can tell the page.
  await send('WebAuthn.clearCredentials', { authenticatorId });
  await nav(send, `${BASE}/account/sign-in`, 3000);

  const token = await evaluate(send,
    `(() => { const f = document.querySelector('${PHONE_FIELD}'); return f ? f.getAttribute('autocomplete') : null; })()`);
  say(typeof token === 'string' && token.split(/\s+/).includes('webauthn'),
    `the door's one field carries the webauthn autocomplete token (got: ${token})`);

  const sheetClick = await clickInView(send, SHEET_KEY);
  await sleep(900);
  say(await evaluate(send, `!!document.querySelector('.auth-sheet')`) === true,
    `the «інші способи» sheet opened (click: ${sheetClick})`);
  const rowVisible = await evaluate(send,
    `(() => { const b = document.querySelector('${SIGNIN_ROW}'); return !!b && !b.hasAttribute('hidden'); })()`);
  say(rowVisible === true, 'the sheet offers the passkey row, revealed by script');
  const rowClick = await clickInView(send, SIGNIN_ROW);
  say(rowClick === 'ok', `and it is actually under the pointer (${rowClick})`);

  // 4 — the control. Same door, no authenticator: nothing signs anybody in, so step 3 measured the
  // passkey rather than a cookie that was never cleared.
  await send('WebAuthn.removeVirtualAuthenticator', { authenticatorId });
  await nav(send, 'about:blank', 300);
  await send('Network.clearBrowserCookies');
  await sleep(500);
  await nav(send, `${BASE}/account/sign-in`, 6000);
  const stillAtDoor = await evaluate(send, `!!document.querySelector('${PHONE_FIELD}')`);
  say(stillAtDoor === true, 'with the authenticator gone the door stays shut — step 3 measured the passkey');

  console.log(report.join('\n'));
  console.log(fail.length === 0 ? '\nALL PASS' : `\n${fail.length} FAILED`);
  process.exit(fail.length === 0 ? 0 : 2);
})().catch(e => { console.error('probe error:', e); process.exit(1); });
