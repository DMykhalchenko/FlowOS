// SPDX-License-Identifier: Apache-2.0
// #5150 — photograph the native <select> popup on the REAL app page, in dark theme.
//
// A native select's dropdown is an OS-level window OUTSIDE the page bitmap: Page.captureScreenshot and
// every screenshot path in this folder are blind to it, which is why this bug survived three passes and
// two "cannot verify" parks. The way through is a HEADED browser on this host's X session plus an
// x11grab of the ROOT window, which does include override-redirect popup windows.
//
// Usage: node probe-5150-select-popup.js <cdp-port> <base-url> <email> <password> <out-dir>
const { execSync } = require('child_process');
const path = require('path');
const C = require('./_cdp.js');

const [, , portArg, baseArg, email, pass, outArg] = process.argv;
const PORT = Number(portArg || 9333);
const BASE = baseArg || 'http://127.0.0.1:5000';
const OUT = outArg || '.tmp';

const grab = (name) => {
  execSync(`ffmpeg -loglevel error -f x11grab -video_size 1920x1080 -i :0.0 -frames:v 1 -y ${path.join(OUT, name)}.png`,
    { env: { ...process.env, DISPLAY: ':0' } });
  console.log('captured ' + name + '.png');
};

(async () => {
  const { send } = await C.connect(PORT);
  await C.setup(send);
  const effective = await C.setTheme(send, BASE, 'dark');

  await C.nav(send, BASE + '/account/sign-in', 3000);
  const login = await C.fillAndSubmitLogin(send, email, pass);
  console.log('login: ' + login);

  await C.nav(send, BASE + '/admin/schedule/new', 4000);
  console.log('theme: ' + await effective());
  console.log('url: ' + await C.evaluate(send, 'location.pathname'));

  // Desktop (≥768px) hides `.dtf-native` and puts the HH:MM pair inside FlowDateTimeField's own
  // popover, so the hour select only exists after the field is opened — which is why a probe that
  // looked for a visible select on load found none.
  // The consent notice is a real overlay and its keys are plain JS (no Blazor handler), so a
  // scripted click is the right instrument here — unlike the Blazor trigger below, which needs a
  // trusted CDP mouse event.
  await C.evaluate(send, `(() => { const b = document.querySelector('[data-cc-accept-all]'); if (b) { b.click(); return 'accepted'; } return 'no-notice'; })()`);
  await C.sleep(800);

  const opened = await C.clickSelector(send, '.dtf-trigger', 1);
  console.log('opened datetime popover: ' + opened);
  await C.sleep(900);

  const found = await C.evaluate(send, `(() => {
    const sels = [...document.querySelectorAll('.dtf-time-sel, .ftf-sel select')].filter(e => e.offsetParent !== null);
    return JSON.stringify(sels.map(s => {
      const cs = getComputedStyle(s), r = s.getBoundingClientRect();
      return { cls: s.className, background: cs.backgroundColor,
               optionBackground: s.options[1] ? getComputedStyle(s.options[1]).backgroundColor : null,
               optionColor: s.options[1] ? getComputedStyle(s.options[1]).color : null,
               x: Math.round(r.x), y: Math.round(r.y), w: Math.round(r.width), h: Math.round(r.height) };
    }));
  })()`);
  console.log('TIME SELECTS ' + found);
  // The popover's HH:MM row can sit below the fold; a click at a coordinate outside the viewport
  // reports success and opens nothing, which is the same silence as a dead control.
  await C.evaluate(send, `(() => { const s = document.querySelector('.dtf-time-sel'); if (s) s.scrollIntoView({block:'center'}); })()`);
  await C.sleep(600);
  const sels = JSON.parse(found || '[]');
  if (!sels.length) throw new Error('no visible time select after opening the datetime popover');

  // Chrome's save-password bubble opens over the page after the login post and swallows the next
  // click; dismissing it costs one Escape and is invisible in the capture otherwise.
  send('Input.dispatchKeyEvent', { type: 'rawKeyDown', windowsVirtualKeyCode: 27, key: 'Escape', code: 'Escape' }).catch(() => {});
  await C.sleep(400);

  const fresh = JSON.parse(await C.evaluate(send, `(() => {
    const s = [...document.querySelectorAll('.dtf-time-sel')].filter(e => e.offsetParent !== null)[0];
    const r = s.getBoundingClientRect();
    return JSON.stringify({ x: r.x, y: r.y, w: r.width, h: r.height, inView: r.bottom <= window.innerHeight });
  })()`));
  console.log('TARGET ' + JSON.stringify(fresh));
  if (!fresh.inView) throw new Error('time select still below the fold — a click there would open nothing');
  const x = fresh.x + fresh.w / 2, y = fresh.y + fresh.h / 2;
  // Fire-and-forget: the open popup blocks the renderer, so awaiting these would hang.
  send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }).catch(() => {});
  send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }).catch(() => {});
  await C.sleep(1500);
  grab('5150-real-page-popup');
  process.exit(0);
})().catch(e => { console.error('ERR ' + e.message); process.exit(1); });
