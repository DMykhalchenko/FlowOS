// #6693 — landing follow-up: primary label has no «— безкоштовно», the glass secondaries are visible in
// dark, and the public header carries a language switcher (EN | UA) and a theme toggle. Shoots 390px and
// 1440px in both themes and asserts on the LIVE page; every absence carries its positive half.
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const outDir = process.argv[4] || '.tmp/6693';

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { send, ws } = await connect(port);
  await setup(send, {});
  const out = [];
  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    for (const [w, h] of [[390, 844], [1440, 900]]) {
      await setDeviceMetrics(send, w, h);
      await nav(send, base + '/', 2500);
      const facts = JSON.parse(await evaluate(send, `(() => {
        const rgb = s => (s.match(/[\\d.]+/g) || []).map(Number);
        const lum = ([r,g,b]) => { const f = c => { c/=255; return c<=.03928?c/12.92:Math.pow((c+.055)/1.055,2.4); }; return .2126*f(r)+.7152*f(g)+.0722*f(b); };
        const cr = (a,b) => { const x = lum(a), y = lum(b); return (Math.max(x,y)+.05)/(Math.min(x,y)+.05); };
        const paper = rgb(getComputedStyle(document.body).backgroundColor);
        const glass = [...document.querySelectorAll('.lp-hero .lp-btn-glass')].map(a => {
          const bg = rgb(getComputedStyle(a).backgroundColor), al = bg[3] ?? 1;
          const comp = [0,1,2].map(i => Math.round(bg[i]*al + paper[i]*(1-al)));
          return { text: a.textContent.trim(), fillVsPaper: +cr(comp, paper).toFixed(2), labelVsFill: +cr(rgb(getComputedStyle(a).color), comp).toFixed(2) };
        });
        const nav = document.querySelector('header.lp-nav');
        const inner = nav.querySelector('.lp-nav-inner');
        return JSON.stringify({
          theme: document.documentElement.getAttribute('data-theme'),
          primary: document.querySelector('.lp-hero .lp-btn-fill')?.textContent.trim(),
          suffixLeft: document.body.textContent.includes('Почати викладати — безкоштовно'),
          glass,
          langOpts: [...nav.querySelectorAll('button.flow-lang-opt')].map(b => b.textContent.trim()),
          themeToggle: !!nav.querySelector('button[data-theme-toggle]'),
          navScrollW: inner.scrollWidth, navClientW: inner.clientWidth, docScrollW: document.documentElement.scrollWidth, vw: innerWidth,
        });
      })()`));
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(`${outDir}/landing-${theme}-${w}.png`, Buffer.from(shot.data, 'base64'));
      out.push({ w, theme, ...facts });
    }
  }
  // the toggle WORKS: real click flips <html data-theme>, and the choice persists across a reload
  await setDeviceMetrics(send, 1440, 900);
  await nav(send, base + '/', 2000);
  const before = await evaluate(send, `document.documentElement.getAttribute('data-theme')`);
  await evaluate(send, `document.querySelector('header.lp-nav button[data-theme-toggle]').click()`);
  await new Promise(r => setTimeout(r, 500));
  const after = await evaluate(send, `document.documentElement.getAttribute('data-theme')`);
  await nav(send, base + '/', 2000);
  const reloaded = await evaluate(send, `document.documentElement.getAttribute('data-theme')`);
  console.log(JSON.stringify(out, null, 1));
  console.log('toggle', { before, after, reloaded });
  ws.close();
})().catch(e => { console.error(e); process.exit(1); });
