// Probe for #6187 — measures the actual DOM boxes of the top-bar action cluster (search / bell /
// account) instead of a screenshot's ink pixels, because the icons' own glyph shapes (the magnifier's
// diagonal handle, the bell's notification badge) make a pixel-ink bounding box a bad proxy for the
// button BOX geometry the fix changed. getBoundingClientRect is the ground truth for "are the three
// boxes the same size and evenly spaced."
// Usage: node probe-6187-header-action-cluster.js <wsPort> <baseUrl> <email> <password> <W>x<H>
const { connect, setup, nav, sleep, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, evaluate } = require('./_cdp');

const [port, base, email, pass, vp] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);

  await nav(send, base + '/me/feed');
  await sleep(1500);
  const loginResult = await fillAndSubmitLogin(send, email, pass);
  if (loginResult === 'already-signed-in')
    console.warn(`WARNING: no sign-in door — measuring as whoever the session already is, NOT as ${email}`);
  await sleep(3500);

  if (await isDisciplinesGateActive(send)) {
    const cleared = await passDisciplinesGate(send);
    if (!cleared) console.error('WARNING: disciplines gate did not clear — measurement may be of the gate, not the header.');
  }

  await setDeviceMetrics(send, W, H, { mobile: true });
  await nav(send, base + '/me/feed');
  await sleep(1800);

  const result = await evaluate(send, `JSON.stringify((() => {
    const actions = document.querySelector('.flow-header-actions');
    if (!actions) return { error: 'no .flow-header-actions found' };
    const search = actions.querySelector('.hs-open') || actions.querySelector('button.flow-hact');
    const bell = actions.querySelector('a.flow-hact[href="/me/notifications"]');
    const account = actions.querySelector('.fam-trigger');
    const rect = el => el ? (({ x, y, width, height, right, left }) => ({ x, y, width, height, right, left }))(el.getBoundingClientRect()) : null;
    return {
      search: rect(search),
      bell: rect(bell),
      account: rect(account),
    };
  })())`);

  const data = JSON.parse(result);
  console.log(JSON.stringify(data, null, 2));

  if (data.error) {
    console.error('ERR', data.error);
    process.exit(1);
  }

  const { search, bell, account } = data;
  const dims = { search, bell, account };
  let ok = true;
  for (const [name, r] of Object.entries(dims)) {
    if (!r) { console.error(`ERR ${name} not found`); ok = false; continue; }
    if (Math.round(r.width) !== 44 || Math.round(r.height) !== 44) {
      console.error(`ERR ${name} box is ${r.width}x${r.height}, expected 44x44`);
      ok = false;
    }
  }
  if (ok) {
    const gap1 = bell.left - search.right;
    const gap2 = account.left - bell.right;
    console.log(`gap search→bell: ${gap1.toFixed(2)}px, gap bell→account: ${gap2.toFixed(2)}px`);
    if (Math.abs(gap1 - gap2) > 0.5) {
      console.error(`ERR gaps differ: ${gap1} vs ${gap2}`);
      ok = false;
    } else {
      console.log('OK — all three boxes are 44×44 and evenly spaced');
    }
  }

  ws.close();
  process.exit(ok ? 0 : 1);
}

main().catch(e => { console.error(e); process.exit(1); });
