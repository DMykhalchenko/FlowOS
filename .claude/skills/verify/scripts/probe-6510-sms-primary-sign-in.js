// probe-6510-sms-primary-sign-in.js — DEC-152/#6510 live verification: SMS leads /account/sign-in,
// Telegram is reachable from the "Other ways" sheet, and Enter/the lit key agree.
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, setDeviceMetrics, captureFullPage } = require('./_cdp.js');

async function shoot(send, w, h, path) {
  const b64 = await captureFullPage(send, w, h);
  fs.writeFileSync(path, Buffer.from(b64, 'base64'));
}

async function main() {
  const port = Number(process.argv[2] || 9222);
  const base = process.argv[3] || 'http://host.containers.internal:5000';
  const outDir = process.argv[4] || '.tmp';

  const { ws, send } = await connect(port);
  try {
    await setup(send);
    await setDeviceMetrics(send, 390, 844);
    await nav(send, `${base}/account/sign-in`);

    const formAction = await evaluate(send, `document.querySelector('form#af')?.getAttribute('action')`);
    const confirmLabel = await evaluate(send, `document.querySelector('.adk-confirm span')?.textContent?.trim()`);
    const authAltPresent = await evaluate(send, `!!document.querySelector('.auth-alt')`);

    console.log('FormAction:', formAction);
    console.log('ConfirmLabel:', confirmLabel);
    console.log('auth-alt still present (must be false):', authAltPresent);

    if (authAltPresent) throw new Error('.auth-alt should no longer exist');

    // This dev server has no TurboSMS credential configured (matches every stand in DEC-122's own
    // history — DEC-152 ruling 2's SYMMETRIC FALLBACK is therefore the live case here, not the
    // SMS-primary case). Assert whichever branch is actually live is internally consistent, and open
    // the sheet to check the Telegram-row-omitted-when-redundant rule for that same branch.
    const smsPrimary = formAction === '/account/sign-in/phone';
    const telegramPrimary = formAction === '/account/telegram-signin/start';
    if (!smsPrimary && !telegramPrimary) throw new Error(`Unexpected form action: ${formAction}`);
    if (smsPrimary && confirmLabel !== 'SMS') throw new Error(`SMS primary but label is '${confirmLabel}'`);
    if (telegramPrimary && confirmLabel !== 'Telegram') throw new Error(`Telegram primary but label is '${confirmLabel}'`);
    console.log(smsPrimary ? 'Live case: SMS PRIMARY (SMS configured).' : 'Live case: TELEGRAM FALLBACK (SMS not configured — DEC-152 ruling 2).');

    await shoot(send, 390, 844, `${outDir}/live-6510-signin-${smsPrimary ? 'sms-primary' : 'telegram-fallback'}-390.png`);

    // Open the "Other ways" sheet — locale-independent selector (the live browser defaults to uk,
    // where the label reads "Інші способи" rather than the EN unit-test fixture's "Other ways").
    await clickSelector(send, `.auth-dock .adk:not(.adk-confirm)`);
    await new Promise(r => setTimeout(r, 400));

    const telegramRow = await evaluate(send, `
      Array.from(document.querySelectorAll('.auth-sheet button.auth-prov'))
        .find(b => b.getAttribute('formaction') === '/account/telegram-signin/start')
        ?.textContent?.trim() || null
    `);
    console.log('Telegram sheet row text:', telegramRow);
    if (smsPrimary && (!telegramRow || !telegramRow.includes('Telegram')))
      throw new Error('Telegram sheet row not found while SMS is primary — it should be offered');
    if (telegramPrimary && telegramRow)
      throw new Error('Telegram sheet row present while Telegram is ALREADY primary — should be omitted as redundant');

    await shoot(send, 390, 844, `${outDir}/live-6510-signin-sheet-${smsPrimary ? 'sms-primary' : 'telegram-fallback'}-390.png`);

    console.log('PASS — primary/fallback branch consistent, sheet row correctly present/omitted, .auth-alt gone.');
  } finally {
    ws.close();
  }
}

main().catch(err => { console.error('FAIL:', err.message); process.exit(1); });
