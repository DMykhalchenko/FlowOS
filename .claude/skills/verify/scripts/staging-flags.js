// SPDX-License-Identifier: Apache-2.0
// staging-flags.js — the Release flags staging runs with, as env vars for the local dev server, #10121.
//
// The local server starts with every `Release.*` flag OFF; staging runs appsettings.Staging.json -> Release
// (owner rule 2026-10-18: everything behind a flag is on at staging). Measuring the flag-off path made
// /me/account look like a list page and filed a defect that was not one (#10083). So:
//
//   node scripts/staging-flags.js                    # prints Release__Area__Name=true, one per line
//   env $(node .claude/skills/verify/scripts/staging-flags.js) dotnet run --no-build --project src/Web/FlowOS.Web
//   node scripts/staging-flags.js --stand            # prints VerificationStand__Enabled/__Secret for a LOCAL server (below)
//   node scripts/staging-flags.js --check <pid>      # proves the RUNNING process has them: exit 1 unless all are set
//
// Keys that start with `//` are the file's comments, not flags, and are skipped. `--check` reads
// /proc/<pid>/environ, so it answers about the process, not about the shell that launched it.
const fs = require('fs');
const path = require('path');

const file = path.join(__dirname, '..', '..', '..', '..', 'src', 'Web', 'FlowOS.Web', 'appsettings.Staging.json');

function flags() {
  const out = [];
  const walk = (o, p) => {
    for (const [k, v] of Object.entries(o)) {
      if (k.startsWith('//')) continue;
      if (v !== null && typeof v === 'object') walk(v, p + k + '__');
      else if (v === true) out.push(`Release__${p}${k}`);
    }
  };
  walk(JSON.parse(fs.readFileSync(file, 'utf8')).Release ?? {}, '');
  return out;
}

// --stand: a local server with the verification stand on lets scripts/tooling/stand-session.ps1 sign in as a seeded
// account with NO password (and so no lockout after three wrong ones, #10121). The secret is a throwaway for this
// machine's dev endpoint only, made once in ~/.flowos/stand-secret-local (mode 600); stand-session reads it from
// FLOWOS_STAND_SECRET: export FLOWOS_STAND_SECRET=$(cat ~/.flowos/stand-secret-local). Use it inside `env $(...)`.
if (process.argv.includes('--stand')) {
  const os = require('os'), f = path.join(os.homedir(), '.flowos', 'stand-secret-local');
  if (!fs.existsSync(f)) { fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, require('crypto').randomBytes(32).toString('hex'), { mode: 0o600 }); }
  console.log(`VerificationStand__Enabled=true\nVerificationStand__Secret=${fs.readFileSync(f, 'utf8').trim()}`);
  process.exit(0);
}

const all = flags();
const ci = process.argv.indexOf('--check');
if (ci < 0) { console.log(all.map(f => `${f}=true`).join('\n')); process.exit(0); }

const pid = process.argv[ci + 1];
if (!/^\d+$/.test(pid ?? '')) { console.error('usage: staging-flags.js --check <pid>'); process.exit(2); }
const env = fs.readFileSync(`/proc/${pid}/environ`, 'utf8').split('\0');
const set = new Set(env.filter(e => e.endsWith('=true')).map(e => e.slice(0, -5)));
const missing = all.filter(f => !set.has(f));
// A control: a flag name that cannot exist must read as missing, or this check cannot say no.
const control = !set.has('Release__No__SuchFlag');
console.log(`${all.length - missing.length}/${all.length} staging Release flags are set on pid ${pid}${control ? '' : ' (CONTROL FAILED)'}`);
for (const m of missing) console.log(`MISSING ${m}`);
process.exit(missing.length || !control ? 1 : 0);
