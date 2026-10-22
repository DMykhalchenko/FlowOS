// SPDX-License-Identifier: Apache-2.0
// #8226 group 4 — board vs real screen: a clipped screenshot of each and the computed styles of the title, the primary action, the first input and the logo.
// Usage: node probe-8226-g4.js <wsPort> <appBase> <boardBase> <outDir> <W>x<H> <shotId,...|all>   (accounts are the demo-seed logins below)
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector } = require('./_cdp');

const [port, base, boards, outDir, vp, only] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const STUDENT = ['s2.student@demo.flowos.ua', 'Demo!S2#2026'];
const TEACHER = ['s6.teacher@demo.flowos.ua', 'Demo!S6#2026'];

// id, board (phone) , desk board, live route, account, optional pre-step run in the page
const SHOTS = [
  { id: 'signin', board: 'Welcome', desk: 'DeskSignIn', route: '/account/sign-in' },
  { id: 'signin-more', board: 'SignInMore', desk: 'DeskSignIn', route: '/account/sign-in', step: `document.querySelector('.auth-ways [data-way="email"], .auth-ways button, .auth-more')?.click()` },
  { id: 'register', board: 'SignUpName', desk: 'DeskSignIn', route: '/account/register' },
  { id: 'complete-phone', board: 'SignUpName', desk: 'DeskSignIn', route: '/account/complete-phone-signup-form' },
  { id: 'complete-facebook', board: 'SignUpName', desk: 'DeskSignIn', route: '/account/complete-facebook-signup-form' },
  { id: 'forgot', board: 'EmailSignIn', desk: 'DeskSignIn', route: '/account/forgot-password' },
  { id: 'reset-form', board: 'NewPassword', desk: 'DeskSignIn', route: '/account/reset-password?token=probe&email=olena.koval%40ukr.net' },
  { id: 'reset-expired', board: 'LinkExpired', desk: 'DeskSignIn', route: '/account/reset-password' },
  { id: 'verify-email', board: 'CheckMail', desk: 'DeskSignIn', route: '/account/verify-email' },
  { id: 'tg-wait', board: 'TgWait', desk: 'DeskSignIn', route: '/account/telegram-signin/waiting' },
  { id: 'tenant-off', board: 'SpaceOff', desk: 'DeskSignIn', route: '/account/tenant-unavailable?state=suspended', account: STUDENT },
  { id: 'activate', board: 'BecomeTeacher', desk: null, route: '/activate', account: STUDENT },
  { id: 'activate-firstrun', board: 'FirstRun', desk: null, route: '/activate', account: STUDENT },
  { id: 'onboarding-host', board: 'NewSpace', desk: null, route: '/onboarding/host', account: STUDENT },
  { id: 'acc-settings', board: 'Security', desk: null, route: '/account/settings', account: STUDENT },
  { id: 'acc-security', board: 'Security', desk: null, route: '/account/settings/security', account: STUDENT },
  { id: 'settings', board: 'Settings', desk: null, route: '/settings', account: STUDENT },
];

