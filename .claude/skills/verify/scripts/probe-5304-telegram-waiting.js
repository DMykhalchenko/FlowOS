// SPDX-License-Identifier: Apache-2.0
// #5304 — the one half of the Telegram door no test can reach: a real browser, pressing the real key,
// and the poll that runs afterwards. The integration suite drives the whole HTTP flow including the
// webhook, so what is left unmeasured is exactly what lives in the browser — that the door's POST
// lands on our own page rather than t.me, that the page carries a reachable completion link, and that
// the poll actually leaves the page under CSP `script-src 'self'` (an inline script would have been
// blocked silently, which looks identical to a poll that simply never resolved).
//
// Anonymous, and it must be: this door exists for someone who is not signed in.
//
// PRECONDITION: the dev server needs the platform bot configured, or the door refuses before it ever
// reaches the waiting page —
//   Telegram__PlatformBot__{BotToken,WebhookToken,WebhookSecret,BotUsername}
//
// Usage: node probe-5304-telegram-waiting.js <cdpPort> <baseUrl> <outDir>
const path = require('path');
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, setDeviceMetrics, setTheme, sleep } = require('./_cdp');

// Every request the page makes, so the poll can be observed LEAVING rather than inferred from a
// marker the page could have carried for another reason. `_cdp.connect` only routes command
// replies, so events are read straight off the socket.
function recordRequests(ws, bucket) {
  ws.on('message', (m) => {
    const msg = JSON.parse(m);
    if (msg.method === 'Network.requestWillBeSent') bucket.push(msg.params.request.url);
  });
}

