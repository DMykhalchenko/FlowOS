// SPDX-License-Identifier: Apache-2.0
// #7121 / DEC-167 — live DoD proof for the person-level Messenger block in «Акаунт → Сповіщення»: a REAL click on
// «Підключити» mints a code against the live DB and the row becomes «очікуємо повідомлення» with a deep link; a
// signed webhook (the inbound message Meta would deliver) then connects it; «Відключити» (with its confirm) revokes.
// Needs the dev server started with Messenger__Platform__* and Meta__AppSecret set. Usage:
//   node probe-7121-platform-messenger.js 9222 http://host.containers.internal:5000 <email> <password> <outDir> <webhookUrlReachableFromHost> <appSecret>
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, clickSelector, setDeviceMetrics } = require('./_cdp.js');
const crypto = require('crypto');
const fs = require('fs');

const [port, base, email, pass, outDir, hostBase, appSecret] = process.argv.slice(2);
let failed = 0;
const check = (name, ok, detail = '') => { console.log((ok ? 'PASS' : 'FAIL') + ' ' + name + (detail ? ' — ' + detail : '')); if (!ok) failed++; };

const badge = (surface) => `(() => { const b = document.querySelector('[data-channel-menu="messenger-${surface}"]'); const row = b?.closest('.asr, [class*=assist], li, div'); const s = document.querySelectorAll('[data-messenger-state]'); return JSON.stringify([...s].map(e => ({ state: e.getAttribute('data-messenger-state'), text: e.textContent.trim(), cls: e.className }))); })()`;

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(r.data, 'base64'));
}

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  await nav(send, base + '/me/feed');
  await sleep(1500);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);

  await nav(send, base + '/settings?active=notifications');
  await sleep(3500);

  let states = JSON.parse(await evaluate(send, badge('Facebook')));
  check('block shows two rows (Facebook, Instagram)', states.length === 2, JSON.stringify(states.map(s => s.state)));
  check('both start «not connected» (dot + words)', states.every(s => s.state === 'NotConnected' && /не підключено/.test(s.text)), states.map(s => s.text).join(' | '));
  await shot(send, 'messenger-1-not-connected-390');

  // REAL click: open the Facebook menu, then «Підключити».
  check('opens the Facebook menu', await clickSelector(send, '[data-channel-menu="messenger-Facebook"]'));
  await sleep(600);
  check('«Підключити» is offered', await clickSelector(send, '[data-action="messenger-connect"]'));
  await sleep(2500);

  states = JSON.parse(await evaluate(send, badge('Facebook')));
  const fb = states[0];
  check('Facebook row is now «очікуємо повідомлення» (half dot)', fb.state === 'AwaitingMessage' && /очікуємо повідомлення/.test(fb.text) && /ns-ch-half/.test(fb.cls), fb.text);
  check('Instagram untouched (independent)', states[1].state === 'NotConnected');
  const link = await evaluate(send, `document.querySelector('[data-action="messenger-open"]')?.getAttribute('href') || ''`);
  check('the strip offers the m.me deep link carrying a code', /^https:\/\/m\.me\/fb-local-test\?ref=[A-Za-z0-9_-]{16}$/.test(link), link);
  await shot(send, 'messenger-2-awaiting-390');

  // Reading again must NOT mint: «Оновити» keeps the SAME code.
  await clickSelector(send, '[data-action="messenger-refresh"]');
  await sleep(1500);
  const link2 = await evaluate(send, `document.querySelector('[data-action="messenger-open"]')?.getAttribute('href') || ''`);
  check('«Оновити» re-reads without minting a new code', link2 === link, link2);

  // The inbound message Meta would deliver: a signed webhook carrying the ref.
  const code = link.split('ref=')[1];
  const body = JSON.stringify({ object: 'page', entry: [{ id: 'fb-local-test', messaging: [{ sender: { id: 'psid-probe-7121' }, referral: { ref: code }, message: { mid: 'm1' } }] }] });
  const sig = 'sha256=' + crypto.createHmac('sha256', appSecret).update(body).digest('hex');
  const res = await fetch(hostBase + '/messenger/webhook', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Hub-Signature-256': sig }, body });
  check('signed webhook accepted (200)', res.status === 200, String(res.status));
  const bad = await fetch(hostBase + '/messenger/webhook', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Hub-Signature-256': 'sha256=' + '0'.repeat(64) }, body });
  check('unsigned/forged webhook refused (403) — the control', bad.status === 403, String(bad.status));

  await clickSelector(send, '[data-action="messenger-refresh"]');
  await sleep(1500);
  states = JSON.parse(await evaluate(send, badge('Facebook')));
  check('after «Оновити» Facebook is «підключено»', states[0].state === 'Connected' && /підключено/.test(states[0].text) && /ns-ch-active/.test(states[0].cls), states[0].text);
  await shot(send, 'messenger-3-connected-390');

  // Disconnect needs its confirm step.
  await clickSelector(send, '[data-action="messenger-disconnect"]');
  await sleep(500);
  check('first tap on «Відключити» only asks to confirm', !!(await evaluate(send, `!!document.querySelector('[data-action="messenger-confirm-disconnect"]')`)));
  await clickSelector(send, '[data-action="messenger-confirm-disconnect"]');
  await sleep(2000);
  states = JSON.parse(await evaluate(send, badge('Facebook')));
  check('after confirm Facebook is «відкликано»', states[0].state === 'Revoked' && /відкликано/.test(states[0].text), states[0].text);

  // A revoked person who writes again is NOT silently reconnected.
  const body2 = JSON.stringify({ object: 'page', entry: [{ id: 'fb-local-test', messaging: [{ sender: { id: 'psid-probe-7121' }, message: { mid: 'm2' } }] }] });
  const sig2 = 'sha256=' + crypto.createHmac('sha256', appSecret).update(body2).digest('hex');
  await fetch(hostBase + '/messenger/webhook', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Hub-Signature-256': sig2 }, body: body2 });
  await nav(send, base + '/settings?active=notifications');
  await sleep(3500);
  states = JSON.parse(await evaluate(send, badge('Facebook')));
  check('writing again does not reconnect a revoked person', states[0].state === 'Revoked', states[0].state);
  await shot(send, 'messenger-4-revoked-390');

  ws.close();
  console.log(failed === 0 ? '\nALL PASS' : `\n${failed} FAILED`);
  process.exit(failed === 0 ? 0 : 1);
})().catch(e => { console.error('PROBE ERROR', e); process.exit(2); });
