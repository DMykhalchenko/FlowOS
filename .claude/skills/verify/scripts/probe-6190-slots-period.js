// #6190 — one-off DoD probe: a real click on the "Сьогодні" segment inside the `slots` («Заняття»)
// feed cell must actually narrow the list, not just render the control. Screenshot alone proves the
// control exists; this proves the handler fires against the live rendered rows.
const fs = require('fs');
const { connect, setup, nav, sleep, fillAndSubmitLogin, clickSelector, evaluate } = require('./_cdp');

const [port, base, email, pass, outDir] = process.argv.slice(2);

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await nav(send, `${base}/account/sign-in`);
  await fillAndSubmitLogin(send, email, pass);
  await nav(send, `${base}/me/feed?group=slots`);
  await sleep(1500);

  const segCount = await evaluate(send, `document.querySelectorAll('.ftb .seg-item').length`);
  console.log('period segments present:', segCount);

  const before = await evaluate(send, `document.querySelectorAll('.fd-item').length`);
  console.log('rows before (Усе):', before);

  await clickSelector(send, '.ftb .seg-item', 0); // "Сьогодні" is segment 0
  await sleep(800);

  const after = await evaluate(send, `document.querySelectorAll('.fd-item').length`);
  console.log('rows after clicking Сьогодні:', after);

  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/probe-6190-slots-today.png`, Buffer.from(shot.data, 'base64'));
  console.log('captured', `${outDir}/probe-6190-slots-today.png`);
})().catch(e => { console.error(e); process.exit(1); });
