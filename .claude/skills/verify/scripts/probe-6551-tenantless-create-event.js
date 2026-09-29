// #6551 — a teacher with NO studio: every «Додати подію» must reach a page that opens (the venue-less form), never
// /admin/schedule/new (403). Reads the feed row's href, then really clicks through the calendar day panel.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const email = process.argv[4];
const pw = process.argv[5];
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 390, 900);
  let failures = 0;
  const check = (label, ok, detail) => { console.log(`${ok ? '✓' : '✗'} ${label}: ${detail}`); if (!ok) failures++; };

  await nav(send, `${base}/account/sign-in`, 2000);
  if (await evaluate(send, "!!document.querySelector('[data-cc-accept-all]')")) { await clickSelector(send, '[data-cc-accept-all]'); await sleep(500); }
  await fillAndSubmitLogin(send, email, pw);

  await nav(send, `${base}/me/feed?group=schedule`, 3500);
  const hrefs = await evaluate(send, "[...document.querySelectorAll('a.asr')].map(a => a.getAttribute('href'))");
  console.log('feed assist hrefs:', JSON.stringify(hrefs));
  check('feed has the venue-less create link', hrefs.includes('/practitioner/events/new'), JSON.stringify(hrefs));
  check('feed has NO studio create link', !hrefs.includes('/admin/schedule/new'), JSON.stringify(hrefs));

  await nav(send, `${base}/calendar`, 3500);
  await clickSelector(send, '.fcal-cell--today');
  await sleep(1200);
  const asr = await evaluate(send, "[...document.querySelectorAll('.fcal-panel .asr, .asr')].map(a => (a.getAttribute('href') ?? 'button') + ' | ' + a.innerText.replace(/\\s+/g,' ').trim())");
  console.log('calendar day-panel assist rows:', JSON.stringify(asr));
  const createSel = await evaluate(send, "(() => { const r = [...document.querySelectorAll('.asr')].find(a => /подію|event/i.test(a.innerText)); if (!r) return null; r.setAttribute('data-probe-create', '1'); return '[data-probe-create]'; })()");
  check('calendar day panel offers a create row', !!createSel, String(createSel));
  if (createSel) {
    await clickSelector(send, createSel);
    await sleep(3000);
    const url = await evaluate(send, 'location.pathname + location.search');
    const title = await evaluate(send, "document.querySelector('h1')?.textContent?.trim() ?? ''");
    const fields = await evaluate(send, "!!document.querySelector('[name=event-title]')");
    console.log(`after click: ${url}  h1="${title}"  form=${fields}`);
    check('click lands on the venue-less form', url.startsWith('/practitioner/events/new') && url.includes('date=') && fields, url);
    const start = await evaluate(send, "document.querySelector('[name=event-start]')?.value ?? ''");
    const today = new Date().toISOString().slice(0, 10);
    console.log(`event-start prefilled: ${start}  (today ${today})`);
  }
  console.log(failures ? `✗ ${failures} failure(s)` : '✓ all checks passed');
  process.exit(failures ? 2 : 0);
})();
