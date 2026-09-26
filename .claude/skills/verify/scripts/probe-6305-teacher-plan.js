// probe-6305-teacher-plan.js — live-drive the teacher route of the learning-path editor (#6305, DEC-146):
// sign in as a Teacher, open /practitioner/learning-paths/new, type a title, add one step, pick a lesson
// from the lesson picker (which must list the teacher's OWN published pages), save, and print where the
// page landed. The owner/tenant of the row that save wrote is then read from the database by the caller.
//
// Usage: node probe-6305-teacher-plan.js <cdp-port> <base-url> <teacherEmail> <password> <title> <lessonTitle>
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, title, lessonTitle] = process.argv;

async function realClick(send, x, y) {
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await sleep(80);
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

async function clickWhere(send, predicateJs) {
  const c = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll('button, a')].filter(b => b.offsetParent !== null).find(${predicateJs});
    if (!el) return '';
    el.scrollIntoView({block: 'center', inline: 'center'});
    const r = el.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2, text: el.textContent.trim()});
  })()`);
  if (!c) return null;
  await sleep(150);
  const { x, y, text } = JSON.parse(c);
  await realClick(send, x, y);
  return text;
}

const byText = re => `b => ${re}.test(b.textContent)`;

async function fillInput(send, name, value) {
  return evaluate(send, `(() => {
    const input = document.querySelector('input[name="${name}"]');
    if (!input) return 'NO_INPUT';
    const setter = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
    setter.call(input, ${JSON.stringify(value)});
    input.dispatchEvent(new Event('input', {bubbles:true}));
    input.dispatchEvent(new Event('change', {bubbles:true}));
    return 'OK';
  })()`);
}

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  require('fs').writeFileSync(`.tmp/lp6305-${name}.png`, Buffer.from(r.data, 'base64'));
}

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);
  await passDisciplinesGate(send);

  await nav(send, `${base}/practitioner/learning-paths/new`);
  await sleep(1500);
  console.log('cookie-consent accept tap:', await clickWhere(send, byText('/Прийняти всі/')));
  await sleep(400);
  await shot(send, '1-new');
  console.log('forbidden shown:', await evaluate(send, `document.body.innerText.includes('Увійдіть як викладач')`));

  console.log('title fill:', await fillInput(send, 'lp-title', title));
  await sleep(300);
  console.log('add-step tap:', await clickWhere(send, byText('/Додати крок/')));
  await sleep(600);
  console.log('step title fill:', await fillInput(send, 'lpe-step-title-0', 'Перший крок'));
  await sleep(300);

  // One published page → the picker renders as a static fact with «Змінити»; promote it to see chips.
  const promote = await clickWhere(send, `b => b.classList.contains('op-static-link')`);
  console.log('picker promote tap:', promote);
  await sleep(500);
  const chips = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.lpe-step-lesson .opt-chip')].map(c => c.textContent.trim()))`);
  console.log('picker chips:', chips);
  console.log('lesson chip tap:', await clickWhere(send, `b => b.classList.contains('opt-chip') && b.textContent.includes(${JSON.stringify(lessonTitle)})`));
  await sleep(500);
  await shot(send, '2-filled');

  console.log('save tap:', await clickWhere(send, `b => b.textContent.trim() === 'Зберегти'`));
  await sleep(2500);
  await shot(send, '3-after-save');
  console.log('landed at:', await evaluate(send, `location.pathname`));
  console.log('inline message:', await evaluate(send, `(document.querySelector('.flow-inline-message')||{}).textContent || ''`));
  console.log('error/reconnect overlay:', await evaluate(send, `!!document.querySelector('.components-reconnect-modal.components-reconnect-show, .blazor-error-boundary')`));
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
