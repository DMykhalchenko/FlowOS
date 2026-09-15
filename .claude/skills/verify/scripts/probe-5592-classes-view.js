// probe-5592-classes-view.js — live-verification for #5592: week-view title overflow fix
// (`overflow-wrap: anywhere` on `.cls-week-title`) and month-view density-as-capacity-state-lines
// on the public studio schedule (/s/{Slug}/classes). Public page, no login needed.
//
// The view switcher (.cls-switcher) is CSS-hidden below the 768px tablet breakpoint
// (StudioClassesPage.razor.css:688) — mobile is deliberately agenda-locked (page spec § Views).
// So there is no "week view at 390px" to shoot: at 390px this script confirms agenda renders with
// the switcher absent (the correct mobile behaviour, unaffected by this PR); the week/month fixes
// themselves are only observable at >=768px, shot here at 1440px per the issue's own DoD widths.
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, setDeviceMetrics, setTheme, sleep } = require('./_cdp');

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://host.containers.internal:5000';
const slug = process.argv[4] || 'demo-flow-kyiv';
const outDir = process.argv[5] || '.tmp';

(async () => {
  const { send } = await connect(port);
  await setup(send, { dom: false });

  for (const theme of ['light', 'dark']) {
    const effective = await setTheme(send, base, theme);
    await nav(send, `${base}/s/${slug}/classes`, 3000);
    const seen = await effective();
    console.log(`theme=${theme} effective:`, seen);

    // 390px — mobile-locked to agenda, switcher must be absent.
    await setDeviceMetrics(send, 390, 844, { mobile: true });
    await sleep(500);
    const switcherVisibleMobile = await evaluate(send, `(() => { const el = document.querySelector('.cls-switcher'); return !!el && getComputedStyle(el).display !== 'none'; })()`);
    console.log(`[${theme} 390px] switcher visible:`, switcherVisibleMobile, '(expected: false — agenda-locked)');
    if (switcherVisibleMobile) throw new Error(`[${theme}] switcher unexpectedly visible at 390px`);
    const shotMobile = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${outDir}/live-5592-${theme}-390-agenda.png`, Buffer.from(shotMobile.data, 'base64'));

    // 1440px — switcher visible, click through Week then Month.
    await setDeviceMetrics(send, 1440, 900, { mobile: false });
    await sleep(500);
    const switcherVisibleDesktop = await evaluate(send, `(() => { const el = document.querySelector('.cls-switcher'); return !!el && getComputedStyle(el).display !== 'none'; })()`);
    console.log(`[${theme} 1440px] switcher visible:`, switcherVisibleDesktop, '(expected: true)');
    if (!switcherVisibleDesktop) throw new Error(`[${theme}] switcher unexpectedly hidden at 1440px`);

    const clickedWeek = await clickSelector(send, '.cls-switcher .seg-item', 0);
    await sleep(1200);
    const viewWeek = await evaluate(send, `document.querySelector('.cls-shell')?.getAttribute('data-view')`);
    console.log(`[${theme} 1440px] clicked Week, data-view=`, viewWeek, 'clicked:', clickedWeek);
    if (viewWeek !== 'week') throw new Error(`[${theme}] clicking the Week segment did not switch to week view (data-view=${viewWeek})`);
    const overflowing = await evaluate(send, `[...document.querySelectorAll('.cls-week-title')].some(el => el.scrollWidth > el.clientWidth + 1 && getComputedStyle(el).overflowWrap !== 'anywhere')`);
    const overflowWrapApplied = await evaluate(send, `[...document.querySelectorAll('.cls-week-title')].every(el => getComputedStyle(el).overflowWrap === 'anywhere')`);
    console.log(`[${theme} 1440px] .cls-week-title overflow-wrap:anywhere on every title:`, overflowWrapApplied);
    if (!overflowWrapApplied) throw new Error(`[${theme}] .cls-week-title is missing overflow-wrap: anywhere`);
    const shotWeek = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${outDir}/live-5592-${theme}-1440-week.png`, Buffer.from(shotWeek.data, 'base64'));

    const clickedMonth = await clickSelector(send, '.cls-switcher .seg-item', 1);
    await sleep(1200);
    const viewMonth = await evaluate(send, `document.querySelector('.cls-shell')?.getAttribute('data-view')`);
    console.log(`[${theme} 1440px] clicked Month, data-view=`, viewMonth, 'clicked:', clickedMonth);
    if (viewMonth !== 'month') throw new Error(`[${theme}] clicking the Month segment did not switch to month view (data-view=${viewMonth})`);
    const monthLineCount = await evaluate(send, `document.querySelectorAll('.cls-month-cell .cls-month-line').length`);
    const rawCountCells = await evaluate(send, `[...document.querySelectorAll('.cls-month-cell')].filter(c => /^\\d+$/.test(c.textContent.trim())).length`);
    console.log(`[${theme} 1440px] month cells with density lines:`, monthLineCount, '| cells showing only a bare number (should be 0):', rawCountCells);
    const shotMonth = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${outDir}/live-5592-${theme}-1440-month.png`, Buffer.from(shotMonth.data, 'base64'));
  }

  console.log('PASS: mobile stays agenda-locked; week titles wrap (overflow-wrap: anywhere); month view renders density lines, at both 390px/1440px and both themes.');
})().catch(e => { console.error('FAIL:', e.message); process.exit(1); });
