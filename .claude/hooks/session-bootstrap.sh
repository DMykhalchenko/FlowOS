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

# Cloud sessions (Anthropic-managed VM) have no flowos CLI, daemon or private tooling source: the steps
# below would only mislead. The rules live in docs/process/cloud-agents.md.
if [ "${CLAUDE_CODE_REMOTE:-}" = "true" ]; then
  emit "  ☁ cloud session — do NOT run activate.ps1, flowos, gh issue or gh pr; do NOT attach other repositories; REST via 'gh api' is fine."
  emit "  • build: pwsh -c \"./dev.ps1 fast\"; test: ./dev.ps1 test; never ./dev.ps1 ci (9 lint steps need blocked hosts)."
  emit "  • rules and limits: docs/process/cloud-agents.md"
  exit 0
fi

# This hook greps the boxed output of `flowos status|node list|review list|issue list`. In an agent session flowos prints plain output by itself (flowos-ops#2928, CLAUDECODE=1), so the
# boxed form is asked for by name; an older CLI ignores the variable.
export FLOWOS_OUTPUT=decorated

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
  emit "  ⚠ daemon unreachable at ${daemon_url:-the configured daemon-url}. This is very likely an SSH TUNNEL that dropped, not the absence of a daemon — NEVER run 'flowos node serve'/provision a local daemon to 'fix' this (a second socket owner/build-node splits chat messages and competes for CI runs, flowos-ops#510). Restore it: 'flowos connect --tunnel <alias>' (see ~/.ssh/config for this host's alias). AGENTS.md → Daemon unavailable fallback only applies if 'flowos connect' itself fails."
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
#    A process check cannot answer the question that matters. What matters is whether THIS
#    agent RECEIVES the stream — and a watch is received only by whoever reads its stdout.
#    This hook runs at session start, before the agent has done anything, so any watch alive
#    right now was started by someone else: an earlier session, or a detached nohup. Its
#    output goes to a log file or a terminal this agent will never read. Reporting that as
#    "msg watch: running" produced the worst state available — the agent believed it was
#    coordinating and received nothing — and, because the daemon allows one watch per session
#    name, the orphan also refused the agent's own readable watch (#2504, observed).
#    So: an existing watch is never good news here. It is a lock to take over.
watch_recipe="start ONE Monitor task running 'flowos msg watch' (Monitor tool, timeout_ms: 1800000) so its lines arrive as notifications you actually see. A Monitor is never persistent: it is killed after at most 30 minutes, so on its expiry notice start the same single Monitor again, or the watch goes deaf. Do NOT wrap it in a supervisor restart loop and do NOT nohup it: the daemon refuses a second watch per session, so a loop just spins on 'already running', and a detached watch is a watch nobody reads. See CLAUDE.md → Coordination watch."

# Ownership test. A watch this agent can read is one it spawned itself (Monitor task), so it
# descends from the very `claude` process that is running this hook. A watch left by an earlier
# session descends from a different `claude` — or, once that one exits, from none at all.
# Comparing ancestries is what "is this watch MINE?" actually means; `pgrep` only answers "does
# a watch exist?", and answering the second question as if it were the first is the whole bug.
# (SessionStart also fires on resume/compact, when the agent's own watch IS already up — so this
# must not cry orphan at it, or the warning becomes noise and gets ignored.)
# The ancestry walk itself lives in watch-ownership.sh, shared with the SessionEnd reaper
# (#4703). Two copies of it would drift, and the drift is invisible until the day one of them
# reaps a peer's watch. Fail-open: if the shared file is missing, skip the watch section rather
# than report a wrong answer about it.
# shellcheck source=/dev/null
if ! . "$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)/watch-ownership.sh" 2>/dev/null; then
  nearest_claude_ancestor() { return 1; }
  watch_takeover_advice() { printf '%s' "Start a readable watch: $2"; }
fi

my_claude="$(nearest_claude_ancestor "$$" || true)"
watch_pid="$(pgrep -f 'flowos msg watch' 2>/dev/null | head -1)"
watch_is_mine=0
if [ -n "$watch_pid" ] && [ -n "$my_claude" ]; then
  watch_claude="$(nearest_claude_ancestor "$watch_pid" || true)"
  [ "$watch_claude" = "$my_claude" ] && watch_is_mine=1
