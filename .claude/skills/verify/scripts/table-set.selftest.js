// SPDX-License-Identifier: Apache-2.0
// table-set.selftest.js — `table-set.js --add` against a fake `gh` (no network, #8226 is never touched), flowos-ops#3184.
// Usage: node table-set.selftest.js        Exit 0 only when every case holds, including the ones that must REFUSE.
const fs = require('fs');
const os = require('os');
const path = require('path');
const { spawnSync } = require('child_process');

const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'table-set-selftest-'));
fs.mkdirSync(path.join(dir, 'bin'));
const file = n => path.join(dir, n);
const reset = () => {
  fs.writeFileSync(file('body.md'), ['# t', '| `/a` | BA | 6 | X | сверяется | na | p |', '| `/b` | BB | 6 | Y | сверяется | nb | p |', 'tail'].join('\n'));
  fs.writeFileSync(file('ts'), 'T0'); fs.rmSync(file('seen'), { force: true });
};
fs.writeFileSync(file('bin/gh'), `#!/usr/bin/env bash
D=$(dirname "$(dirname "$0")")
case "$*" in
  *"-X PATCH"*) for a in "$@"; do case "$a" in body=@*) cp "\${a#body=@}" "$D/body.md";; esac; done; echo T-after > "$D/ts" ;;
  *updated_at*) if [ -n "$FAKE_BUMP" ] && [ -f "$D/seen" ]; then echo T-bumped; else cat "$D/ts"; touch "$D/seen"; fi ;;
  *.body*) cat "$D/body.md" ;;
esac
`, { mode: 0o755 });

const run = (args, env = {}) => spawnSync(process.execPath, [path.join(__dirname, 'table-set.js'), ...args],
  { encoding: 'utf8', env: { ...process.env, PATH: `${file('bin')}${path.delimiter}${process.env.PATH}`, ...env } });
let failed = 0;
const check = (name, ok, detail = '') => { console.log(`${ok ? '  ok ' : 'FAIL '} ${name}${ok ? '' : ' — ' + detail}`); if (!ok) failed++; };
const body = () => fs.readFileSync(file('body.md'), 'utf8').split('\n');
const ADD = ['--add', '/a/{id}', '--after', '/a', '--boards=BA', '--state=сверяется', '--note=n'];

reset();
let r = run(ADD);
check('dry run writes nothing', r.status === 0 && body().length === 4, r.stderr);
r = run([...ADD, '--apply']);
const lines = body();
check('apply adds exactly one line, right after the anchor', r.status === 0 && lines.length === 5 && lines[2].startsWith('| `/a/{id}` | BA | 6 |'), r.stderr + lines.join('|'));
check('the other lines are unchanged', lines[0] === '# t' && lines[1].startsWith('| `/a` |') && lines[3].startsWith('| `/b` |') && lines[4] === 'tail');
r = run([...ADD, '--apply']);
check('a route that already has a row is refused', r.status === 1 && /already has a row/.test(r.stderr), r.stderr);
check('…and nothing was written by the refusal', body().length === 5);

reset();
r = run(['--add', '/b/{id}', '--after', '/b', '--boards=BB', '--state=x', '--apply'], { FAKE_BUMP: '1' });
check('an edit of #8226 by someone else during the run refuses', r.status === 1 && /changed while this ran/.test(r.stderr), r.stderr);
check('…and writes nothing', body().length === 4);

reset();
r = run(['--add', '/z', '--after', '/nope', '--boards=B', '--state=s']);
check('an anchor that matches no row is refused', r.status === 1 && /matches 0 rows/.test(r.stderr), r.stderr);
r = run(['--add', '/z', '--after', '/a', '--state=s']);
check('a missing --boards is refused', r.status === 1 && /needs --boards/.test(r.stderr), r.stderr);

fs.rmSync(dir, { recursive: true, force: true });
console.log(failed ? `${failed} FAILED` : 'all passed');
process.exit(failed ? 1 : 0);
