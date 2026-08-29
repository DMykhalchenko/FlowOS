#!/usr/bin/env bash
# Tests for the SessionEnd watch reaper, its shared ownership test, and the status line.
#
# Driven as SUBPROCESSES, per #2545: the fail-open guards live at the top of each script and a
# suite that sources them can never reach those lines — delete a guard and a source-based suite
# stays green.
#
# THE SUITE MUST NEVER TOUCH THE REAL WATCH. The first version of this file did: it ran the real
# reaper in a live session, the reaper correctly identified this session's `flowos msg watch` as
# its own, and killed it (exit 144, coordination channel down until restarted). The reaper was
# right; the test was wrong. So every case here sets FLOWOS_WATCH_PATTERN to a decoy pattern
# unique to this run — that narrows the candidate set only, leaving the ownership logic itself
# running for real against processes we planted.
#
# The load-bearing assertion is the NEGATIVE one. "It killed the decoy" passes for every reason a
# process can die, including a reaper that kills indiscriminately — which is the peer-blackout
# defect. What must be proved is that it REFUSES a watch it does not own. An instrument that has
# not been shown to answer "no" is not evidence (AGENTS.md → Evidence).

set -u
HOOK_DIR="$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)"
TAG="flowos-watch-decoy-$$-$(date +%s)"
export FLOWOS_WATCH_PATTERN="$TAG"

pass=0; fail=0
ok()  { pass=$((pass+1)); printf '  ok   %s\n' "$1"; }
bad() { fail=$((fail+1)); printf '  FAIL %s\n' "$1"; }

cleanup=""
trap 'for p in $cleanup; do kill -KILL "$p" 2>/dev/null; done' EXIT

# NOT a command substitution. `x="$(plant_own_decoy)"` runs the planting in a SUBSHELL, which
# exits immediately and orphans the background child to init — so the "own" decoy is reparented and
# becomes foreign, and the positive case silently tests the negative one. That is what the first
# run of this suite actually did: the ownership check "missed our own watch" while the foreign case
# passed, which is the signature of a candidate set that is empty for the reason you did not think
# of. These set a variable in the CURRENT shell instead.
plant_own_decoy() {   # -> $DECOY ; child of THIS shell, shares our `claude` ancestor
  bash -c "exec -a '$TAG' sleep 30" >/dev/null 2>&1 &
  DECOY=$!; cleanup="$cleanup $DECOY"
}
# A genuinely FOREIGN decoy needs a double fork. `setsid` alone starts a new session but the
# process keeps its parent while that parent lives, so a plain `setsid ... &` from here is still a
# descendant of our `claude` — measured: its nearest claude ancestor was ours, and the reaper
# correctly reaped it, which the suite then reported as a peer-blackout defect. Wrapping it in
# `( ... & )` lets the intermediate subshell exit immediately, orphaning the child to init, which
# is what another session's abandoned watch actually looks like.
plant_foreign_decoy() {   # -> $DECOY
  ( setsid bash -c "exec -a '$TAG' sleep 30" >/dev/null 2>&1 & )
  sleep 0.2
  DECOY="$(pgrep -f "$TAG" | grep -vx "${own:-0}" | tail -1)"
  cleanup="$cleanup $DECOY"
}

alive() { kill -0 "$1" 2>/dev/null; }

# ------------------------------------------------------------------ guard: the real watch is safe
# If the pattern seam ever stops working, everything below would target the live watch. Assert the
# seam bites before planting anything: the real phrase must NOT be what we are matching.
case "$FLOWOS_WATCH_PATTERN" in
  *"flowos msg watch"*) bad "decoy pattern overlaps the real watch phrase — refusing to run"; exit 1 ;;
  *)                    ok  "decoy pattern cannot match a real 'flowos msg watch'" ;;
esac

# ------------------------------------------------------------------ ownership query, both answers
plant_own_decoy; own=$DECOY
plant_foreign_decoy; foreign=$DECOY
sleep 0.4
if ! alive "$own" || ! alive "$foreign"; then
  bad "decoys did not start; the controls never ran"; exit 1
