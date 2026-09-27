// #6388 — the #6382 ruling (B + C) measured live, on the cells that carry the §6a-subview period key.
//   B: the key sits 4px left of the axis (not at the plate edge), draws `filter`, and is lit while narrowed —
//      so the narrowed plate must now DIFFER from the «Усе» plate (#6382 measured them pixel-identical).
//   C: while narrowed and non-empty, the list's first line names the period; its «Усе» restores it.
// Per theme × width: geometry, a pixel diff of the plate (with a same-state recapture as the control that
// must come out 0), the line, and a REAL click on the line's «Усе». Also: the axis is where it is with and
// without the key («Абонементи» → «Видані» vs the timeless «Плани»), and no line under a header search.
const fs = require('fs');
const { connect, setup, setTheme, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, sleep } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const email = process.argv[4];
const secret = process.argv[5];
const out = process.argv[6] || '.tmp/6388';
fs.mkdirSync(out, { recursive: true });

const MEASURE = `(() => {
  const plate = document.querySelector('.ftb');
  if (!plate) return JSON.stringify({ plate: 'NO PLATE' });
  const r = e => { const b = e.getBoundingClientRect(); return [Math.round(b.left), Math.round(b.right)]; };
  const key = plate.querySelector('.ftb-period-key');
  const axis = plate.querySelector('.ftb-axis');
  const line = document.querySelector('.fd-period-line');
  const pb = plate.getBoundingClientRect();
  return JSON.stringify({
    plate: [Math.round(pb.left), Math.round(pb.right)],
    axis: axis ? r(axis) : null,
    axisCentreOffset: axis ? Math.round((axis.getBoundingClientRect().left + axis.getBoundingClientRect().right) / 2 - (pb.left + pb.right) / 2) : null,
    key: key ? { rect: r(key), gap: Math.round(axis.getBoundingClientRect().left - key.getBoundingClientRect().right), lit: key.classList.contains('is-narrowed'), aria: key.getAttribute('aria-label'), expanded: key.getAttribute('aria-expanded') } : null,
    segs: [...plate.querySelectorAll('.seg-item')].map(s => s.textContent.trim()),
    line: line ? line.innerText.replace(/\\s+/g, ' ').trim() : null,
    rows: document.querySelectorAll('.fd-item').length,
    periodEmpty: document.querySelector('.fd-empty-msg')?.textContent.trim() ?? null,
  });
})()`;

async function plateClip(send) {
  const v = await evaluate(send, `(() => { const b = document.querySelector('.ftb').getBoundingClientRect();
    return JSON.stringify({ x: b.left, y: b.top, width: b.width, height: b.height, scale: 1 }); })()`);
  const s = await send('Page.captureScreenshot', { format: 'png', clip: JSON.parse(v) });
  return s.data;
}

// Decodes both PNGs in the page and counts pixels whose RGB differs by more than 8 levels on any channel.
async function diff(send, a, b) {
  const r = await send('Runtime.evaluate', {
    awaitPromise: true, returnByValue: true,
    expression: `(async () => {
      const load = d => new Promise(res => { const i = new Image(); i.onload = () => res(i); i.src = 'data:image/png;base64,' + d; });
      const [x, y] = await Promise.all([load(${JSON.stringify(a)}), load(${JSON.stringify(b)})]);
      if (x.width !== y.width || x.height !== y.height) return 'size ' + x.width + 'x' + x.height + ' vs ' + y.width + 'x' + y.height;
      const px = i => { const c = document.createElement('canvas'); c.width = i.width; c.height = i.height;
        const g = c.getContext('2d'); g.drawImage(i, 0, 0); return g.getImageData(0, 0, i.width, i.height).data; };
      const p = px(x), q = px(y); let n = 0;
      for (let k = 0; k < p.length; k += 4)
        if (Math.abs(p[k] - q[k]) > 8 || Math.abs(p[k + 1] - q[k + 1]) > 8 || Math.abs(p[k + 2] - q[k + 2]) > 8) n++;
      return n;
    })()`,
  });
  return r.result.value;
}

