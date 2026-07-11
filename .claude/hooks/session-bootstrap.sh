#!/usr/bin/env bash
# SessionStart hook — automate the AGENTS.md mandatory session-start bootstrap (#2254).
# Surfaces daemon health + data staleness, flags whether the coordination watch is
# running, and points at the ranked context guide, so the bootstrap state is in front of
# the agent immediately instead of relying on it remembering the sequence.
#
# Fail-open by design: a hung daemon can't stall session start (flowos runs under a
# timeout), and any failure just prints less — it never exits non-zero.
#
# Opt-in: set FLOWOS_BOOTSTRAP_WATCH=1 to auto-spawn `flowos msg watch` detached when it
# isn't already running. Default only warns (auto-spawning a persistent process on every
# session is environment-specific — the operator opts in).

emit() { printf '%s\n' "$1"; }

emit "📋 FlowOS session bootstrap (AGENTS.md → How to Start Any Task):"

# 0. Distinguish a missing CLI from a dead daemon — otherwise everything below misreports.
if ! command -v flowos >/dev/null 2>&1; then
  emit "  ⚠ flowos CLI not installed — run ./dev.ps1 tools, then '. ./scripts/tooling/activate.ps1'."
  exit 0
fi

# 1. Daemon health + data staleness.
daemon_url="$(flowos config get daemon-url 2>/dev/null | tr -d '[:space:]')"
status="$(timeout 8 flowos status 2>/dev/null || true)"
if [ -n "$status" ]; then
  health="$(printf '%s' "$status" | grep -iE 'daemon' | grep -iE 'healthy|unhealthy|degraded' | head -1 | sed -E 's/[│]//g; s/^[[:space:]]*daemon[[:space:]]*//I; s/^[[:space:]]+//; s/[[:space:]]+$//')"
  emit "  • daemon: ${health:-unknown}"
  stale="$(printf '%s' "$status" | grep -iE '(fresh|stale|never)' | grep -iE 'stale|never' | sed -E 's/[│]//g; s/^[[:space:]]+//; s/[[:space:]]+$//' | head -3)"
  if [ -n "$stale" ]; then
    emit "  ⚠ stale local data (rebuild via 'flowos sync' if >48h — AGENTS.md staleness rule):"
    printf '%s\n' "$stale" | sed 's/^/      /'
  fi
else
  emit "  ⚠ daemon unreachable at ${daemon_url:-the configured daemon-url}. This is very likely an SSH TUNNEL that dropped, not the absence of a daemon — NEVER run 'flowos node serve'/provision a local daemon to 'fix' this (a second poller/build-node splits Telegram messages and competes for CI runs, flowos-ops#510). Restore it: 'flowos connect --tunnel <alias>' (see ~/.ssh/config for this host's alias). AGENTS.md → Daemon unavailable fallback only applies if 'flowos connect' itself fails."
fi

# 1a. 'daemon: healthy' above only proves something answered on daemon-url — it does not
#     prove that's the shared remote daemon reached via the SSH tunnel ('flowos connect
#     --tunnel <alias>', local port -> remote 5100). A session pointed at a stray/local
#     daemon-url can still see 'healthy' and wrongly conclude peer sessions (other machines)
#     don't exist. Observed directly (FlowOS#2466, paired with the CLI-side fix in
#     flowos-ops#510): nothing here or in the operating procedure told the agent to check or
#     run 'flowos connect' — and the risk isn't just a stale read, it's an agent concluding
#     'no daemon' and standing up a rival local one.
if printf '%s' "$daemon_url" | grep -qE '^https?://(localhost|127\.0\.0\.1)'; then
  port="$(printf '%s' "$daemon_url" | sed -E 's#.*:([0-9]+)/?$#\1#')"
  if [ -n "$port" ] && command -v ss >/dev/null 2>&1; then
    if ! ss -tln 2>/dev/null | grep -q ":${port}[[:space:]]"; then
      emit "  ⚠ daemon-url ($daemon_url) has nothing listening on :${port} — this is a dropped SSH tunnel, not 'no daemon'. Do NOT provision a local daemon/build node. Reconnect: 'flowos connect --tunnel <alias>' (see ~/.ssh/config for this host's alias)."
    elif ! pgrep -f "L ${port}:localhost" >/dev/null 2>&1; then
      emit "  ⚠ something is listening on :${port} but no SSH tunnel process was found — verify it's the shared remote daemon, not a stray local one ('flowos connect --tunnel <alias>' to (re)establish)."
    fi
  fi
