// SPDX-License-Identifier: Apache-2.0
// #6378 — screenshot the public booking guest-phone step at 390/1440, both themes, to verify the
// spacing-rhythm fix (BookingPage.razor.css .bk-guest-form gap/margin, .bk-guest-signin-hint centring,
// and the .bk-guest-register/.bk-guest-form>.bk-pay-prompt margin-zeroing added in review round 2).
//
// Covers Phase 1 (phone alone) and Phase 1b (name/email/checkbox — the "no account" branch), reached
// by typing a phone number with no existing account. The two OTP-code renders (Phase 2) are NOT
// reachable this way: SendGuestCodeAsync requires ISmsSender.IsConfigured, which is false on a plain
// local dev server (no TurboSMS credentials configured) — see PR #6385's Validation section for why
// this is a stated gap rather than a worked-around one. Phase 1b already exercises every CSS rule the
// OTP renders would (.bk-guest-form's gap/margin, .bk-guest-form>.bk-pay-prompt's margin reset,
// .bk-guest-register's margin reset); the OTP renders add no rule of their own.
//
// usage: node probe-6378-guest-phone-rhythm.js <cdpPort> <base> <slug> <slotId> [outDir] [testPhone]
const fs = require('fs');
const { connect, setup, nav, sleep, setDeviceMetrics, setTheme, clickSelector, clearCookies, evaluate } = require('./_cdp');

const [port, base, slug, slotId] = process.argv.slice(2);
const OUT = process.argv[6] || '.tmp/p6378';
const TEST_PHONE = process.argv[7] || '+380500000001';
fs.mkdirSync(OUT, { recursive: true });

async function shoot(send, name) {
  for (const [w, h] of [[390, 844], [1440, 900]]) {
    await setDeviceMetrics(send, w, h, { mobile: w < 700 });
    await sleep(300);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${OUT}/${name}-${w}.png`, Buffer.from(shot.data, 'base64'));
  }
}

async function setInputValue(send, selector, value) {
  return evaluate(send, `(() => {
    const el = document.querySelector(${JSON.stringify(selector)});
    if (!el) return 'missing';
    const setter = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
    setter.call(el, ${JSON.stringify(value)});
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
    return 'ok';
  })()`);
}

(async () => {
  const { send } = await connect(port);
  await setup(send);

  for (const theme of ['light', 'dark']) {
    await clearCookies(send);
    await setTheme(send, base, theme);
    await setDeviceMetrics(send, 390, 844, { mobile: true });
    await nav(send, `${base}/s/${slug}/book/${slotId}`, 3500);
    await sleep(1500);
    if (await clickSelector(send, '[data-cc-reject]')) await sleep(400);

    // Phase 1 — phone alone.
    await shoot(send, `guest-phone-1-${theme}`);

    // Advance to Phase 1b: type a phone with no existing account, click «Далі».
    const filled = await setInputValue(send, 'input[name="phone"]', TEST_PHONE);
    if (filled !== 'ok') throw new Error(`phone field not found (theme=${theme})`);
    await sleep(300);
    if (!await clickSelector(send, '.bk-guest-form .bk-confirm-btn'))
      throw new Error(`Далі button not found (theme=${theme})`);

    let reachedDetails = false;
    for (let waited = 0; waited < 8000; waited += 400) {
      await sleep(400);
      if (await evaluate(send, `!!document.querySelector('input[name="fullname"]')`) === true) {
        reachedDetails = true;
        break;
      }
    }
    if (!reachedDetails) {
      const errKey = await evaluate(send, `document.querySelector('.lf-msg, .bk-guest-error')?.textContent || ''`);
      throw new Error(`did not reach Phase 1b (Details) within 8s (theme=${theme}); on-page error: "${errKey}"`);
    }
    await sleep(500);
    await shoot(send, `guest-phone-1b-${theme}`);
  }

  console.log('done — screenshots in', OUT);
})().catch(e => { console.error(e); process.exit(1); });
