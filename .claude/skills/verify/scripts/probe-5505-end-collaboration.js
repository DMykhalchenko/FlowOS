// SPDX-License-Identifier: Apache-2.0
// #5505 — drive the studio's «Завершити співпрацю» affordance for real: click it, choose a reason,
// confirm, and read back what the roster says. A screenshot proves the key exists; only the click
// proves it works (Definition of Done item 7).
//
// Usage: node probe-5505-end-collaboration.js <cdp-port> <base-url> <email> <password> <out-dir> [WxH]
const path = require('path');
const fs = require('fs');
const C = require('./_cdp.js');

const [, , portArg, baseArg, email, pass, outArg, vpArg] = process.argv;
const PORT = Number(portArg || 9222);
const BASE = baseArg || 'http://host.containers.internal:5000';
const OUT = outArg || '.tmp/v5505';
const [W, H] = (vpArg || '390x844').split('x').map(Number);

const shot = async (send, name) => {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.mkdirSync(OUT, { recursive: true });
  fs.writeFileSync(path.join(OUT, name + '.png'), Buffer.from(data, 'base64'));
  console.log('captured ' + name + '.png');
};

(async () => {
  const { send } = await C.connect(PORT);
  await C.setup(send);
  await C.setDeviceMetrics(send, W, H);

  await C.nav(send, BASE + '/account/sign-in', 3000);
  console.log('login: ' + await C.fillAndSubmitLogin(send, email, pass));

  await C.nav(send, BASE + '/practitioner/instructors', 3500);
  // The consent notice is a plain-JS overlay (no Blazor handler), so a scripted click is right here.
  await C.evaluate(send, `(() => { const b = document.querySelector('[data-cc-accept-all]'); if (b) { b.click(); return 'accepted'; } return 'no-notice'; })()`);
  await C.sleep(800);

  // The POSITIVE half of the absence assertion below: the roster itself rendered.
  console.log('rows: ' + await C.evaluate(send, 'document.querySelectorAll(".ins-card").length'));
  console.log('end affordances: ' + await C.evaluate(send, 'document.querySelectorAll(".ins-end").length'));
  console.log('delete affordances: ' + await C.evaluate(send, 'document.querySelectorAll(".ins-del").length'));
  await shot(send, 'roster-before');

  // A trusted CDP mouse event — a synthetic el.click() is ignored by Blazor Server handlers.
  console.log('clicked .ins-end: ' + await C.clickSelector(send, '.ins-end', 0));
  await C.sleep(900);
  console.log('dialog open: ' + await C.evaluate(send, '!!document.querySelector("dialog.ins-end-confirm[open], dialog.ins-confirm[open]")'));
  console.log('confirm disabled before a reason: ' +
    await C.evaluate(send, '(() => { const b = [...document.querySelectorAll(".ins-confirm-acts button.destructive")].pop(); return b ? b.disabled : "no-button"; })()'));
  await shot(send, 'confirm-dialog');

  // @bind on the native <select> listens to change; set the value then dispatch both.
  console.log('reason set: ' + await C.evaluate(send, `(() => {
    const s = [...document.querySelectorAll('dialog select')].pop();
    if (!s) return 'no-select';
    s.value = 'collaboration_end.by_mutual_agreement';
    s.dispatchEvent(new Event('change', { bubbles: true }));
    s.dispatchEvent(new Event('input', { bubbles: true }));
    return s.value;
  })()`));
  await C.sleep(700);
  console.log('confirm enabled after a reason: ' +
    await C.evaluate(send, '(() => { const b = [...document.querySelectorAll(".ins-confirm-acts button.destructive")].pop(); return b ? !b.disabled : "no-button"; })()'));

  console.log('clicked confirm: ' + await C.clickSelector(send, 'dialog .ins-confirm-acts button.destructive', 0));
  await C.sleep(1800);

  console.log('notice: ' + await C.evaluate(send, '(() => { const n = document.querySelector(".ins-notice"); return n ? n.textContent.trim() : "NONE"; })()'));
  console.log('rows after: ' + await C.evaluate(send, 'document.querySelectorAll(".ins-card").length'));
  console.log('end affordances after: ' + await C.evaluate(send, 'document.querySelectorAll(".ins-end").length'));
  await shot(send, 'roster-after');

  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
