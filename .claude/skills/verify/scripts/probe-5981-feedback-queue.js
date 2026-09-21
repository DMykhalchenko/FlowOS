// probe-5981-feedback-queue.js — one-off verification for #5981: the /platform/feedback queue.
// Logs in as the dev-seeded platform admin (dev-owner@flowos.local), against three seeded messages
// (oldest first: «Ігор» New, an anonymous New one, «Оксана» New with a long multi-line message), then:
//   PART 1 — read-only, in BOTH themes at 390px and 1440px:
//     /platform lists a «Відгуки» row with the open count; REAL-click it; assert it landed on
//     /platform/feedback; assert the rows (order, status labels, anonymous sender, the long message is
//     clamped and carries a «Показати повністю» key while the short ones do not); assert ≥44px hit areas
//     and no horizontal page scroll; REAL-click «Показати повністю» and assert it expands and the key
//     flips; screenshot; REAL-click the back link and assert it returned to /platform.
//   PART 2 — mutating, once, at the end (a real click on a real database):
//     REAL-click «Взяти в роботу» on the oldest row and assert the row STAYS with «В роботі» and only one
//     action; REAL-click «Вирішено» on the anonymous row and assert it LEAVES the list; reload and assert
//     both survived the round trip. The DB side of the same claim is read with psql by the caller.
// Reset the three rows before every run (the caller does — see the PR's Validation section).
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme, sleep } = require('./_cdp');

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://host.containers.internal:5000';
const email = process.argv[4] || 'dev-owner@flowos.local';
const pass = process.argv[5] || 'DevOwner!2026';
const outDir = process.argv[6] || '.tmp';

const fail = m => { throw new Error(m); };

const readPage = send => evaluate(send, `JSON.stringify({
  path: location.pathname,
  h1: document.querySelector('h1')?.textContent ?? null,
  sub: document.querySelector('.fb-sub')?.textContent ?? null,
  rows: [...document.querySelectorAll('.fb-row-item')].map(li => ({
    who: li.querySelector('.fb-who')?.textContent.trim() ?? null,
    status: li.querySelector('.fb-meta [class^="fb-status"]')?.textContent.trim() ?? null,
    msgLen: li.querySelector('.fb-msg')?.textContent.length ?? 0,
    open: li.querySelector('.fb-msg')?.classList.contains('open') ?? false,
    cut: (li.querySelector('.fb-msg')?.textContent ?? '').endsWith('…'),
    more: li.querySelector('.fb-more')?.textContent.trim() ?? null,
    acts: [...li.querySelectorAll('.fb-act')].map(b => b.textContent.trim()),
    minHit: Math.min(...[...li.querySelectorAll('.fb-act, .fb-more')].map(b => b.getBoundingClientRect().height)),
  })),
  overflowX: document.documentElement.scrollWidth > document.documentElement.clientWidth,
  skeleton: !!document.querySelector('.fb-sk'),
})`).then(JSON.parse);

