// probe-6337-practitioner-studio-chips.js — one-off probe for FlowOS#6337: as a student, opens a
// practitioner's sheet from Discover, reads the «Студії» chips (logo/initial + name) and the hero's
// icon-only full-profile link, REAL-clicks a studio chip and the profile icon, and asserts where each
// landed. Shoots the sheet at 390/1440 × light/dark.
// Usage: node probe-6337-practitioner-studio-chips.js <port> <base> <out> "<practitioner name>"
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const NAME = process.argv[5] || 'Феодосія Свидригайло';
const EMAIL = 's2.student@demo.flowos.ua';
const PASS = 'Demo!S2#2026';

async function openSheet(send) {
  const url = `${BASE}/me/feed?group=discover`;
  await nav(send, url, 3500);
  if (await fillAndSubmitLogin(send, EMAIL, PASS) === 'ok') {
    await sleep(2000);
    await nav(send, url, 3500);
  }
  for (let i = 0; i < 40 && !(await evaluate(send, `[...document.querySelectorAll('.fc-card--clickable')].some(e => e.textContent.includes(${JSON.stringify(NAME)}))`)); i++) await sleep(250);
  const idx = await evaluate(send, `[...document.querySelectorAll('.fc-card--clickable')].filter(e => e.offsetParent !== null)
    .findIndex(e => e.textContent.includes(${JSON.stringify(NAME)}))`);
  if (idx < 0) throw new Error(`no Discover card for ${NAME}`);
  await evaluate(send, `[...document.querySelectorAll('.fc-card--clickable')].filter(e => e.offsetParent !== null)[${idx}].scrollIntoView({block:'center'})`);
  await sleep(300);
  await clickSelector(send, '.fc-card--clickable', idx);
  for (let i = 0; i < 24 && !(await evaluate(send, `!!document.querySelector('.prd-shell')`)); i++) await sleep(250);
  await sleep(500);
  return JSON.parse(await evaluate(send, `JSON.stringify({
    sheet: !!document.querySelector('.prd-shell'),
    name: document.querySelector('.prd-hero-title')?.textContent?.trim(),
    chips: [...document.querySelectorAll('.prd-studio')].map(a => ({
      href: a.getAttribute('href'),
      name: a.querySelector('.prd-studio-title')?.textContent?.trim(),
      logoImg: a.querySelector('.prd-studio-logo image')?.getAttribute('href') ?? null,
      logoText: a.querySelector('.prd-studio-logo')?.textContent?.trim(),
      h: Math.round(a.getBoundingClientRect().height),
      w: Math.round(a.getBoundingClientRect().width),
    })),
    profile: (() => { const a = document.querySelector('.prd-hero .prd-profile-link'); if (!a) return null;
      const b = a.getBoundingClientRect();
      return { href: a.getAttribute('href'), aria: a.getAttribute('aria-label'), text: a.textContent.trim(), w: Math.round(b.width), h: Math.round(b.height) }; })(),
    oldRow: document.querySelectorAll('.prd-studio-row, .prd-shell > .prd-profile-link').length,
  })`));
}

async function landedAfterClick(send, selector, want) {
  await evaluate(send, `document.querySelector(${JSON.stringify(selector)})?.scrollIntoView({block:'center'})`);
  await sleep(300);
  if (!await clickSelector(send, selector)) throw new Error(`could not click ${selector}`);
  let url = '';
  for (let i = 0; i < 24; i++) {
    await sleep(250);
    url = await evaluate(send, 'location.pathname');
    if (url === want) break;
  }
  return url;
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const { send } = await connect(PORT);
  await setup(send);

  let last;
  for (const [w, h, theme] of [[390, 844, 'light'], [390, 844, 'dark'], [1440, 900, 'light'], [1440, 900, 'dark']]) {
    const setter = await setTheme(send, BASE, theme);
    await setDeviceMetrics(send, w, h);
    await setter();
    last = await openSheet(send);
    if (!last.sheet) throw new Error(`PractitionerDetail did not open at ${w}-${theme}`);
    await evaluate(send, `document.querySelector('.prd-studios')?.scrollIntoView({block:'center'})`);
    await sleep(300);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    const out = path.join(OUT, `prd-studios-${w}-${theme}.png`);
    fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
    console.log(`${out} ${JSON.stringify(last)}`);
  }

  if (last.chips.length === 0) throw new Error('no studio chips rendered');
  if (!last.profile) throw new Error('no icon profile link in the hero');
  if (last.oldRow !== 0) throw new Error('old studio row / footer profile row still rendered');

  const chipHref = last.chips[0].href;
  const chipLanded = await landedAfterClick(send, '.prd-studio', chipHref);
  console.log(`clicked studio chip → ${chipLanded}`);
  if (chipLanded !== chipHref) throw new Error(`studio chip expected ${chipHref}`);

  await openSheet(send);
  const profileLanded = await landedAfterClick(send, '.prd-hero .prd-profile-link', last.profile.href);
  console.log(`clicked profile icon → ${profileLanded}`);
  if (profileLanded !== last.profile.href) throw new Error(`profile icon expected ${last.profile.href}`);

  console.log('PASS');
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
