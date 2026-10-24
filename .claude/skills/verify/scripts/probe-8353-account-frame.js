#!/usr/bin/env node
// #8353 — the AccountLayout frame of the /account/* pages against their boards: shots + computed styles,
// both themes, 390 and 1440. tenant-unavailable is [Authorize], so it signs in first (email, password args).
// Usage: node probe-8353-account-frame.js <cdpPort> <baseUrl> <outDir> [email] [password]
const fs = require('fs');
const { connect, setup, setTheme, setDeviceMetrics, nav, evaluate, fillAndSubmitLogin } = require('./_cdp.js');
const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp/account8353', email, password] = process.argv;

const ROUTES = [
  ['sign-in', '/account/sign-in'],
  ['register', '/account/register'],
  ['complete-phone', '/account/complete-phone-signup-form'],
  ['complete-facebook', '/account/complete-facebook-signup-form'],
  ['forgot-password', '/account/forgot-password'],
  ['reset-password', '/account/reset-password?email=olena.koval%40ukr.net&token=x'],
  ['verify-email', '/account/verify-email'],
  ['tenant-unavailable', '/account/tenant-unavailable', true],
];

const probe = `(() => {
  const q = s => document.querySelector(s);
  const r = e => { if (!e) return null; const b = e.getBoundingClientRect(); return [Math.round(b.left), Math.round(b.top), Math.round(b.width), Math.round(b.height)]; };
  const h1 = q('.account-card-body h1');
  const h1s = h1 && getComputedStyle(h1);
  const sub = q('.account-card-body .auth-submit');
  const subs = sub && getComputedStyle(sub);
  const card = q('.account-card');
  return JSON.stringify({
    url: location.pathname + location.search,
    logo: r(q('.account-card-top .flow-wordmark')), panel: r(q('.account-panel')), card: r(card),
    h1: h1 && { text: h1.textContent.trim().slice(0, 40), rect: r(h1), font: h1s.fontFamily.split(',')[0] + ' ' + h1s.fontSize + '/' + h1s.fontWeight, align: h1s.textAlign },
    primary: sub && { rect: r(sub), radius: subs.borderRadius, bg: subs.backgroundColor, color: subs.color, gapToViewportBottom: Math.round(innerHeight - sub.getBoundingClientRect().bottom) },
    util: r(q('.account-card .auth-util')),
    scrollW: document.documentElement.scrollWidth, innerW: innerWidth,
  });
})()`;

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  fs.mkdirSync(outDir, { recursive: true });
  let signedIn = false;
  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    for (const [vp, w, h] of [['390', 390, 844], ['1440', 1440, 900]]) {
      await setDeviceMetrics(send, w, h);
      for (const [name, path, needsLogin] of ROUTES) {
        if (needsLogin && !signedIn) {
          if (!email) { console.log(name, 'SKIPPED — no credentials'); continue; }
          await nav(send, `${base}/account/sign-in`, 1500);
          await fillAndSubmitLogin(send, email, password);
          signedIn = true;
        }
        await nav(send, `${base}${path}`, 2500);
        await evaluate(send, `document.querySelector('[data-cookie-consent]')?.remove()`);
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        const fn = `${outDir}/${name}-${vp}-${theme}.png`;
        fs.writeFileSync(fn, Buffer.from(shot.data, 'base64'));
        console.log(fn, await evaluate(send, probe));
      }
    }
  }
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
