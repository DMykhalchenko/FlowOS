// #2583 — CLAIM: the role you chose is still your role after a FULL PAGE LOAD.
//
// This is the one check a screenshot cannot make. ActiveFacetState is Scoped, and in Blazor Server one
// scope is one CIRCUIT, so the bug is invisible in any single rendering of the page: the switcher works,
// the label updates, the shot looks perfect — and then the circuit dies and the teacher is a student
// again. Only a RELOAD, in a live browser against a live database, can tell the two apart.
//
// Usage: node role-persistence.js 9222 http://localhost:5000 <email> '<password>'
const WS = require('ws');
const http = require('http');

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://localhost:5000';
const email = process.argv[4];
const pass = process.argv[5];

function httpGet(path) {
  return new Promise((res, rej) => {
    http.get({ host: '127.0.0.1', port, path }, r => {
      let d = ''; r.on('data', c => d += c); r.on('end', () => res(d));
    }).on('error', rej);
  });
}
const connect = url => new Promise((res, rej) => {
  const ws = new WS(url); ws.on('open', () => res(ws)); ws.on('error', rej);
});

(async () => {
  let list = JSON.parse(await httpGet('/json/list'));
  let page = list.find(t => t.type === 'page');
  const ws = await connect(page.webSocketDebuggerUrl);

  let idc = 0; const pend = new Map();
  ws.on('message', m => {
    const msg = JSON.parse(m);
    if (msg.id && pend.has(msg.id)) { pend.get(msg.id)(msg.result); pend.delete(msg.id); }
  });
  const send = (method, params = {}) => new Promise(r => { const id = ++idc; pend.set(id, r); ws.send(JSON.stringify({ id, method, params })); });
  const sleep = ms => new Promise(r => setTimeout(r, ms));

  await send('Page.enable');
  await send('Runtime.enable');
  await send('Network.clearBrowserCookies');

  const nav = async url => { await send('Page.navigate', { url }); await sleep(3000); };
  const evalJs = async expr => (await send('Runtime.evaluate', { expression: expr, returnByValue: true }))?.result?.value;

  // A trusted click — Blazor Server ignores a JS el.click() that carries no trusted event.
  async function click(selector, nth = 0) {
    const v = await evalJs(`(() => {
      const els = [...document.querySelectorAll(${JSON.stringify(selector)})].filter(e => e.offsetParent !== null);
      const el = els[${nth}]; if (!el) return '';
      const b = el.getBoundingClientRect();
      return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
    })()`);
    if (!v) return false;
    const { x, y } = JSON.parse(v);
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
    await sleep(2500);
    return true;
  }

  const roleLabel = () => evalJs(`(document.querySelector('.rfm-current')||{}).textContent?.trim() || '(none)'`);

  await nav(base + '/me/feed');
  await evalJs(`(() => {
    const e = document.querySelector('input[name="Email"]'), p = document.querySelector('input[name="Password"]');
    if (!e || !p) return 'no-form';
    const set = (el,v) => { el.value = v; el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); };
    set(e, ${JSON.stringify(email)}); set(p, ${JSON.stringify(pass)});
    const b = document.querySelector('button.adk-confirm'); if (b) b.click(); else e.closest('form').submit();
    return 'submitted';
  })()`);
  await sleep(4000);

  const before = await roleLabel();
  console.log(`role label after login          : ${before}`);

  // Switch to another facet, in settings (page-canon §5a — the only switcher lives there).
  // The settings groups are a RING: advance it (structurally, via the next-peek key) until the role
  // group is the active one. Selected by class, never by the localized label, so this survives a
  // translation change — the disciplines-gate lesson in cdpshot.js.
  await nav(base + '/me/settings');
  const ROLE_ROW = '.active-role-rows .as-row, .active-role-rows .assist-row, .active-role-rows [role="button"], .active-role-rows button';

  const rowsVisible = () => evalJs(`[...document.querySelectorAll(${JSON.stringify(ROLE_ROW)})].filter(e=>e.offsetParent!==null).length`);

  for (let i = 0; i < 8 && !(await rowsVisible()); i++) {
    if (!await click('.fr-next')) break;
  }

  const rows = await rowsVisible();
  console.log(`switchable role rows on screen  : ${rows}`);
  if (!rows) {
    console.log('INCONCLUSIVE — could not reach the role switch. Cannot test the claim.');
    process.exit(2);
  }

  await click(ROLE_ROW, 0);
  const afterSwitch = await roleLabel();
  console.log(`role label right after switch   : ${afterSwitch}`);

  // THE CLAIM. A full page load — a brand-new circuit, a brand-new ActiveFacetState.
  await nav(base + '/me/feed');
  await sleep(1500);
  const afterReload = await roleLabel();
  console.log(`role label AFTER FULL RELOAD    : ${afterReload}`);

  const pass_ = afterReload === afterSwitch && afterReload !== '(none)';
  console.log(pass_
    ? `\nPASS — the role survived the reload (${afterReload}). A fresh circuit is no longer a fresh person.`
    : `\nFAIL — chose "${afterSwitch}", came back as "${afterReload}". The choice did not survive the circuit.`);
  process.exit(pass_ ? 0 : 1);
})();
