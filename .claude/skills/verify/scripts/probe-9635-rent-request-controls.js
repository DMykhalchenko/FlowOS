// probe-9635-rent-request-controls.js — FlowOS#9635 DoD action check: on /practitioner/host-leases/new the
// practitioner is a row with «Змінити», the rooms are chips («Усі зали» first), the period is the range
// calendar. Taps each with a real click and reads the summary card back (name, room, «… · N днів»).
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';

const read = (send) => evaluate(send, `JSON.stringify({
  whoValue: document.querySelector('.phl-who-value')?.textContent.trim(),
  whoChange: !!document.querySelector('.phl-who-change'),
  whoChips: [...document.querySelectorAll('.phl-chips--who .phl-chip')].map(c => c.textContent.trim()),
  roomChips: [...document.querySelectorAll('.phl-rooms .phl-chip')].map(c => c.textContent.trim() + (c.classList.contains('phl-chip--sel') ? ' [sel]' : '')),
  card: [...document.querySelectorAll('.phl-sum-row')].map(r => r.textContent.replace(/\\s+/g, ' ').trim()),
  title: document.querySelector('.phl-sum-title')?.textContent.trim(),
})`);

const click = (send, sel, text) => evaluate(send, `(() => {
  const el = [...document.querySelectorAll(${JSON.stringify(sel)})].find(e => !${JSON.stringify(text)} || e.textContent.includes(${JSON.stringify(text)}));
  if (!el) return 'MISSING ' + ${JSON.stringify(sel)};
  el.click(); return 'ok';
})()`);

(async () => {
  const { send } = await connect(PORT);
  await setup(send);
  await setDeviceMetrics(send, 1440, 1000);
  await nav(send, `${BASE}/practitioner/host-leases/new`, 3000);
  if (await fillAndSubmitLogin(send, 'collab.host@demo.flowos.ua', 'Demo!People#2026') === 'ok') {
    await sleep(2500);
    await nav(send, `${BASE}/practitioner/host-leases/new`, 3500);
  }
  console.log('initial', await read(send));

  console.log('pick practitioner', await click(send, '.phl-chips--who .phl-chip'));
  await sleep(800);
  console.log('after practitioner', await read(send));

  console.log('Змінити', await click(send, '.phl-who-change'));
  await sleep(600);
  console.log('reopened', await read(send));

  const rooms = await evaluate(send, `document.querySelectorAll('.phl-rooms .phl-chip').length`);
  if (Number(rooms) > 1) console.log('pick room', await click(send, '.phl-rooms .phl-chip:nth-child(2)'));
  await sleep(600);

  // a range: first and last enabled days of the visible month after today
  const cells = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.fcal-cell')].map((c, i) => [i, c.classList.contains('fcal-cell--off')]).filter(x => !x[1]).map(x => x[0]))`);
  const idx = JSON.parse(cells);
  const a = idx[1], b = idx[idx.length > 6 ? 6 : idx.length - 1];
  await evaluate(send, `document.querySelectorAll('.fcal-cell')[${a}].click()`);
  await sleep(500);
  await evaluate(send, `document.querySelectorAll('.fcal-cell')[${b}].click()`);
  await sleep(800);
  console.log('after range', await read(send), 'painted:', await evaluate(send, `document.querySelectorAll('.fcal-cell--in-range').length`));
  process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