fi

if [ -n "$watch_pid" ] && [ "$watch_is_mine" = "1" ]; then
  emit "  • msg watch: running and readable by you (pid ${watch_pid})"
elif [ -n "$watch_pid" ]; then
  watch_age="$(ps -o etimes= -p "$watch_pid" 2>/dev/null | tr -d ' ')"
  watch_who="pid ${watch_pid}"
  [ -n "$watch_age" ] && watch_who="${watch_who}, up ${watch_age}s"
  watch_advice="$(watch_takeover_advice "$watch_pid" "$watch_recipe" 2>/dev/null)"
  emit "  ⚠ msg watch: one is running (${watch_who}) — but it is NOT YOURS: its output goes to a log or terminal you will never read, and it holds the daemon's one-watch-per-session lock against you. ${watch_advice}"
elif [ "${FLOWOS_BOOTSTRAP_WATCH:-}" = "1" ]; then
  # Deliberately no longer auto-spawns. Auto-starting a detached watch was actively harmful:
  # nothing reads its output, and it blocks the readable one the agent must start itself.
  emit "  ⚠ msg watch NOT running. FLOWOS_BOOTSTRAP_WATCH=1 is set but no longer honoured — auto-spawning a detached watch made things worse, not better (nobody reads it, and it locks out the agent's own). ${watch_recipe}"
else
  emit "  ⛔ FIRST ACTION, before anything else: msg watch is NOT running. Until you start it, flowos issue start / issue finish / plan next / pr open are REFUSED by the watch-gate hook, and you silently miss peer dispatches, collision flags and CI/deploy alerts (AGENTS.md → Team chat (Slack)). ${watch_recipe}"
fi

# 3. Build node — informational only. The FLEET IS PAUSED (owner ruling 2026-09-02, FlowOS#4951:
#    "не хочу чтобы рабочие машины сейчас брали билды, пусть пока билдит GH"), so a host that is
#    registered but not serving is in the WANTED state and this block must not prescribe bringing
#    it back. It did, until #4951: the line below told a session to run 'flowos node service
#    install', a session did exactly that, and the owner rolled it back within the hour — a
#    session-start ⚠ reads as an obligation, which is precisely why the wrong one is expensive.
#
#    It also does not tell anyone to STOP a node. Branch protection is NOT the reason — `main` already
#    requires the GitHub Actions `ci` check, not the daemon's `flowos/ci` (contexts:["ci"], measured
#    under an admin credential 2026-09-02), so GitHub's own merge gate survives a stopped fleet. The
#    reason is `flowos pr merge`, the only merge path this project permits: `PipelineWatchService`
#    enqueues a fleet run on every push whether or not a node is online, so at zero capacity every
#    head acquires a permanently-queued run and `PrMergeGate`'s in-flight refusal fires before it can
#    reach the GitHub-`ci` fallback flowos-ops#1588 added. Tracked as flowos-ops#1597.
#
#    Reversing the pause (rule 1's "если будут машины помощнее — вернём назад") means restoring the
#    prescription here, not adding a new mechanism — this comment is the record of why it left.
#    An ordinary machine that was never a build node stays silent either way, so the ⚠ keeps
#    meaning "something's wrong" instead of firing every session everywhere.
node_host="$(hostname 2>/dev/null || echo '')"
node_line="$([ -n "$node_host" ] && timeout 6 flowos node list 2>/dev/null | grep -iF "$node_host" | head -1)"
if pgrep -f 'flowos node serve' >/dev/null 2>&1; then
  if printf '%s' "$node_line" | grep -qiE 'stale'; then
    emit "  ⚠ build node '${node_host}': serve process up but the registry says STALE (heartbeat lagging) — check 'flowos node list'."
  else
    emit "  • build node: serving${node_host:+ ($node_host)}"
  fi
elif [ -n "$node_line" ]; then
  emit "  • build node '${node_host}': registered, not serving — EXPECTED while the fleet is paused (#4951). CI builds on the GitHub Actions 'ci' workflow. Do NOT start it to 'fix' this."
elif [ "${FLOWOS_EXPECT_BUILD_NODE:-}" = "1" ]; then
  emit "  ⚠ build node expected here (FLOWOS_EXPECT_BUILD_NODE=1) but not serving. That variable is an explicit opt-out of the #4951 pause — if you did not set it deliberately, unset it rather than running 'flowos node service install'."
