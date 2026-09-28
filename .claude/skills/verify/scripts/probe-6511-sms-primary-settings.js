// probe-6511-sms-primary-settings.js — DEC-152/#6511 live verification: SMS leads the phone-verification
// row in Settings > Безпека, Telegram is the muted fallback beneath it.
const fs = require('fs');
const { connect, setup, nav, evaluate, setDeviceMetrics, fillAndSubmitLogin, captureFullPage } = require('./_cdp.js');

async function shoot(send, w, h, path) {
  const b64 = await captureFullPage(send, w, h);
  fs.writeFileSync(path, Buffer.from(b64, 'base64'));
}

async function main() {
  const port = Number(process.argv[2] || 9222);
  const base = process.argv[3] || 'http://host.containers.internal:5000';
  const outDir = process.argv[4] || '.tmp';
  const email = process.argv[5] || 'dev-owner@flowos.local';
  const pass = process.argv[6] || 'DevOwner!2026';

  const { ws, send } = await connect(port);
  try {
    await setup(send);
    await setDeviceMetrics(send, 390, 844);
    await nav(send, `${base}/account/sign-in`);
    await fillAndSubmitLogin(send, email, pass);

    await nav(send, `${base}/me/settings?active=security`);
    await new Promise(r => setTimeout(r, 600));

    const rows = await evaluate(send, `
      Array.from(document.querySelectorAll('.sec-phone-verify')).map(p => ({
        muted: p.classList.contains('flow-muted'),
        text: p.textContent.trim(),
        buttonText: p.querySelector('button.sec-edit')?.textContent?.trim() || null,
      }))
    `);
    console.log('Phone verify rows:', JSON.stringify(rows, null, 2));

    if (rows.length < 1) throw new Error('No .sec-phone-verify rows rendered — check platform bot config');
    const primary = rows.find(r => !r.muted);
    const fallback = rows.find(r => r.muted);

    if (!primary) throw new Error('No primary (non-muted) row found');
    if (!primary.buttonText || !primary.buttonText.includes('SMS'))
      throw new Error(`Primary row button should read SMS, got: ${primary.buttonText}`);

    if (fallback) {
      if (!fallback.buttonText || !fallback.buttonText.includes('Telegram'))
        throw new Error(`Fallback row button should read Telegram, got: ${fallback.buttonText}`);
    } else {
      console.log('(No fallback row — phone may already be confirmed/read-only on this account.)');
    }

    await shoot(send, 390, 844, `${outDir}/live-6511-settings-security-390.png`);

    console.log('PASS — primary row is SMS, fallback row (if present) is Telegram.');
  } finally {
    ws.close();
  }
}

main().catch(err => { console.error('FAIL:', err.message); process.exit(1); });
