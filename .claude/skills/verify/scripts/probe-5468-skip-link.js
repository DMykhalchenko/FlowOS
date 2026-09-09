// #5468 — the LandingLayout skip link resolved against App.razor's <base href="/">, so on any
// non-root public page activating it navigated to the marketing homepage instead of jumping to
// #lp-main. A screenshot cannot see this: the link renders identically either way, and the defect
// is only visible in where the browser LANDS and where FOCUS ends up. So this probe focuses the
// link, presses Enter (the browser's own default activation — not a synthetic el.click(), which
// Blazor Server ignores), and then asks the two questions a keyboard user would: did focus move
// into the landmark, and does the next Tab continue INSIDE the content rather than back in the nav.
// Focusing the link directly rather than Tabbing to it is deliberate: Routes.razor's
// <FocusOnNavigate Selector="h1" /> re-focuses the heading after every navigation, so a Tab from
// there starts past the skip link and would measure the router, not this control.
const { connect, setup, nav, evaluate, clickSelector } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const routes = process.argv.slice(4);
const ROUTES = routes.length > 0 ? routes : ['/practitioners', '/p/anhelina-myklashevska', '/'];

(async () => {
  const { send } = await connect(port);
  await setup(send, {});

  let failures = 0;
  for (const route of ROUTES) {
    await nav(send, base + route, 2500);

    const href = await evaluate(send, "document.querySelector('a.lp-skip')?.getAttribute('href') ?? 'NO SKIP LINK'");
    const before = await evaluate(send, 'location.pathname + location.search + location.hash');

    await evaluate(send, 'const a = document.querySelector("a.lp-skip"); a && a.focus(); "ok"');
    await new Promise(r => setTimeout(r, 200));
    const focused = await evaluate(send, "document.activeElement ? document.activeElement.className : 'NONE'");
    for (const type of ['rawKeyDown', 'keyUp'])
      await send('Input.dispatchKeyEvent', { type, windowsVirtualKeyCode: 13, code: 'Enter', key: 'Enter' });
    await new Promise(r => setTimeout(r, 2500));

    const after = await evaluate(send, 'location.pathname + location.search + location.hash');
    // The positive half: the landmark the link names must exist and be what the browser scrolled to.
    const landmark = await evaluate(send, "(() => { const m = document.getElementById('lp-main'); return m ? String(Math.round(m.getBoundingClientRect().top)) : 'NO #lp-main'; })()");

    // Landing on the right URL is only half of it. Blazor intercepts a same-page hash click and runs
    // scrollIntoView() with preventDefault(), so the browser's own fragment behaviour — which moves
    // the sequential-focus starting point — never runs. A skip link that scrolls but leaves focus on
    // itself sends the very next Tab back into the nav bar, i.e. it skips nothing. Read focus AFTER
    // the activation, then take one more Tab and see where it lands.
    const landedOn = await evaluate(send, "(() => { const a = document.activeElement; return a ? (a.id || a.className || a.tagName) : 'NONE'; })()");
    for (const type of ['rawKeyDown', 'keyUp'])
      await send('Input.dispatchKeyEvent', { type, windowsVirtualKeyCode: 9, code: 'Tab', key: 'Tab' });
    await new Promise(r => setTimeout(r, 300));
    const nextTab = await evaluate(send, "(() => { const a = document.activeElement; const inMain = !!(a && document.getElementById('lp-main')?.contains(a)); return (a ? (a.id || a.className || a.tagName) : 'NONE') + (inMain ? ' [inside #lp-main]' : ' [OUTSIDE #lp-main]'); })()");

    const stayed = after.split('#')[0] === before.split('#')[0];
    const jumped = after.endsWith('#lp-main');
    const focusMoved = landedOn.includes('lp-main');
    const tabbedIntoContent = nextTab.includes('[inside #lp-main]');
    const ok = stayed && jumped && focused.includes('lp-skip') && focusMoved && tabbedIntoContent;
    if (!ok) failures++;
    console.log(`${ok ? 'PASS' : 'FAIL'}  ${route}  href=${href}  ${before} → ${after}  top=${landmark}  focusAfterEnter=${landedOn}  nextTab=${nextTab}`);
  }

  // The layout instance is REUSED across a client-side navigation between two pages that share it,
  // so an href computed once at first render would keep naming the page the visitor entered on. This
  // walks that path for real — a mouse click on the nav's own link, no reload — and re-reads the href.
  await nav(send, base + '/p/anhelina-myklashevska', 2500);
  const entered = await evaluate(send, "document.querySelector('a.lp-skip')?.getAttribute('href') ?? 'NO SKIP LINK'");
  const clicked = await clickSelector(send, 'header.lp-nav a.lp-nav-browse');
  await new Promise(r => setTimeout(r, 2500));
  const nowAt = await evaluate(send, 'location.pathname');
  const afterNav = await evaluate(send, "document.querySelector('a.lp-skip')?.getAttribute('href') ?? 'NO SKIP LINK'");
  const navOk = clicked && nowAt === '/practitioners' && afterNav === '/practitioners#lp-main';
  if (!navOk) failures++;
  console.log(`${navOk ? 'PASS' : 'FAIL'}  client-side nav  entered=${entered}  clicked=${clicked}  now=${nowAt}  href=${afterNav}`);

  console.log(failures === 0 ? '\nALL PASS' : `\n${failures} FAILED`);
  process.exit(failures === 0 ? 0 : 2);
})().catch(e => { console.error('FAILED', e); process.exit(1); });
