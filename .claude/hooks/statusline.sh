#!/usr/bin/env bash
# Thin wrapper: forwards the statusLine JSON to statusline.py, which holds all the logic.
# Same shape as the other hooks in this directory (single source of truth, no parity drift).
# Fails open and silent when python3 is absent.
set -u
command -v python3 >/dev/null 2>&1 || exit 0
exec python3 "$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)/statusline.py"
