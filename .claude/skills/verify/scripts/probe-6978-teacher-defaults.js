// #6978 / DEC-165 slice d — a teacher with NO studio: the default format + room link rows in «Заняття», and the
// venue-less create form opening with them. `nopro` asserts the Pro refusal (controls revert, upgrade link);
// `pro` saves the default, checks the pre-fill and really creates the online class (the caller checks the DB row).
// Shots at 390 and 1440, both themes.
const { connect, setup, setTheme, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');
const fs = require('fs');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const email = process.argv[4];
const pw = process.argv[5];
const mode = process.argv[6] || 'nopro';
const out = process.argv[7] || `.tmp/probe-6978-teacher-${mode}`;
const sleep = ms => new Promise(r => setTimeout(r, ms));

(async () => {
  fs.mkdirSync(out, { recursive: true });
  const { send } = await connect(port);
  await setup(send, {});
  let failures = 0;
  const check = (label, ok, detail) => { console.log(`${ok ? '✓' : '✗'} ${label}: ${detail}`); if (!ok) failures++; };
  const shot = async name => {
    const r = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${out}/${name}.png`, Buffer.from(r.data, 'base64'));
  };
  const tag = async (sel, text) => evaluate(send, `(() => { const el = [...document.querySelectorAll(${JSON.stringify(sel)})].filter(e => e.offsetParent !== null).find(e => ${text === undefined ? 'true' : `e.innerText.replace(/\\s+/g, ' ').trim() === ${JSON.stringify(text)}`}); if (!el) return false; el.setAttribute('data-probe', '1'); el.scrollIntoView({ block: 'center' }); return true; })()`);
  const click = async (sel, text) => {
    if (!await tag(sel, text)) return false;
    await sleep(250);
    await clickSelector(send, '[data-probe]');
    await evaluate(send, "document.querySelector('[data-probe]')?.removeAttribute('data-probe')");
    await sleep(700);
    return true;
  };
  const typeInto = async (selector, text) => {
    await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).scrollIntoView({ block: 'center' })`);
    await sleep(250);
    await clickSelector(send, selector);
    await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).select()`);
    await send('Input.insertText', { text });
    await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).dispatchEvent(new Event('change', { bubbles: true }))`);
    await evaluate(send, `document.querySelector(${JSON.stringify(selector)}).blur()`);
    await sleep(900);
  };
  const link = `https://meet.example.com/teacher-${Date.now().toString().slice(-5)}`;
  const SETTINGS = `${base}/settings?active=teacher-bookings`;

  await setDeviceMetrics(send, 1440, 1000);
  await nav(send, `${base}/account/sign-in`, 2000);
  if (await evaluate(send, "!!document.querySelector('[data-cc-accept-all]')")) { await clickSelector(send, '[data-cc-accept-all]'); await sleep(500); }
  console.log('login:', await fillAndSubmitLogin(send, email, pw));

  await nav(send, SETTINGS, 3500);
  console.log('at:', await evaluate(send, 'location.pathname + location.search'));
  // Positive half first: both rows and the cancellation row exist before anything is asserted about them.
  check('cancellation row present', await evaluate(send, "!!document.querySelector('[name=cancellation-window-hours]')"), '');
  check('default-format picker present', await evaluate(send, "[...document.querySelectorAll('.op-label')].some(l => /Формат за замовчуванням/.test(l.textContent))"), '');
  check('default-link field present', await evaluate(send, "!!document.querySelector('[name=default-meeting-link]')"), '');
  await shot('1440-light-settings-initial');

  if (mode === 'nopro') {
    check('Онлайн chip clicked', await click('.opt-chip', 'Онлайн'), '');
    const msg = await evaluate(send, "document.querySelector('p.flow-inline-message-error')?.innerText ?? ''");
    const href = await evaluate(send, "document.querySelector('p.flow-inline-message-error a')?.getAttribute('href') ?? ''");
    check('Pro refusal says so, with an upgrade link', /Pro/.test(msg) && href === '/pricing', `${msg.replace(/\s+/g, ' ')} -> ${href}`);
    check('format reverted to Очно', await evaluate(send, "(() => { const f = [...document.querySelectorAll('.op-label')].find(l => /Формат за замовчуванням/.test(l.textContent))?.parentElement; const sel = f?.querySelector('.opt-chip--sel'); return sel?.innerText.trim() === 'Очно'; })()"), '');
    await shot('1440-light-settings-refused');
  } else {
    check('Онлайн chip clicked', await click('.opt-chip', 'Онлайн'), '');
    await typeInto('[name=default-meeting-link]', link);
    const ok = await evaluate(send, "document.querySelector('p.flow-inline-message-success')?.innerText ?? ''");
    check('saved inline', /Збережено|Saved/.test(ok), ok);
    await shot('1440-light-settings-saved');

    await nav(send, SETTINGS, 3500);
    check('stored link survives a reload', await evaluate(send, "document.querySelector('[name=default-meeting-link]')?.value") === link, '');

    await nav(send, `${base}/practitioner/events/new`, 3500);
    check('create form opens with the saved link (positive: field exists)',
      await evaluate(send, "document.querySelector('[name=event-meeting-link]')?.value") === link, '');
    check('address block hidden while Онлайн', await evaluate(send, "(document.querySelector('.cve-ac')?.getAttribute('style') ?? '').includes('display:none')"), '');
    await shot('1440-light-create-prefilled');
    await click('.dk-act--save');
    await sleep(3500);
    console.log('after create:', await evaluate(send, 'location.pathname'), '|', await evaluate(send, "document.querySelector('p[role=status]')?.innerText ?? ''"));
    console.log('PROBE_LINK=' + link);
    await shot('after-create');
  }

  for (const [w, h] of [[390, 844], [1440, 1000]]) {
    for (const theme of ['light', 'dark']) {
      await setDeviceMetrics(send, w, h);
      await setTheme(send, base, theme);
      for (const [name, url] of [['settings', SETTINGS], ['create', `${base}/practitioner/events/new`]]) {
        await nav(send, url, 3500);
        await sleep(500);
        const overflow = await evaluate(send, 'document.documentElement.scrollWidth > document.documentElement.clientWidth');
        check(`${w}px ${theme} ${name}: no horizontal overflow`, overflow === false, String(overflow));
        await shot(`${w}-${theme}-${name}`);
      }
    }
  }
  console.log(failures ? `✗ ${failures} failure(s)` : '✓ all checks passed');
  process.exit(failures ? 2 : 0);
})();