fi

# 2. Coordination watch — the most-forgotten step. Not watching → silently missing peer
#    dispatches / collision flags → duplicate work (AGENTS.md flags this as observed twice).
if pgrep -f 'flowos msg watch' >/dev/null 2>&1; then
  # A long-running watch keeps the subscription its own binary was built with. One started before
  # flowos-ops#393/#429 shows no deploy/CI alerts at all — silently. Observed: a two-day-old watch
  # while the operator polled `flowos daemon health` in a loop for the deploy it was already told about.
  watch_pid="$(pgrep -f 'flowos msg watch' | head -1)"
  watch_age="$(ps -o etimes= -p "$watch_pid" 2>/dev/null | tr -d ' ')"
  flowos_bin="$(command -v flowos 2>/dev/null || true)"
  if [ -n "$watch_age" ] && [ -n "$flowos_bin" ] && [ -e "$flowos_bin" ]; then
    started_at=$(( $(date +%s) - watch_age ))
    bin_mtime="$(stat -c %Y "$(readlink -f "$flowos_bin")" 2>/dev/null || echo 0)"
    if [ "$bin_mtime" -gt "$started_at" ] 2>/dev/null; then
      emit "  ⚠ msg watch is OLDER than the installed flowos CLI — it still uses the subscription its binary was built with, so it may show no deploy/CI alerts. Restart it: pkill -f 'flowos msg watch' && nohup flowos msg watch >/tmp/tgwatch.log 2>&1 &"
    else
      emit "  • msg watch: running"
    fi
  else
    emit "  • msg watch: running"
  fi
elif [ "${FLOWOS_BOOTSTRAP_WATCH:-}" = "1" ]; then
  logf="${TMPDIR:-/tmp}/flowos-msg-watch.log"
  nohup flowos msg watch >"$logf" 2>&1 &
  emit "  • msg watch: not running → auto-started (FLOWOS_BOOTSTRAP_WATCH=1), logging to $logf"
else
  emit "  ⚠ msg watch NOT running — start a persistent 'flowos msg watch' NOW, else you miss peer dispatches/collision flags (AGENTS.md → Telegram Channel). Or set FLOWOS_BOOTSTRAP_WATCH=1 to auto-start it."
fi

# 3. Build node — warn ONLY when this host is a registered node that's down/stale (the
#    stale-node failure mode: the systemd unit died, the node aged out, CI stalled). An
#    ordinary machine that was never a build node stays silent, so the ⚠ keeps meaning
#    "something's wrong" instead of firing every session everywhere.
node_host="$(hostname 2>/dev/null || echo '')"
node_line="$([ -n "$node_host" ] && timeout 6 flowos node list 2>/dev/null | grep -iF "$node_host" | head -1)"
if pgrep -f 'flowos node serve' >/dev/null 2>&1; then
  if printf '%s' "$node_line" | grep -qiE 'stale'; then
    emit "  ⚠ build node '${node_host}': serve process up but the registry says STALE (heartbeat lagging) — check 'flowos node list'."
  else
    emit "  • build node: serving${node_host:+ ($node_host)}"
  fi
elif [ -n "$node_line" ]; then
  emit "  ⚠ build node '${node_host}' is REGISTERED but 'flowos node serve' isn't running — it won't claim CI/deploy jobs. Restart: 'flowos node service install' (+ 'loginctl enable-linger \$USER')."
elif [ "${FLOWOS_EXPECT_BUILD_NODE:-}" = "1" ]; then
  emit "  ⚠ build node expected here (FLOWOS_EXPECT_BUILD_NODE=1) but not serving — 'flowos node service install'."
fi

# 4. Ranked context guide.
guide=".tmp/flowos/context-index/flowos-context-guide.md"
if [ -f "${CLAUDE_PROJECT_DIR:-.}/$guide" ]; then
  emit "  • context guide: read $guide — load the rank-1 docs for your workflow"
else
  emit "  • context guide: missing — run 'flowos sync' / 'flowos context rebuild'"
fi

emit "  Then load the task: flowos issue get <N> --context --diagrams --diff --related --pr-comments"
exit 0
