#!/usr/bin/env bash
# Cloud sessions only (docs/process/cloud-agents.md): the VM has Docker but no running daemon, and
# the Testcontainers suites need one. Docker Hub rate-limits pulls (HTTP 429), so the Postgres image
# the suites use is fetched from mirror.gcr.io when absent. Idempotent; waits up to ~15 s; always exits 0.
set -x

[ "${CLAUDE_CODE_REMOTE:-}" = "true" ] || exit 0

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

if ! docker info >/dev/null 2>&1; then
  nohup dockerd >/tmp/dockerd.log 2>&1 &
  for _ in $(seq 1 15); do
    docker info >/dev/null 2>&1 && break
    sleep 1
  done
fi

postgres_image="$(grep -oP 'PostgreSqlBuilder\("\K[^"]+' "$repo_root/tests/FlowOS.Tests.TestKit/SharedPostgresContainer.cs")"
if [ -n "$postgres_image" ] && docker info >/dev/null 2>&1 && ! docker image inspect "$postgres_image" >/dev/null 2>&1; then
  if docker pull "mirror.gcr.io/library/$postgres_image"; then
    docker tag "mirror.gcr.io/library/$postgres_image" "$postgres_image"
    docker image inspect --format '{{index .RepoDigests 0}}' "$postgres_image"
  fi
fi

exit 0
