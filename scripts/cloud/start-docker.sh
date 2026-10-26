#!/usr/bin/env bash
# Cloud sessions only (docs/process/cloud-agents.md): the VM has Docker but no running daemon, and
# the Testcontainers suites need one. Idempotent; waits up to ~15 s; always exits 0.
set -x

[ "${CLAUDE_CODE_REMOTE:-}" = "true" ] || exit 0

if ! docker info >/dev/null 2>&1; then
  nohup dockerd >/tmp/dockerd.log 2>&1 &
  for _ in $(seq 1 15); do
    docker info >/dev/null 2>&1 && break
    sleep 1
  done
fi

exit 0
