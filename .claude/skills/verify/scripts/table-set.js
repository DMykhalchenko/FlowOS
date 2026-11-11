// SPDX-License-Identifier: Apache-2.0
// table-set.js — change ONE row of the #8226 verification table, with the guard it needs, #10121.
//
//   node .claude/skills/verify/scripts/table-set.js '<route>' [--checker=Name] [--state='…'] [--note='…'] [--apply]
//   node .claude/skills/verify/scripts/table-set.js --list [--group=N]        # rows with checker and state
//
// The table (issue #8226) has no `flowos` verb (flowos-ops#2727 asks for one). Two agents edit it all day, and the
// way it was done — fetch the body, replace a line, PATCH the whole body — overwrites a concurrent edit the moment
// `updated_at` moved between the fetch and the PATCH. This does the same thing with the guard built in:
//   - the row is found by its route cell (`| `<route>` |`); zero or several matches is an error, not a guess;
//   - ONLY that line may differ between the fetched body and the one sent (asserted by diffing line by line);
//   - `updated_at` is re-read right before the PATCH, and a change refuses (nothing is written);
//   - without --apply it prints the row before and after and writes nothing; the PATCH result is re-read and checked.
// Columns, counted from the LEFT: 0 route, 1 boards, 2 group, 3 checker, 4 state, 5 note (later cells, such as the
// menu path, are left alone — counting from the right put the edit on the path column, caught by the dry run).
// --note is PREPENDED to the existing note (a dated line goes first, older notes stay); --state and --checker replace.
const { execFileSync } = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');

const REPO = 'DMykhalchenko/FlowOS', ISSUE = 8226;
const gh = (...a) => execFileSync('gh', a, { encoding: 'utf8', maxBuffer: 64 << 20 });
const flag = n => (process.argv.find(a => a.startsWith(`--${n}=`)) || '').slice(n.length + 3) || undefined;
const has = n => process.argv.includes(`--${n}`);
const updated = () => gh('api', `repos/${REPO}/issues/${ISSUE}`, '--jq', '.updated_at').trim();
const body = () => gh('api', `repos/${REPO}/issues/${ISSUE}`, '--jq', '.body');

// rowCells(line) -> cells split on ` | ` outside the leading pipe, or null when the line is not a table row of routes.
const COL = { route: 0, boards: 1, group: 2, checker: 3, state: 4, note: 5 };
function cells(line) {
  if (!line.startsWith('| `')) return null;
  const p = line.replace(/^\| /, '').replace(/ \|$/, '').split(' | ');
  return p.length >= 6 ? p : null;
}

// edit(line, {checker, state, note}) -> the new line. Pure, so the control below can call it.
function edit(line, o) {
  const p = cells(line);
  if (!p) throw new Error('not a table row');
  if (o.checker !== undefined) p[COL.checker] = o.checker;
  if (o.state !== undefined) p[COL.state] = o.state;
  if (o.note !== undefined) p[COL.note] = `${o.note} · ${p[COL.note]}`;
  return '| ' + p.join(' | ') + ' |';
}

function main() {
  if (has('list')) {
    const g = flag('group');
    let inGroup = !g;
    for (const l of body().split('\n')) {
      const h = /^#{2,4} .*?(\d+)/.exec(l);
      if (g && /^#{2,4} /.test(l)) inGroup = h && h[1] === g;
      const p = inGroup && cells(l);
      if (p) console.log(`${p[0].padEnd(44)} ${p[COL.checker].padEnd(10)} ${p[COL.state].slice(0, 50)}`);
    }
    return;
  }
  const route = process.argv.slice(2).find(a => !a.startsWith('--'));
  if (!route) throw new Error("usage: table-set.js '<route>' [--checker=…] [--state=…] [--note=…] [--apply] | --list");
  const o = { checker: flag('checker'), state: flag('state'), note: flag('note') };
  if (o.checker === undefined && o.state === undefined && o.note === undefined) throw new Error('nothing to change: give --checker, --state or --note');

  // The control: the pure edit must change exactly the cells asked and nothing else.
  const probe = '| `/x` | boards | 3 | Who | old | notes | menu > path |';
  if (edit(probe, { state: 'new' }) !== '| `/x` | boards | 3 | Who | new | notes | menu > path |' || edit(probe, { note: 'N' }) !== '| `/x` | boards | 3 | Who | old | N · notes | menu > path |' || edit(probe, { checker: 'Me' }) !== '| `/x` | boards | 3 | Me | old | notes | menu > path |') throw new Error('control failed: the row editor is wrong');

  const t0 = updated(), lines = body().split('\n');
  const hits = lines.map((l, i) => [l, i]).filter(([l]) => l.startsWith(`| \`${route}\` |`));
  if (hits.length !== 1) throw new Error(`the route «${route}» matches ${hits.length} rows; need exactly 1`);
  const [oldLine, idx] = hits[0], newLine = edit(oldLine, o);
  console.log('BEFORE ' + oldLine.slice(0, 600) + '\nAFTER  ' + newLine.slice(0, 600));
  if (!has('apply')) { console.log('(dry run — nothing written; add --apply)'); return; }

  const next = lines.slice(); next[idx] = newLine;
  const changed = next.reduce((n, l, i) => n + (l !== lines[i] ? 1 : 0), 0);
  if (changed !== 1 || next.length !== lines.length) throw new Error(`refusing: ${changed} lines differ, expected exactly 1`);
  const f = path.join(os.tmpdir(), `table-set-${process.pid}.md`);
  fs.writeFileSync(f, next.join('\n'));
  try {
    const t1 = updated();
    if (t1 !== t0) throw new Error(`refusing: #${ISSUE} changed while this ran (updated_at ${t0} -> ${t1}); nothing written — run again`);
    gh('api', '-X', 'PATCH', `repos/${REPO}/issues/${ISSUE}`, '-F', `body=@${f}`);
  } finally { try { fs.unlinkSync(f); } catch { /* temp file already gone */ } }
  const back = body().split('\n').find(l => l.startsWith(`| \`${route}\` |`));
  if (back !== newLine) throw new Error('written, but the row read back differs from what was sent — check #' + ISSUE);
  console.log('written and read back; updated_at ' + updated());
}
try { main(); } catch (e) { console.error('table-set: ' + e.message); process.exit(1); }
