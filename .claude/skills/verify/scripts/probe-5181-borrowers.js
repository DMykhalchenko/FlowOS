// probe-5181-borrowers.js — one-off verification for #5181: four components that borrowed CSS classes
// from another component's scoped .razor.css now carry their own. Each surface is REACHED (real CDP mouse
// clicks where a click is the route), then getComputedStyle proves the rules APPLY (not merely that the
// class exists), with a positive half (real content rendered) in the same run.
//   OrderDetail   .ord-*  — host feed, group=orders, click the order row
//   WaitlistDetail .wld-* — host feed, group=waitlist, click the waitlist row
//   PlatformContentPublicPage — /p/<actor>/pages/<slug> (image block + 4-item gallery block)
//   FlowParticipants — /admin/schedule/new, expand «Учасники», add a participant
// Fixtures (local dev DB only): a Pro trial on demo-s7, one Pending order + line items, one Queued
// waitlist entry, one published platform page with Image+Gallery blocks (see .tmp/seed5181*.sql).
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme, sleep } = require('./_cdp');

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://host.containers.internal:5000';
const outDir = process.argv[4] || '.tmp/shots5181';
const pageUrl = process.argv[5] || '/p/iana-iurchyshyna/pages/probe-5181';
fs.mkdirSync(outDir, { recursive: true });

const fail = m => { throw new Error(m); };
const shot = async (send, name) => {
  const s = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(s.data, 'base64'));
};
const cs = (send, sel, props, nth = 0) => evaluate(send, `JSON.stringify((() => {
  const el = document.querySelectorAll(${JSON.stringify(sel)})[${nth}];
  if (!el) return null;
  const c = getComputedStyle(el); const o = {};
  for (const p of ${JSON.stringify(props)}) o[p] = c.getPropertyValue(p);
  o._w = el.getBoundingClientRect().width;
  return o; })())`).then(JSON.parse);
// A passkey-enrolment nudge («Не зараз») can float over the feed after repeated sign-ins and swallow
// real clicks at that point; dismiss it with a real click when present.
const dismissNudge = async send => {
  const has = await evaluate(send, `(() => { const b = [...document.querySelectorAll('button')].find(x => x.textContent.trim() === 'Не зараз'); if (b) b.setAttribute('data-probe-nudge', '1'); return !!b; })()`);
  if (has) { await clickSelector(send, '[data-probe-nudge]'); await sleep(600); }
};
const count = (send, sel) => evaluate(send, `document.querySelectorAll(${JSON.stringify(sel)}).length`);

async function detailShell(send, vp, tag, group, rowSel, p, expectText) {
  await nav(send, `${base}/me/feed?group=${group}`, 3500);
  await dismissNudge(send);
  if (!await clickSelector(send, rowSel)) fail(`[${tag}] could not click the ${group} row`);
  await sleep(2200);
  const n = await count(send, `.${p}-shell`);
  if (n !== 1) fail(`[${tag}] .${p}-shell count = ${n} (detail did not open)`);
  const shell = await cs(send, `.${p}-shell`, ['display', 'flex-direction', 'max-width', 'margin-left', 'row-gap']);
  const hero = await cs(send, `.${p}-hero`, ['display', 'flex-direction']);
  const row = await cs(send, `.${p}-row`, ['display', 'align-items', 'padding-top', 'padding-bottom']);
  const title = await cs(send, `.${p}-hero-title`, ['font-size', 'font-weight']);
  const rows = await count(send, `.${p}-row`);
  const text = await evaluate(send, `document.querySelector('.${p}-shell').innerText`);
  console.log(`[${tag}]`, JSON.stringify({ shell, hero, row, title, rows }), '| text:', JSON.stringify(text.slice(0, 120)));
  if (shell.display !== 'flex' || shell['flex-direction'] !== 'column') fail(`[${tag}] shell not flex column: ${JSON.stringify(shell)}`);
  if (vp.w >= 700 && shell['max-width'] !== '560px') fail(`[${tag}] shell max-width ${shell['max-width']}`);
  if (shell['max-width'] !== '560px') fail(`[${tag}] shell max-width ${shell['max-width']} (want 560px)`);
  if (hero.display !== 'flex') fail(`[${tag}] hero display ${hero.display}`);
  if (row.display !== 'flex' || row['padding-top'] !== '13px') fail(`[${tag}] row ${JSON.stringify(row)}`);
  if (parseFloat(title['font-size']) <= 16) fail(`[${tag}] hero title still browser-default-ish: ${title['font-size']}`);
  if (rows < 2) fail(`[${tag}] expected >=2 rows, got ${rows}`);
  if (!expectText.test(text)) fail(`[${tag}] real content missing: ${text}`);
  await shot(send, `5181-${p === 'ord' ? 'orderdetail' : 'waitlistdetail'}-${tag}`);
  console.log(`PASS [${tag}] ${p}-detail`);
}