async function shot(send, name) {
  const s = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${out}/${name}.png`, Buffer.from(s.data, 'base64'));
}

async function dismissCookieBanner(send) {
  if (await evaluate(send, "!!document.querySelector('[data-cc-accept-all]')")) {
    await clickSelector(send, '[data-cc-accept-all]');
    await sleep(500);
  }
}

async function narrow(send, index) {
  await clickSelector(send, '.ftb-period-key');
  await sleep(700);
  await clickSelector(send, '.ftb-period .seg-item', index);
  await sleep(1200);
}

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${base}/account/sign-in`, 2500);
  await dismissCookieBanner(send);
  await fillAndSubmitLogin(send, email, secret);

  // Gate 1 — the served stylesheet is this branch's, or nothing below is about the change.
  console.log('build stamp (.ftb-axis in served scoped CSS):', await send('Runtime.evaluate', {
    awaitPromise: true, returnByValue: true,
    expression: "fetch('/FlowOS.Web.styles.css', {cache:'no-store'}).then(r => r.text()).then(t => t.includes('.ftb-axis') && t.includes('.fd-period-line'))",
  }).then(r => r.result.value));

  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    for (const [w, h] of [[390, 844], [1440, 900]]) {
      const tag = `${w}-${theme}`;
      await setDeviceMetrics(send, w, h);

      for (const [cell, url] of [['bookings', 'group=bookings'], ['rozklad', 'group=studio&view=all']]) {
        await nav(send, `${base}/me/feed?${url}`, 4000);
        await dismissCookieBanner(send);
        const rest = await evaluate(send, MEASURE);
        console.log(`[${tag} ${cell}] rest:`, rest);
        if (!JSON.parse(rest).key) { console.log(`[${tag} ${cell}] ✗ no key`); continue; }
        const a1 = await plateClip(send);
        const a2 = await plateClip(send);
        await shot(send, `${tag}-${cell}-1-rest`);

        await narrow(send, 1); // «Тиждень»
        const narrowed = await evaluate(send, MEASURE);
        console.log(`[${tag} ${cell}] narrowed:`, narrowed);
        const b = await plateClip(send);
        console.log(`[${tag} ${cell}] plate diff — control rest/rest: ${await diff(send, a1, a2)} px, rest/narrowed: ${await diff(send, a1, b)} px`);
        await shot(send, `${tag}-${cell}-2-narrowed`);

        if (JSON.parse(narrowed).line) {
          await clickSelector(send, '.fd-period-line-action');
          await sleep(1200);
          console.log(`[${tag} ${cell}] after the line's «Усе» (real click):`, await evaluate(send, MEASURE));
        } else {
          await narrow(send, 2);
          console.log(`[${tag} ${cell}] (no line) restored via key:`, await evaluate(send, MEASURE));
        }
      }

      // The axis must not move when the key comes and goes: «Видані» (key) vs the timeless «Плани» (none).
      await nav(send, `${base}/me/feed?group=memberships`, 4000);
      const issued = await evaluate(send, MEASURE);
      await nav(send, `${base}/me/feed?group=memberships&view=plans`, 4000);
      const plans = await evaluate(send, MEASURE);
      console.log(`[${tag} memberships] issued:`, issued, '\n                     plans: ', plans);
    }
  }

  // Under a header search the period does not apply, so no line — with its positive half in the same run.
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${base}/me/feed?group=studio&view=all`, 4000);
  await narrow(send, 1);
  console.log('[search] narrowed, no query:', await evaluate(send, MEASURE));
  await nav(send, `${base}/me/feed?group=studio&view=all&q=${encodeURIComponent('а')}`, 4000);
  console.log('[search] narrowed, ?q=а:', await evaluate(send, MEASURE));
  await nav(send, `${base}/me/feed?group=studio&view=all`, 4000);
  await narrow(send, 2);
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
