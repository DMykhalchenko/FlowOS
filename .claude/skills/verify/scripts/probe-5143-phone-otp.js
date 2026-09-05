// SPDX-License-Identifier: Apache-2.0
// #5143 — verify CompletePhoneSignupPage's two-phase SMS flow renders correctly and the phase-1 form
// actually submits through a real click (not a screenshot). Anonymous page, no login needed.
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics, setTheme, clickSelector } = require('./_cdp');

const [port, base] = process.argv.slice(2);
const OUT = process.argv[4] || '.tmp';
const fs = require('fs');

async function shoot(send, w, h, name) {
  await setDeviceMetrics(send, w, h, { mobile: w < 700 });
  await sleep(300);
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
  fs.writeFileSync(`${OUT}/${name}.png`, Buffer.from(shot.data, 'base64'));
  console.log(`wrote ${OUT}/${name}.png`);
}

let failures = 0;
function check(label, actual, expected) {
  const ok = actual === expected;
  if (!ok) failures++;
  console.log(`${ok ? '✓' : '✗'} ${label}: ${JSON.stringify(actual)}${ok ? '' : `  (expected ${JSON.stringify(expected)})`}`);
}

(async () => {
  const { send, ws } = await connect(port);
  await setup(send);

  for (const theme of ['light', 'dark']) {
    const effective = await setTheme(send, base, theme);

    // Phase 1 — phone entry
    await nav(send, `${base}/account/complete-phone-signup-form?returnUrl=%2Ffeed`, 3000);
    await sleep(1200);
    console.log(JSON.stringify(await effective()));
    const phase1Fields = await evaluate(send, `document.querySelectorAll('input[type="tel"]').length`);
    check(`phase1 tel field present (${theme})`, phase1Fields, 1);
    await shoot(send, 1440, 900, `p5143-phase1-1440-${theme}`);
    await shoot(send, 390, 844, `p5143-phase1-390-${theme}`);

    // Phase 2 — code entry, phone carried via query
    await nav(send, `${base}/account/complete-phone-signup-form?phase=code&phone=%2B380671234567&returnUrl=%2Ffeed`, 3000);
    await sleep(1200);
    const phase2Fields = await evaluate(send, `document.querySelectorAll('input[type="text"][autocomplete="one-time-code"]').length`);
    check(`phase2 code field present (${theme})`, phase2Fields, 1);
    const subtitle = await evaluate(send, `(document.querySelector('.signin-subtitle')?.textContent || '')`);
    console.log(`phase2 subtitle: ${JSON.stringify(subtitle)}`);
    check('phase2 subtitle names the phone', subtitle.includes('+380671234567'), true);
    await shoot(send, 1440, 900, `p5143-phase2-1440-${theme}`);
    await shoot(send, 390, 844, `p5143-phase2-390-${theme}`);
  }

  // Real click through phase 1: type a number, click confirm, observe the real server response.
  // No external-login cookie exists in this browser, so the server redirects to sign-in with
  // phone_session_expired — that IS the correct, real behaviour for an anonymous request with no
  // OAuth cookie, and it proves the form actually POSTs to the real endpoint and the endpoint's
  // GetExternalLoginInfoAsync()-null guard actually fires. The OTP send/verify logic itself is
  // covered by SocialSignupProvisioningTests/PhoneVerificationConfirmFlowTests against the real
  // handlers with a real (faked-cookie) external login — this proves the BROWSER-side wiring.
  await nav(send, `${base}/account/complete-phone-signup-form?returnUrl=%2Ffeed`, 3000);
  await sleep(1000);
  await evaluate(send, `(() => {
    const el = document.querySelector('input[name="PhoneNumber"]');
    el.focus();
    el.value = '+380671234567';
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
  })()`);
  await sleep(300);
  const typed = await evaluate(send, `document.querySelector('input[name="PhoneNumber"]').value`);
  check('typed phone value committed', typed, '+380671234567');
  const clicked = await clickSelector(send, 'button.adk-confirm');
  check('confirm button clicked', clicked, true);
  await sleep(1500);
  const landed = await evaluate(send, `location.pathname + location.search`);
  console.log(`landed at: ${landed}`);
  check('real click on the form navigates the server (session-expired, no OAuth cookie in this browser)',
    landed.startsWith('/account/sign-in'), true);

  console.log(failures === 0 ? '\nALL CHECKS PASSED' : `\n${failures} CHECK(S) FAILED`);
  ws.close();
  process.exit(failures === 0 ? 0 : 1);
})();
