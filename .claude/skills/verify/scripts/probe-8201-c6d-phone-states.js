// SPDX-License-Identifier: Apache-2.0
// #8201 C6d — the phone month's Empty / Loading / Error (boards CalendarMonthEmpty / -Loading / -Error), Release.Calendar.PhoneBoards ON, 390px.
// The EMPTY state is the real one (pages forward to a month with no classes, REAL clicks on the page's own controls). Loading and Error cannot be forced from the browser (the failure is
// server-side), so their markup is INJECTED into the real shell to measure the real stylesheet against the boards' values; the states themselves are pinned by component tests.
// Usage: node probe-8201-c6d-phone-states.js <wsPort> <baseUrl> <email> <password> <outDir>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp');
const [port, base, email, pass, outDir] = process.argv.slice(2);

const styleOf = (sel) => `JSON.stringify((() => { const el = document.querySelector(${JSON.stringify(sel)}); if (!el) return null; const c = getComputedStyle(el); const r = el.getBoundingClientRect();
  return { fs: c.fontSize, fw: c.fontWeight, ff: c.fontFamily.split(',')[0], color: c.color, bg: c.backgroundColor, pad: c.padding, h: Math.round(r.height), w: Math.round(r.width), br: c.borderRadius, bd: c.border, mt: c.marginTop, gap: c.gap }; })())`;

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}.png`, Buffer.from(r.data, 'base64')); console.log('captured', n); };

  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await setTheme(send, base, 'light');

  await nav(send, base + '/calendar'); await sleep(4000);
  console.log('shell phone     ', await evaluate(send, `!!document.querySelector('.fcal-shell--phone')`));
  console.log('loaded: states  ', await evaluate(send, `document.querySelectorAll('.fcal-pstate, .fcal-pstate-skel').length`), '(0 expected while the month has classes)');
  await shot('c6d-month-loaded');

  // Page forward (the phone header hides the arrows; the handler is the page's own) until a month holds no class.
  let found = false;
  for (let i = 0; i < 12 && !found; i++) {
    await evaluate(send, `document.querySelectorAll('.fcal-nav-btn')[1]?.click()`); await sleep(1500);
    found = await evaluate(send, `!!document.querySelector('.fcal-pstate')`);
  }
  console.log('empty month     ', found);
  if (found) {
    await shot('c6d-month-empty');
    console.log('title text      ', await evaluate(send, `document.querySelector('.fcal-pstate-title').textContent.trim()`));
    console.log('block           ', await evaluate(send, styleOf('.fcal-pstate')), '  board: padding 22px 20px 0');
    console.log('title           ', await evaluate(send, styleOf('.fcal-pstate-title')), '  board: 22px / 600 Cormorant');
    console.log('hint            ', await evaluate(send, styleOf('.fcal-pstate-sub')), '  board: 14px, mt 4, rgb(84,75,63)');
    console.log('buttons         ', await evaluate(send, `JSON.stringify([...document.querySelectorAll('.fcal-pstate-btn')].map(b => { const c = getComputedStyle(b); return { t: b.textContent.trim(), h: Math.round(b.getBoundingClientRect().height), br: c.borderRadius, fs: c.fontSize, fw: c.fontWeight, color: c.color, bg: c.backgroundColor, bd: c.border }; }))`), '  board: 36px, r18, 13px, 600 / 700 take');
    console.log('grid kept       ', await evaluate(send, `document.querySelectorAll('.fcal-cell').length`), 'cells,', await evaluate(send, `document.querySelectorAll('.fcal-dot').length`), 'dots');
  }

  // Loading and Error: the markup the razor renders, injected into the real shell so the real stylesheet draws it.
  // Component CSS is scoped (Blazor isolation): an injected element matches the stylesheet only if it carries the component's b-xxxx attribute, on itself and on every descendant.
  await evaluate(send, `window.scope = (root) => { const attr = [...document.querySelector('.fcal-grid').attributes].find(a => a.name.startsWith('b-'))?.name; if (!attr) return; root.setAttribute(attr, ''); root.querySelectorAll('*').forEach(e => e.setAttribute(attr, '')); }`);
  await evaluate(send, `(() => { const at = document.querySelector('.fcal-pstate') || document.querySelector('.fcal-grid'); document.querySelectorAll('.fcal-pstate, .fcal-pstate-skel').forEach(e => e.remove());
    const sk = document.createElement('div'); sk.className = 'fcal-pstate-skel'; sk.setAttribute('aria-busy', 'true'); sk.id = 'probe-skel';
    sk.innerHTML = '<div class="fcal-pstate-skel-row"><span class="fcal-pstate-bar fcal-pstate-bar--time"></span><span class="fcal-pstate-bar fcal-pstate-bar--title"></span></div>'.repeat(6);
    document.querySelector('.fcal-grid').after(sk); scope(sk); })()`);
  await sleep(300);
  console.log('skeleton rows   ', await evaluate(send, `document.querySelectorAll('#probe-skel .fcal-pstate-skel-row').length`));
  console.log('skeleton block  ', await evaluate(send, styleOf('#probe-skel')), '  board: padding 18px 20px 0, gap 14');
  console.log('skeleton row    ', await evaluate(send, styleOf('#probe-skel .fcal-pstate-skel-row')), '  board: min-height 40, gap 14');
  console.log('bars            ', await evaluate(send, styleOf('#probe-skel .fcal-pstate-bar--time')), await evaluate(send, styleOf('#probe-skel .fcal-pstate-bar--title')), '  board: 12px high, r6, 48px / 60%');
  await shot('c6d-month-loading-injected');

  await evaluate(send, `(() => { document.getElementById('probe-skel')?.remove();
    const er = document.createElement('div'); er.className = 'fcal-pstate'; er.setAttribute('role', 'alert'); er.id = 'probe-err';
    er.innerHTML = '<div class="fcal-pstate-title">Не вдалося завантажити календар</div><div class="fcal-pstate-sub">Перевірте зʼєднання і спробуйте ще раз.</div><div class="fcal-pstate-actions"><button type="button" class="fcal-pstate-btn fcal-pstate-btn--take">Спробувати ще</button></div>';
    document.querySelector('.fcal-grid').after(er); scope(er); })()`);
  await sleep(300);
  await shot('c6d-month-error-injected');

  ws.close(); process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