const MEASURE = `(() => {
  const root = document.querySelector('#dc-root [data-sc-name] > div') || document.body;
  const vis = e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(e).visibility !== 'hidden'; };
  const own = e => [...e.childNodes].filter(n => n.nodeType === 3).map(n => n.textContent.trim()).join(' ').trim();
  const texts = [...root.querySelectorAll('*')].filter(e => vis(e) && own(e).length > 1 && !['SCRIPT','STYLE','TITLE'].includes(e.tagName));
  const info = e => { const cs = getComputedStyle(e), r = e.getBoundingClientRect(); return { text: own(e).slice(0, 40), fs: parseFloat(cs.fontSize), ff: cs.fontFamily.split(',')[0].replace(/["']/g, '').trim(), fw: cs.fontWeight, color: cs.color, ta: cs.textAlign, x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height) }; };
  const title = texts.slice().sort((a, b) => parseFloat(getComputedStyle(b).fontSize) - parseFloat(getComputedStyle(a).fontSize))[0];
  const bgOf = e => { for (let n = e; n; n = n.parentElement) { const c = getComputedStyle(n).backgroundColor; if (c && !/rgba\\(.*, 0\\)$|transparent/.test(c)) return c; } return null; };
  const rr = root.getBoundingClientRect();
  const prim = [...root.querySelectorAll('button, a, [role=button], div, span')].filter(e => { if (!vis(e)) return false; const cs = getComputedStyle(e), r = e.getBoundingClientRect(); return !/rgba\\(.*, 0\\)$|transparent/.test(cs.backgroundColor) && parseFloat(cs.borderRadius) >= 8 && r.height >= 36 && r.height <= 80 && r.width > 100 && r.width < rr.width && own(e).length > 1 || (!!e.querySelector && false); })
    .map(e => ({ e, a: e.getBoundingClientRect().width * e.getBoundingClientRect().height })).sort((a, b) => b.a - a.a)[0]?.e;
  const out = { artboard: { w: Math.round(rr.width), h: Math.round(rr.height) }, title: title ? info(title) : null };
  if (prim) { const cs = getComputedStyle(prim); out.primary = { ...info(prim), bg: cs.backgroundColor, radius: cs.borderRadius }; }
  const inp = root.querySelector('input:not([type=hidden]):not([type=checkbox])');
  if (inp) { const cs = getComputedStyle(inp), r = inp.getBoundingClientRect(); out.input = { fs: parseFloat(cs.fontSize), h: Math.round(r.height), bb: cs.borderBottom, bx: Math.round(r.left) }; }
  const logo = root.querySelector('svg:not([aria-hidden=true]), [class*=wordmark], [class*=flow-logo]');
  if (logo) { const r = logo.getBoundingClientRect(); out.logo = { x: Math.round(r.left - rr.left), y: Math.round(r.top - rr.top), w: Math.round(r.width) }; }
  out.bg = bgOf(root);
  out.texts = texts.slice(0, 14).map(e => own(e).slice(0, 28));
  return JSON.stringify(out);
})()`;

const CLIP = `(() => { const el = document.querySelector('#dc-root [data-sc-name] > div') || document.body; const r = el.getBoundingClientRect(); return JSON.stringify({ x: r.left + scrollX, y: r.top + scrollY, width: r.width, height: r.height }); })()`;

async function shoot(send, out, clipJs) {
  const clip = clipJs ? JSON.parse(await evaluate(send, clipJs)) : { x: 0, y: 0, width: W, height: H };
  const shot = await send('Page.captureScreenshot', { format: 'png', clip: { ...clip, scale: 2 } });
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, W, H, { mobile: W < 1024 });
  const wanted = only === 'all' ? SHOTS : SHOTS.filter(s => only.split(',').includes(s.id));
  let signed = null;
  const result = {};
  for (const s of wanted) {
    // account switch: clear cookies, log in once per account
    const who = s.account ? s.account[0] : null;
    if (who !== signed) {
      await send('Network.clearBrowserCookies');
      signed = who;
      if (s.account) {
        await nav(send, base + '/me/feed'); await sleep(1500);
        await fillAndSubmitLogin(send, s.account[0], s.account[1]); await sleep(3000);
        await setDeviceMetrics(send, W, H, { mobile: W < 1024 });
      }
    }
    await nav(send, base + s.route); await sleep(2200);
    if (s.step) { await evaluate(send, s.step); await sleep(1200); }
    await shoot(send, `${outDir}/${s.id}-live-${vp}.png`, null);
    const liveM = await evaluate(send, MEASURE);
    const bname = (W >= 1024 && s.desk) ? s.desk : s.board;
    await nav(send, `${boards}/${bname}.html`); await sleep(2500);
    await shoot(send, `${outDir}/${s.id}-board-${vp}.png`, CLIP);
    const boardM = await evaluate(send, MEASURE);
    result[s.id] = { board: bname, boardM: JSON.parse(boardM), liveM: JSON.parse(liveM), url: s.route };
    console.log('done', s.id, bname);
  }
  fs.writeFileSync(`${outDir}/measure-${vp}.json`, JSON.stringify(result, null, 1));
  ws.close(); process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