const shot = async (send, name) => {
  const s = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/live-5981-${name}.png`, Buffer.from(s.data, 'base64'));
};

(async () => {
  const { send } = await connect(port);
  await setup(send, { dom: false });
  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1500);

  for (const theme of ['light', 'dark']) {
    console.log(`theme=${theme} effective:`, await (await setTheme(send, base, theme))());
    for (const [w, h] of [[390, 844], [1440, 900]]) {
      const tag = `${theme}-${w}x${h}`;
      await setDeviceMetrics(send, w, h, { mobile: w < 700 });
      await nav(send, `${base}/platform`, 3200);

      const home = JSON.parse(await evaluate(send, `JSON.stringify([...document.querySelectorAll('.ph-rows')[0]?.querySelectorAll('.ph-row-item') ?? []].map(li => ({
        name: li.querySelector('.ph-name')?.textContent, fact: li.querySelector('.ph-fact')?.textContent ?? null,
        href: li.querySelector('a.ph-row')?.getAttribute('href') ?? null })))`));
      console.log(`[${tag}] home queue rows:`, JSON.stringify(home));
      const row = home.find(r => r.href === '/platform/feedback');
      if (!row) fail(`[${tag}] no «Відгуки» row on /platform`);
      if (!/3/.test(row.fact ?? '')) fail(`[${tag}] the feedback row does not show the open count 3: ${row.fact}`);

      if (!await clickSelector(send, 'a.ph-row[href="/platform/feedback"]')) fail(`[${tag}] could not click the Відгуки row`);
      await sleep(2800);
      const st = await readPage(send);
      console.log(`[${tag}] page:`, JSON.stringify(st));
      if (st.path !== '/platform/feedback') fail(`[${tag}] clicking the row landed on ${st.path}`);
      if (st.h1 !== 'Відгуки') fail(`[${tag}] h1 is ${st.h1}`);
      if (st.skeleton) fail(`[${tag}] still a skeleton`);
      if (st.rows.length !== 3) fail(`[${tag}] expected 3 rows, got ${st.rows.length}`);
      if (!/3/.test(st.sub ?? '')) fail(`[${tag}] count line: ${st.sub}`);
      // Oldest first: Ігор, anonymous, Оксана.
      if (!st.rows[0].who.startsWith('Ігор Бондар')) fail(`[${tag}] row 0 is ${st.rows[0].who}`);
      if (st.rows[1].who !== 'Анонімно') fail(`[${tag}] anonymous row shows «${st.rows[1].who}»`);
      if (!st.rows[2].who.startsWith('Оксана')) fail(`[${tag}] row 2 is ${st.rows[2].who}`);
      if (st.rows.some(r => r.status !== 'Нове')) fail(`[${tag}] a New row shows ${JSON.stringify(st.rows.map(r => r.status))}`);
      for (const r of st.rows) if (JSON.stringify(r.acts) !== JSON.stringify(['Взяти в роботу', 'Вирішено'])) fail(`[${tag}] actions: ${JSON.stringify(r.acts)}`);
      // Positive half + negative half of the cut claim, in the same run.
      if (!st.rows[2].more) fail(`[${tag}] the long message has no «Показати повністю» key`);
      if (!st.rows[2].cut) fail(`[${tag}] the long message is not shown cut`);
      if (st.rows[0].more || st.rows[1].more) fail(`[${tag}] a short message carries a show-all key`);
      if (st.rows.some(r => r.minHit < 44)) fail(`[${tag}] a hit area is under 44px: ${JSON.stringify(st.rows.map(r => r.minHit))}`);
      if (st.overflowX) fail(`[${tag}] horizontal page scroll`);
      await shot(send, tag);

      // REAL click on the show-all key of the long message (third row, the only one with a key).
      if (!await clickSelector(send, '.fb-row-item:nth-child(3) .fb-more')) fail(`[${tag}] could not click show-all`);
      await sleep(1200);
      const ex = await readPage(send);
      if (!ex.rows[2].open || ex.rows[2].cut || ex.rows[2].msgLen <= st.rows[2].msgLen) fail(`[${tag}] show-all did not expand the message: ${JSON.stringify(ex.rows[2])}`);
      if (ex.rows[2].more !== 'Згорнути') fail(`[${tag}] the key did not flip to «Згорнути»: ${ex.rows[2].more}`);
      await shot(send, `${tag}-expanded`);
      if (!await clickSelector(send, '.fb-row-item:nth-child(3) .fb-more')) fail(`[${tag}] could not click collapse`);
      await sleep(1000);
      if ((await readPage(send)).rows[2].open) fail(`[${tag}] collapse did not collapse`);

      if (!await clickSelector(send, 'a.pbl')) fail(`[${tag}] no back link`);
      await sleep(2500);
      const back = await evaluate(send, `location.pathname`);
      if (back !== '/platform') fail(`[${tag}] back link landed on ${back}`);
      console.log(`PASS [${tag}]: home row -> /platform/feedback (3 rows, statuses, anonymous, clamp + expand, hit areas) -> back`);
    }
  }

  // PART 2 — mutating, once. Light, phone width: the thumb-reach case.
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await nav(send, `${base}/platform/feedback`, 3200);
  if (!await clickSelector(send, '.fb-row-item:nth-child(1) .fb-act-primary')) fail('could not click «Взяти в роботу» on row 1');
  await sleep(2200);
  let a = await readPage(send);
  console.log('after Start:', JSON.stringify(a.rows.map(r => [r.who, r.status, r.acts])));
  if (a.rows.length !== 3) fail(`Start must keep the row in the list, got ${a.rows.length} rows`);
  if (a.rows[0].status !== 'В роботі') fail(`row 0 status after Start: ${a.rows[0].status}`);
  if (JSON.stringify(a.rows[0].acts) !== JSON.stringify(['Вирішено'])) fail(`row 0 actions after Start: ${JSON.stringify(a.rows[0].acts)}`);
  await shot(send, 'after-start-light-390x844');

  if (!await clickSelector(send, '.fb-row-item:nth-child(2) .fb-act:not(.fb-act-primary)')) fail('could not click «Вирішено» on the anonymous row');
  await sleep(2200);
  a = await readPage(send);
  console.log('after Resolve:', JSON.stringify(a.rows.map(r => [r.who, r.status, r.acts])));
  if (a.rows.length !== 2) fail(`Resolve must remove the row, got ${a.rows.length} rows`);
  if (a.rows.some(r => r.who === 'Анонімно')) fail('the resolved anonymous row is still listed');
  if (!/2/.test(a.sub ?? '')) fail(`count line after Resolve: ${a.sub}`);
  await shot(send, 'after-resolve-light-390x844');

  // Round trip: a reload must show the same thing, i.e. the change reached the database.
  await nav(send, `${base}/platform/feedback`, 3200);
  a = await readPage(send);
  if (a.rows.length !== 2 || a.rows[0].status !== 'В роботі') fail(`after reload: ${JSON.stringify(a.rows.map(r => [r.who, r.status]))}`);
  console.log('PASS: Start kept the row with «В роботі»; Resolve removed the row; both survived a reload');
  process.exit(0);
})().catch(e => { console.error('FAIL:', e.message); process.exit(1); });
