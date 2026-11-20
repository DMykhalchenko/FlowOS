#!/usr/bin/env bash
# Probe: which hook events accept a `type: "prompt"` hook on the installed Claude Code (flowos-ops#2874).
# Writes a throwaway project per event, starts `claude -p` in it and prints what the CLI said. Two
# answers matter and they are different: does the settings SCHEMA accept it (an unknown or unsupported
# entry is reported as "skipped"), and does it RUN (a prompt hook needs a model call and the REPL).
# Usage: probe-prompt-hook-events.sh [Event ...]   (default: Stop PreCompact PostCompact SessionEnd)
set -u
events=("$@")
[ ${#events[@]} -eq 0 ] && events=(Stop PreCompact PostCompact SessionEnd)
root="$(mktemp -d)"
trap 'rm -rf "$root"' EXIT
echo "claude $(claude --version 2>/dev/null)"
for ev in "${events[@]}" Bogus; do
  mkdir -p "$root/$ev/.claude"
  # shellcheck disable=SC2016
  printf '{"hooks":{"%s":[{"hooks":[{"type":"prompt","prompt":"x $ARGUMENTS"}]}]}}' "$ev" >"$root/$ev/.claude/settings.json"
  out="$(cd "$root/$ev" && timeout 90 claude -p "say ok" --max-turns 1 </dev/null 2>&1)"
  if grep -q "was ignored\|were skipped" <<<"$out"; then schema="REJECTED"; else schema="accepted"; fi
  run="$(grep -o 'Prompt [a-z]* hook[s]* are not yet supported[^.]*' <<<"$out" | head -1)"
  echo "$ev: schema $schema${run:+; runtime: $run}"
done
echo "(Bogus is the control: it must read REJECTED, or the probe cannot answer 'no'.)"