fi

# 3b. Claude Code usage budget (flowos-ops#827) — surface today's + rolling-7-day
#     equivalent API cost so heavy spend (long sessions re-reading a big context,
#     the 98%-cache-read pattern) is visible in the moment, not a week later via
#     ccusage. Fully fail-open: no python3 / no script / any error -> silent.
usage_script="$(cd "$(dirname "${BASH_SOURCE[0]:-$0}")" 2>/dev/null && pwd)/usage-budget.py"
if command -v python3 >/dev/null 2>&1 && [ -f "$usage_script" ]; then
  usage_line="$(timeout 6 python3 "$usage_script" 2>/dev/null || true)"
  [ -n "$usage_line" ] && emit "$usage_line"
fi

# 3d. Free disk on the working volume (flowos-ops#3199) — one line under FLOWOS_DISK_WARN_GB (default 10), silent otherwise. An agent host reached 0 MB mid-session on
#     2026-11-28 and every shell command then failed; the policy it points at is docs/process/agent-host-disk-hygiene.md. Fail-open like the usage line.
disk_script="$(cd "$(dirname "${BASH_SOURCE[0]:-$0}")" 2>/dev/null && pwd)/disk-line.py"
if command -v python3 >/dev/null 2>&1 && [ -f "$disk_script" ]; then
  disk_line="$(timeout 6 python3 "$disk_script" 2>/dev/null || true)"
  [ -n "$disk_line" ] && emit "$disk_line"
fi

# 3c. Work that is ADDRESSED TO THIS SESSION and has no other way of reaching it (#5096 follow-up).
#
#     Two signals were invisible until an agent thought to go looking, which means in practice they
#     were invisible. Both were measured on 2026-09-05, on a session that had been running for hours:
#     `flowos review list` showed two PRs pending review by this very session name, and neither had
#     surfaced anywhere. A review someone REQUESTED is not optional work that can wait for the
#     reviewer to be curious — the requester is blocked on it, and on this project submitting a
#     review is also what releases the merge gate.
#
#     Match is on the session's own display name, never a hardcoded one — the same rule the
#     coordination watch follows.
#
#     The row is an ISSUE number, not a PR number — caught immediately after the first version of
#     this line shipped, by trying to open the two it reported as PRs (`gh pr view 3940` → "Could not
#     resolve to a PullRequest"). They are issues in review whose PR carries a different number, so
#     the wording says so rather than sending the reader to a number that does not exist. The count
#     can also lag: `flowos review list` hides rows whose issue is already closed, but a just-closed
#     one can still appear as `pending` for a while. An over-count costs a glance; naming the wrong
#     artifact costs a wrong search, which is the more expensive of the two.
me="$(printf '%s' "$status" | grep -iE 'display name' | sed -E 's/[│]//g; s/^[[:space:]]*display name[[:space:]]*//I; s/[[:space:]]+$//')"
if [ -n "$me" ]; then
  mine="$(timeout 8 flowos review list 2>/dev/null | grep -iF "$me" | grep -icE 'pending|in_review' || true)"
  if [ "${mine:-0}" -gt 0 ]; then
    emit "  ⚠ ${mine} issue(s) with a review assigned to YOU as '${me}' — 'flowos review list' (the row is the ISSUE; its PR is a different number). Someone is blocked on each; a requested review is not background work."
  fi
  # The row above predates `to review · opened by <agent>` (flowos-ops#2906), which names no reviewer, so it stays
  # at 0 for a partner's PR. pending_reviews.py reads that form and the age (flowos-ops#2904): a `/clear` or a
  # resume shows the count again with the oldest age, after the owner's reminders had been the only trigger.
  partner="$(timeout 12 python3 "$(cd "$(dirname "${BASH_SOURCE[0]:-$0}")" 2>/dev/null && pwd)/pending_reviews.py" --banner 2>/dev/null || true)"
  if [ -n "$partner" ]; then
    emit "$partner"
  fi
  # WIP gate (docs/process/wip-limit.md): `issue start` refuses at MaxWipPerAgent (3) in_progress issues held.
  # Say it at 2 of 3, while avoiding it is still free; silent below that. Rows of `issue list` are boxed table
  # lines starting with the issue number; a wrapped title leaves a row with no number, which is not counted.
  held="$(timeout 8 flowos issue list --status in_progress 2>/dev/null | grep -E '^[^0-9]*[0-9]+ ' | grep -iF "$me" | sed -E 's/^[^0-9]*([0-9]+) .*/#\1/' | tr '\n' ' ')"
  held_n="$(printf '%s' "$held" | wc -w | tr -d ' ')"
  if [ "${held_n:-0}" -ge 2 ]; then
    emit "  ⚠ WIP: you hold ${held_n}/3 in_progress issues (${held% }) — at 3 'flowos issue start' is refused. Finish one (PR open), park one you wait on ('flowos issue block <N> --reason …') or release one you will not touch ('flowos issue release <N>') before taking more. A merge or a flowos command refreshes the rows it touches at once; a listed issue that is closed anyway was closed on GitHub by hand — 'flowos sync' first. docs/process/wip-limit.md"
  fi
