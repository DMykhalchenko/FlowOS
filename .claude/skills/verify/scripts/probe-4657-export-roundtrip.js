// SPDX-License-Identifier: Apache-2.0
// #4657 — drive a REAL data-export request on staging, so the R2 store is exercised end to end.
//
// The DoD refuses configuration-reading: it asks for a package that was actually built, fetched back
// through the download path, and visible in the bucket. This script owns the first half — the click a
// person makes. The link and the object are read afterwards, from the database and the bucket, because
// the link travels by email only and nothing in the UI ever shows it.
//
// Usage: node probe-4657-export-roundtrip.js <cdpPort> <baseUrl> <email> <password>
const path = require('path');
const { connect, setup, sleep, evaluate, nav, clickSelector, setDeviceMetrics,
        fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate } = require(path.join(__dirname, '_cdp.js'));

const PRIVACY_TAB = 'Приватність';
const REQUEST_EXPORT = 'Запросити копію';
const CONFIRM_EXPORT = 'Так, запросити копію';

// Click the visible element matching `selector` whose trimmed text equals `text`. Returns false when no
// such element exists, so a caller can tell "not there" from "clicked" — the two must never collapse.
async function clickByText(send, selector, text) {
  const idx = await evaluate(send, `(() => {
    const els = [...document.querySelectorAll(${JSON.stringify(selector)})].filter(e => e.offsetParent !== null);
    return els.findIndex(e => e.textContent.trim() === ${JSON.stringify(text)});
  })()`);
  if (typeof idx !== 'number' || idx < 0) return false;
  return await clickSelector(send, selector, idx);
}

// Poll until `expr` evaluates true. A fixed sleep after a navigation is the reason this probe once read a
// still-loading sign-in page as "already signed in" and then found an empty settings list — the two
// symptoms of one missed wait, neither of which names it.
async function waitFor(send, expr, what, timeoutMs = 20000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    if (await evaluate(send, expr) === true) return true;
    await sleep(500);
  }
  throw new Error(`timed out after ${timeoutMs}ms waiting for ${what}`);
}

(async () => {
  const [, , port, baseUrl, email, password] = process.argv;
  if (!port || !baseUrl || !email || !password) {
    console.error('usage: probe-4657-export-roundtrip.js <cdpPort> <baseUrl> <email> <password>');
    process.exit(2);
  }

  const { ws, send } = await connect(Number(port));
  try {
    await setup(send, {});
    // Desktop, deliberately: the settings shell collapses its category list on a narrow viewport, so at
    // the container's default size the privacy category is present in the DOM and not clickable — which
    // reads as "the category is missing", a different and wrong finding.
    await setDeviceMetrics(send, 1440, 900);

    await nav(send, `${baseUrl}/account/sign-in`, 4000);
    const landed = await evaluate(send, 'location.href');
    if (!/^https?:/.test(String(landed))) throw new Error(`navigation failed — location is ${landed}`);

    await waitFor(send, `!!document.querySelector('input[name="PhoneNumber"]')`, 'the sign-in door to render');

    const login = await fillAndSubmitLogin(send, email, password);
    console.log(`login: ${login}`);
    await sleep(2500);

    if (await isDisciplinesGateActive(send)) {
      console.log('disciplines gate active — passing it');
      await passDisciplinesGate(send);
      await sleep(2000);
    }

    await nav(send, `${baseUrl}/me/settings`, 4000);

    await waitFor(send, `document.querySelectorAll('.ss-li').length > 0`, 'the settings category list');

    const categories = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.ss-li')].map(e => e.textContent.trim()))`);
    console.log(`at ${await evaluate(send, 'location.pathname')} — categories: ${categories}`);

    if (!await clickByText(send, '.ss-li', PRIVACY_TAB))
      throw new Error(`the privacy category (${PRIVACY_TAB}) is not in the settings list`);
    // The body renders a loading line first and fetches the person's open requests before it knows which
    // buttons exist at all, so anything read before `.prv-rows` is a read of the placeholder.
    await waitFor(send, `!!document.querySelector('.prv-rows')`, 'the privacy section to finish loading');

    // The positive half of every absence check below: the section really rendered.
    const rows = await evaluate(send, `document.querySelectorAll('.prv-row-action').length`);
    console.log(`privacy section rendered, ${rows} action row(s)`);
    if (!rows) throw new Error('the privacy section rendered no action rows — wrong tab, or the section did not load');

    const statusBefore = await evaluate(send, `(() => {
      const r = [...document.querySelectorAll('.prv-row')].find(e => e.textContent.includes('копі'));
      return r ? r.textContent.replace(/\\s+/g, ' ').trim() : '';
    })()`);
    console.log(`status before: ${statusBefore}`);

    if (!await clickByText(send, '.prv-row-action', REQUEST_EXPORT))
      throw new Error(`no "${REQUEST_EXPORT}" button — the account may already have an open export request`);
    await sleep(1200);

    if (!await clickByText(send, '.prv-row-action', CONFIRM_EXPORT))
      throw new Error(`the confirmation "${CONFIRM_EXPORT}" never appeared`);
    await sleep(4000);

    const statusAfter = await evaluate(send, `(() => {
      const r = [...document.querySelectorAll('.prv-row')].find(e => e.textContent.includes('копі'));
      return r ? r.textContent.replace(/\\s+/g, ' ').trim() : '';
    })()`);
    console.log(`status after:  ${statusAfter}`);

    if (statusAfter === statusBefore)
      throw new Error('the row reads exactly as it did before the click — the request was not accepted');

    console.log('REQUESTED — the click was accepted by the server');
  } finally {
    ws.close();
  }
})().catch(e => { console.error(`FAILED: ${e.message}`); process.exit(1); });
