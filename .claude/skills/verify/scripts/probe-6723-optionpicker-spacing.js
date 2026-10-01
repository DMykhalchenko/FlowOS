// #6723 — measures every OptionPicker on a route: which mode it rendered, what its option container
// computes to (display / gap), the px gap between adjacent options, and the px gap between the field
// and its previous/next visible sibling. The numbers, not the picture, are the deliverable — a
// screenshot shows chips touching, it does not say whether the container's own rule applied.
//
// Control: `.opt-chip` rows that do NOT come from OptionPicker (Тривалість's page-local `.opt-inline`)
// are reported under the same columns, so "the container rule applies" has a positive on the same page.
//
// Usage: node probe-6723-optionpicker-spacing.js <wsPort> <baseUrl> <email> <password> <outDir> <tag> <route>...
const fs = require('fs');
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass, outDir, tag, ...routes] = process.argv.slice(2);

const MEASURE = `(() => {
  const vis = e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
  const px = n => Math.round(n * 10) / 10;
  const sibling = (el, dir) => {
    let s = el[dir];
    while (s && !vis(s)) s = s[dir];
    return s;
  };
  const describe = e => e ? (e.tagName.toLowerCase() + (e.className && typeof e.className === 'string' ? '.' + e.className.trim().split(/\\s+/)[0] : '')) : null;
  const rowOf = box => {
    const chips = [...box.querySelectorAll(':scope > .opt-chip')].filter(vis).map(c => c.getBoundingClientRect());
    const gaps = [];
    for (let i = 1; i < chips.length; i++)
      if (Math.abs(chips[i].top - chips[i - 1].top) < 4) gaps.push(px(chips[i].left - chips[i - 1].right));
    const cs = getComputedStyle(box);
    return { cls: box.className, display: cs.display, gap: cs.gap, chips: chips.length, chipGaps: [...new Set(gaps)] };
  };
  const out = [];
  for (const f of document.querySelectorAll('.op-field')) {
    if (!vis(f)) continue;
    const r = f.getBoundingClientRect();
    const box = f.querySelector('.op-inline, .opt-inline');
    const mode = box ? 'Inline' : f.querySelector('.op-sheet-trigger') ? 'Sheet' : f.querySelector('.op-static') ? 'Static' : '?';
    const prev = sibling(f, 'previousElementSibling');
    const next = sibling(f, 'nextElementSibling');
    out.push({
      label: (f.querySelector('.op-label')?.textContent || '(no label)').trim(),
      mode,
      parent: describe(f.parentElement),
      above: prev ? px(r.top - prev.getBoundingClientRect().bottom) + ' to ' + describe(prev) : 'first child',
      below: next ? px(next.getBoundingClientRect().top - r.bottom) + ' to ' + describe(next) : 'last child',
      row: box ? rowOf(box) : null,
    });
  }
  const control = [...document.querySelectorAll('.opt-inline')].filter(b => !b.closest('.op-field') && vis(b)).map(rowOf);
  return JSON.stringify({ fields: out, control });
})()`;

async function main() {
  const { send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  if (email) {
    await nav(send, base + '/me/feed');
    await sleep(1500);
    await fillAndSubmitLogin(send, email, pass);
    await sleep(2000);
  }

  for (const route of routes) {
    for (const [w, h, mobile] of [[390, 844, true], [1440, 900, false]]) {
      await setDeviceMetrics(send, w, h, { mobile, deviceScaleFactor: mobile ? 2 : 1 });
      await nav(send, base + route);
      await sleep(3000);
      const m = JSON.parse(await evaluate(send, MEASURE));
      const name = `${outDir}/6723-${tag}-${route.replace(/[^a-z0-9]+/gi, '_').replace(/^_|_$/g, '')}-${w}.png`;
      // A viewport shot centred on the first picker, not a full-page stitch: the subject is the field
      // and its neighbours, and a tall public page fails the stitch at 1440 (flowos-ops#1092).
      await evaluate(send, `document.querySelector('.op-field')?.scrollIntoView({ block: 'center', behavior: 'instant' })`);
      await sleep(400);
      fs.writeFileSync(name, Buffer.from((await send('Page.captureScreenshot', { format: 'png' })).data, 'base64'));
      console.log(`\n== ${route} @${w}  → ${name}`);
      if (!m.fields.length) console.log('   NO .op-field rendered on this route');
      for (const f of m.fields)
        console.log(`   [${f.mode}] «${f.label}» in ${f.parent} | above: ${f.above} | below: ${f.below}` +
          (f.row ? ` | row: class="${f.row.cls}" display=${f.row.display} gap=${f.row.gap} chips=${f.row.chips} chipGaps=${JSON.stringify(f.row.chipGaps)}` : ''));
      for (const c of m.control)
        console.log(`   (control, not OptionPicker) class="${c.cls}" display=${c.display} gap=${c.gap} chips=${c.chips} chipGaps=${JSON.stringify(c.chipGaps)}`);
    }
  }
  process.exit(0);
}

main().catch(e => { console.error(e); process.exit(1); });
