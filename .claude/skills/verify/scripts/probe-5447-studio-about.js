// FlowOS#5447 — does what a studio types about itself actually reach its public front door?
//
// A screenshot cannot answer this. The region renders from `Tenant.About`, and the two failures worth
// catching are both invisible in a picture: the settings row binding without saving (this tab commits on
// change, so a two-way bind would update the field and persist nothing), and the public page reading a
// value the admin surface never wrote. So this probe TYPES the text on the settings tab, reloads, then
// reads the anonymous public page — and finally clears it and checks the region is gone.
//
// Usage: node probe-5447-studio-about.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, clearCookies,
        fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate } = require('./_cdp');

const [port, base] = process.argv.slice(2);

const HOST = { email: 's7.host@demo.flowos.ua', pass: 'Demo!S7#2026' };
const SLUG = 'demo-s7';
const TEXT = 'Простір для щоденної практики: два зали, ранкові та вечірні класи.';

// The settings tab commits a row on the change that leaves it, so a real `change` event is what saves —
// a value assignment alone would prove nothing about the save path.
const typeAbout = (value) => `
  (() => {
    const el = document.querySelector('textarea[name="studio-about"]');
    if (!el) return 'no-field';
    const setter = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value').set;
    setter.call(el, ${JSON.stringify(value)});
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
    return 'typed';
  })()`;

async function publicAbout(send) {
  await nav(send, `${base}/s/${SLUG}`, 3000);
  await sleep(1200);
  return {
    // The positive half of every absence claim below: the page itself rendered.
    cta: await evaluate(send, `!!document.querySelector('a.sh-cta')`),
    region: await evaluate(send, `document.querySelectorAll('.sh-about').length`),
    text: await evaluate(send, `(document.querySelector('.sh-about') || {}).textContent || ''`),
    // Reading order is the claim, not just presence.
    beforeSchedule: await evaluate(send,
      `(() => { const m = document.documentElement.innerHTML;
                const a = m.indexOf('sh-about'), s = m.indexOf('sh-cta');
                return a > 0 && s > 0 && s < a; })()`),
  };
}

(async () => {
  const { ws, send } = await connect(port);
  await setup(send);

  // 1) Anonymous, before anything is written: the region must not exist at all.
  await clearCookies(send);
  const before = await publicAbout(send);
  console.log(`BEFORE  cta=${before.cta}  .sh-about=${before.region}`);

  // 2) The host writes it on the settings tab.
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log(`login: ${await fillAndSubmitLogin(send, HOST.email, HOST.pass)}`);
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) { await passDisciplinesGate(send); await sleep(2500); }

  await nav(send, `${base}/admin/settings`, 4000);
  await sleep(2500);
  console.log(`field present: ${await evaluate(send, `!!document.querySelector('textarea[name="studio-about"]')`)}`);
  console.log(`type: ${await evaluate(send, typeAbout(TEXT))}`);
  await sleep(2500);

  // Reload the settings tab: a value that only lives in the circuit does not survive this.
  await nav(send, `${base}/admin/settings`, 4000);
  await sleep(2500);
  const persisted = await evaluate(send, `(document.querySelector('textarea[name="studio-about"]') || {}).value || ''`);
  console.log(`persisted in settings: ${JSON.stringify(persisted)}`);

  // 3) Anonymous again — the visitor's own view.
  await clearCookies(send);
  const after = await publicAbout(send);
  console.log(`AFTER   cta=${after.cta}  .sh-about=${after.region}  beforeSchedule=${after.beforeSchedule}`);
  console.log(`AFTER   text: ${JSON.stringify(after.text.trim())}`);

  // 4) Clearing it removes the region rather than leaving an empty one. `--keep` stops before this,
  // so a screenshot run can leave the text in place.
  if (process.argv.includes('--keep')) {
    console.log('\n--keep: leaving the About in place, skipping the clear half');
    ws.close();
    process.exit(0);
  }

  await nav(send, `${base}/account/sign-in`, 2500);
  await fillAndSubmitLogin(send, HOST.email, HOST.pass);
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) { await passDisciplinesGate(send); await sleep(2500); }
  await nav(send, `${base}/admin/settings`, 4000);
  await sleep(2500);
  console.log(`clear: ${await evaluate(send, typeAbout('   '))}`);
  await sleep(2500);
  await clearCookies(send);
  const cleared = await publicAbout(send);
  console.log(`CLEARED cta=${cleared.cta}  .sh-about=${cleared.region}`);

  const pass = before.region === 0 && after.region === 1 && after.text.includes('щоденної практики')
    && after.beforeSchedule && persisted.includes('щоденної практики') && cleared.region === 0 && cleared.cta;
  console.log(`\n#5447 ${pass ? 'PASS' : 'FAIL'}`);
  ws.close();
  process.exit(pass ? 0 : 2);
})();
