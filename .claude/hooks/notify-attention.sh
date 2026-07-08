#!/usr/bin/env bash
# Notification hook — route Claude Code notifications (permission-needed / "waiting for
# your input" / idle) to the team Telegram chat via `flowos msg send`, so a remote
# operator sees a blocked session without watching the terminal (#2256).
#
# Identity is SESSION-scoped, not host-scoped: the coordination chat identifies peers by
# session name (AGENTS.md → Telegram), and two sessions commonly run on one host — so the
# prefix is FLOWOS_SESSION_NAME (the session's own coordination name) if set, else the
# hostname, plus a short session-id so concurrent sessions on one host are distinguishable.
# The dedupe state file is per-session for the same reason (one session's ping must never
# suppress another's).
#
# Fail-open by design: any failure path exits 0 and posts nothing — a notifier must never
# break or stall the session.

command -v flowos >/dev/null 2>&1 || exit 0
command -v python3 >/dev/null 2>&1 || exit 0

payload="$(cat)"
extract() {
  printf '%s' "$payload" | python3 -c "import json,sys
try:
    print((json.load(sys.stdin).get('$1') or '').strip())
except Exception:
    pass" 2>/dev/null
}
msg="$(extract message)"
[ -n "$msg" ] || exit 0
# The coordination chat is a shared team feed; say "Team" rather than the product name in the
# forwarded notification ("Claude is waiting for your input" -> "Team is waiting …") (#2268).
msg="${msg//Claude/Team}"
sid="$(extract session_id)"
sid8="${sid:0:8}"

host="$(hostname 2>/dev/null || echo session)"
label="${FLOWOS_SESSION_NAME:-$host}"
[ -n "$sid8" ] && label="$label/$sid8"

# Rate-limit per session: skip an identical message already sent in the last 60s.
state="${TMPDIR:-/tmp}/flowos-notify-attention-${sid:-nosid}.state"
key="$(printf '%s' "$msg" | cksum 2>/dev/null | awk '{print $1}')"
now="$(date +%s 2>/dev/null || echo 0)"
if [ -f "$state" ]; then
  read -r lastkey lastts <"$state" 2>/dev/null || true
  if [ "${lastkey:-}" = "$key" ] && [ "$(( now - ${lastts:-0} ))" -lt 60 ]; then
    exit 0
  fi
fi

# Write the dedupe slot only after a successful send, so a failed send doesn't suppress a
# retry for 60s.
if flowos msg send "⌨️ $label needs attention: $msg" >/dev/null 2>&1; then
  printf '%s %s\n' "$key" "$now" >"$state" 2>/dev/null || true
fi
exit 0
