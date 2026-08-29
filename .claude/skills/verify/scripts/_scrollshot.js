const http = require('http');
const WebSocket = require('ws');
function get(u){return new Promise((res,rej)=>http.get(u,r=>{let d='';r.on('data',c=>d+=c);r.on('end',()=>res(JSON.parse(d)));}).on('error',rej));}
(async()=>{
  const targets = await get('http://localhost:9224/json');
  const page = targets.find(t=>t.type==='page' && t.url.includes('/me/feed')) || targets.find(t=>t.type==='page');
  const ws = new WebSocket(page.webSocketDebuggerUrl, {perMessageDeflate:false});
  let id=0; const pend={};
  const send=(m,p={})=>new Promise(r=>{const i=++id;pend[i]=r;ws.send(JSON.stringify({id:i,method:m,params:p}));});
  await new Promise(r=>ws.on('open',r));
  ws.on('message',d=>{const m=JSON.parse(d);if(m.id&&pend[m.id]){pend[m.id](m.result);delete pend[m.id];}});
  await send('Runtime.enable'); await send('Page.enable');
  // scroll the feed scroller down
  await send('Runtime.evaluate',{expression:`(function(){var s=document.querySelector('main.flow-content')||document.scrollingElement;s.scrollTop=400;s.dispatchEvent(new Event('scroll'));return s.scrollTop;})()`});
  await new Promise(r=>setTimeout(r,600));
  const shot = await send('Page.captureScreenshot',{format:'png'});
  require('fs').writeFileSync('.tmp/feed-scrolled.png', Buffer.from(shot.data,'base64'));
  console.log('captured scrolled');
  ws.close();
})().catch(e=>{console.error(e.message);process.exit(1)});
