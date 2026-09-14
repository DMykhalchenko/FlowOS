#!/usr/bin/env python3
"""PreCompact / PostCompact hook — guard against #4713's failure mode: an invoked skill
silently losing most of its content at compaction because Claude Code re-attaches only
the first ~5,000 tokens of each invoked skill's SKILL.md after compacting
(code.claude.com/docs/en/skills). FlowOS#5646, follow-up from #5633.

#4713 measured `.claude/skills/verify/SKILL.md` — 47,760 bytes, ~11,940 tokens by the
same bytes/4 estimate this module uses — losing 59% of itself at the first
auto-compaction of a long session, with nothing in the transcript saying so. The half
that vanished (login credentials, the claims.js DoD gate, runtime diagnosis) was the
half the skill exists for. Nobody could have caught it by reading the transcript,
because the transcript reported the skill as attached and said nothing about the cut.

One script, dispatched by an explicit --pre/--post flag on argv — not sniffed from the
payload's own hook_event_name, so a settings.json wiring mistake (the wrong flag on the
wrong event) fails open and silent rather than silently running the wrong half:

  --pre   (PreCompact, before content is lost) — reads which skills
          skill-invoke-log.py recorded as invoked this session, measures each one's
          SKILL.md against the re-attach budget right now, and for any over budget:
          writes a snapshot for --post to react to, and surfaces a warning immediately,
          while the full content is still in context — so it can be restated or acted on
          before it is gone. Never blocks compaction: a measurement hook has no business
          risking a stuck session over exit-code semantics nobody has verified here.

  --post  (PostCompact, after content is lost) — reads --pre's snapshot for this session
          and re-asserts which skills just lost content, naming them so the agent
          re-invokes rather than assumes stale content is still in context. Consumes the
          snapshot so a later compaction in the same session re-measures fresh.

Fail-open throughout, same contract as every other hook in this folder: a guard that can
break a session is worse than no guard.
"""

import json
import os
import sys

import compact_guard_state as cgs


def _root() -> str:
    return os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()


def format_pre_message(over_budget: list) -> str:
    lines = [
        f"⚠ compact-skill-guard: {len(over_budget)} invoked skill(s) exceed the "
        f"~{cgs.RE_ATTACH_TOKEN_BUDGET}-token compaction re-attach budget and are about "
        "to be silently truncated:"
    ]
    for r in over_budget:
        lines.append(
            f"  - {r['skill']} ({r['path']}): ~{r['tokens']} tokens loaded, only "
            f"~{r['survive_pct']}% will survive re-attach after this compaction."
        )
    lines.append(
        "If you rely on content past that cut, restate the load-bearing part now, or "
        "plan to re-invoke the skill after compaction rather than assume it is still "
        "there (FlowOS#4713)."
    )
    return "\n".join(lines)


def format_post_message(over_budget: list) -> str:
    lines = [
        f"⚠ compact-skill-guard: compaction just ran. {len(over_budget)} skill(s) "
        f"invoked before it exceeded the ~{cgs.RE_ATTACH_TOKEN_BUDGET}-token re-attach "
        "budget and had content silently dropped:"
    ]
    for r in over_budget:
        lines.append(
            f"  - {r['skill']} ({r['path']}): only ~{r['survive_pct']}% of the "
            f"~{r['tokens']}-token skill survived re-attach. Do not assume the rest is "
            "still in context — re-invoke it if you need the retired sections."
        )
    return "\n".join(lines)


def run_pre(payload: dict):
    session = str(payload.get("session_id") or "unknown")
    over_budget = cgs.over_budget_skills(_root(), session)
    if not over_budget:
        return None
    cgs.write_snapshot(session, over_budget)
    return {
        "hookSpecificOutput": {
            "hookEventName": "PreCompact",
            "additionalContext": format_pre_message(over_budget),
        }
    }


def run_post(payload: dict):
    session = str(payload.get("session_id") or "unknown")
    over_budget = cgs.read_and_consume_snapshot(session)
    if not over_budget:
        return None
    return {
        "hookSpecificOutput": {
            "hookEventName": "PostCompact",
            "additionalContext": format_post_message(over_budget),
        }
    }


def main(argv=None) -> int:
    argv = argv if argv is not None else sys.argv
    if "--pre" in argv:
        mode = "pre"
    elif "--post" in argv:
        mode = "post"
    else:
        # Wired without a mode flag — fail open rather than guess which half to run.
        return 0

    try:
        payload = json.load(sys.stdin)
    except (json.JSONDecodeError, ValueError):
        return 0
    if not isinstance(payload, dict):
        return 0

    output = run_pre(payload) if mode == "pre" else run_post(payload)
    if output:
        json.dump(output, sys.stdout)
        sys.stdout.write("\n")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        # Fail-open, deliberately broad: this hook guards a measurement, and a guard that
        # can break a session (or block a compaction on unverified assumptions) is worse
        # than no guard.
        sys.exit(0)
