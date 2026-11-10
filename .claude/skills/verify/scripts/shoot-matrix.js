// SPDX-License-Identifier: Apache-2.0
// One command, one route (or several), BOTH widths (390 / 1440) × BOTH themes — prints the PNG paths (#10040).
// Usage: node shoot-matrix.js <wsPort> <baseUrl> <outDir> <auth> <route1> [route2 ...]
//   <auth> = --cookie=name=value  (a session handed in by the operator — nothing typed into the script)
//          | --login=<email>:<password>  (the local seed stand account, SKILL.md → "Login credentials")
//          | --public  (anonymous visitor)
//   Repeat --cookie= for more than one cookie. Works against local and staging alike; for staging use
//   --cookie= (never put a real account's password on a command line).
// It wraps cdpshot.js, so every shot carries its theme and innerWidth assertions; a run that cannot
// confirm 390 or 1440 aborts and prints no path for it. Files land in <outDir>/390x844/ and <outDir>/1440x900/
// as live-<route>-<theme>.png — attach with: flowos pr attach <N> <paths...> --caption "390/1440, light/dark".
const { spawnSync } = require('child_process');
const http = require('http');
const path = require('path');

const VIEWPORTS = ['390x844', '1440x900'];
const THEMES = ['light', 'dark'];

const [port, base, outDir, auth, ...routes] = process.argv.slice(2);
if (!port || !base || !outDir || !auth || routes.length === 0) {
  console.error('Usage: node shoot-matrix.js <wsPort> <baseUrl> <outDir> <--cookie=n=v ...|--login=email:pass|--public> <route> [route ...]');
  process.exit(1);
}
const authArgs = process.argv.slice(2).filter(a => a.startsWith('--cookie=') || a.startsWith('--login=') || a === '--public');
const routeArgs = routes.filter(r => !authArgs.includes(r));
const login = authArgs.find(a => a.startsWith('--login='));
const [email, pass] = login ? [login.slice(8, login.indexOf(':')), login.slice(login.indexOf(':') + 1)] : ['', ''];
const passthrough = authArgs.filter(a => !a.startsWith('--login='));

// The container starts with no page target and a shot closes its own, so seed one before every run.
function seedTarget() {
  return new Promise(resolve => {
    const req = http.request({ host: '127.0.0.1', port, method: 'PUT', path: '/json/new?about:blank' }, res => { res.resume(); res.on('end', resolve); });
    req.on('error', resolve);
    req.end();
  });
}

(async () => {
  const shots = [];
  let failed = false;
  for (const vp of VIEWPORTS) {
    for (const theme of THEMES) {
      await seedTarget();
      const dir = path.join(outDir, vp);
      const r = spawnSync('node', [path.join(__dirname, 'cdpshot.js'), port, base, email, pass, dir, vp, `--theme=${theme}`, ...passthrough, ...routeArgs], { encoding: 'utf8' });
      for (const line of (r.stdout || '').split('\n'))
        if (line.startsWith('captured ')) shots.push(line.slice('captured '.length));
      if (r.status !== 0) {
        failed = true;
        console.error(`FAILED ${vp} ${theme}: ${(r.stderr || r.stdout || '').trim().split('\n').pop()}`);
      }
    }
  }
  console.log(shots.join('\n'));
  process.exit(failed ? 1 : 0);
})();