(async () => {
  const { send } = await connect(port);
  await setup(send, { dom: false });
  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, 's7.host@demo.flowos.ua', 'Demo!S7#2026'));
  await sleep(1500);
  console.log('theme effective:', await (await setTheme(send, base, 'light'))());

  for (const vp of [{ w: 390, h: 844 }, { w: 1440, h: 900 }]) {
    const tag = `light-${vp.w}`;
    await setDeviceMetrics(send, vp.w, vp.h, { mobile: vp.w < 700 });

    await detailShell(send, vp, tag, 'orders', '.fd-item [role="button"]', 'ord', /Probe mat ×2/);
    await detailShell(send, vp, tag, 'waitlist', '.fd-item [role="button"]', 'wld', /Probe Client|№1|1/);

    // Public content page: image + gallery.
    await nav(send, `${base}${pageUrl}`, 3500);
    const wrap = await cs(send, '.pub-content-img-wrap', ['display', 'margin-top', 'margin-bottom']);
    const img = await cs(send, '.pub-content-img', ['display', 'max-width', 'border-radius']);
    const cap = await cs(send, '.pub-content-img-caption', ['font-size', 'text-align']);
    const gal = await cs(send, '.pub-content-gallery', ['display', 'grid-template-columns', 'column-gap']);
    const gimg = await cs(send, '.pub-content-gallery-img', ['display', 'width', 'aspect-ratio', 'object-fit']);
    const gcap = await cs(send, '.pub-content-gallery-caption', ['font-size']);
    const loaded = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.pub-content-img, .pub-content-gallery-img')].map(i => i.complete && i.naturalWidth > 0))`);
    const items = await count(send, '.pub-content-gallery-item');
    const overflowX = await evaluate(send, `document.documentElement.scrollWidth > document.documentElement.clientWidth`);
    const natW = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.pub-content-img, .pub-content-gallery-img')].map(i => i.naturalWidth))`);
    console.log(`[${tag}] public page:`, JSON.stringify({ natW, wrap, img, cap, gal, gimg, gcap, loaded, items, overflowX }));
    if (!wrap || !img || !gal || !gimg) fail(`[${tag}] public page blocks missing`);
    if (items !== 4) fail(`[${tag}] gallery items ${items}`);
    if (img.display !== 'block') fail(`[${tag}] .pub-content-img display ${img.display}`);
    if (gal.display !== 'grid') fail(`[${tag}] gallery display ${gal.display}`);
    const tracks = gal['grid-template-columns'].trim().split(/\s+/).length;
    console.log(`[${tag}] gallery tracks: ${tracks}`);
    if (vp.w === 390 && tracks !== 2) fail(`[${tag}] gallery tracks ${tracks}, want 2 at 390px`);
    if (gimg.display !== 'block') fail(`[${tag}] gallery img display ${gimg.display}`);
    if (JSON.parse(loaded).some(x => !x)) fail(`[${tag}] an image did not load (assertion would measure a broken image)`);
    if (overflowX) fail(`[${tag}] horizontal page scroll`);
    await shot(send, `5181-contentpage-${tag}`);
    console.log(`PASS [${tag}] public content page`);

    // FlowParticipants on the create-slot page.
    await nav(send, `${base}/admin/schedule/new`, 3500);
    const reach = async sel => { await evaluate(send, `document.querySelector(${JSON.stringify(sel)})?.scrollIntoView({block:'center'})`); await sleep(400); return clickSelector(send, sel); };
    await dismissNudge(send); await clickSelector(send, '[data-cc-reject]'); await sleep(500);
    if (!await reach('.fac-head')) fail(`[${tag}] no accordion header`);
    await sleep(900);
    if (!await reach('.fp-add')) fail(`[${tag}] no .fp-add after expanding the accordion`);
    await sleep(1500);
    if (!await reach('.fac-body .flow-search-row button')) fail(`[${tag}] no picker Search button`);
    await sleep(2000);
    await evaluate(send, `(() => { const b = [...document.querySelectorAll('.fac-body button')].find(x => x.textContent.trim() === 'Вибрати'); if (b) b.setAttribute('data-probe-pick', '1'); })()`);
    if (!await reach('[data-probe-pick]')) fail(`[${tag}] no «Вибрати» button in the picker results`);
    await sleep(1500);
    const rows = await count(send, '.fp-row');
    const fpRoot = await evaluate(send, `JSON.stringify((() => { const r = document.querySelector('.fp-row')?.parentElement; return r ? { tag: r.tagName, cls: r.className, kids: [...r.children].map(c => c.className.split(' ')[0]) } : null; })())`);
    const fpRow = await cs(send, '.fp-row', ['display', 'align-items', 'gap', 'padding-top']);
    const fpAv = await cs(send, '.fp-av', ['display', 'width', 'height', 'border-radius']);
    const fpName = await cs(send, '.fp-name', ['font-weight', 'font-size']);
    const fpAdd = await cs(send, '.fp-add', ['display', 'align-items']);
    const fpText = await evaluate(send, `document.querySelector('.fp-row')?.innerText`);
    console.log(`[${tag}] participants:`, JSON.stringify({ rows, fpRoot, fpRow, fpAv, fpName, fpAdd, fpText }));
    if (rows !== 1) fail(`[${tag}] expected 1 .fp-row after picking, got ${rows}`);
    if (JSON.parse(fpRoot).cls !== '') fail(`[${tag}] FlowParticipants root still carries a class: ${fpRoot}`);
    if (fpRow.display !== 'flex' || fpRow['padding-top'] === '0px') fail(`[${tag}] .fp-row not styled: ${JSON.stringify(fpRow)}`);
    if (fpAv.display === 'inline' ) fail(`[${tag}] .fp-av not styled: ${JSON.stringify(fpAv)}`);
    if (!/Probe Client/.test(fpText)) fail(`[${tag}] participant name missing: ${fpText}`);
    await evaluate(send, `document.querySelector('.fp-row').scrollIntoView({block:'center'})`);
    await sleep(500);
    await shot(send, `5181-flowparticipants-${tag}`);
    console.log(`PASS [${tag}] FlowParticipants`);
  }
  console.log('ALL PASS');
  process.exit(0);
})().catch(e => { console.error('FAIL:', e.message); process.exit(1); });
