// SPDX-License-Identifier: Apache-2.0
//
// #7258 — the #7242 probe with the page as an argument: what one open booking widget (/embed/s/{slug}) costs
// the web process live and retained, beside the sign-in page measured the same way in the same run.
// Opens N anonymous circuits (tabs on /account/sign-in), then takes the network away from each BEFORE
// closing it, so the server learns of the drop by keep-alive timeout and RETAINS the circuit (a clean tab
// close ends it at once and would measure nothing). RSS of the web process is sampled live → retained →
// evicted. A lower bound: the sign-in page holds far less component state than /me/feed.
// Control: N=0 shows the sampling noise on its own.
//
// usage: node probe-7258-widget-circuit-memory.js <cdpPort> <base> <webPid> [N=30] [page=/embed/s/demo-plans]
const http = require('http');
const fs = require('fs');
const WS = require('ws');
const sleep = ms => new Promise(r => setTimeout(r, ms));
const [PORT = 9222, BASE, PID, N_ARG, PAGE = '/embed/s/demo-plans'] = process.argv.slice(2);
const N = Number(N_ARG ?? 30);
const rssMb = () => Number(/VmRSS:\s+(\d+)/.exec(fs.readFileSync(`/proc/${PID}/status`, 'utf8'))[1]) / 1024;
const get = (p, m = 'GET') => new Promise((res, rej) => http.request({ host: '127.0.0.1', port: PORT, path: p, method: m },
  r => { let d = ''; r.on('data', c => d += c); r.on('end', () => res(d)); }).on('error', rej).end());
const mem = {};
const sample = (k) => { mem[k] = rssMb(); console.log(`${k.padEnd(28)} ${mem[k].toFixed(1)} MB`); };

(async () => {
  sample('baseline');
  const tabs = [];
  for (let i = 0; i < N; i++) {
    const t = JSON.parse(await get(`/json/new?${encodeURIComponent(BASE + PAGE)}`, 'PUT'));
    tabs.push(t);
    await sleep(250);
  }
  await sleep(6000);
  sample(`${N} live circuits`);
  const socks = [];
  for (const t of tabs) {
    const ws = new WS(t.webSocketDebuggerUrl, { perMessageDeflate: false });
    await new Promise(r => ws.on('open', r));
    ws.send(JSON.stringify({ id: 1, method: 'Network.enable' }));
    ws.send(JSON.stringify({ id: 2, method: 'Network.emulateNetworkConditions',
      params: { offline: true, latency: 0, downloadThroughput: -1, uploadThroughput: -1 } }));
    socks.push(ws);
  }
  await sleep(3000);
  for (const t of tabs) await get(`/json/close/${t.id}`);
  socks.forEach(s => s.close());
  const t0 = Date.now();
  for (const at of [40, 90, 150, 210, 300]) {
    await sleep(Math.max(0, at * 1000 - (Date.now() - t0)));
    sample(`+${at}s after close`);
  }
  console.log(`\nretained delta (+90s − baseline): ${(mem['+90s after close'] - mem.baseline).toFixed(1)} MB for ${N} circuits`);
  process.exit(0);
})().catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
