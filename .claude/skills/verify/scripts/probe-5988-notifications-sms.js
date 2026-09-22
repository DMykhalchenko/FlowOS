// probe-5988-notifications-sms.js — confirms the SMS section (below the fold on the failures list)
// actually renders real data, and captures a viewport screenshot after scrolling to it (avoids the
// captureBeyondViewport reliability limit on a tall page — SKILL.md gate 5).
//
// Usage: node probe-5988-notifications-sms.js <wsPort> <baseUrl> <email> <password> <outDir>
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, evaluate, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

async function main() {
  const [, , wsPort, base, email, pass, outDir] = process.argv;
  const { ws, send } = await connect(Number(wsPort));
  try {
    await setup(send);
    await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false });
    await nav(send, `${base}/account/sign-in`);
    await fillAndSubmitLogin(send, email, pass);
    await passDisciplinesGate(send).catch(() => {});
    await nav(send, `${base}/platform/notifications`, 2500);

    const smsText = await evaluate(send, `
      (() => {
        const groups = [...document.querySelectorAll('.nf-group')];
        const sms = groups.find(g => g.textContent.trim() === 'SMS');
        if (!sms) return 'NO_SMS_GROUP';
        let n = sms.nextElementSibling; const parts = [];
        while (n && !n.classList.contains('nf-group')) { parts.push(n.outerHTML); n = n.nextElementSibling; }
        return parts.join('\\n');
      })()
    `);
    console.log('--- SMS section HTML ---');
    console.log(smsText);

    // Scroll the SMS heading into view, then screenshot the viewport only.
    await evaluate(send, `
      (() => {
        const groups = [...document.querySelectorAll('.nf-group')];
        const sms = groups.find(g => g.textContent.trim() === 'SMS');
        if (sms) sms.scrollIntoView({block:'start'});
      })()
    `);
    await new Promise(r => setTimeout(r, 300));
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    const outPath = path.join(outDir, 'live-platform-notifications-sms-section.png');
    fs.writeFileSync(outPath, Buffer.from(shot.data, 'base64'));
    console.log('captured', outPath);
  } finally {
    ws.close();
  }
}

main().catch(e => { console.error(e); process.exit(1); });
