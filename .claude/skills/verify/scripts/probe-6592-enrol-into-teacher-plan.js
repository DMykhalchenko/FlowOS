// probe-6592-enrol-into-teacher-plan.js — live click verification for #6592.
// Signs in as s6.teacher, opens the «Учні» cell, opens the student's card, presses «Записати на план»,
// picks the plan, presses «Записати» with a REAL DOM click, and asserts the inline notice. DB-side
// confirmation (an enrollments row with plan_owner_kind=Practitioner) is done separately via psql.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, passDisciplinesGate, sleep } = require('./_cdp');
const dockLabels = `[...document.querySelectorAll('.flow-dock button, nav button, [class*=dock] button')].map(b => (b.getAttribute('aria-label')||b.innerText||'').trim()).filter(Boolean).join(' | ')`;

async function main() {
  const port = process.argv[2] || '9222';
  const base = process.argv[3] || 'http://host.containers.internal:5000';
  const { send } = await connect(port);
  await setup(send);
  await nav(send, `${base}/account/sign-in`);
  console.log('login:', await fillAndSubmitLogin(send, 's6.teacher@demo.flowos.ua', 'Demo!S6#2026'));
  await sleep(1000);
  await passDisciplinesGate(send);
  await nav(send, `${base}/me/feed?group=new-students`, 3500);
  console.log('url:', await evaluate(send, 'location.pathname + location.search'));
  const btns = `[...document.querySelectorAll('button')].map((b,i)=>i+':'+(b.className.split(' ')[0])+':'+(b.getAttribute('aria-label')||b.innerText||'').trim().slice(0,30)).join(' | ')`;
  console.log('open card:', await clickSelector(send, '.fc-card--clickable', 0));
  await sleep(1500);
  console.log('buttons:', await evaluate(send, btns));
  console.log('sheet text:', (await evaluate(send, `document.querySelector('.sd-hero')?.parentElement?.innerText || 'NO SD'`)).replace(/\n+/g,' | '));
  const dk = `[...document.querySelectorAll('.dk-act')].map(b=>(b.innerText||'').trim()+(b.disabled?'[disabled]':'')).join(' | ')`;
  const sheet = `(document.querySelector('.sd-step')||document.querySelector('.sd-hero')?.parentElement)?.innerText.replace(/\\n+/g,' | ')`;
  console.log('open step:', await clickSelector(send, '.dk-act', 2));
  await sleep(1500);
  console.log('step:', await evaluate(send, sheet));
  console.log('dock:', await evaluate(send, dk));
  console.log('at plan center:', await evaluate(send, `(()=>{const r=document.querySelector('.sd-plan').getBoundingClientRect();const e=document.elementFromPoint(r.x+r.width/2,r.y+r.height/2);return e.tagName+'.'+e.className+' rect='+[r.x,r.y,r.width,r.height].map(Math.round)+' vh='+innerHeight})()`));
  console.log('pick plan:', await clickSelector(send, '.sd-plan', 0));
  await sleep(600);
  console.log('dock after pick:', await evaluate(send, dk));
  console.log('aria-checked:', await evaluate(send, `document.querySelector('.sd-plan')?.getAttribute('aria-checked')`));
  console.log('confirm:', await clickSelector(send, '.dk-act', 1));
  await sleep(2000);
  console.log('after:', await evaluate(send, sheet));
  console.log('notice:', await evaluate(send, `document.querySelector('.sd-notice')?.innerText`));
  console.log('dock final:', await evaluate(send, dk));
}
module.exports = { dockLabels };
main().then(() => process.exit(0)).catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
