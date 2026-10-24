#!/usr/bin/env node
// #8433 — the real /account/* pages against their RENDERED boards, role by role (logo, title, subtitle, label, input,
// primary, secondary), computed styles side by side; prints only what differs.
// The boards are served by `python3 -m http.server 8099 --bind 0.0.0.0 --directory docs/ui/redesign/canvas`.
// Usage: node probe-8353-board-compare.js <cdpPort> <appBase> <boardBase> [outDir]
const fs = require('fs');
const { connect, setup, setTheme, setDeviceMetrics, nav, evaluate } = require('./_cdp.js');
const [, , port = '9222', app = 'http://host.containers.internal:5000', boards = 'http://host.containers.internal:8099', outDir = '.tmp/compare8433'] = process.argv;

const PAIRS = [
  ['390', '/account/reset-password?email=olena.koval%40ukr.net&token=x', 'NewPassword'],
  ['390', '/account/verify-email', 'CheckMail'],
  ['390', '/account/complete-phone-signup-form', 'SignUpName'],
  ['390', '/account/forgot-password', 'EmailSignIn'],
  ['390', '/account/sign-in', 'Welcome'],
  ['1440', '/account/sign-in', 'DeskSignIn'],
  ['1440', '/account/forgot-password', 'DeskSignIn'],
];

const PROPS = ['fontFamily', 'fontSize', 'fontWeight', 'lineHeight', 'color', 'backgroundColor', 'borderRadius', 'textAlign'];
const grab = `(roles) => {
  const out = {};
  for (const [role, el] of Object.entries(roles)) {
    if (!el) { out[role] = null; continue; }
    const cs = getComputedStyle(el), b = el.getBoundingClientRect();
    const o = { rect: [Math.round(b.left), Math.round(b.top), Math.round(b.width), Math.round(b.height)] };
    for (const p of ${JSON.stringify(PROPS)}) o[p] = p === 'fontFamily' ? cs[p].split(',')[0].replace(/"/g, '') : cs[p];
    out[role] = o;
  }
  return out;
}`;

const boardRoles = `(() => {
  const all = [...document.querySelectorAll('a,button,span,div')];
  const primary = all.find(e => { const b = e.getBoundingClientRect(), r = parseFloat(getComputedStyle(e).borderRadius); return e.innerText && e.innerText.trim() && Math.abs(b.height - (innerWidth > 800 ? 48 : 56)) < 1 && r >= 24 && getComputedStyle(e).backgroundColor !== 'rgba(0, 0, 0, 0)' && !e.querySelector('a,button'); });
  const sec = primary && [...document.querySelectorAll('a,span')].find(e => e !== primary && (primary.compareDocumentPosition(e) & 4) && e.innerText && e.innerText.trim() && !e.querySelector('a,span,div'));
  return (${grab})({
    h1: document.querySelector('h1'), subtitle: document.querySelector('h1 + p'), label: document.querySelector('label'),
    input: document.querySelector('label input'), primary, secondary: sec,
    logo: document.querySelector('svg[aria-label="FlowOS"]'),
  });
})()`;

const appRoles = `(() => {
  const q = s => document.querySelector(s);
  return (${grab})({
    h1: q('.account-card-body h1'), subtitle: q('.account-card-body h1 + p'), label: q('.account-card-body label'),
    input: q('.account-card-body input:not([type=hidden])'), primary: q('.auth-submit'), secondary: q('.account-card-body .auth-back a, .account-card-body .auth-back button'),
    logo: q('.account-card-top .flow-wordmark') || q('.account-panel .flow-wordmark'),
  });
})()`;

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  fs.mkdirSync(outDir, { recursive: true });
  await setTheme(send, app, 'light');
  for (const [vp, path, board] of PAIRS) {
    await setDeviceMetrics(send, Number(vp), vp === '390' ? 844 : 900);
    await nav(send, `${boards}/${board}.html`, 3000);
    const b = JSON.parse(await evaluate(send, `JSON.stringify(${boardRoles})`));
    fs.writeFileSync(`${outDir}/board-${board}-${vp}.png`, Buffer.from((await send('Page.captureScreenshot', { format: 'png' })).data, 'base64'));
    await nav(send, `${app}${path}`, 2500);
    await evaluate(send, `document.querySelector('[data-cookie-consent]')?.remove()`);
    // A board draws its fields FILLED (the label has floated); the page at rest has not — compare like with like.
    await evaluate(send, `document.querySelectorAll('.account-card-body input:not([type=hidden])').forEach(i => { i.focus(); i.value = i.type === 'password' ? 'Abcdef1!xy' : 'x'; i.dispatchEvent(new Event('input', { bubbles: true })); i.dispatchEvent(new Event('change', { bubbles: true })); })`);
    await new Promise(r => setTimeout(r, 400));
    const a = JSON.parse(await evaluate(send, `JSON.stringify(${appRoles})`));
    console.log(`\n=== ${vp}  ${path}  <->  ${board}`);
    for (const role of ['logo', 'h1', 'subtitle', 'label', 'input', 'primary', 'secondary']) {
      const x = a[role], y = b[role];
      if (!x || !y) { console.log(`  ${role}: ${x ? 'page only' : y ? 'BOARD only' : 'neither'}`); continue; }
      const d = [];
      for (const p of ['rect', ...PROPS]) {
        const sx = JSON.stringify(x[p]), sy = JSON.stringify(y[p]);
        if (sx !== sy) d.push(`${p}: page ${sx} | board ${sy}`);
      }
      console.log(`  ${role}: ${d.length ? '\n      ' + d.join('\n      ') : 'same'}`);
    }
  }
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
