// probe-5972-platform-home.js — one-off verification for #5972: the /platform home.
// Logs in as the dev-seeded platform admin (dev-owner@flowos.local, Platform:Admins in
// appsettings.Development.json), then in BOTH themes at 390px and 1440px:
//   1. opens the account menu and asserts the platform group is ONE entry, /platform (positive half:
//      the entry is present; negative half: the four per-page entries are gone — in the same run);
//   2. REAL-clicks that entry and asserts the app navigated to /platform;
//   3. reads the queue rows and screenshots the page;
//   4. REAL-clicks a queue row, asserts it landed on that queue's page, then REAL-clicks the back link
//      and asserts it returned to /platform.
// A real click, not presence: the Definition of Done asks for the action actually taken.
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme, sleep } = require('./_cdp');

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://host.containers.internal:5000';
const email = process.argv[4] || 'dev-owner@flowos.local';
const pass = process.argv[5] || 'DevOwner!2026';
const outDir = process.argv[6] || '.tmp';

const fail = m => { throw new Error(m); };

async function openMenuLinks(send, w, h) {
  await setDeviceMetrics(send, w, h, { mobile: w < 700 });
  await sleep(600);
  if (await evaluate(send, `!!document.querySelector('.fam-panel')`)) {
    await clickSelector(send, '.fam-trigger');
    await sleep(300);
  }
  const clicked = await clickSelector(send, '.fam-trigger');
  await sleep(700);
  const links = JSON.parse(await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('.fam-panel a.fam-item')].map(a => a.getAttribute('href')))`));
  console.log(`[${w}x${h}] trigger click:`, clicked, '| menu links:', JSON.stringify(links));
  return links;
}

(async () => {
  const { send } = await connect(port);
  await setup(send, { dom: false });
  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1500);

  const old = ['/platform/legal', '/platform/privacy-requests', '/platform/subscriptions', '/platform/conversion-leads'];

  for (const theme of ['light', 'dark']) {
    const effective = await setTheme(send, base, theme);
    await nav(send, `${base}/me/feed`);
    console.log(`theme=${theme} effective:`, await effective());

    for (const [w, h] of [[390, 844], [1440, 900]]) {
      const tag = `${theme}-${w}x${h}`;
      await nav(send, `${base}/me/feed`);
      const links = await openMenuLinks(send, w, h);
      if (!links.includes('/platform')) fail(`[${tag}] menu has no /platform entry`);
      for (const href of old) if (links.includes(href)) fail(`[${tag}] menu still carries ${href}`);
      console.log(`PASS [${tag}]: one platform entry (/platform), the four per-page entries are gone`);

      const before = await evaluate(send, `location.pathname`);
      if (!await clickSelector(send, 'a.fam-item[href="/platform"]')) fail(`[${tag}] could not click the Платформа row`);
      await sleep(2500);
      const after = await evaluate(send, `location.pathname`);
      console.log(`[${tag}] navigation: ${before} -> ${after}`);
      if (after !== '/platform') fail(`[${tag}] clicking the row landed on ${after}, not /platform`);

      await sleep(1200);
      const state = JSON.parse(await evaluate(send, `JSON.stringify({
        h1: document.querySelector('h1')?.textContent,
        sub: document.querySelector('.ph-sub')?.textContent ?? null,
        queues: [...document.querySelectorAll('.ph-rows')[0]?.querySelectorAll('.ph-row-item') ?? []].map(li => ({
          name: li.querySelector('.ph-name')?.textContent,
          fact: li.querySelector('.ph-fact')?.textContent ?? null,
          dot: li.querySelector('.ph-dot')?.className ?? null,
          href: li.querySelector('a.ph-row')?.getAttribute('href') ?? null,
          skeleton: !!li.querySelector('.ph-sk'),
        })),
        sections: [...document.querySelectorAll('.ph-rows')[1]?.querySelectorAll('a.ph-row') ?? []].map(a => a.getAttribute('href')),
        overflowX: document.documentElement.scrollWidth > document.documentElement.clientWidth,
      })`));
      console.log(`[${tag}] page state:`, JSON.stringify(state));
      if (state.h1 !== 'Платформа') fail(`[${tag}] h1 is ${state.h1}`);
      if (state.queues.length !== 3) fail(`[${tag}] expected 3 queue rows, got ${state.queues.length}`);
      if (state.queues.some(q => q.skeleton)) fail(`[${tag}] a row is still a skeleton`);
      if (state.overflowX) fail(`[${tag}] horizontal page scroll`);
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(`${outDir}/live-5972-${tag}.png`, Buffer.from(shot.data, 'base64'));

      // Real click on a queue row, then the back link.
      const target = state.queues.find(q => q.href);
      if (!target) fail(`[${tag}] no queue row is a link`);
      if (!await clickSelector(send, `a.ph-row[href="${target.href}"]`)) fail(`[${tag}] could not click ${target.href}`);
      await sleep(2500);
      const landed = await evaluate(send, `location.pathname`);
      if (landed !== target.href) fail(`[${tag}] queue row landed on ${landed}, not ${target.href}`);
      if (!await clickSelector(send, 'a.pbl')) fail(`[${tag}] no back link on ${landed}`);
      await sleep(2500);
      const back = await evaluate(send, `location.pathname`);
      if (back !== '/platform') fail(`[${tag}] back link landed on ${back}`);
      console.log(`PASS [${tag}]: menu -> /platform -> ${landed} -> back link -> /platform`);
    }
  }
  console.log('PASS: the platform home works end to end, both themes, both widths');
  process.exit(0);
})().catch(e => { console.error('FAIL:', e.message); process.exit(1); });