fi
# Sourced, not shelled out: own_watch_pids is a library function and its answer depends on the
# CALLER's ancestry, so wrapping it in another shell measures that wrapper instead. The reaper
# itself is still run as a subprocess below, which is where the fail-open guards live (#2545).
. "$HOOK_DIR/watch-ownership.sh"
owned="$(own_watch_pids 2>/dev/null | tr '\n' ' ')"
case " $owned " in *" $own "*)     ok  "own_watch_pids finds a watch that IS ours" ;;
                   *)              bad "own_watch_pids missed our own watch (pid $own)" ;; esac
case " $owned " in *" $foreign "*) bad "own_watch_pids claimed a foreign watch (pid $foreign)" ;;
                   *)              ok  "own_watch_pids refuses a watch with a different ancestry" ;; esac

# ------------------------------------------------------------------ the reaper acts on that answer
out="$("$HOOK_DIR/session-end-reap-watch.sh" </dev/null 2>&1)"; rc=$?
sleep 0.5
[ "$rc" -eq 0 ] && ok "reaper exits 0" || bad "reaper exited $rc (>128 means it signalled itself)"
[ -z "$out" ]   && ok "reaper is silent" || bad "reaper printed: $out"
alive "$own"     && bad "reaper did not reap this session's own watch" || ok "reaper reaped our own watch"
alive "$foreign" && ok "reaper left another session's watch running"   || bad "reaper KILLED a foreign watch — peer-blackout defect"

# ------------------------------------------------------------------ override
plant_own_decoy; own2=$DECOY; sleep 0.3
FLOWOS_GUARD_OFF=1 "$HOOK_DIR/session-end-reap-watch.sh" </dev/null >/dev/null 2>&1
rc=$?; sleep 0.3
[ "$rc" -eq 0 ] && ok "FLOWOS_GUARD_OFF=1 exits 0" || bad "FLOWOS_GUARD_OFF=1 exited $rc"
alive "$own2" && ok "FLOWOS_GUARD_OFF=1 reaped nothing" || bad "override was ignored"

# ------------------------------------------------------------------ no watch at all is not an error
export FLOWOS_WATCH_PATTERN="flowos-watch-decoy-nothing-matches-$$"
rc=0; "$HOOK_DIR/session-end-reap-watch.sh" </dev/null >/dev/null 2>&1 || rc=$?
[ "$rc" -eq 0 ] && ok "no matching watch exits 0" || bad "no matching watch exited $rc"

# ------------------------------------------------------------------ status line
sl="$HOOK_DIR/statusline.sh"
render() { printf '%s' "$1" | "$sl" 2>/dev/null; }
full='{"model":{"display_name":"Opus 5"},"context_window":{"used_percentage":73},"cost":{"total_cost_usd":4.33}}'
case "$(render "$full")" in *"73%"*)   ok "statusline renders the context percentage" ;;
                            *)         bad "statusline lost the percentage" ;; esac
case "$(render "$full")" in *'$4.33'*) ok "statusline renders session cost" ;;
                            *)         bad "statusline lost the cost" ;; esac
# The colour must change with the number, or the bar is decoration rather than a signal.
[ "$(render '{"context_window":{"used_percentage":10}}')" != "$(render '{"context_window":{"used_percentage":95}}')" ] \
  && ok "statusline distinguishes low from high context" || bad "statusline renders 10% and 95% identically"
# Malformed input prints NOTHING — a broken line is worse than no line, because it looks configured.
for junk in 'not json' '' '[]'; do
  [ -z "$(render "$junk")" ] && ok "statusline silent on: ${junk:-<empty>}" \
                             || bad "statusline emitted junk for: ${junk:-<empty>}"
done

printf '\n%s passed, %s failed\n' "$pass" "$fail"
[ "$fail" -eq 0 ]