fi

# 3d. Live PRODUCTION incidents, and who holds them.
#
#     An incident is claimed the way an issue is claimed, because that claim is already atomic and
#     already proven — a flowos-ops issue labelled `incident:prod`, taken with `flowos issue start`.
#     Nothing new to build, and `TakenBy` is decided by a machine rather than by who announced first
#     in chat (AGENTS.md → *Picking up work*: announcing is not claiming).
#
#     The point of printing it here is NON-COMPETITION. A second agent arriving mid-incident cannot
#     see it any other way: the chat scrolls, and prod damage is the one place where two agents
#     acting at once is worse than neither acting. If the row says someone else holds it, you do not
#     touch prod — you ask them.
incidents="$(timeout 8 gh issue list --repo DMykhalchenko/flowos-ops --label 'incident:prod' --state open --json number,title,assignees --jq '.[] | "#\(.number) \(.title)"' 2>/dev/null || true)"
if [ -n "$incidents" ]; then
  emit "  🔴 OPEN PRODUCTION INCIDENT(S):"
  printf '%s\n' "$incidents" | while IFS= read -r line; do [ -n "$line" ] && emit "      $line"; done
  emit "      Read AGENTS.md → *Production incidents* BEFORE touching prod. One holder at a time; check TakenBy with 'flowos issue get <N> --repo DMykhalchenko/flowos-ops'."
fi

# 4. Ranked context guide.
guide=".tmp/flowos/context-index/flowos-context-guide.md"
if [ -f "${CLAUDE_PROJECT_DIR:-.}/$guide" ]; then
  emit "  • context guide: read $guide — load the rank-1 docs for your workflow"
else
  emit "  • context guide: missing — run 'flowos sync' / 'flowos context rebuild'"
fi

# Derived class diagrams go stale as soon as a domain file moves; measured 2026-11-18, 16 of 20 locally
# generated module diagrams were stale and nothing regenerated them (2 s for all, local files only).
# Refresh in the background so the session start does not wait; it only touches diagrams already
# generated, and a failure prints nothing.
if command -v flowos >/dev/null 2>&1; then
  (cd "${CLAUDE_PROJECT_DIR:-.}" && timeout 60 flowos diagram check --fix >/dev/null 2>&1 &) >/dev/null 2>&1
fi

# #4347 — was "--context --diagrams --diff --related --pr-comments". AGENTS.md retired that
# incantation (--context/--related are default-on, --diagrams is compatibility-only, per
# `flowos issue get --help`) precisely because this line is the FIRST thing every agent reads at
# SessionStart, ahead of the paragraph that corrects it — the exact case its own retirement text warns
# about. Only --diff and --pr-comments still do anything; trust `flowos issue get --help` over this
# line if it drifts again.
emit "  • pair mode: only if the owner says so in chat — then read docs/process/pair-mode.md (standing orders for working with a partner)"
emit "  Take a task: flowos plan next --agent <your-session-name> (claims the next one) | flowos issue get <N> --diff --pr-comments, then flowos issue start <N> (create one: flowos issue create \"<title>\" --type task|bug --domain domain:<x> --parent <N> --milestone \"<M>\" --objective … --dod …). After start, commit, push and PR hints appear once each as you go."
exit 0
