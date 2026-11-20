#!/usr/bin/env python3
"""One list of what marks a harness-injected turn — shared by every `--prompt` hook (flowos-ops#2886).

Measured 2026-11-20 on Claude Code 2.1.318: a background-task notification and a Monitor (team-chat) event
both reach `UserPromptSubmit`, so «only the user's own message gets there» is false. A Monitor event carries
peer-controlled text at the start of lines. A hook that turns a prompt into a decision (a grant of the
protected core, a pair-mode record) must therefore refuse a prompt that wears the harness wrapper: unknown is
not a yes. The list lives here once, and this file is protected core: weakening it is weakening the grant.
"""

MARKERS = ("<task-notification", "SYSTEM NOTIFICATION", "<event>")


def is_harness_turn(text):
    return any(marker in text for marker in MARKERS)
