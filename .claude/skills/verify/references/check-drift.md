# Catching drift in these scripts themselves — `check-drift.js` (#4347)

The selectors and paths `_cdp.js`/`_harness.js`/`claims/*.js`/`cdpshot.js` and `.claude/hooks/*.sh` assert against
are ordinary strings — nothing stops the component or route they name from being renamed or removed
out from under them, silently, the way FlowOS#4104 stranded `passDisciplinesGate`'s `.chips .chip`
selector for weeks before #4346/#4347 found it by hand. `node .claude/skills/verify/scripts/check-drift.js`
statically sweeps every selector/path literal in this folder's `*.js` and the hooks' `*.sh`, and
fails (exit 2) if a selector's class/id token is no longer reachable from the component it names, or
a path no longer exists on disk.

**It is not a whole-repo grep — that was tried and it lies.** A component can be *unwired* (no
longer referenced by anything) without being *deleted*: `DisciplineChips.razor(.css)` — the exact
component FlowOS#4104 replaced — still has real, live `.chip`/`.chips` CSS rules on disk, so a plain
"does this string exist anywhere in src/Web" search reports the retired selector as fine. `check-
drift.js` instead resolves the selector's first class token to the component that renders it, then
walks that component's own `<ChildComponent>` references (a few hops) and checks the REST of the
selector's tokens only within that reachable subtree — the same question a human asks when reading
the component's own markup, not "does this string appear somewhere in a million lines of CSS."

Run `node scripts/check-drift.js --self-test` before trusting a change to the checker itself (the probe rule
above, applied to a static tool): it replays the actual `.disc-gate .chips .chip:not(.chip--on)`
regression this task was filed over through the same functions the real sweep uses, alongside a
seeded bogus selector/path, and fails if either is not correctly reported missing. Run
`node scripts/check-drift.js` (no args) to sweep for real; it is not yet wired into a pre-commit/CI gate
(scoped out of #4347 — the mechanism existing and having proven it can say NO was the DoD, not
enforcement placement, which is its own decision about blocking vs. advisory).
