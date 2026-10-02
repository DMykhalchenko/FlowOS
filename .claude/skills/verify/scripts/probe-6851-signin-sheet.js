// #6851 — the sign-in «інші способи» sheet: its dock key becomes «Закрити» while it is up, and it closes by
// that key, by Escape and by the scrim. Positive control: the sheet must be open before each close.
const { connect, setup, nav, evaluate, clickSelector, setDeviceMetrics } = require('./_cdp.js');
const [port, base, width, outDir] = [Number(process.argv[2] || 9222), process.argv[3], Number(process.argv[4] || 390), process.argv[5] || '.tmp'];
const sleep = ms => new Promise(r => setTimeout(r, ms));
(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, width, 900);
  await nav(send, `${base}/account/sign-in`, 2500);
  if (await evaluate(send, "!!document.querySelector('[data-cc-accept-all]')")) { await clickSelector(send, '[data-cc-accept-all]'); await sleep(400); }
  let failures = 0;
  const check = (n, ok, d = '') => { console.log(`${ok ? 'PASS' : 'FAIL'} ${n} ${d}`); if (!ok) failures++; };
  const open = () => evaluate(send, "!!document.querySelector('.auth-sheet')");
  const key = () => evaluate(send, "(() => { const b = document.querySelector('.auth-dock .adk:not(.adk-confirm)'); return b ? b.textContent.trim() : null; })()");
  const openSheet = async () => { await clickSelector(send, '.adk:not(.adk-confirm)'); await sleep(900); };

  check('closed at start (control)', !(await open()), `key=${await key()}`);
  await openSheet();
  check('opens', await open());
  check('dock key reads «Закрити» while open', /Закрити/.test(await key() || ''), `key=${await key()}`);
  await send('Page.captureScreenshot', { format: 'png' }).then(r => require('fs').writeFileSync(`${outDir}/signin-sheet-${width}.png`, Buffer.from(r.data, 'base64')));
  await clickSelector(send, '.adk:not(.adk-confirm)'); await sleep(700);
  check('dock «Закрити» closes it', !(await open()));
  await openSheet();
  check('reopens (control)', await open());
  await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  await sleep(700);
  check('Escape closes it', !(await open()), `active=${await evaluate(send, 'document.activeElement && document.activeElement.className')}`);
  await openSheet();
  check('reopens again (control)', await open());
  // The scrim is full-screen, so its CENTRE sits under the sheet — tap the strip above the sheet instead.
  const sheetTop = await evaluate(send, "document.querySelector('.auth-sheet').getBoundingClientRect().top");
  const y = Math.max(10, Math.floor(sheetTop / 2));
  console.log('scrim tap at y=' + y + ', hit:', await evaluate(send, `document.elementFromPoint(${Math.floor(width / 2)}, ${y})?.className`));
  for (const type of ['mousePressed', 'mouseReleased']) await send('Input.dispatchMouseEvent', { type, x: Math.floor(width / 2), y, button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1 });
  await sleep(700);
  check('scrim closes it', !(await open()));
  console.log(failures ? `✗ ${failures} failed` : '✓ all passed');
  process.exit(failures ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
