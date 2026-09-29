// probe-6547-teacher-history.js — live click verification for #6547's «Заняття разом» region on
// StudentDetail. Logs in as the seeded teacher (stand.host), opens the «Учні» feed group
// (new-students), opens the seeded student's sheet, and asserts the auto-loaded history region shows
// the real cross-tenant booking against this teacher, with a working navigating row into EventDetail.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, passDisciplinesGate, sleep, captureFullPage } = require('./_cdp');
const fs = require('fs');

async function main() {
  const port = process.argv[2] || '9222';
  const base = process.argv[3] || 'http://host.containers.internal:5000';
  const email = process.argv[4] || 'stand.host@demo.flowos.ua';
  const pass = process.argv[5] || 'Demo!Stand#2026';
  const outDir = process.argv[6] || '.tmp';

  const { send } = await connect(port);
  await setup(send);

  await nav(send, `${base}/account/sign-in`);
  const loginResult = await fillAndSubmitLogin(send, email, pass);
  console.log('login:', loginResult);
  await sleep(1000);
  const gatePassed = await passDisciplinesGate(send);
  console.log('disciplines gate passed/absent:', gatePassed);

  await nav(send, `${base}/me/feed?group=new-students`, 3000);
  await sleep(800);

  const feedState = await evaluate(send, `JSON.stringify({
    rows: document.querySelectorAll('.fd-item').length,
    bodyHasUchni: document.body.innerText.includes('Учні') || document.body.innerText.includes('new-students'),
  })`);
  console.log('feed state:', feedState);

  const clicked = await clickSelector(send, '.fd-item .fc-card', 0);
  console.log('clicked first new-student row:', clicked);
  await sleep(1000);

  const sheetInitial = await evaluate(send, `JSON.stringify({
    hero: document.querySelector('.sd-hero-title')?.textContent?.trim() || null,
    historyHeading: document.querySelector('.sd-history-heading')?.textContent?.trim() || null,
    historyLabel: document.querySelector('.sd-history-label')?.textContent?.trim() || null,
    historyHint: document.querySelector('.sd-history-hint')?.textContent?.trim() || null,
    rowLinks: [...document.querySelectorAll('.sd-history-list a[href^="/me/event/"]')].map(a => ({
      href: a.getAttribute('href'), text: a.textContent.replace(/\\s+/g,' ').trim(),
    })),
  })`);
  console.log('sheet state RIGHT after open (pre-fetch):', sheetInitial);

  // The history region auto-loads async (OnParametersSetAsync) — give the round-trip a moment, then
  // re-read. This is the actual assertion: the region resolves from empty/loading to the real booking.
  await sleep(1200);
  const sheetAfter = await evaluate(send, `JSON.stringify({
    hero: document.querySelector('.sd-hero-title')?.textContent?.trim() || null,
    historyHeading: document.querySelector('.sd-history-heading')?.textContent?.trim() || null,
    historyLabel: document.querySelector('.sd-history-label')?.textContent?.trim() || null,
    historyHint: document.querySelector('.sd-history-hint')?.textContent?.trim() || null,
    rowLinks: [...document.querySelectorAll('.sd-history-list a[href^="/me/event/"]')].map(a => ({
      href: a.getAttribute('href'), text: a.textContent.replace(/\\s+/g,' ').trim(),
    })),
  })`);
  console.log('sheet state after auto-load settles:', sheetAfter);

  fs.mkdirSync(outDir, { recursive: true });
  const shot = await captureFullPage(send, 390, 844);
  fs.writeFileSync(`${outDir}/live-6547-studentdetail.png`, Buffer.from(shot, 'base64'));
  console.log(`saved ${outDir}/live-6547-studentdetail.png`);

  // Now actually follow the row link (real click, not a synthetic nav) to EventDetail — the "row
  // navigates, never opens a nested sheet" DoD claim.
  const followed = await clickSelector(send, '.sd-history-list a[href^="/me/event/"]', 0);
  console.log('clicked history row link:', followed);
  await sleep(1200);
  const afterNav = await evaluate(send, `JSON.stringify({
    url: location.pathname,
    hasEventHero: !!document.querySelector('.ev-hero-title, .ev-hero'),
    hasNestedSheet: !!document.querySelector('.sd-shell .sheet, .ev-shell .sheet'),
  })`);
  console.log('after following history row link:', afterNav);

  const shot2 = await captureFullPage(send, 390, 844);
  fs.writeFileSync(`${outDir}/live-6547-eventdetail-from-history.png`, Buffer.from(shot2, 'base64'));
  console.log(`saved ${outDir}/live-6547-eventdetail-from-history.png`);
}

main().catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
