#!/usr/bin/env bash
# TEMPORARY probe for FlowOS#4199 — a deliberate shellcheck violation, reverted in the next commit.
cd /tmp
target=$1
if [ $target = "x" ]; then
  echo "matched"
fi
