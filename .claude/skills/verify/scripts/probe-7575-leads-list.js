#!/usr/bin/env node
// #7575 layer 3/3 — /platform/conversion-leads: the board's columns, the masked contact, the search pill, and the real «Відповіли» action.
// Usage: node probe-7575-leads-list.js <cdpPort> <baseUrl> <email> <password>
const { connect, setup, setDeviceMetrics, nav, evaluate, fillAndSubmitLogin, sleep } = require('./_cdp.js');
const [, , port = '9222', base = 'http://host.containers.internal:5000', email, pass] = process.argv;
const rows = `JSON.stringify([...document.querySelectorAll('.cl-row-item')].map(r => [r.querySelector('.cl-name')?.textContent, r.querySelector('.cl-cell-who .cl-sub-line')?.textContent, r.querySelector('.cl-contact-val')?.textContent, r.querySelector('.cl-state-chip')?.textContent]))`;
(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 1440, 900);
  await nav(send, base + '/platform/conversion-leads', 2500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3000);
  await nav(send, base + '/platform/conversion-leads', 3000);
  console.log('rows:', await evaluate(send, rows));
  console.log('full contact anywhere in the list:', await evaluate(send, `/380990001122|kora_studio|671235410/.test(document.querySelector('.cl').textContent)`));
  await evaluate(send, `(() => { const i = document.querySelector('.cl-search-input'); i.value = 'Ужгород'; i.dispatchEvent(new Event('input', {bubbles:true})); })()`);
  await sleep(800);
  console.log('after search «Ужгород»:', await evaluate(send, rows));
  await evaluate(send, `(() => { const i = document.querySelector('.cl-search-input'); i.value = ''; i.dispatchEvent(new Event('input', {bubbles:true})); })()`);
  await sleep(500);
  await evaluate(send, `[...document.querySelectorAll('.cl-row-item')].find(r => r.textContent.includes('Рівновага')).querySelector('.cl-act-primary').click()`);
  await sleep(2000);
  console.log('after «Відповіли» on Рівновага:', await evaluate(send, rows));
  await evaluate(send, `document.querySelectorAll('.seg-item')[1].click()`);
  await sleep(1500);
  console.log('«Відповіли» filter:', await evaluate(send, rows));
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
