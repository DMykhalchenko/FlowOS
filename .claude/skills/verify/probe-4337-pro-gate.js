// SPDX-License-Identifier: Apache-2.0
// #4337 — live proof that the Free-tier payment-provider gate REFUSES, not merely that it hides.
//
// The UI half (a Free studio sees «Розблокувати Pro» instead of the credential fields) is provable with a
// screenshot. The half that matters is not: PaymentProviderConnectionsClient.ConnectAsync re-reads the
// entitlement per call, so a studio whose Pro lapsed while the page was open must be REFUSED on click.
// This probe drives exactly that race against a live database:
//
//   1. Pro       → render the tab; assert the credential fields are there   (the positive half — without
//                  it, "no connection was created" passes for a page that never rendered a Connect button)
//   2. flip DB   → suspend the subscription, page untouched and still showing the fields
//   3. click     → assert an inline ERROR appears AND payment_provider_connections gained no row
//
// Usage: node probe-4337-pro-gate.js <cdpPort> <baseUrl> <email> <password> <tenantId>
const { execFileSync } = require('child_process');
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [port, baseUrl, email, pass, tenantId] = process.argv.slice(2);
const psql = (sql) => execFileSync('podman',
  ['exec', '-i', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-t', '-A', '-c', sql],
  { encoding: 'utf8' }).trim();

const setStatus = (s) => psql(
  `update platform.subscriptions set status = ${s} where subject_id = '${tenantId}' and subject_kind = 0;`);
const connectionCount = () => Number(psql(
  `select count(*) from payments.payment_provider_connections where tenant_id = '${tenantId}';`));

(async () => {
  const { send, ws } = await connect(Number(port));
  const fail = [];
  try {
    await setup(send, { dom: true });
    await setDeviceMetrics(send, 1440, 900);

    if (!psql(`select count(*) from platform.subscriptions where subject_id = '${tenantId}' and subject_kind = 0;`).endsWith('1'))
      psql(`insert into platform.subscriptions (id, plan, status, started_at, subject_id, subject_kind, dunning_attempt)
            values (gen_random_uuid(), 0, 1, now(), '${tenantId}', 0, 0);`);
    setStatus(1); // Active → Pro
    await nav(send, `${baseUrl}/me/feed`, 2500);
    await fillAndSubmitLogin(send, email, pass);
    await sleep(3000);
    await nav(send, `${baseUrl}/admin/settings?active=payments`, 4000);

    console.log(`[0] url=${await evaluate(send, 'location.pathname + location.search')}` +
      ` locks=${await evaluate(send, `document.querySelectorAll('.ps-grp a.asr').length`)}` +
      ` groups=${await evaluate(send, `document.querySelectorAll('section.ps-grp').length`)}`);
    // The rail split, read from the live DOM while the subject is NOT Pro: the two online rails lock, the
    // in-person Terminal keeps its two credential fields (owner ruling 2026-08-23). Measured BEFORE the Pro
    // leg below, since that is the state a Free studio is actually in.
    setStatus(3);
    await nav(send, `${baseUrl}/admin/settings?active=payments`, 4000);
    const free = {
      locks: await evaluate(send, `document.querySelectorAll('section.ps-grp a.asr').length`),
      terminalFields: await evaluate(send, `document.querySelectorAll(".ps-grp .lf input.lf-input[name^='connect-PrivatBankTerminal']").length`),
      onlineFields: await evaluate(send, `document.querySelectorAll(".ps-grp .lf input.lf-input[name^='connect-LiqPay'], .ps-grp .lf input.lf-input[name^='connect-Monobank']").length`),
    };
    console.log(`[0b] Free: locks=${free.locks} terminalFields=${free.terminalFields} onlineFields=${free.onlineFields}`);
    if (free.locks !== 2) fail.push(`expected 2 locked online rails on Free, saw ${free.locks}`);
    if (free.terminalFields !== 2) fail.push(`the in-person Terminal must NOT be gated — saw ${free.terminalFields} of its fields`);
    if (free.onlineFields !== 0) fail.push(`an online rail still offered ${free.onlineFields} credential field(s) on Free`);

    setStatus(1);
    await nav(send, `${baseUrl}/admin/settings?active=payments`, 4000);

    const fields = await evaluate(send, `document.querySelectorAll('.ps-grp .lf input.lf-input').length`);
    console.log(`[1] Pro: credential fields rendered = ${fields}`);
    if (!fields) fail.push('precondition: no credential fields rendered while Pro — nothing to click');

    const before = connectionCount();
    setStatus(3); // Suspended → no longer Pro, page NOT reloaded
    console.log(`[2] subscription suspended; connections before = ${before}`);

    const typed = await evaluate(send, `(() => {
      const i = document.querySelector('.ps-grp .lf input.lf-input');
      if (!i) return 'no-input';
      const s = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
      s.call(i, 'probe-4337-token');
      i.dispatchEvent(new Event('input', { bubbles: true }));
      i.dispatchEvent(new Event('change', { bubbles: true }));
      return 'ok';
    })()`);
    await sleep(800);
    const clicked = await evaluate(send, `(() => {
      const b = [...document.querySelectorAll('.ps-grp button')]
        .find(x => /Під'єднати|Connect/.test(x.textContent) && !x.disabled);
      if (!b) return 'no-enabled-connect-button';
      b.click(); return 'ok';
    })()`);
    console.log(`[3] typed=${typed} clicked=${clicked}`);
    if (clicked !== 'ok') fail.push(`could not press Connect: ${clicked}`);
    await sleep(2500);

    const err = await evaluate(send,
      `(document.querySelector('.ps-grp .flow-inline-message-error') || {}).textContent || null`);
    const after = connectionCount();
    console.log(`[4] inline error = ${JSON.stringify(err)}`);
    console.log(`[5] connections after = ${after}`);

    if (!err) fail.push('no inline error shown after Connect on a non-Pro tenant');
    if (after !== before) fail.push(`a connection WAS created (${before} → ${after})`);
  } finally {
    // Leave the dev DB as it was found: this studio had no subscription row before the probe.
    psql(`delete from platform.subscriptions where subject_id = '${tenantId}' and subject_kind = 0;`);
    ws.close();
  }
  console.log(fail.length ? `FAIL\n - ${fail.join('\n - ')}` : 'PASS — refused, and no connection persisted');
  process.exit(fail.length ? 1 : 0);
})();
