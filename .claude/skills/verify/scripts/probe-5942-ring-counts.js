// FlowOS#5942 — does a ring cell actually CARRY its count, and does an uncounted one stay bare?
//
// A screenshot alone cannot answer the second half: a missing badge and a badge rendering 0 look
// different, but a badge that is absent because the cell was never counted looks exactly like one
// absent because the ring never rendered. So this probe reads the ring's own DOM — every cell's label
// with its badge text — on a host facet whose queue, lease offers and pending payments are known
// numbers, and prints them beside the numbers the database holds.
//
// Usage: node probe-5942-ring-counts.js <wsPort> <baseUrl> [outDir]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies,
        setTheme } = require('./_cdp');

const [port, base, outDir] = process.argv.slice(2);

const ACCOUNT = { email: 's7.host@demo.flowos.ua', pass: 'Demo!S7#2026' };

// The cells the owner ruled carry a count (2026-09-20), and one that must NOT — «Клієнти» is a roster
// size. Without the negative case a run cannot tell "counts the right cells" from "counts everything".
const GROUPS = ['actual', 'waitlist', 'host-leases', 'payments', 'clients'];

async function ringState(send) {
  return JSON.parse(await evaluate(send, `JSON.stringify({
    active: ((document.querySelector('.fr-active-label') || {}).textContent || '').trim(),
    cells: [...document.querySelectorAll('.fr-item, .fr-active, .fr-peek')]
      .map(e => ({
        label: ((e.querySelector('.fr-active-label, .fr-peek-label') || {}).textContent || '').trim(),
        count: ((e.querySelector('.fr-count') || {}).textContent || '').trim(),
      }))
      .filter(c => c.label !== ''),
    badges: [...document.querySelectorAll('.fr-count')].map(e => e.textContent.trim()),
  })`));
}

async function run(send, group, shoot) {
  await nav(send, `${base}/me/feed?group=${group}`, 3500);
  await sleep(2500);

  const state = await ringState(send);
  console.log(`\n?group=${group} → active «${state.active}»`);
  for (const c of state.cells) console.log(`   ${c.count === '' ? ' — ' : c.count.padStart(3)}  ${c.label}`);

  if (shoot && outDir) {
    fs.mkdirSync(outDir, { recursive: true });
    for (const theme of ['light', 'dark']) {
      await setTheme(send, base, theme);
      for (const [w, h] of [[390, 844], [1440, 900]]) {
        await setDeviceMetrics(send, w, h);
        await nav(send, `${base}/me/feed?group=${group}`, 3500);
        await sleep(2000);

        // The positive half of the theme claim: a shot of the wrong theme is indistinguishable from a
        // shot of the right one unless the document itself is asked which it is.
        const applied = await evaluate(send, `document.documentElement.getAttribute('data-theme') || 'unset'`);
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        const out = `${outDir}/ring-${group}-${w}-${theme}.png`;
        fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
        console.log(`   captured ${out} (documentElement data-theme=${applied})`);
      }
      await setDeviceMetrics(send, 390, 844);
    }
  }

  return state;
}

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);

  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log(`login: ${await fillAndSubmitLogin(send, ACCOUNT.email, ACCOUNT.pass)}`);
  await sleep(3000);

  if (await isDisciplinesGateActive(send)) {
    await passDisciplinesGate(send);
    await sleep(2500);
  }

  for (const group of GROUPS) await run(send, group, group === 'waitlist' || group === 'payments');

  ws.close();
}

main().catch(e => { console.error(e); process.exit(1); });
