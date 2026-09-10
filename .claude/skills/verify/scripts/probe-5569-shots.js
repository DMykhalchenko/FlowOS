// #5569 — the four screenshots the frontend-ux self-review asks for: the booking step's pay-timing
// options at 390px and 1440px, in both themes. The surface itself is unchanged (#2494's body step);
// what this shows is WHICH options it offers under the studio's policy, which is the change.
//
// Usage: node probe-5569-shots.js <wsPort> <baseUrl> <email> <password> <slotId> [outDir]
const fs = require('fs');
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp');

const [port, base, email, pass, slotId, outDir = '.tmp'] = process.argv.slice(2);

async function clickText(send, selector, re) {
  const box = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll(${JSON.stringify(selector)})].find(e => ${re}.test(e.textContent.trim()));
    if (!el) return '';
    const r = el.getBoundingClientRect();
    return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 });
  })()`);
  if (!box) return false;
  const { x, y } = JSON.parse(box);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
}

async function main() {
  const { send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(2000);
  await clickText(send, 'button', '/Прийняти всі|Accept all/i');
  await sleep(800);

  for (const theme of ['light', 'dark']) {
    // Theme is reset by navigation, so it is re-applied inside the loop rather than once up front.
    await setTheme(send, base, theme);
    for (const [w, h, mobile] of [[390, 844, true], [1440, 900, false]]) {
      await setDeviceMetrics(send, w, h, { mobile });
      await nav(send, `${base}/me/event/${slotId}`);
      await sleep(2500);
      await setTheme(send, base, theme);
      await sleep(400);
      if (!await clickText(send, '.dk-act', '/Записатися|Book/i'))
        throw new Error(`no «Записатися» key at ${w}px/${theme} — already booked on this slot?`);
      await sleep(1800);

      const options = await evaluate(send,
        `JSON.stringify([...document.querySelectorAll('.ev-step .ev-opt')].map(b => b.textContent.trim()))`);
      if (!JSON.parse(options || '[]').length)
        throw new Error(`the step rendered no options at ${w}px/${theme} — nothing to photograph`);

      const { data } = await send('Page.captureScreenshot', { format: 'png' });
      const name = `${outDir}/live-5569-step-${w}-${theme}.png`;
      fs.writeFileSync(name, Buffer.from(data, 'base64'));
      console.log(`${name}  options=${options}`);
    }
  }
}

main().catch(e => { console.error('SHOTS FAILED:', e.message); process.exit(1); });
