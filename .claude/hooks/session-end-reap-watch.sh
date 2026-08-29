#!/usr/bin/env bash
# SessionEnd — reap THIS session's `flowos msg watch`.
#
# Why this exists. The daemon allows one watch per session name, and a watch delivers the team
# chat only to whoever reads its stdout. So a watch that outlives its session is doubly bad: its
# output goes to a terminal nobody reads, AND it holds the lock against the next session's own
# readable watch. The next agent then believes it is coordinating and receives nothing (#2504).
#
# Until now the only treatment was detection: session-bootstrap reports the orphan at START and
# hands over a takeover command, which means every new session pays for the previous one not
# cleaning up. Detecting a class you can close is the weaker half. This closes it.
#
# Two rules it must not break:
#   1. Never kill a PEER's watch. Ownership is decided by process ancestry (own_watch_pids),
#      never by a bare pattern match — `pkill -f 'flowos msg watch'` would take out every agent
#      on this host, and the failure is silent on their side.
#   2. Never kill ITSELF. A `pkill -f` pattern also matches the shell running it; that is the
#      recorded exit-144 self-kill. This kills by pid, and skips $$.
#
# Fail-open and silent by design: no watch, no resolvable ancestry, no `pgrep` — exit 0, say
# nothing. SessionEnd cannot block a session from ending, so a noisy failure here would only
# ever be noise. FLOWOS_GUARD_OFF=1 disables it, matching the other hooks.

set -u

[ "${FLOWOS_GUARD_OFF:-}" = "1" ] && exit 0
command -v pgrep >/dev/null 2>&1 || exit 0
command -v ps    >/dev/null 2>&1 || exit 0

HOOK_DIR="$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)"
# shellcheck source=/dev/null
. "$HOOK_DIR/watch-ownership.sh" 2>/dev/null || exit 0

pids="$(own_watch_pids 2>/dev/null || true)"
[ -n "$pids" ] || exit 0

for pid in $pids; do
  # TERM, not KILL: the watch closes its daemon subscription on a clean exit, which is what
  # actually releases the one-watch lock. A KILL leaves the daemon holding it until timeout.
  kill -TERM "$pid" 2>/dev/null || true
done

# Give them a moment to unsubscribe, then escalate only for what is still alive. Bounded: this
# runs while the session is closing and must not hang it.
for _ in 1 2 3 4 5 6 7 8 9 10; do
  still=""
  for pid in $pids; do
    kill -0 "$pid" 2>/dev/null && still="$still $pid"
  done
  [ -z "$still" ] && break
  sleep 0.2
done

for pid in ${still:-}; do
  kill -KILL "$pid" 2>/dev/null || true
done

exit 0
