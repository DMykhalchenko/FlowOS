// SPDX-License-Identifier: Apache-2.0
// #7121 — the UI-PR evidence: «Месенджери» block in «Акаунт → Сповіщення», 390 and 1440, light and dark, in the
// three states a person actually sees (nothing connected · awaiting the first message · connected). Real clicks
// and a real signed webhook against the dev server; the probe's own rows are deleted between combinations.
//   node shot-7121-platform-messenger.js 9222 http://host.containers.internal:5000 <email> <password> <outDir> <hostBase> <appSecret>
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, clickSelector, setDeviceMetrics, setTheme } = require('./_cdp.js');
const crypto = require('crypto');
const fs = require('fs');
const { execSync } = require('child_process');

const [port, base, email, pass, outDir, hostBase, appSecret] = process.argv.slice(2);

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(r.data, 'base64'));
  console.log('shot', name);
}
const must = (ok, what) => { if (!ok) throw new Error('click did not land: ' + what); };
const states = (send) => evaluate(send, `JSON.stringify([...document.querySelectorAll('[data-messenger-state]')].map(e => e.getAttribute('data-messenger-state')))`);
const cleanup = () => execSync(`podman exec flowos_db_1 psql -U flowos -d flowos -c "delete from messenger.platform_messenger_bindings where page_scoped_user_id = 'psid-shot-7121' or created_at_utc > now() - interval '30 minutes';"`, { stdio: 'ignore' });

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);

  for (const [w, h] of [[390, 844], [1440, 900]]) {
    for (const theme of ['light', 'dark']) {
      cleanup();
      await setDeviceMetrics(send, w, h, { mobile: w < 700 });
      await setTheme(send, base, theme);
      await nav(send, base + '/settings?active=notifications');
      await sleep(3500);
      // Dismiss the cookie banner so it does not sit over the evidence — with a REAL click, on a button found by
      // its text and tagged. (An earlier version clicked "the first button on the page", which opened something
      // unrelated and swallowed the next click; every state after it silently never happened.)
      const tagged = await evaluate(send, `(() => { const b = [...document.querySelectorAll('button')].find(b => /Відхилити необов/.test(b.textContent)); if (!b) return false; b.setAttribute('data-shot-dismiss', '1'); return true; })()`);
      if (tagged) { await clickSelector(send, '[data-shot-dismiss="1"]'); await sleep(600); }
      const tag = `${w}-${theme}`;
      await shot(send, `1-nothing-connected-${tag}`);

      must(await clickSelector(send, '[data-channel-menu="messenger-Facebook"]'), 'open menu');
      await sleep(500);
      must(await clickSelector(send, '[data-action="messenger-connect"]'), 'connect');
      await sleep(2500);
      must((await states(send)) === '["AwaitingMessage","NotConnected"]', 'awaiting state, got ' + await states(send));
      await shot(send, `2-awaiting-menu-open-${tag}`);

      const link = await evaluate(send, `document.querySelector('[data-action="messenger-open"]')?.getAttribute('href') || ''`);
      const code = link.split('ref=')[1];
      const body = JSON.stringify({ object: 'page', entry: [{ id: 'fb-local-test', messaging: [{ sender: { id: 'psid-shot-7121' }, referral: { ref: code }, message: { mid: 'm1' } }] }] });
      await fetch(hostBase + '/messenger/webhook', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Hub-Signature-256': 'sha256=' + crypto.createHmac('sha256', appSecret).update(body).digest('hex') }, body });
      must(await clickSelector(send, '[data-action="messenger-refresh"]'), 'refresh');
      await sleep(1800);
      must((await states(send)) === '["Connected","NotConnected"]', 'connected state, got ' + await states(send));
      await shot(send, `3-connected-${tag}`);
    }
  }
  cleanup();
  ws.close();
  process.exit(0);
})().catch(e => { console.error('SHOT ERROR', e); process.exit(2); });
