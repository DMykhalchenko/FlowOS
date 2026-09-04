// #5096 — the landing's imitation feed panel is replaced by a scope field, and the footer's flat
// 15-link row becomes four labelled clusters. Shoots 390px + 1440px in both themes and asserts the
// structure on the LIVE page, because a screenshot proves a thing was drawn, never that the old
// thing is gone (SKILL.md gate 3: every absence assertion carries its positive half in the same run).
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const outDir = process.argv[4] || '.tmp/5096';

const VIEWPORTS = [[390, 844], [1440, 900]];
const THEMES = ['light', 'dark'];

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { send, ws } = await connect(port);
  await setup(send, {});

  const results = [];
  for (const theme of THEMES) {
    const effective = await setTheme(send, base, theme);
    for (const [w, h] of VIEWPORTS) {
      await setDeviceMetrics(send, w, h);
      await nav(send, base + '/', 2500);

      const themeState = JSON.parse(await effective());
      const facts = JSON.parse(await evaluate(send, `(() => {
        const q = s => document.querySelectorAll(s);
        const scope = document.querySelector('section.lp-scope');
        return JSON.stringify({
          // positive half — the thing that MUST be there
          scopeSection: !!scope,
          scopeItems: q('section.lp-scope .lp-scope-item').length,
          scopeOpenEnd: q('section.lp-scope .lp-scope-open').length,
          scopeFirst: (q('section.lp-scope .lp-scope-item')[0] || {}).textContent || null,
          scopeAriaHidden: scope ? scope.getAttribute('aria-hidden') : 'NO SECTION',
          // negative half — the thing that must be GONE
          feedSections: q('section.lp-feed').length,
          feedPanels: q('.lp-feed-panel, .lp-feed-tabs, .lp-feed-row').length,
          comingSoon: q('[data-coming-soon]').length,
          // the old panel's defect: the only element promising interactivity
          interactiveInScope: scope ? scope.querySelectorAll('a, button, input, [tabindex], [role=tab]').length : -1,
          // footer
          footerGroups: q('.lp-footer-links .lp-footer-group').length,
          footerGroupTitles: [...q('.lp-footer-group-title')].map(e => e.textContent.trim()),
          footerLinks: q('.lp-footer-group a[href]').length,
          footerDeadHrefs: [...q('.lp-footer-group a[href]')].filter(a => {
            const h = a.getAttribute('href'); return !h || h === '#';
          }).length,
          // measure: head and field must share one width (DoD 3)
          headWidth: Math.round(document.querySelector('.lp-scope-head').getBoundingClientRect().width),
          fieldWidth: Math.round(document.querySelector('.lp-scope-field').getBoundingClientRect().width),
          // The element BOX is not the content. The first version of this probe asserted only the
          // box widths and passed while seven items rendered outside a 640px field (scrollWidth
          // 1189) — a measurement of the question next to the one being asked. These two read the
          // content, and the mid-phrase break that made «Стрільба / з / лука» three lines.
          fieldClientWidth: document.querySelector('.lp-scope-field').clientWidth,
          fieldScrollWidth: document.querySelector('.lp-scope-field').scrollWidth,
          itemsBrokenAcrossLines: [...q('section.lp-scope .lp-scope-item')]
            .filter(i => i.getClientRects().length > 1).map(i => i.textContent.trim()),
          itemsOutsideTheField: (() => {
            const f = document.querySelector('.lp-scope-field').getBoundingClientRect();
            return [...q('section.lp-scope .lp-scope-item')]
              .filter(i => { const r = i.getBoundingClientRect(); return r.right > f.right + 1 || r.left < f.left - 1; })
              .map(i => i.textContent.trim());
          })(),
          // no horizontal scroll anywhere on the page
          scrollWidth: document.documentElement.scrollWidth,
          innerWidth: window.innerWidth,
        });
      })()`));

      // captureBeyondViewport returns undefined on a tall 1440px page here; size the viewport to the
      // content instead and take an ordinary shot, which is the same picture by a route that works.
      const metrics = await send('Page.getLayoutMetrics');
      const contentH = Math.min(Math.ceil((metrics.cssContentSize || metrics.contentSize).height), 16000);
      await setDeviceMetrics(send, w, contentH, { deviceScaleFactor: 1 });
      const file = path.join(outDir, `landing-${w}-${theme}.png`);
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      if (!shot || !shot.data) throw new Error(`captureScreenshot returned nothing at ${w}px/${theme}`);
      fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
      results.push({ theme, w, themeState, facts, file });
      console.log(`\n── ${w}px · ${theme} → ${file}`);
      console.log(`   theme applied: doc=${themeState.documentElement} lpRoot=${themeState.lpRoot}`);
      console.log(`   scope: section=${facts.scopeSection} items=${facts.scopeItems} openEnd=${facts.scopeOpenEnd} first="${facts.scopeFirst}" ariaHidden=${facts.scopeAriaHidden}`);
      console.log(`   removed: lp-feed sections=${facts.feedSections} panel parts=${facts.feedPanels} comingSoon=${facts.comingSoon}`);
      console.log(`   interactive inside scope: ${facts.interactiveInScope}  (must be 0)`);
      console.log(`   footer: groups=${facts.footerGroups} links=${facts.footerLinks} deadHrefs=${facts.footerDeadHrefs} titles=${JSON.stringify(facts.footerGroupTitles)}`);
      console.log(`   measure: head=${facts.headWidth}px field=${facts.fieldWidth}px  (must match)`);
      console.log(`   field content: clientWidth=${facts.fieldClientWidth} scrollWidth=${facts.fieldScrollWidth}  brokenNames=${JSON.stringify(facts.itemsBrokenAcrossLines)}  outside=${facts.itemsOutsideTheField.length}`);
      console.log(`   overflow: scrollWidth=${facts.scrollWidth} innerWidth=${facts.innerWidth}  (scrollWidth must be <=)`);
    }
  }

  const fail = [];
  for (const r of results) {
    const f = r.facts, at = `${r.w}px/${r.theme}`;
    if (!f.scopeSection) fail.push(`${at}: no section.lp-scope — the positive control failed, every absence below is meaningless`);
    if (f.scopeItems < 10) fail.push(`${at}: only ${f.scopeItems} scope items`);
    if (f.scopeOpenEnd !== 1) fail.push(`${at}: expected exactly one open-end item, got ${f.scopeOpenEnd}`);
    if (f.scopeAriaHidden !== null) fail.push(`${at}: scope section is aria-hidden=${f.scopeAriaHidden}`);
    if (f.feedSections || f.feedPanels) fail.push(`${at}: imitation panel survives (sections=${f.feedSections}, parts=${f.feedPanels})`);
    if (f.comingSoon) fail.push(`${at}: ${f.comingSoon} data-coming-soon placeholder(s) survive`);
    if (f.interactiveInScope !== 0) fail.push(`${at}: ${f.interactiveInScope} interactive element(s) inside the scope section`);
    if (f.footerGroups !== 4) fail.push(`${at}: ${f.footerGroups} footer groups, expected 4`);
    if (f.footerGroupTitles.length !== 4 || f.footerGroupTitles.some(t => !t)) fail.push(`${at}: a footer group has no visible title`);
    if (f.footerDeadHrefs) fail.push(`${at}: ${f.footerDeadHrefs} dead footer href(s)`);
    if (f.headWidth !== f.fieldWidth) fail.push(`${at}: head ${f.headWidth}px vs field ${f.fieldWidth}px — the section has two measures again`);
    if (f.fieldScrollWidth > f.fieldClientWidth) fail.push(`${at}: field content overflows its box (scrollWidth ${f.fieldScrollWidth} > clientWidth ${f.fieldClientWidth})`);
    if (f.itemsBrokenAcrossLines.length) fail.push(`${at}: name(s) broken mid-phrase: ${f.itemsBrokenAcrossLines.join(', ')}`);
    if (f.itemsOutsideTheField.length) fail.push(`${at}: item(s) rendered outside the field: ${f.itemsOutsideTheField.join(', ')}`);
    if (f.scrollWidth > f.innerWidth) fail.push(`${at}: horizontal overflow (${f.scrollWidth} > ${f.innerWidth})`);
    if (r.themeState.documentElement !== r.theme && r.themeState.lpRoot !== r.theme)
      fail.push(`${at}: theme not applied (doc=${r.themeState.documentElement}, lpRoot=${r.themeState.lpRoot}) — this run did not measure ${r.theme}`);
  }

  console.log('\n' + '='.repeat(70));
  if (fail.length) { console.log('FAIL:\n' + fail.map(f => '  ✗ ' + f).join('\n')); }
  else { console.log('PASS — all four runs (390/1440 × light/dark) satisfy #5096.'); }
  ws.close();
  process.exit(fail.length ? 2 : 0);
})().catch(e => { console.error(e); process.exit(1); });
