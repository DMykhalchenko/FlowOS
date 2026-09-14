#!/usr/bin/env python3
"""Regression tests for compact-skill-guard.py. Run: python3 compact-skill-guard.test.py

The load-bearing case (#5646's own DoD bullet 1) replays FlowOS#4713 almost exactly:
a `verify`-sized SKILL.md (over the 5,000-token re-attach budget) invoked in a session,
then a PreCompact firing followed by a PostCompact firing for the same session — and
asserts the guard would have named the loss BEFORE it happened and re-asserted it AFTER,
which is precisely the visibility #4713 found missing (nothing in the transcript said a
word while 59% of the skill silently vanished).

Driven as real subprocesses (#2545) against a throwaway TMPDIR + CLAUDE_PROJECT_DIR, so
the fail-open guard under `if __name__ == "__main__"` is actually exercised and nothing
touches the real /tmp or this repo's own .claude/skills/.
"""

import json
import os
import pathlib
import subprocess
import sys
import tempfile

HOOK = pathlib.Path(__file__).with_name("compact-skill-guard.py")
INVOKE_HOOK = pathlib.Path(__file__).with_name("skill-invoke-log.py")

sys.path.insert(0, str(HOOK.parent))
import compact_guard_state as cgs  # noqa: E402


def run():
    failures = []
    total = [0]

    def check(name, cond):
        total[0] += 1
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        root = os.path.join(tmp, "repo")
        os.makedirs(os.path.join(root, ".claude", "skills", "verify"))
        os.makedirs(os.path.join(root, ".claude", "skills", "small-skill"))

        # #4713's own measurement: 47,760 bytes ≈ 11,940 tokens at bytes/4, well over the
        # 5,000-token budget. Reproduce the byte count exactly rather than a round number,
        # so this test is anchored to the real incident, not to a convenient fixture.
        pathlib.Path(root, ".claude", "skills", "verify", "SKILL.md").write_text(
            "x" * 47760, encoding="utf-8"
        )
        # Comfortably under budget — must never trigger anything.
        pathlib.Path(root, ".claude", "skills", "small-skill", "SKILL.md").write_text(
            "y" * 400, encoding="utf-8"
        )

        state_home = os.path.join(tmp, "state")
        os.makedirs(state_home, exist_ok=True)
        env = dict(os.environ, TMPDIR=state_home, CLAUDE_PROJECT_DIR=root)
        # compact_guard_state reads TMPDIR from THIS process's environment when the test
        # calls it directly (snapshot_path, invoked_skills) — the subprocess env above
        # only reaches the child. Point this process at the same throwaway dir so both
        # halves agree on where state lives.
        prev_tmpdir = os.environ.get("TMPDIR")
        os.environ["TMPDIR"] = state_home

        def invoke_skill(session, skill):
            subprocess.run(
                [sys.executable, str(INVOKE_HOOK)],
                input=json.dumps(
                    {"session_id": session, "tool_input": {"skill": skill}}
                ),
                capture_output=True,
                text=True,
                env=env,
            )

        def guard(mode, payload):
            return subprocess.run(
                [sys.executable, str(HOOK), mode],
                input=json.dumps(payload),
                capture_output=True,
                text=True,
                env=env,
            )

        # --- The #4713 replay ---------------------------------------------------
        invoke_skill("sess-4713", "verify")

        pre = guard("--pre", {"session_id": "sess-4713"})
        check("--pre exits clean", pre.returncode == 0)
        pre_out = json.loads(pre.stdout)
        check(
            "--pre fires BEFORE compaction and names the doomed hookEventName",
            pre_out["hookSpecificOutput"]["hookEventName"] == "PreCompact",
        )
        pre_msg = pre_out["hookSpecificOutput"]["additionalContext"]
        check("--pre names the over-budget skill by name", "verify" in pre_msg)
        check("--pre states the measured token count", "11940" in pre_msg)
        check(
            "--pre states how much would survive re-attach",
            "42%" in pre_msg,  # round(5000/11940*100) == 42
        )
        check(
            "--pre never mentions the under-budget skill",
            "small-skill" not in pre_msg,
        )

        snapshot = cgs.snapshot_path("sess-4713")
        check("--pre writes a snapshot for --post to react to", snapshot.is_file())

        post = guard("--post", {"session_id": "sess-4713"})
        check("--post exits clean", post.returncode == 0)
        post_out = json.loads(post.stdout)
        check(
            "--post fires AFTER compaction and names the right hookEventName",
            post_out["hookSpecificOutput"]["hookEventName"] == "PostCompact",
        )
        post_msg = post_out["hookSpecificOutput"]["additionalContext"]
        check(
            "--post re-asserts the loss by name, so the agent knows to re-invoke it",
            "verify" in post_msg and "re-invoke" in post_msg,
        )
        check(
            "this is exactly the visibility #4713 found missing: something in the "
            "transcript now says the loss happened, before AND after",
            "verify" in pre_msg and "verify" in post_msg,
        )

        check(
            "--post consumes the snapshot — a later compaction re-measures fresh",
            not snapshot.exists(),
        )
        post_again = guard("--post", {"session_id": "sess-4713"})
        check(
            "a second --post with nothing left to report emits nothing",
            post_again.stdout == "",
        )

        # --- Under-budget skills never trigger anything --------------------------
        invoke_skill("sess-small", "small-skill")
        pre_small = guard("--pre", {"session_id": "sess-small"})
        check(
            "an under-budget invoked skill produces no --pre output",
            pre_small.stdout == "",
        )
        check(
            "…and writes no snapshot",
            not cgs.snapshot_path("sess-small").exists(),
        )

        # --- A session with nothing invoked at all --------------------------------
        pre_empty = guard("--pre", {"session_id": "sess-nothing-invoked"})
        check("no invoked skills at all → no --pre output", pre_empty.stdout == "")

        # --- Wiring-mistake fail-open: no mode flag -------------------------------
        no_mode = subprocess.run(
            [sys.executable, str(HOOK)],
            input=json.dumps({"session_id": "sess-4713"}),
            capture_output=True,
            text=True,
            env=env,
        )
        check(
            "no --pre/--post flag → fails open silently rather than guessing",
            no_mode.returncode == 0 and no_mode.stdout == "",
        )

        # --- Fail-open on malformed input -----------------------------------------
        bad = subprocess.run(
            [sys.executable, str(HOOK), "--pre"],
            input="{ not json",
            capture_output=True,
            text=True,
            env=env,
        )
        check("fail-open: malformed stdin on --pre → exit 0", bad.returncode == 0)

        # --- Pure unit checks on the shared budget math ---------------------------
        check(
            "estimate_tokens matches #4713's own bytes/4 math",
            cgs.estimate_tokens(47760) == 11940,
        )
        check(
            "a skill exactly at the budget does not count as over budget",
            cgs.estimate_tokens(cgs.RE_ATTACH_TOKEN_BUDGET * cgs.BYTES_PER_TOKEN)
            == cgs.RE_ATTACH_TOKEN_BUDGET,
        )

        if prev_tmpdir is None:
            os.environ.pop("TMPDIR", None)
        else:
            os.environ["TMPDIR"] = prev_tmpdir

    print(f"\n{total[0] - len(failures)}/{total[0]} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
