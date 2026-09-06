// SPDX-License-Identifier: Apache-2.0
// #5205 — the phone-signup code step ASKS for the name instead of falling back to the email address.
// Verifies the field, its prefill, where the focus lands, and that a REAL click cannot submit it empty.
//
// What this probe deliberately does NOT prove: the server-side refusal. The confirm endpoint's
// external-login guard fires first for a cookieless browser (phone_session_expired), so the
// display_name_required path is unreachable from here by design — it is covered against a real faked
// external login by SocialSignupProvisioningTests, including that the OTP is not spent.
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

const CODE_STEP = '/account/complete-phone-signup-form?phase=code&phone=%2B380671234567&returnUrl=%2Ffeed';

(async () => {
  const { send, ws } = await connect(port);
  await setup(send);

  for (const theme of ['light', 'dark']) {
    const effective = await setTheme(send, base, theme);

    // No prefill — the provider sent no name claim. This is the case that used to become `?? email`.
    await nav(send, `${base}${CODE_STEP}`, 3000);
    await sleep(1200);
    console.log(JSON.stringify(await effective()));

    check(`name field present (${theme})`,
      await evaluate(send, `document.querySelectorAll('input[name="FullName"]').length`), 1);
    check(`name field is required (${theme})`,
      await evaluate(send, `document.querySelector('input[name="FullName"]').required`), true);
    check(`name field is empty with nothing to prefill (${theme})`,
      await evaluate(send, `document.querySelector('input[name="FullName"]').value`), '');
    // The positive half of the absence assertion above: the code field must still be there, so an
    // empty name value cannot pass for "the form failed to render".
    check(`code field still present (${theme})`,
      await evaluate(send, `document.querySelectorAll('input[autocomplete="one-time-code"]').length`), 1);
    // The ATTRIBUTE, not document.activeElement. Measured control: /account/sign-in's email field has
    // carried a plain `autofocus` since long before this change and activeElement there is BODY, so this
    // headless browser does not act on autofocus at all — an activeElement assertion would have been
    // testing the instrument. The attribute is the part this change actually decides.
    check(`the name carries autofocus when there is nothing to prefill (${theme})`,
      await evaluate(send, `document.querySelector('input[name="FullName"]').hasAttribute('autofocus')`), true);
    check(`the code does NOT take it in that case (${theme})`,
      await evaluate(send, `document.querySelector('input[autocomplete="one-time-code"]').hasAttribute('autofocus')`), false);

    await shoot(send, 1440, 900, `p5205-code-noprefill-1440-${theme}`);
    await shoot(send, 390, 844, `p5205-code-noprefill-390-${theme}`);

    // Prefilled — the provider did send a claim, so the person confirms rather than types.
    await nav(send, `${base}${CODE_STEP}&fullname=Provider%20Supplied%20Name`, 3000);
    await sleep(1200);
    check(`prefill lands in the field (${theme})`,
      await evaluate(send, `document.querySelector('input[name="FullName"]').value`), 'Provider Supplied Name');
    check(`autofocus moves to the code once the name is prefilled (${theme})`,
      await evaluate(send, `document.querySelector('input[autocomplete="one-time-code"]').hasAttribute('autofocus')`), true);
    check(`and the prefilled name gives it up (${theme})`,
      await evaluate(send, `document.querySelector('input[name="FullName"]').hasAttribute('autofocus')`), false);

    await shoot(send, 1440, 900, `p5205-code-prefilled-1440-${theme}`);
    await shoot(send, 390, 844, `p5205-code-prefilled-390-${theme}`);

    // The refusal banner, rendered as the page's own sentence and never as the raw code.
    await nav(send, `${base}${CODE_STEP}&error=display_name_required`, 3000);
    await sleep(1200);
    const banner = await evaluate(send, `(document.querySelector('.signin-error')?.textContent || '').trim()`);
    console.log(`banner (${theme}): ${JSON.stringify(banner)}`);
    check(`banner is not the raw code (${theme})`, banner.includes('display_name_required'), false);
    check(`banner is non-empty (${theme})`, banner.length > 0, true);
    await shoot(send, 390, 844, `p5205-code-refused-390-${theme}`);
  }

  // A REAL click, not a screenshot: an empty required name must stop the submit in the browser, so the
  // person is corrected before a request is spent. Measured by whether the location changed at all.
  await nav(send, `${base}${CODE_STEP}`, 3000);
  await sleep(1000);
  await evaluate(send, `(() => {
    const code = document.querySelector('input[autocomplete="one-time-code"]');
    code.focus(); code.value = '123456';
    code.dispatchEvent(new Event('input', { bubbles: true }));
    code.dispatchEvent(new Event('change', { bubbles: true }));
  })()`);
  await sleep(300);
  const before = await evaluate(send, `location.pathname + location.search`);
  check('confirm button clicked', await clickSelector(send, 'button.adk-confirm'), true);
  await sleep(1500);
  const after = await evaluate(send, `location.pathname + location.search`);
  console.log(`before: ${before}\nafter:  ${after}`);
  check('an empty required name does not submit', after, before);

  // Control for that assertion — with the name filled, the SAME click does leave the page. Without
  // this, "did not submit" would also pass for a dead button, which is the defect it looks like.
  await evaluate(send, `(() => {
    const n = document.querySelector('input[name="FullName"]');
    n.focus(); n.value = 'Оксана Литвин';
    n.dispatchEvent(new Event('input', { bubbles: true }));
    n.dispatchEvent(new Event('change', { bubbles: true }));
  })()`);
  await sleep(300);
  await clickSelector(send, 'button.adk-confirm');
  await sleep(1800);
  const landed = await evaluate(send, `location.pathname + location.search`);
  console.log(`landed with a name: ${landed}`);
  check('with a name the same click reaches the server', landed !== before, true);

  console.log(failures === 0 ? '\nALL CHECKS PASSED' : `\n${failures} CHECK(S) FAILED`);
  ws.close();
  process.exit(failures === 0 ? 0 : 1);
})();
