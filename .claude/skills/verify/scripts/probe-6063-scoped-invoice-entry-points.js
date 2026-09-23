// SPDX-License-Identifier: Apache-2.0
// #6063 — the detail page's two new operator actions, «Виставити рахунок» (scoped) and «Підтвердити»,
// against a real database: issue a first invoice from the ledger for a brand-new subject, confirm it
// from the DETAIL page's new key (not the ledger row), then issue a SECOND invoice from the detail
// page's own new scoped form (subject already known, no Суб'єкт fields) and leave it visible.
// Usage: node probe-6063-scoped-invoice-entry-points.js <cdpPort> <baseUrl> <email> <password> <outDir>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');
const fs = require('fs');
const crypto = require('crypto');

const [, , port, base, email, password, out] = process.argv;

const center = text => `(() => {
  const els = [...document.querySelectorAll('button,a,[role=button]')]
    .filter(e => e.offsetParent !== null && e.textContent.trim() === ${JSON.stringify(text)});
  const e = els[els.length - 1]; if (!e) return null;
  const r = e.getBoundingClientRect(); return JSON.stringify({x: r.x + r.width/2, y: r.y + r.height/2});
})()`;

async function realClick(cdp, expr) {
  const c = await evaluate(cdp, expr);
  if (!c) return false;
  const { x, y } = JSON.parse(c);
  for (const type of ['mousePressed', 'mouseReleased'])
    await cdp('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
  return true;
}

async function clickText(cdp, text) {
  const ok = await realClick(cdp, center(text));
  if (!ok) throw new Error(`clickText: no visible element with exact text "${text}"`);
  await sleep(900);
}

async function setInput(cdp, selector, value) {
  const ok = await evaluate(cdp, `(() => {
    const el = document.querySelector(${JSON.stringify(selector)});
    if (!el) return false;
    el.value = ${JSON.stringify(value)};
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
    return true;
  })()`);
  if (!ok) throw new Error(`setInput: no element for ${selector}`);
}

const shot = async (cdp, name) => fs.writeFileSync(`${out}/${name}.png`,
  Buffer.from((await cdp('Page.captureScreenshot', { format: 'png' })).data, 'base64'));

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);
  await setDeviceMetrics(cdp, 1440, 1000, { mobile: false });
  await nav(cdp, `${base}/account/sign-in`);
  console.log('login:', await fillAndSubmitLogin(cdp, email, password));
  await sleep(1200);

  // ── 1) Ledger: issue a first invoice for a brand-new practitioner subject ──────────────────────
  const subjectId = crypto.randomUUID();
  console.log('subject id:', subjectId);
  await nav(cdp, `${base}/platform/subscriptions`, 3000);
  console.log('on ledger:', /Підписки/.test(await evaluate(cdp, 'document.body.innerText')));
  await clickText(cdp, 'Виставити рахунок');
  console.log('ledger issue-form open:', await evaluate(cdp, `!!document.querySelector('.sb-form')`));

  await setInput(cdp, 'select.sb-fld-in', 'Practitioner');
  // Two plain <input class="sb-fld-in"> in this form, subject-id first then reference — index rather
  // than a bare selector so the second setInput below cannot silently overwrite the first.
  const refInputs = await evaluate(cdp, `document.querySelectorAll('.sb-form input.sb-fld-in').length`);
  console.log('ledger form text inputs:', refInputs);
  await evaluate(cdp, `(() => {
    const inputs = document.querySelectorAll('.sb-form input.sb-fld-in');
    const set = (el, v) => { el.value = v; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); };
    set(inputs[0], ${JSON.stringify(subjectId)});
    set(inputs[1], 'VERIFY-6063-A');
  })()`);
  await shot(cdp, '01-ledger-issue-form-filled');
  await clickText(cdp, 'Виставити');
  await sleep(1500);
  console.log('ledger form error, if any:', await evaluate(cdp, `document.querySelector('.flow-inline-message-error')?.textContent ?? null`));
  console.log('first invoice on ledger:', await evaluate(cdp, `document.body.innerText.includes('VERIFY-6063-A')`));
  await shot(cdp, '02-ledger-after-first-issue');

  // ── 2) Navigate to the new subject's DETAIL page ────────────────────────────────────────────────
  await nav(cdp, `${base}/platform/subscriptions/practitioner/${subjectId}`, 2500);
  const detailBody1 = await evaluate(cdp, 'document.body.innerText');
  console.log('detail shows pending invoice VERIFY-6063-A:', detailBody1.includes('VERIFY-6063-A'));
  console.log('detail has NEW Issue-invoice key:', detailBody1.includes('Виставити рахунок'));
  console.log('detail has NEW Confirm key on that invoice:', /Підтвердити/.test(detailBody1));
  await shot(cdp, '03-detail-before-confirm');

  // ── 3) Click the NEW «Підтвердити» key ON THE DETAIL PAGE (not the ledger row) ─────────────────
  await clickText(cdp, 'Підтвердити');
  await sleep(600);
  const sheetHasNoReason = await evaluate(cdp, `!document.querySelector('#sas-reason')`);
  console.log('confirm-settlement sheet has NO reason field (spec: item 3 exception):', sheetHasNoReason);
  console.log('sheet title mentions the reference:', /VERIFY-6063-A/.test(await evaluate(cdp, 'document.body.innerText')));
  await shot(cdp, '04-confirm-settlement-sheet');
  await clickText(cdp, 'Підтвердити'); // the sheet's own primary key, same visible text
  await sleep(1500);
  const detailBody2 = await evaluate(cdp, 'document.body.innerText');
  console.log('invoice line gone after confirming from the DETAIL page:', !detailBody2.includes('VERIFY-6063-A'));
  console.log('status now Підтверджено:', detailBody2.includes('Підтверджено'));
  await shot(cdp, '05-detail-after-confirm-settlement');

  // ── 4) Issue a SECOND invoice from the detail page's OWN scoped form (no Суб'єкт fields) ───────
  await clickText(cdp, 'Виставити рахунок');
  await sleep(500);
  const scopedFormHasNoSubjectFields = await evaluate(cdp, `!document.body.innerText.includes('Суб’єкт') && !document.body.innerText.includes("Суб'єкт")`);
  console.log('scoped issue form has NO subject-kind/id fields:', scopedFormHasNoSubjectFields);
  await shot(cdp, '06-detail-issue-scoped-form-open');
  await setInput(cdp, 'input.sd-fld-in', 'VERIFY-6063-B');
  await shot(cdp, '07-detail-issue-scoped-form-filled');
  await clickText(cdp, 'Виставити');
  await sleep(1500);
  const detailBody3 = await evaluate(cdp, 'document.body.innerText');
  console.log('second invoice (issued from the DETAIL page) now visible:', detailBody3.includes('VERIFY-6063-B'));
  await shot(cdp, '08-detail-after-scoped-issue');

  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
