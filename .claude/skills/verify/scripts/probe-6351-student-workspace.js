// One-off probe for #6351 — the Student workspace: one upcoming row per teacher, no drawn heading, no
// lit «зараз» line under every row, and the five tiles in the owner's order (4 + 1 on a phone, one line from 600px). Measured from the
// DOM (not a screenshot), then a screenshot per viewport/theme, then a real click on an upcoming row.
// Usage: node probe-6351-student-workspace.js <port> <base> <email> <pass> <outDir> <WxH> <light|dark> [click]
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector, sleep } = require('./_cdp.js');

async function main() {
  const [port, base, email, pass, outDir, size, theme, click] = process.argv.slice(2);
  const [w, h] = size.split('x').map(Number);
  const { ws, send } = await connect(+port);
  try {
    await setup(send);
    await setDeviceMetrics(send, w, h);
    await setTheme(send, base, theme);
    await nav(send, `${base}/account/sign-in`);
    console.log('login', await fillAndSubmitLogin(send, email, pass));
    await nav(send, `${base}/me/workspace`, 5000);
    // A label measured in the fallback font is not the label a user reads — wait for the web font.
    await evaluate(send, 'document.fonts.ready.then(() => 1)');
    await sleep(500);
    const m = JSON.parse(await evaluate(send, `JSON.stringify((() => {
      const r = el => { const b = el.getBoundingClientRect(); return { left: Math.round(b.left), right: Math.round(b.right), top: Math.round(b.top), width: Math.round(b.width) }; };
      const up = document.querySelector('.ws-up');
      const rows = [...document.querySelectorAll('.ws-up .fc-card')];
      const tiles = [...document.querySelectorAll('.ws-row a.ws-tile')];
      const tops = [...new Set(tiles.map(t => Math.round(t.getBoundingClientRect().top)))];
      const ebAfter = rows.map(c => getComputedStyle(c, '::after'));
      return {
        url: location.pathname,
        theme: document.documentElement.getAttribute('data-theme'),
        viewport: innerWidth, docOverflowX: document.documentElement.scrollWidth > document.documentElement.clientWidth,
        shellClass: document.querySelector('.ws-shell')?.className,
        up: up ? { ...r(up), ariaLabel: up.getAttribute('aria-label'), drawnHeadings: up.querySelectorAll('p:not(.ws-up-empty),h1,h2,h3').length, empty: !!up.querySelector('.ws-up-empty') } : null,
        upcoming: rows.map((c, i) => ({ teacher: c.querySelector('.fc-title, .fc-essence')?.textContent?.trim(), text: c.innerText.replace(/\\s+/g, ' ').slice(0, 90), focus: c.classList.contains('fc-focus'), lineH: ebAfter[i].height, lineBg: ebAfter[i].backgroundImage !== 'none' ? 'gradient' : ebAfter[i].backgroundColor })),
        grid: document.querySelector('.ws-grid') ? r(document.querySelector('.ws-grid')) : null,
        tileLines: tops.length,
        tiles: tiles.map(t => ({ label: t.querySelector('.ws-lbl').textContent.trim(), ...r(t), sq: Math.round(t.querySelector('.ws-sq').getBoundingClientRect().width), labelLines: Math.round(t.querySelector('.ws-lbl').getBoundingClientRect().height / parseFloat(getComputedStyle(t.querySelector('.ws-lbl')).lineHeight)), truncated: t.querySelector('.ws-lbl').scrollHeight > t.querySelector('.ws-lbl').clientHeight + 1 || t.querySelector('.ws-lbl').scrollWidth > t.querySelector('.ws-lbl').clientWidth })),
      };
    })())`));
    console.log(JSON.stringify(m, null, 1));
    // The consent sheet is bottom-anchored and sits on top of the grid on a first visit — dismiss it.
    if (await clickSelector(send, '[data-cc-reject]')) await sleep(800);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    const file = path.join(outDir, `ws-6351-${w}-${theme}.png`);
    fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
    console.log('shot', file);
    if (click) {
      const ok = await clickSelector(send, '.ws-up .fc-card--clickable', 0);
      await sleep(2500);
      console.log('click', ok, 'landed', await evaluate(send, 'location.pathname'));
    }
  } finally {
    ws.close();
  }
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
