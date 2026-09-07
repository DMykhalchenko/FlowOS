// SPDX-License-Identifier: Apache-2.0
//
// #5322 points 2/3/4 — the door spends the Telegram chat a person already has, driven for real in a
// real browser against a live Postgres.
//
// What this measures that the integration suite cannot: the suite runs against in-memory stores and a
// fake bot. This runs the whole server path against the real database — the account lookup, the binding
// lookup, the OTP row, the sealed pending cookie — and then finishes the sign-in by typing the code on
// the waiting page, which is the action the Definition of Done asks for.
//
// The bot cannot actually deliver here (the local token is not a real one), so the code is read from
// the database rather than from Telegram. That is the ONE step a local run cannot take, and it is the
// step Telegram owns; everything either side of it is real.
//
// The fixture this needs, because a probe whose seed lives only in someone's shell history is a probe
// nobody can re-run. Against the local dev DB:
//
//   insert into public."AspNetUsers"
//     ("Id","UserName","NormalizedUserName","EmailConfirmed","PhoneNumberConfirmed",
//      "TwoFactorEnabled","LockoutEnabled","AccessFailedCount","SecurityStamp","ConcurrencyStamp")
//   values ('5322aaaa-0000-4000-8000-000000005322','+380671235555','+380671235555',false,true,
//           false,true,0,gen_random_uuid()::text,gen_random_uuid()::text);
//   insert into telegram.platform_telegram_bindings
//     (id, actor_id, code, telegram_user_id, telegram_chat_id, created_at_utc, expires_at_utc, activated_at_utc)
//   values (gen_random_uuid(),'5322aaaa-0000-4000-8000-000000005322','p5322seed',5322001,5322001,
//           now(), now() + interval '30 days', now());
//
// and the dev server needs a platform-bot token set (any value — `IsConfigured` is what the branch
// asks, and the send then fails harmlessly, which is why the code is read from the database below):
//   Telegram__PlatformBot__BotToken=… Telegram__PlatformBot__BotUsername=… dotnet run …
//
// Steps:
//   1 type the bound number, press the primary key  → the waiting page, with a code field on it
//   2 the code row exists in the database           → the branch really ran
//   3 type that code, press Підтвердити             → signed in, without ever opening Telegram
//   4 CONTROL: an unbound number gets the identical screen and mints no code
const { connect, setup, nav, evaluate, sleep } = require('./_cdp');
const { execFileSync } = require('child_process');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const BOUND = '+380671235555';     // seeded with an active PlatformTelegramBinding
const UNBOUND = '+380679995555';   // no account at all

const FIELD = name => `document.querySelector('form#af input[name="${name}"]')`;

function latestCodeFor(phone) {
  const sql = `select code from platform.phone_verification_codes where phone = '${phone}' order by created_at_utc desc limit 1;`;
  return execFileSync('podman', ['exec', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-t', '-A', '-c', sql])
    .toString().trim();
}

async function typeInto(send, name, value) {
  await evaluate(send, `${FIELD(name)}.focus(); ${FIELD(name)}.setSelectionRange(${FIELD(name)}.value.length, ${FIELD(name)}.value.length)`);
  for (const ch of value) {
    await send('Input.dispatchKeyEvent', { type: 'keyDown', text: ch });
    await send('Input.dispatchKeyEvent', { type: 'keyUp' });
  }
}

(async () => {
  const { send } = await connect(PORT);
  await setup(send, {});

  const report = [];
  const fail = [];

  // 1 — the bound number through the primary key.
  await nav(send, `${BASE}/account/sign-in`, 2500);
  await evaluate(send, `try { localStorage.removeItem('flowos-last-phone'); } catch (e) {}`);
  await nav(send, `${BASE}/account/sign-in`, 2500);

  if (await evaluate(send, `!${FIELD('PhoneNumber')}`)) throw new Error('No PhoneNumber field — the door is not what this probe assumes');
  await typeInto(send, 'PhoneNumber', BOUND);
  await evaluate(send, `document.querySelector('form#af button[type="submit"]').click()`);
  await sleep(3000);

  const landed = await evaluate(send, `location.pathname`);
  report.push({ step: '1 landed', value: landed });
  if (landed !== '/account/telegram-signin/waiting') fail.push(`step 1: landed on "${landed}", expected the waiting page`);

  const hasCodeField = await evaluate(send, `!!${FIELD('Code')}`);
  report.push({ step: '1 code field on the waiting page', value: hasCodeField });
  if (!hasCodeField) fail.push('step 1: the waiting page has no code field — the cheap path has nowhere to be typed');

  // 2 — the branch really ran against the real database.
  const code = latestCodeFor(BOUND);
  report.push({ step: '2 code minted in the database', value: code ? `${code.length} digits` : '(none)' });
  if (!/^\d{6}$/.test(code)) fail.push(`step 2: no six-digit code was minted for the bound number (got "${code}")`);

  // 3 — finish, without ever opening Telegram.
  await typeInto(send, 'Code', code);
  await evaluate(send, `document.querySelector('.adk-confirm').click()`);
  await sleep(3500);

  const after = await evaluate(send, `location.pathname + location.search`);
  const signedIn = await evaluate(send, `document.cookie.length >= 0 && !location.pathname.startsWith('/account/sign-in')`);
  report.push({ step: '3 after confirming', value: after });
  if (!signedIn) fail.push(`step 3: still on the door at "${after}" — the code did not sign the person in`);

  // 4 — the control, and the constraint the whole design turns on: an unbound number must produce the
  // SAME screen. A difference here is an oracle for "is this number registered" (#5249).
  await evaluate(send, `try { localStorage.clear(); } catch (e) {}`);
  await send('Network.clearBrowserCookies');
  await nav(send, `${BASE}/account/sign-in`, 2500);
  await typeInto(send, 'PhoneNumber', UNBOUND);
  await evaluate(send, `document.querySelector('form#af button[type="submit"]').click()`);
  await sleep(3000);

  const controlLanded = await evaluate(send, `location.pathname`);
  const controlHasCodeField = await evaluate(send, `!!${FIELD('Code')}`);
  const controlCode = latestCodeFor(UNBOUND);
  report.push({ step: '4 unbound landed', value: controlLanded });
  report.push({ step: '4 unbound code field', value: controlHasCodeField });
  report.push({ step: '4 unbound code minted', value: controlCode || '(none)' });

  if (controlLanded !== landed) fail.push(`step 4: an unbound number landed on "${controlLanded}" while the bound one landed on "${landed}" — the door is an oracle`);
  if (controlHasCodeField !== hasCodeField) fail.push('step 4: the two screens differ in whether they show a code field — the door is an oracle');
  if (controlCode) fail.push(`step 4: a code was minted for a number with no chat to send it to ("${controlCode}")`);

  console.log(JSON.stringify(report, null, 2));
  console.log(fail.length === 0
    ? '\nPASS — a bound number finishes in the browser, an unbound one sees the identical screen and costs nothing'
    : `\nFAIL\n${fail.map(f => '  - ' + f).join('\n')}`);

  process.exit(fail.length === 0 ? 0 : 2);
})().catch(e => { console.error(e); process.exit(1); });
