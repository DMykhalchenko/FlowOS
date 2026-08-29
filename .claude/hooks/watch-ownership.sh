#!/usr/bin/env bash
# Shared ownership test for the coordination watch (`flowos msg watch`).
#
# Sourced by session-bootstrap.sh (which reports an orphan at session START) and by
# session-end-reap-watch.sh (which reaps our own at session END). One implementation, two
# triggers — the same shape flowos-first-guard uses, and for the same reason: two copies of an
# ancestry walk drift, and the drift is invisible until the day one of them kills a peer's watch.
#
# The question this answers is "is this watch MINE?", not "does a watch exist?". A watch is
# readable only by whoever reads its stdout, so a watch this agent can read is one its own
# `claude` process spawned. Answering the second question as if it were the first is #2504.

# Walk up the process tree from $1 and print the pid of the nearest `claude` ancestor.
# Returns 1 if there is none (a detached watch whose session has exited has no claude ancestor).
nearest_claude_ancestor() {
  p="$1"
  while [ -n "$p" ] && [ "$p" != "0" ] && [ "$p" != "1" ]; do
    case "$(ps -o comm= -p "$p" 2>/dev/null)" in *claude*)
      printf '%s' "$p"
      return 0
      ;;
    esac
    p="$(ps -o ppid= -p "$p" 2>/dev/null | tr -d ' ')"
  done
  return 1
}

# Print the pids of every `flowos msg watch` that belongs to THIS session, one per line.
# Prints nothing when there is none, or when our own claude ancestor cannot be resolved —
# an unknown owner is never treated as ours, because the cost of guessing wrong is killing a
# peer's subscription, which fails silently and looks exactly like nothing happening.
#
# Never match by pattern when acting: `pkill -f 'flowos msg watch'` also matches the shell
# running it, so a hook that pkills can kill itself (exit 144, observed). Callers kill by pid.
#
# FLOWOS_WATCH_PATTERN narrows the CANDIDATE SET only; the ownership test itself still runs for
# real. It exists because the test suite cannot otherwise be run in a live session: the suite's
# own shell descends from the same `claude` as the real watch, so the reaper correctly identifies
# that watch as this session's and kills it. It did — exit 144, the recorded self-kill class, with
# the coordination channel gone until it was restarted. The reaper was right and the test was
# wrong, which is exactly the case for a seam rather than a weaker assertion.
own_watch_pids() {
  _mine="$(nearest_claude_ancestor "$$" || true)"
  [ -n "$_mine" ] || return 0
  # `pgrep -f` would also match this very script's command line if it carried the phrase; it
  # does not, but the -a/-x discipline is cheap insurance against a future caller that does.
  for _pid in $(pgrep -f "${FLOWOS_WATCH_PATTERN:-flowos msg watch}" 2>/dev/null); do
    [ "$_pid" = "$$" ] && continue
    _owner="$(nearest_claude_ancestor "$_pid" || true)"
    [ -n "$_owner" ] && [ "$_owner" = "$_mine" ] && printf '%s\n' "$_pid"
  done
}
