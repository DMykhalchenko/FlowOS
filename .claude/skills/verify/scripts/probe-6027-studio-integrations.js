// SPDX-License-Identifier: Apache-2.0
// #6027 — the «Інтеграції» section of /platform/studios/{id}, against a LIVE database.
//
// The section is read-only, so the action taken is the operator's own path to it: sign in, open the directory,
// and REAL-CLICK the studio's row (a synthetic el.click() is ignored by Blazor Server handlers). What is then
// on the page is compared with what the DATABASE holds, not with what the code says it should show:
//   - the studio with fixtures shows one row per (provider, capability), connected/not-connected from
//     external_accounts, and the LATEST recorded failure date across the three places that record one;
//   - a studio with none shows «No integrations.» — with its positive half (the section heading) in the same run;
//   - no token, account reference or error text from the fixtures appears anywhere in the page.
//
// Fixtures are local dev rows seeded by .tmp/seed-6027.sql on demo-s1 (Google/CalendarSync connected + Degraded
// on 10 Sep + a logged failure on 5 Sep; Meta/Messaging revoked, no failure) and none on demo-s2.
//
// Usage: node probe-6027-studio-integrations.js <cdpPort> <baseUrl> <outDir> <operatorEmail> <operatorPassword> \
//          <studioWithIntegrationsId> <studioWithoutId>
const path = require('path');
const fs = require('fs');
const { execSync } = require('child_process');
const { connect, setup, setTheme, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const sql = (q) => execSync(`podman exec flowos_db_1 psql -U flowos -d flowos -Atc ${JSON.stringify(q.replace(/\s+/g, ' '))}`, { encoding: 'utf8' }).trim();

const VIEWPORTS = [
  { label: '390', width: 390, height: 844, mobile: true },
  { label: '1440', width: 1440, height: 900, mobile: false },
];
const THEMES = ['light', 'dark'];
const SECRETS = ['SECRET-ACCOUNT-REF', 'SECRET-ACCESS-TOKEN', 'SECRET-REFRESH-TOKEN', 'SECRET-ERROR-TEXT', 'SECRET-DETAIL'];

let failures = 0;
const check = (ok, what) => {
  if (!ok) failures++;
  console.log(`${ok ? '  ✓' : '  ✗'} ${what}`);
  return ok;
};

(async () => {
  const [, , port, baseUrl, outDir, email, password, withId, withoutId] = process.argv;
  if (!withoutId) {
    console.error('usage: probe-6027-studio-integrations.js <cdpPort> <baseUrl> <outDir> <email> <password> <withId> <withoutId>');
    process.exit(2);
  }
  fs.mkdirSync(outDir, { recursive: true });
  const { send, ws } = await connect(port);
  await setup(send, {});

  const shot = async (name) => {
    const s = await send('Page.captureScreenshot', { format: 'png' });
    if (check(!!s?.data, `screenshot ${name}`)) fs.writeFileSync(path.join(outDir, name), Buffer.from(s.data, 'base64'));
  };
  const waitSection = () => evaluate(send, `new Promise(r => { const t = Date.now(); const i = setInterval(() => {
    const done = [...document.querySelectorAll('h2.sd-group')].length >= 5 && !document.querySelector('[aria-busy=true]');
    if (done || Date.now() - t > 9000) { clearInterval(i); r(); } }, 150); })`);
  const section = () => evaluate(send, `(() => {
    const h = [...document.querySelectorAll('h2.sd-group')].find(x => /Інтеграції|Integrations/.test(x.textContent));
    if (!h) return null;
    const out = []; let n = h.nextElementSibling;
    while (n && n.tagName !== 'H2') { out.push(n.innerText.trim()); n = n.nextElementSibling; }
    return out.join('\\n'); })()`);

  try {
    // Ground truth from the DATABASE, before looking at the page.
    const dbRows = sql(`select a.provider||'/'||a.capability||'/'||bool_or(a.is_connected)::text from integrations.external_accounts a where a.tenant_id='${withId}' group by a.provider,a.capability order by 1`);
    console.log(`DATABASE accounts (provider/capability/connected):\n${dbRows}`);
    const dbFailure = sql(`select to_char(greatest(
        (select max(occurred_at) from integrations.integration_event_log where tenant_id='${withId}' and error_code is not null and provider=1 and capability=2),
        (select max(updated_at) from integrations.tenant_integrations where tenant_id='${withId}' and provider=1 and capability=2 and status in (3,4))) at time zone 'utc','YYYY-MM-DD')`);
    console.log(`DATABASE latest recorded Google/CalendarSync failure: ${dbFailure}`);
    check(dbRows.split('\n').length === 2 && dbFailure === '2026-09-10', 'fixtures are what the probe expects (2 accounts; latest failure 2026-09-10)');

    await nav(send, `${baseUrl}/account/sign-in`, 2500);
    console.log(`login: ${await fillAndSubmitLogin(send, email, password)}`);
    await nav(send, `${baseUrl}/platform/studios`, 2500);
    const accepted = await evaluate(send, `(() => {
      const b = [...document.querySelectorAll('button')].find(x => /Прийняти всі|Accept all/i.test(x.textContent));
      if (!b) return ''; const r = b.getBoundingClientRect(); return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 }); })()`);
    if (accepted) {
      const { x, y } = JSON.parse(accepted);
      await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
      await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
      await sleep(600);
    }

    for (const theme of THEMES) {
      await setTheme(send, baseUrl, theme);
      for (const vp of VIEWPORTS) {
        const tag = `${vp.label}-${theme}`;
        console.log(`\n== ${tag} ==`);
        await setDeviceMetrics(send, vp.width, vp.height, { mobile: vp.mobile });

        // The operator's real path: directory → click the studio's row → detail.
        await nav(send, `${baseUrl}/platform/studios`, 2500);
        await evaluate(send, `new Promise(r => { const t = Date.now(); const i = setInterval(() => { if (document.querySelector('a.sd-row') || Date.now() - t > 8000) { clearInterval(i); r(); } }, 100); })`);
        const idx = await evaluate(send, `[...document.querySelectorAll('a.sd-row')].findIndex(a => a.getAttribute('href') === '/platform/studios/${withId}')`);
        check(idx >= 0, `the directory lists the studio (row ${idx})`);
        check(await clickSelector(send, 'a.sd-row', idx), 'REAL click on the studio row');
        await waitSection();
        check((await evaluate(send, `location.pathname`)) === `/platform/studios/${withId}`, 'landed on the studio detail');

        const text = await section();
        console.log(`  section text: ${JSON.stringify(text)}`);
        check(text !== null, 'POSITIVE: the «Інтеграції»/Integrations heading is on the page');
        const isUk = /Інтеграції/.test(await evaluate(send, `document.body.innerText`));
        const rows = await evaluate(send, `JSON.stringify([...document.querySelectorAll('h2.sd-group')].filter(x => /Інтеграції|Integrations/.test(x.textContent)).flatMap(h => [...h.nextElementSibling.querySelectorAll('li.sd-kv')].map(li => li.innerText.replace(/\\s+/g,' ').trim())))`).then(JSON.parse);
        check(rows.length === 2, `two integration rows, as the DATABASE holds → ${JSON.stringify(rows)}`);
        const google = rows.find((r) => /Google/.test(r)) || '';
        const meta = rows.find((r) => /Meta/.test(r)) || '';
        check(/(Підключено|Connected)/.test(google) && !/(Не підключено|Not connected)/.test(google), 'Google: connected (DB is_connected = true)');
        check(/(10 (вер|Sep))/i.test(google), 'Google: last failure is the LATEST recorded (10 Sep, not the older logged 5 Sep)');
        check(/(Не підключено|Not connected)/.test(meta), 'Meta: not connected (DB revoked)');
        check(/(збоїв не записано|no failures recorded)/.test(meta) && !/(останній збій|last failure)/.test(meta), 'Meta: «none recorded», never «works»');
        const body = await evaluate(send, `document.documentElement.outerHTML`);
        check(SECRETS.every((s) => !body.includes(s)), 'NO token, account reference or error text from the fixtures is anywhere in the page');
        await evaluate(send, `(() => { const h = [...document.querySelectorAll('h2.sd-group')].find(x => /Інтеграції|Integrations/.test(x.textContent)); h && h.scrollIntoView({ block: 'center' }); })()`);
        await sleep(400);
        await shot(`6027-1-integrations-${tag}.png`);

        // A studio with NO integration, opened the same way.
        await nav(send, `${baseUrl}/platform/studios/${withoutId}`, 3000);
        await waitSection();
        const empty = await section();
        check(empty !== null && /(Інтеграцій немає|No integrations)/.test(empty), `studio without integrations says so → ${JSON.stringify(empty)}`);
        await evaluate(send, `(() => { const h = [...document.querySelectorAll('h2.sd-group')].find(x => /Інтеграції|Integrations/.test(x.textContent)); h && h.scrollIntoView({ block: 'center' }); })()`);
        await sleep(300);
        await shot(`6027-2-none-${tag}.png`);
        void isUk;
      }
    }
  } finally {
    ws.close();
  }
  console.log(failures ? `\n${failures} check(s) FAILED` : '\nall checks passed');
  process.exit(failures ? 2 : 0);
})().catch((e) => { console.error(e); process.exit(1); });
