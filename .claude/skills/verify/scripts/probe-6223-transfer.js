// Live probe for #6223 — host transfers one or more booked participants to a different event.
// 1. Logs in as the demo-stand host.
// 2. Opens a future class, adds ONE walk-in-style participant via the existing #6125 add-participant flow
//    (so there is a real confirmed booking to select — no fixture DB writes needed).
// 3. Opens «Перенести учасників», checks that one participant, confirms selection.
// 4. Picks a different future target slot and confirms the transfer.
// 5. Reads back the per-participant result row.
//
// Usage: node probe-6223-transfer.js <cdpPort> <baseUrl> <email> <password> <originalSlotId> <targetSlotId>
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, passDisciplinesGate, sleep } = require('./_cdp.js');

async function main() {
  const [, , portArg, baseUrl, email, password, originalSlotId, targetSlotId] = process.argv;
  const port = Number(portArg);
  const { ws, send } = await connect(port);
  await setup(send);

  await nav(send, `${baseUrl}/account/sign-in`);
  await fillAndSubmitLogin(send, email, password);
  await passDisciplinesGate(send);

  await nav(send, `${baseUrl}/me/event/${originalSlotId}`);
  await sleep(2000);

  // Dismiss the cookie-consent banner if present — it can overlay dock keys.
  await evaluate(send, `[...document.querySelectorAll('button')].find(b => /Прийняти всі|Accept all/i.test(b.textContent))?.click()`);
  await sleep(500);

  const signUpsBefore = await evaluate(send, `document.querySelectorAll('.ev-signup-row').length`);
  console.log('sign-ups before adding a participant:', signUpsBefore);

  // Open «Додати учасника» from the dock — live server renders uk-UA by default (bare Ukrainian text,
  // not the invariant-culture English the component test suite runs under).
  const addClicked = await evaluate(send, `(() => {
    const keys = [...document.querySelectorAll('.dk-act')];
    const add = keys.find(k => /Додати учасника|Add participant/i.test(k.textContent));
    if (!add) return false;
    add.click();
    return true;
  })()`);
  console.log('«Add participant» dock key clicked:', addClicked);
  await sleep(1200);

  // The add-participant step opens a FlowClientPicker — search over EXISTING CRM clients (no
  // create-new affordance in this component). demo-stand's own guaranteed CRM client, stand.payer, is
  // used here (the throwaway account documented for exactly this kind of scripted use).
  const pickerOpen = await evaluate(send, `document.querySelectorAll('.flow-client-picker').length`);
  console.log('.flow-client-picker present:', pickerOpen);
  if (pickerOpen > 0) {
    const searchOpened = await clickSelector(send, '.flow-client-picker button', 0);
    console.log('search opened:', searchOpened);
    await sleep(500);
    await evaluate(send, `(() => {
      const input = document.querySelector('.flow-client-picker input');
      if (input) { input.value = 'stand.payer'; input.dispatchEvent(new Event('input', {bubbles:true})); }
    })()`);
    await sleep(1000);
    // NOT index 0 by assumption — the search also matches the host themselves (they are this class's
    // own instructor, so selecting them would refuse with booking.instructor_cannot_book_own_class).
    // stand.payer specifically is the guaranteed non-instructor CRM client for this tenant. A real CDP
    // click (clickSelector), never a synthetic el.click() — Blazor Server ignores an untrusted event.
    const payerIndex = await evaluate(send, `[...document.querySelectorAll('.fep-result')].findIndex(r => r.textContent.includes('stand.payer'))`);
    console.log('client search results, stand.payer at index:', payerIndex);
    if (payerIndex >= 0) {
      await clickSelector(send, '.fep-result .fep-result-btn', payerIndex);
      await sleep(1200);
    }
  }

  const rowsAfterAdd = await evaluate(send, `document.querySelectorAll('.ev-signup-row').length`);
  console.log('sign-up rows after add attempt:', rowsAfterAdd, '(if unchanged, the add flow needs a manual follow-up — see notes)');

  await nav(send, `${baseUrl}/me/event/${originalSlotId}`);
  await sleep(1500);

  await evaluate(send, `[...document.querySelectorAll('button')].find(b => /Прийняти всі|Accept all/i.test(b.textContent))?.click()`);
  await sleep(300);

  const transferKeyPresent = await evaluate(send, `(() => {
    const keys = [...document.querySelectorAll('.dk-act')];
    return keys.some(k => /Перенести учасників|Transfer participants/i.test(k.textContent));
  })()`);
  console.log('«Перенести учасників» dock key present:', transferKeyPresent);

  if (transferKeyPresent) {
    await evaluate(send, `[...document.querySelectorAll('.dk-act')].find(k => /Перенести учасників|Transfer participants/i.test(k.textContent))?.click()`);
    await sleep(800);
    const checkboxCount = await evaluate(send, `document.querySelectorAll('.ev-signup-select input[type=checkbox]').length`);
    console.log('selection checkboxes rendered:', checkboxCount);

    if (checkboxCount > 0) {
      await evaluate(send, `(() => {
        const cb = document.querySelector('.ev-signup-select input[type=checkbox]');
        cb.checked = true;
        cb.dispatchEvent(new Event('change', {bubbles:true}));
      })()`);
      await sleep(800);
      const confirmLabel = await evaluate(send, `[...document.querySelectorAll('.dk-act')].map(k => k.textContent.trim()).find(t => /^Перенести \\(|^Transfer \\(/.test(t))`);
      console.log('confirm-selection dock key label:', confirmLabel);

      const openedTarget = await evaluate(send, `(() => {
        const key = [...document.querySelectorAll('.dk-act')].find(k => /^Перенести \\(|^Transfer \\(/.test(k.textContent.trim()));
        if (!key) return false;
        key.click();
        return true;
      })()`);
      console.log('opened target-slot step:', openedTarget);
      await sleep(1500);

      const candidateCount = await evaluate(send, `document.querySelectorAll('.ev-resched-opt').length`);
      console.log('candidate target slots shown:', candidateCount);

      if (candidateCount > 0) {
        await clickSelector(send, '.ev-resched-opt', 0);
        await sleep(600);
        const transferHereEnabled = await evaluate(send, `(() => {
          const key = [...document.querySelectorAll('.dk-act')].find(k => /^Перенести сюди$|^Transfer here$/i.test(k.textContent.trim()));
          return key ? !key.disabled : false;
        })()`);
        console.log('«Перенести сюди» enabled after picking a target:', transferHereEnabled);

        if (transferHereEnabled) {
          await evaluate(send, `[...document.querySelectorAll('.dk-act')].find(k => /^Перенести сюди$|^Transfer here$/i.test(k.textContent.trim()))?.click()`);
          await sleep(2000);
          const resultRows = await evaluate(send, `[...document.querySelectorAll('.ev-transfer-result-row')].map(r => r.textContent.trim())`);
          console.log('per-participant result rows:', JSON.stringify(resultRows));
        }
      }
    }
  }

  ws.close();
}

main().catch(e => { console.error('PROBE FAILED:', e); process.exit(1); });
