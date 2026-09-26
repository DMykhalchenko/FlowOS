// One-off live probe for #6293 — verifies the Teacher facet's «Оплати» cell reads the
// PRACTITIONER's own money (payee-scoped, ConnectionOwner.Practitioner), not the studio's, and is
// read-only (no Accept/Refund, no «Записати»/«Новий чек»).
//
// Usage: node probe-6293-teacher-payments.js <cdpPort> <baseUrl> <email> <password>
const { connect, setup, nav, evaluate, fillAndSubmitLogin, passDisciplinesGate, sleep } = require('./_cdp.js');

async function main() {
  const [, , portArg, baseUrl, email, password] = process.argv;
  const port = Number(portArg);
  const { ws, send } = await connect(port);
  await setup(send);

  await nav(send, `${baseUrl}/account/sign-in`);
  await fillAndSubmitLogin(send, email, password);
  await passDisciplinesGate(send);

  await nav(send, `${baseUrl}/me/feed?group=payments`);
  await sleep(2000);

  const facetLabel = await evaluate(send, `document.querySelector('.fh-title, h1, .ftb-title')?.textContent ?? null`);
  console.log('page heading near payments cell:', facetLabel);

  const rowTexts = await evaluate(send, `[...document.querySelectorAll('.fd-pay .fd-item')].map(el => el.textContent.trim().replace(/\\s+/g,' ').slice(0,120))`);
  console.log('payment rows visible:', JSON.stringify(rowTexts, null, 2));

  // Isolation: the row we seeded carries description "Верифікація #6293 — hoteling" — assert it's present.
  const seededRowPresent = await evaluate(send, `document.body.innerText.includes('Верифікація #6293')`);
  console.log('seeded payee-scoped row present:', seededRowPresent);

  // Read-only: FlowCard rows should render role="article" (no OnOpen), not role="button".
  const roles = await evaluate(send, `[...document.querySelectorAll('.fd-pay .fd-item [role]')].map(el => el.getAttribute('role'))`);
  console.log('fd-item descendant roles:', JSON.stringify(roles));

  // No «Записати»/«Новий чек» assist rows on Teacher.
  const recordBtn = await evaluate(send, `document.body.innerText.includes('Записати')`);
  const checkoutBtn = await evaluate(send, `document.body.innerText.includes('Новий чек')`);
  console.log('«Записати» present (should be false on Teacher):', recordBtn, '| «Новий чек» present (should be false):', checkoutBtn);

  ws.close();
}

main().catch(e => { console.error('PROBE FAILED:', e); process.exit(1); });
