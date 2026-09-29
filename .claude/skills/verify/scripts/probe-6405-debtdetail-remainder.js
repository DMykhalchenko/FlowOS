// probe-6405-debtdetail-remainder.js — live-drive DebtDetail's «Записати» key on a PARTIALLY settled
// order from the «Оплати» cell (#6405, DEC-150 follow-up to #6396). Before this task the partial case
// offered nothing (component-canon §6b); this reads the sheet's own key against a real, already
// part-settled order and confirms the remainder lands as its own :desk:<n> settlement on the SAME
// order, exactly as probe-6396-desk-remainder.js confirmed for the phone-add walk-in surface.
//
// The order/first settlement are seeded directly into the local dev DB beforehand (mirrors
// tests/UI's E2ESeedFixture convention of direct Npgsql/psql inserts rather than a UI walkthrough for
// prerequisite state) — this script drives only the ACTION under test: the real click on «Записати».
//
// Usage: node probe-6405-debtdetail-remainder.js <cdp-port> <base-url> <hostEmail> <hostPassword> <subjectRef>
const fs = require('fs');
const { execFileSync } = require('child_process');
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, subjectRef] = process.argv;

const psql = sql => execFileSync('podman', ['exec', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-Atc', sql]).toString().trim();

async function realClick(send, x, y) {
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await sleep(80);
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

async function clickWhere(send, finder) {
  const c = await evaluate(send, `(() => {
    const b = (${finder})();
    if (!b) return '';
    b.scrollIntoView({block: 'center', inline: 'center'});
    const r = b.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2, text: b.textContent.trim()});
  })()`);
  if (!c) return null;
  await sleep(150);
  const { x, y, text } = JSON.parse(c);
  await realClick(send, x, y);
  return text;
}

const byRowText = re => `() => [...document.querySelectorAll('[role="button"]')].find(x => ${re}.test(x.textContent))`;
const byButtonText = re => `() => [...document.querySelectorAll('button')].filter(b => b.offsetParent !== null && !b.disabled).find(x => ${re}.test(x.textContent))`;

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`.tmp/p6405-${name}.png`, Buffer.from(r.data, 'base64'));
}

const dockKeys = send => evaluate(send, `[...document.querySelectorAll('button.dk-act')].map(b => b.textContent.trim() + (b.disabled ? ' (disabled)' : '')).filter(t => t).join(' | ')`);

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);
  await passDisciplinesGate(send);

  await nav(send, `${base}/me/feed?group=payments`);
  await sleep(1500);
  await shot(send, '1-payments-cell');
  console.log('cookie banner dismissed:', await clickWhere(send, byButtonText('/Відхилити необов/')));
  await sleep(500);
  console.log('debt row found:', await evaluate(send, `document.body.innerText.includes('Верифікація #6405')`));

  // Two rows share the "Верифікація #6405" description — the ORIGINAL cash payment ("Прийнято") and the
  // debt row itself ("Оплачено частково"). Disambiguate on the partial-state eyebrow, not the shared title.
  console.log('open row:', await clickWhere(send, byRowText('/Оплачено частково/')));
  await sleep(1200);
  await shot(send, '2-debtdetail-open');
  console.log('dd-shell present:', await evaluate(send, `!!document.querySelector('.dd-shell')`));
  console.log('hero title (should be the REMAINDER, 500,00):', await evaluate(send, `document.querySelector('.dd-hero-title')?.textContent.trim()`));
  console.log('already-settled row present:', await evaluate(send, `!!document.querySelector('.dd-row')`));
  console.log('method options count (should be 3 — the fix removed the "offers nothing" branch):', await evaluate(send, `document.querySelectorAll('.dd-opt').length`));
  console.log('dock before method chosen:', await dockKeys(send));

  console.log('pick method (pos):', await clickWhere(send, `() => document.querySelectorAll('.dd-opt')[1]`));
  await sleep(400);
  console.log('dock after method chosen:', await dockKeys(send));

  // The dock key's real label is "Зафіксувати платіж" (Payments.Record) — the docs gloss it «Записати»
  // as shorthand, same as PaymentDetail's own family convention. Scoped to .dk-act so this never matches
  // the unrelated "Записати отриманий платіж" assist row, which also contains the word.
  console.log('click record key:', await clickWhere(send, `() => [...document.querySelectorAll('button.dk-act')].find(b => !b.disabled && /Зафіксувати/.test(b.textContent))`));
  await sleep(2000);
  await shot(send, '3-after-record');
  console.log('dd-shell still present (should be gone — the row settled and the feed dropped it):', await evaluate(send, `!!document.querySelector('.dd-shell')`));
  console.log('debt row still in feed text (should be false):', await evaluate(send, `document.body.innerText.includes('Верифікація #6405')`));

  // The ledger, read back from the database the app wrote: both settlement rows on the SAME order,
  // the second one carrying the :desk:1 reference DEC-150/#6396 introduced.
  console.log('ledger rows (ref | order | status | kopecks):\n' + psql(`select provider_order_ref, order_id, status, amount_kopecks
    from payments.payments where provider_order_ref like '${subjectRef}%' order by created_at`));
  console.log('order outstanding (should be 0):\n' + psql(`select o.amount_due_kopecks,
      o.amount_due_kopecks - coalesce(sum(p.amount_kopecks) filter (where p.status = 5), 0) as outstanding
    from payments.orders o left join payments.payments p on p.order_id = o.id
    where '${subjectRef}' = any(o.subject_refs) group by o.id`));
  process.exit(0);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
