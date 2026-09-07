// SPDX-License-Identifier: Apache-2.0
// #5289 / DEC-122 — the door leads with Telegram and offers SMS as a visible choice.
//
// Anonymous throughout, like the door. Two halves, and the second is the one the Definition of Done
// actually asks for: a screenshot proves the key EXISTS, never that it WORKS, so the last stage
// CLICKS the confirm key with a real mouse event and reads where the server sent the browser.
//
// The controls are what make this evidence. Locally neither channel is configured — no platform bot
// token, no TurboSMS credential — so BOTH branches refuse. That is not a weakness here, it is the
// discriminator: they refuse with DIFFERENT error codes, so a click that lands on
// `telegram_unavailable` could not have gone to the SMS endpoint and vice versa. A door still wired
// to SMS (the #5284 defect) would answer `otp_unavailable` on the confirm key, and this probe would
// say so rather than photographing a key that looks right.
//
// Usage: node probe-5289-door-channels.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics, clickSelector } = require('./_cdp');

const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];

const THEMES = ['light', 'dark'];

// Where each control must send the browser. Distinct on purpose — see the header.
const TELEGRAM_LANDING = 'error=telegram_unavailable';
const SMS_LANDING = 'error=otp_unavailable';

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-5289-door-channels.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  await setup(send, {});

  let failures = 0;
  const fail = (msg) => { failures++; console.log(`FAIL ${msg}`); };

  // ---- 1. The door, four ways. Both channels must be on screen from the FIRST paint. ----
  for (const theme of THEMES) {
    await setTheme(send, baseUrl, theme);
    for (const vp of VIEWPORTS) {
      await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });
      await nav(send, `${baseUrl}/account/sign-in`, 2200);

      const formAction = await evaluate(send,
        `(document.querySelector('form#af')||{}).getAttribute
           ? document.querySelector('form#af').getAttribute('action') : null`);
      const smsAction = await evaluate(send,
        `(document.querySelector('.auth-alt button')||{}).getAttribute
           ? document.querySelector('.auth-alt button').getAttribute('formaction') : null`);
      // The positive half of the absence claim below: if the page failed to render at all, this is
      // null and the whole run is reported broken rather than passing on an empty document.
      const confirmLabel = await evaluate(send,
        `(document.querySelector('.adk-confirm span')||{}).textContent || null`);

      const ok = formAction === '/account/telegram-signin/start'
        && smsAction === '/account/sign-in/phone'
        && !!confirmLabel && /Telegram/i.test(confirmLabel);

      if (!ok) {
        fail(`door ${vp.label} ${theme} — form=${formAction} sms=${smsAction} key=${confirmLabel}`);
      } else {
        console.log(`ok   door ${vp.label} ${theme} — key «${confirmLabel.trim()}», SMS offered beside it`);
      }

      const file = path.join(outDir, `5289-door-${vp.label}-${theme}.png`);
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
    }
  }

  // ---- 2. The half a PNG cannot show: press the keys and read where the server sent us. ----
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  for (const branch of [
    { label: 'confirm key → Telegram', selector: '.adk-confirm', expect: TELEGRAM_LANDING, other: SMS_LANDING },
    { label: 'SMS alternative       ', selector: '.auth-alt button', expect: SMS_LANDING, other: TELEGRAM_LANDING },
  ]) {
    await nav(send, `${baseUrl}/account/sign-in`, 2000);
    // The field is `required` on both branches, so an empty form never leaves the page — fill it or
    // the click measures HTML5 validation instead of the server.
    await evaluate(send, `(() => {
      const el = document.querySelector('input[name="PhoneNumber"]');
      el.value = '+380501115289';
      el.dispatchEvent(new Event('input', { bubbles: true }));
      el.dispatchEvent(new Event('change', { bubbles: true }));
      return el.value;
    })()`);

    await clickSelector(send, branch.selector);
    await new Promise(r => setTimeout(r, 2000));

    const landed = await evaluate(send, 'location.pathname + location.search');
    const reached = landed.includes(branch.expect);
    const crossed = landed.includes(branch.other);

    if (reached && !crossed) {
      console.log(`ok   ${branch.label} — landed on ${landed}`);
    } else {
      fail(`${branch.label} — landed on ${landed}, expected ${branch.expect}`);
    }

    // The banner must actually SAY something. #5286 shipped this copy and nothing reached it until
    // now; an unrecognised code renders no banner at all, so an empty one here means the code was
    // never mapped and the person is looking at a silent door.
    const banner = await evaluate(send,
      `(document.querySelector('.auth-error')||{}).textContent || ''`);
    if (banner.trim().length > 0) {
      console.log(`     banner: «${banner.trim()}»`);
    } else {
      fail(`${branch.label} — no banner rendered for ${branch.expect}`);
    }

    const file = path.join(outDir, `5289-landing-${branch.expect.split('=')[1]}.png`);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
  }

  ws.close();
  process.exit(failures ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
