// One-off live probe for #6239 — verifies the two defects against a real dev server + DB:
//  1. Selecting «Сьогодні»/«Тиждень» on «Оплати» no longer silently empties the list with no message —
//     it either shows rows genuinely in the window, or the canon Period-filtered-empty state.
//  2. Accepting a pending payment refreshes the ring badge without switching cells (RefreshRingCountsAsync).
//
// Usage: node probe-6239-payments-period.js <cdpPort> <baseUrl> <email> <password>
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, passDisciplinesGate, sleep } = require('./_cdp.js');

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

  const ringCount = await evaluate(send, `document.querySelector('.fr-count')?.textContent ?? null`);
  const rowsBefore = await evaluate(send, `document.querySelectorAll('.fd-pay .fd-item').length`);
  console.log('ring badge before:', ringCount, '| pending rows visible:', rowsBefore);

  // Click «Сьогодні» (index 0 of the period segment).
  await clickSelector(send, '.ftb-period.seg .seg-item', 0);
  await sleep(1500);

  const rowsToday = await evaluate(send, `document.querySelectorAll('.fd-pay .fd-item').length`);
  const emptyMsg = await evaluate(send, `document.querySelector('.fd-pay .fd-empty .fd-empty-msg')?.textContent ?? null`);
  const bareEmptyDrum = await evaluate(send, `document.querySelectorAll('.fd-pay .fd .fd-item').length === 0 && !!document.querySelector('.fd-pay .fd')`);
  console.log('rows under «Сьогодні»:', rowsToday, '| period-empty message:', emptyMsg, '| bare-empty drum (no message):', bareEmptyDrum);

  // Reset to «Усе» and try Accept on the first pending row, if any, to verify the badge refresh.
  await clickSelector(send, '.ftb-period.seg .seg-item', 2);
  await sleep(1000);

  const rowsAfterReset = await evaluate(send, `document.querySelectorAll('.fd-pay .fd-item').length`);
  const openBtns = await evaluate(send, `document.querySelectorAll('.fd-pay .fd-item .fc-open').length`);
  console.log('rows after resetting to «Усе»:', rowsAfterReset, '| .fc-open matches:', openBtns);

  const hasPending = openBtns > 0;
  if (hasPending) {
    const opened = await clickSelector(send, '.fd-pay .fd-item .fc-open', 0);
    await sleep(1500);
    const shellOpen = await evaluate(send, `document.querySelectorAll('.pd-shell').length`);
    console.log('click on .fc-open reported:', opened, '| .pd-shell matches:', shellOpen);
    const sheetOpen = await evaluate(send, `document.querySelectorAll('.pd-opt').length`);
    console.log('.pd-opt matches after opening the row:', sheetOpen);
    if (sheetOpen > 0) {
      await clickSelector(send, '.pd-opt', 0);
      await sleep(500);
    }
    const saveKeys = await evaluate(send, `[...document.querySelectorAll('.dk-act--save')].map(b => ({disabled: b.disabled, text: b.textContent.trim()}))`);
    console.log('.dk-act--save keys:', JSON.stringify(saveKeys));
    const acceptSelectorHasMatch = await evaluate(send, `document.querySelectorAll('.dk-act--save:not(:disabled)').length > 0`);
    if (acceptSelectorHasMatch) {
      await clickSelector(send, '.dk-act--save:not(:disabled)', 0);
    }
    console.log('accept dock key clicked:', acceptSelectorHasMatch);
    await sleep(1500);
    const ringCountAfter = await evaluate(send, `document.querySelector('.fr-count')?.textContent ?? null`);
    console.log('ring badge after accept:', ringCountAfter);
  } else {
    console.log('no pending payment row to accept on this seed — badge-refresh half not exercised live');
  }

  ws.close();
}

main().catch(e => { console.error('PROBE FAILED:', e); process.exit(1); });
