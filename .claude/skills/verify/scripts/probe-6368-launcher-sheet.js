// #6368 — the dock's «Меню» key raises the launcher sheet over the current page (docs/ui/pages/workspace/
// spec.md → The launcher sheet). Drives it with REAL CDP clicks (a synthetic el.click() never reaches a
// Blazor Server handler) and reads back what each action did, rather than trusting a screenshot:
//   1. sign-in lands on «Актуальне» (/me/feed);
//   2. on /calendar, «Меню» raises the sheet WITHOUT navigating, lights only itself and reads «Закрити»;
//   3. the sheet has no ✕ of its own and holds focus (#6392); the lit dock key, Escape and a scrim tap close it;
//   4. a tile navigates and closes it;
//   5. reopened over /me/feed, the «Актуальне» tile is the current one (and only that one);
//   6. on the profile, «Меню» raises it too.
// Every absence (sheet gone) is paired with a presence read in the same step (gate 3 of the skill).
//
// Usage: node probe-6368-launcher-sheet.js <cdpPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const tag = `${email.split('@')[0]}-${W}-${theme}`;
const results = [];

function check(name, ok, detail) {
  results.push({ name, ok, detail });
  console.log(`${ok ? 'PASS' : 'FAIL'} ${name}${detail ? ` — ${detail}` : ''}`);
}

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, W, H);
  const effective = await setTheme(send, base, theme);

  const shot = async name => {
    const r = await send('Page.captureScreenshot', { format: 'png' });
    const file = path.join(outDir, `6368-${tag}-${name}.png`);
    fs.writeFileSync(file, Buffer.from(r.data, 'base64'));
    return file;
  };
  const state = () => evaluate(send, `JSON.stringify((() => {
    const menu = document.querySelector('.dk-key--menu');
    const sheet = document.querySelector('.ls-sheet');
    return {
      path: location.pathname + location.search,
      sheet: !!sheet,
      tiles: sheet ? sheet.querySelectorAll('a.ws-tile').length : 0,
      current: sheet ? [...sheet.querySelectorAll('a.ws-tile[aria-current="page"]')].map(a => a.getAttribute('href')) : [],
      menu: menu ? { on: menu.classList.contains('is-on'), text: menu.textContent.trim(), expanded: menu.getAttribute('aria-expanded') } : null,
      lit: [...document.querySelectorAll('.dk-key.is-on')].map(k => k.getAttribute('href') || 'menu'),
      theme: document.documentElement.getAttribute('data-theme'),
    };
  })())`).then(JSON.parse);
  const openMenu = async () => { await clickSelector(send, '.dk-key--menu'); await sleep(900); };

  // 1. Sign-in lands on «Актуальне».
  await nav(send, `${base}/account/sign-in`, 2500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(2500);
  // Every run starts with no cookies, so the first-visit consent sheet (z-index 40) sits over the
  // launcher sheet in every shot. Reject non-essential: the banner is not what is being measured.
  if (await clickSelector(send, '[data-cc-reject]')) await sleep(600);
  const landed = await state();
  check('sign-in lands on /me/feed', landed.path.startsWith('/me/feed'), landed.path);
  const eff = JSON.parse(await effective());
  check(`theme is ${theme}`, eff.documentElement === theme, JSON.stringify(eff));

  // 2. Over the calendar.
  await nav(send, `${base}/calendar`, 3500);
  const rest = await state();
  check('calendar: menu at rest is unlit, calendar lit', rest.menu && !rest.menu.on && rest.lit.join() === '/calendar', JSON.stringify(rest));
  await shot('calendar-rest');
  await openMenu();
  const up = await state();
  check('calendar: «Меню» raises the sheet without navigating', up.sheet && up.tiles > 0 && up.path === '/calendar', JSON.stringify(up));
  check('calendar: only «Меню» is lit and it reads «Закрити»', up.menu.on && up.lit.join() === 'menu' && /Закрити|Close/.test(up.menu.text) && up.menu.expanded === 'true', JSON.stringify(up.menu));
  check('calendar: no tile is current', up.current.length === 0, JSON.stringify(up.current));
  await shot('calendar-sheet');

  // 3. The lit dock key and Escape close it. The sheet has no ✕ of its own (#6392), and it holds focus.
  const focus = await evaluate(send, `(() => { const s = document.querySelector('.ls-sheet'); return JSON.stringify({ noButton: !!s && s.querySelectorAll('button').length === 0, focused: document.activeElement === s }); })()`);
  const f = JSON.parse(focus);
  check('the sheet carries no ✕ and holds focus on open', f.noButton && f.focused, focus);
  await clickSelector(send, '.dk-key--menu');
  await sleep(700);
  const afterX = await state();
  check('the lit «Закрити» key closes the sheet (menu back to «Меню»)', !afterX.sheet && afterX.menu && !afterX.menu.on && /Меню|Menu/.test(afterX.menu.text), JSON.stringify(afterX));
  await openMenu();
  const reopened = await state();
  await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await sleep(700);
  const afterEsc = await state();
  check('Escape closes the sheet', reopened.sheet && !afterEsc.sheet, `${reopened.sheet} → ${afterEsc.sheet}`);

  // A real tap on the scrim, near the top of the viewport (clear of the sheet at every width).
  await openMenu();
  const beforeScrim = await state();
  for (const type of ['mousePressed', 'mouseReleased'])
    await send('Input.dispatchMouseEvent', { type, x: Math.round(W / 2), y: 60, button: 'left', clickCount: 1 });
  await sleep(700);
  const afterScrim = await state();
  check('a tap on the scrim closes the sheet', beforeScrim.sheet && !afterScrim.sheet && !!afterScrim.menu, `${beforeScrim.sheet} → ${afterScrim.sheet}`);

  // 4. A tile navigates and closes it.
  await openMenu();
  await clickSelector(send, '.ls-sheet a.ws-tile[href="/me/feed"]');
  await sleep(2500);
  const afterTile = await state();
  check('tile «Актуальне» navigates to /me/feed and closes the sheet', afterTile.path === '/me/feed' && !afterTile.sheet && !!afterTile.menu, JSON.stringify(afterTile));

  // 5. Reopened over the feed: «Актуальне» is current.
  await openMenu();
  const overFeed = await state();
  check('over /me/feed the «Актуальне» tile is current, and only it', overFeed.current.length === 1 && overFeed.current[0] === '/me/feed', JSON.stringify(overFeed.current));
  await shot('feed-sheet');

  // Tile styling (#6368, owner: «заливку как у дока, ну и эффект нажатия»): rest on the dock's plane,
  // press = --key-press over it + the icon sinking. A screenshot cannot hold a press, so :active is
  // forced through CSS.forcePseudoState and the computed style is read back, against the rest values.
  const tileStyle = () => evaluate(send, `JSON.stringify((() => {
    const t = document.querySelector('.ls-sheet a.ws-tile:not([aria-current])');
    const sq = t.querySelector('.ws-sq'), svg = sq.querySelector('svg');
    const dock = getComputedStyle(document.querySelector('.dock')).backgroundColor;
    return { bg: getComputedStyle(sq).backgroundColor, img: getComputedStyle(sq).backgroundImage,
             transform: getComputedStyle(svg).transform, dock };
  })())`).then(JSON.parse);
  const restStyle = await tileStyle();
  check('tile rests on the dock plane', restStyle.bg === restStyle.dock && restStyle.img === 'none', JSON.stringify(restStyle));
  await send('DOM.enable');
  await send('CSS.enable');
  const { root } = await send('DOM.getDocument', { depth: -1 });
  const { nodeId } = await send('DOM.querySelector', { nodeId: root.nodeId, selector: '.ls-sheet a.ws-tile:not([aria-current])' });
  await send('CSS.forcePseudoState', { nodeId, forcedPseudoClasses: ['active'] });
  await sleep(300);
  const pressStyle = await tileStyle();
  check('pressed tile layers the press tone and sinks its icon', pressStyle.img.includes('gradient') && /matrix\(1, 0, 0, 1, 0, 1\.5\)/.test(pressStyle.transform), JSON.stringify(pressStyle));
  await send('CSS.forcePseudoState', { nodeId, forcedPseudoClasses: [] });
  await clickSelector(send, '.dk-key--menu');
  await sleep(700);
  const afterKey = await state();
  check('the lit dock key closes the sheet', overFeed.sheet && !afterKey.sheet, `${overFeed.sheet} → ${afterKey.sheet}`);

  // 6. Over the profile.
  const profileHref = await evaluate(send, `[...document.querySelectorAll('a.dk-key')].map(a => a.getAttribute('href')).find(h => h.includes('profile'))`);
  await nav(send, `${base}${profileHref}`, 3500);
  await openMenu();
  const overProfile = await state();
  check('over the profile «Меню» raises the sheet without navigating', overProfile.sheet && overProfile.path === profileHref, JSON.stringify({ path: overProfile.path, sheet: overProfile.sheet }));

  ws.close();
  const failed = results.filter(r => !r.ok).length;
  console.log(`${tag}: ${results.length - failed}/${results.length} passed`);
  process.exit(failed ? 2 : 0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