(async () => {
  const [, , port, baseUrl, outDir] = process.argv;
  if (!port || !baseUrl || !outDir) {
    console.error('usage: probe-5304-telegram-waiting.js <cdpPort> <baseUrl> <outDir>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });

  const { send, ws } = await connect(port);
  const requests = [];
  recordRequests(ws, requests);
  await setup(send, {});
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  let failures = 0;
  const check = (ok, label, detail) => {
    if (!ok) failures++;
    console.log(`${ok ? '✓' : '✗'} ${label}${detail === undefined ? '' : `  → ${detail}`}`);
  };

  // ── The door, pressed the way a person presses it ──────────────────────────────────────────────
  await nav(send, `${baseUrl}/account/sign-in`, 2500);

  const filled = await evaluate(send, `(() => {
    const f = document.querySelector('input[name="PhoneNumber"]');
    if (!f) return 'no-phone-field';
    f.value = '+380671230099';
    f.dispatchEvent(new Event('input', { bubbles: true }));
    f.dispatchEvent(new Event('change', { bubbles: true }));
    return 'filled';
  })()`);
  check(filled === 'filled', 'the door renders its phone field', filled);

  // A REAL mouse event. The number rides along and is ignored by StartAsync, but the form requires it.
  await clickSelector(send, '.auth-dock .adk-confirm');
  await sleep(2500);

  const landed = await evaluate(send, 'location.pathname');
  // THE defect. A door that navigated the tab to t.me threw away the cookie it had just written.
  check(landed === '/account/telegram-signin/waiting', 'the door keeps the browser on FlowOS', landed);
  check(!landed.includes('t.me'), 'the tab was not navigated to Telegram', landed);

  const deepLink = await evaluate(send,
    `(() => { const a = document.querySelector('.adk-confirm'); return a ? `
    + `a.getAttribute('href') + ' target=' + a.getAttribute('target') : 'none'; })()`);
  check(deepLink.startsWith('https://t.me/') && deepLink.includes('target=_blank'),
    'Telegram is still reachable, in a new tab', deepLink);

  // The second half of the defect: nothing in the product produced this link, anywhere, ever.
  const complete = await evaluate(send,
    `document.querySelector('.auth-alt a')?.getAttribute('href') ?? 'NONE'`);
  check(complete.startsWith('/account/telegram-signin/complete?code=si_'),
    'the page carries the link that finishes the sign-in', complete);

  // ── The poll ───────────────────────────────────────────────────────────────────────────────────
  // Observed on the wire, not inferred from anything the page renders. This is also the CSP check:
  // an inline script would have been blocked with nothing on screen to show it, and no request.
  await sleep(2500);
  check(requests.some((u) => u.includes('/account/telegram-signin/status?code=si_')),
    'the poll actually left the browser (so the script ran under CSP)',
    requests.filter((u) => u.includes('telegram-signin')).length + ' door requests seen');

  const waitingCopy = await evaluate(send, `document.getElementById('tg-wait')?.textContent.trim()`);
  check(!!waitingCopy && waitingCopy.length > 0, 'the status line says something', waitingCopy);

  const shot = await send('Page.captureScreenshot', { format: 'png' });
  check(!!shot?.data, 'waiting shot captured');
  if (shot?.data) fs.writeFileSync(path.join(outDir, '5304-waiting-390-light.png'), Buffer.from(shot.data, 'base64'));

  // ── The Dead path, and it is the control for the assertion above ───────────────────────────────
  // Same browser, same cookie, a code that was never minted. A request leaving proves only that the
  // script runs; ACTING on the answer is a separate claim, and this is the only assertion that
  // measures it. It is also why the answer is a navigation: the first version rewrote this element's
  // text instead, and `blazor.web.js` patched the rewrite away — the poll ran, the answer arrived,
  // and the page still said «Чекаємо на Telegram…» (#5304, measured here).
  await nav(send, `${baseUrl}/account/telegram-signin/waiting?code=si_neverminted`, 4000);
  const afterDead = await evaluate(send, 'location.pathname + location.search');
  check(afterDead === '/account/sign-in?error=telegram_link_expired',
    'a code this browser never minted sends the person back to the door', afterDead);

  // …and the door SAYS why. `telegram_link_expired` had no copy at all before #5304, so the person
  // landed on an ordinary-looking door with the product silent — the exact gap #5286 closed for the
  // door's other two Telegram refusals and missed for this one.
  const banner = await evaluate(send, `document.querySelector('.auth-error')?.textContent.trim() ?? 'NO BANNER'`);
  check(banner !== 'NO BANNER' && banner.length > 0, 'the door explains the refusal', banner);

  const deadShot = await send('Page.captureScreenshot', { format: 'png' });
  if (deadShot?.data) {
    fs.writeFileSync(path.join(outDir, '5304-refused-390-light.png'), Buffer.from(deadShot.data, 'base64'));
  }

  // ── The canon shot set: both widths, both themes, each reached through the real door ───────────
  // The code has to be minted per shot — it is one-per-browser-session and the page is meaningless
  // without one, so a shot taken by typing the route would be photographing the refusal.
  for (const theme of ['light', 'dark']) {
    await setTheme(send, baseUrl, theme);
    for (const vp of [{ label: '390', w: 390, h: 844, mobile: true }, { label: '1440', w: 1440, h: 900, mobile: false }]) {
      if (theme === 'light' && vp.label === '390') continue; // already shot above, through the same path
      await setDeviceMetrics(send, vp.w, vp.h, { mobile: vp.mobile });
      await nav(send, `${baseUrl}/account/sign-in`, 2200);
      await evaluate(send, `(() => { const f = document.querySelector('input[name="PhoneNumber"]');
        if (f) { f.value = '+380671230099'; f.dispatchEvent(new Event('change', { bubbles: true })); } })()`);
      await clickSelector(send, '.auth-dock .adk-confirm');
      await sleep(2200);

      const onWaiting = await evaluate(send, 'location.pathname');
      const carried = await evaluate(send, `document.documentElement.getAttribute('data-theme') || 'unset'`);
      const png = await send('Page.captureScreenshot', { format: 'png' });
      const name = `5304-waiting-${vp.label}-${theme}.png`;
      if (png?.data) fs.writeFileSync(path.join(outDir, name), Buffer.from(png.data, 'base64'));
      check(onWaiting === '/account/telegram-signin/waiting' && carried === theme && !!png?.data,
        name, `${onWaiting} theme=${carried}`);
    }
  }

  ws.close();
  console.log(failures ? `\n${failures} assertion(s) failed` : '\nevery assertion held');
  process.exit(failures ? 2 : 0);
})().catch((e) => {
  console.error(e);
  process.exit(1);
});
