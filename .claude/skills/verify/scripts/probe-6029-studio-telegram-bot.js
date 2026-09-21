// SPDX-License-Identifier: Apache-2.0
// #6029 — the «Telegram-бот» section of /platform/studios/{id}, against a LIVE database.
//
// The section is read-only, so the action taken is the operator's own path to it: sign in, open the directory,
// and REAL-CLICK the studio's row (a synthetic el.click() is ignored by Blazor Server handlers). What is then
// on the page is compared with what the DATABASE holds: an ENABLED bot says «Увімкнено», a DISABLED one says since
// when (the DB's updated_at), a studio with none says so — and never «працює». No token/secret from the fixtures
// may appear anywhere in the page.
//
// Fixtures: .tmp/seed-6029.sql — demo-s1 enabled bot, demo-s2 disabled bot (8 Sep), demo-s3 none.
//
// Usage: node probe-6029-studio-telegram-bot.js <cdpPort> <baseUrl> <outDir> <operatorEmail> <operatorPassword> \
//          <enabledStudioId> <disabledStudioId> <noBotStudioId>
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
const SECRETS = ['SECRET-BOT-TOKEN', 'SECRET-WEBHOOK-TOKEN', 'SECRET-WEBHOOK-SECRET'];

let failures = 0;
const check = (ok, what) => {
  if (!ok) failures++;
  console.log(`${ok ? '  ✓' : '  ✗'} ${what}`);
  return ok;
};

(async () => {
  const [, , port, baseUrl, outDir, email, password, enabledId, disabledId, noneId] = process.argv;
  if (!noneId) {
    console.error('usage: probe-6029-studio-telegram-bot.js <cdpPort> <baseUrl> <outDir> <email> <password> <enabledId> <disabledId> <noneId>');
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
    const h = [...document.querySelectorAll('h2.sd-group')].find(x => /Telegram-бот|Telegram bot/.test(x.textContent));
    if (!h) return null;
    const out = []; let n = h.nextElementSibling;
    while (n && n.tagName !== 'H2') { out.push(n.innerText.trim()); n = n.nextElementSibling; }
    return out.join('\\n'); })()`);


  const HEAD = /Telegram-бот|Telegram bot/;
  const openViaDirectory = async (id) => {
    await nav(send, `${baseUrl}/platform/studios`, 2500);
    await evaluate(send, `new Promise(r => { const t = Date.now(); const i = setInterval(() => { if (document.querySelector('a.sd-row') || Date.now() - t > 8000) { clearInterval(i); r(); } }, 100); })`);
    const idx = await evaluate(send, `[...document.querySelectorAll('a.sd-row')].findIndex(a => a.getAttribute('href') === '/platform/studios/${id}')`);
    check(idx >= 0, `the directory lists the studio (row ${idx})`);
    check(await clickSelector(send, 'a.sd-row', idx), 'REAL click on the studio row');
    await waitSection();
    check((await evaluate(send, `location.pathname`)) === `/platform/studios/${id}`, 'landed on the studio detail');
  };
  const scrollTo = () => evaluate(send, `(() => { const h = [...document.querySelectorAll('h2.sd-group')].find(x => ${HEAD}.test(x.textContent)); h && h.scrollIntoView({ block: 'center' }); })()`);

  try {
    const db = (id) => sql(`select is_enabled::text||'|'||to_char(updated_at_utc at time zone 'utc','YYYY-MM-DD') from telegram.telegram_bot_configs where tenant_id='${id}'`);
    const noneRows = sql(`select count(*) from telegram.telegram_bot_configs where tenant_id='${noneId}'`);
    console.log(`DATABASE enabled studio: ${db(enabledId)}\nDATABASE disabled studio: ${db(disabledId)}\nDATABASE no-bot studio rows: ${noneRows}`);
    check(db(enabledId).startsWith('true|') && db(disabledId) === 'false|2026-09-08' && noneRows === '0', 'fixtures are what the probe expects');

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

        await openViaDirectory(enabledId);
        let text = await section();
        console.log(`  enabled: ${JSON.stringify(text)}`);
        check(text !== null, 'POSITIVE: the «Telegram-бот» heading is on the page');
        check(/(Увімкнено|Enabled)/.test(text || '') && /(збоїв не записано|no failures recorded)/.test(text || '') && !/(Вимкнено|Disabled)/.test(text || ''), 'enabled bot: «Увімкнено · збоїв не записано» (DB is_enabled = true)');
        const body = await evaluate(send, `document.documentElement.outerHTML`);
        check(SECRETS.every((s) => !body.includes(s)), 'NO bot token, webhook token or secret from the fixtures is anywhere in the page');
        await scrollTo(); await sleep(300);
        await shot(`6029-1-enabled-${tag}.png`);

        await nav(send, `${baseUrl}/platform/studios/${disabledId}`, 3000);
        await waitSection();
        text = await section();
        console.log(`  disabled: ${JSON.stringify(text)}`);
        check(/(Вимкнено з 8 вер|Disabled since 8 Sep)/i.test(text || ''), 'disabled bot: «Вимкнено з 8 вер.» (DB updated_at 2026-09-08)');
        check(!/(Увімкнено|Enabled)/.test(text || ''), 'disabled bot is not reported as enabled');
        await scrollTo(); await sleep(300);
        await shot(`6029-2-disabled-${tag}.png`);

        await nav(send, `${baseUrl}/platform/studios/${noneId}`, 3000);
        await waitSection();
        text = await section();
        console.log(`  none: ${JSON.stringify(text)}`);
        check(text !== null && /(Бота не налаштовано|No bot configured)/.test(text), 'studio without a bot says so');
        check(!/(збоїв не записано|no failures recorded)/.test(text || ''), 'and reports no health for a bot that does not exist');
        await scrollTo(); await sleep(300);
        await shot(`6029-3-none-${tag}.png`);
      }
    }
  } finally {
    ws.close();
  }
  console.log(failures ? `\n${failures} check(s) FAILED` : '\nall checks passed');
  process.exit(failures ? 2 : 0);
})().catch((e) => { console.error(e); process.exit(1); });
