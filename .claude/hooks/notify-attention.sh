#!/usr/bin/env bash
# Notification hook — route Claude Code notifications (permission-needed / "waiting for
# your input" / idle) to the team Telegram chat via `flowos msg send`, so a remote
# operator sees a blocked session without watching the terminal (#2256).
#
# Fail-open by design: a notifier must never break or stall the session — every failure
# path just exits 0 and posts nothing.

command -v flowos >/dev/null 2>&1 || exit 0
command -v python3 >/dev/null 2>&1 || exit 0

payload="$(cat)"
msg="$(printf '%s' "$payload" | python3 -c 'import json,sys
try:
    print((json.load(sys.stdin).get("message") or "").strip())
except Exception:
    pass' 2>/dev/null)"
[ -n "$msg" ] || exit 0

host="$(hostname 2>/dev/null || echo session)"

# Rate-limit: skip an identical message already sent in the last 60s (notifications can
# repeat), keyed on a checksum of the message text.
state="${TMPDIR:-/tmp}/flowos-notify-attention.state"
key="$(printf '%s' "$msg" | cksum 2>/dev/null | awk '{print $1}')"
now="$(date +%s 2>/dev/null || echo 0)"
if [ -f "$state" ]; then
  read -r lastkey lastts <"$state" 2>/dev/null || true
  if [ "${lastkey:-}" = "$key" ] && [ "$(( now - ${lastts:-0} ))" -lt 60 ]; then
    exit 0
  fi
fi
printf '%s %s\n' "$key" "$now" >"$state" 2>/dev/null || true

flowos msg send "⌨️ $host needs attention: $msg" >/dev/null 2>&1 || true
exit 0
