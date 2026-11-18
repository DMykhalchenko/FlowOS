#!/usr/bin/env python3
"""Regression tests for context-surface.py. Run: python3 context-surface.test.py

Uses a synthetic index (the real one lives under .tmp, not committed). The synthetic
index deliberately reproduces the SHAPE of the real one, because that shape is what
caused #3028: many documents sharing structural path tokens (`docs`, `architecture`,
`domain`, `adr`, `trc`) that say nothing about their topic. A four-entry fixture cannot
express the bug — IDF only means anything against a realistic document frequency — so
the fixture is built to scale, with a handful of genuinely distinctive documents seeded
among the noise.

Pinned contract: structural words surface NOTHING, distinctive words surface their own
document, a component's canon is reachable by the words a human uses for it, entries do
not repeat prompt after prompt, and the hit-rate signal counts what was actually read.

DELIVERY (#2545). The last block drives the hook as a SUBPROCESS, not just as imported
functions. Two things are unreachable any other way: the `except BaseException` guard
lives inside `if __name__ == "__main__"`, which importlib never executes — so the file's
central "fail-open throughout" promise sat in the one code path an import-based suite is
structurally incapable of reaching, and deleting it would have left this suite green —
and a hook that computes the right answer but writes it nowhere is the #2545 failure
exactly. Guard the channel, not just the words.
"""

import importlib.util
import json
import os
import pathlib
import subprocess
import sys
import tempfile

HOOK = pathlib.Path(__file__).with_name("context-surface.py")
_spec = importlib.util.spec_from_file_location("context_surface", HOOK)
cs = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(cs)


def _noise(n):
    """n documents that share structural tokens and differ only by an opaque id — the
    population that made the old scorer emit the same eight pointers on every prompt."""
    return [
        {
            "path": f"docs/architecture/domain/blueprint-{i:03d}.md",
            "title": f"Domain Architecture Blueprint {i:03d}",
            "flowosArea": "architecture",
            "relevantTo": ["architecture", "domain"],
            "sourceOfTruthRank": 1 if i % 4 == 0 else 3,
            "traceIds": [f"TRC-ARCH-{i:03d}"],
        }
        for i in range(n)
    ]


DISTINCT = [
    {
        "path": "docs/architecture/domain/scheduling-booking-blueprint.md",
        "title": "Scheduling, Booking, Availability, Waitlist Backend Blueprint",
        "flowosArea": "domain",
        "relevantTo": ["domain"],
        "sourceOfTruthRank": 1,
        "traceIds": [],
    },
    {
        "path": "docs/architecture/deployment.md",
        "title": "Deployment",
        "flowosArea": "architecture",
        "relevantTo": ["architecture"],
        "sourceOfTruthRank": 1,
        "traceIds": [],
    },
    {
        "path": "docs/ui/components/SettingsCategoryDrum/spec.md",
        "title": "SettingsCategoryDrum component spec",
        "flowosArea": "ui",
        "relevantTo": ["ui"],
        "sourceOfTruthRank": 3,
        "traceIds": [],
    },
    {
        "path": "docs/operations/liqpay-setup.md",
        "title": "LiqPay setup",
        "flowosArea": "operations",
        "relevantTo": ["operations"],
        "sourceOfTruthRank": 3,
        "traceIds": [],
    },
]

# More than MAX_HITS distinctive documents are needed to observe the BACKFILL, and the backfill is
# the whole point of the repeat-load silence: the repetition cap drops the good hits before the
# top-N cut, so a second block about one task is filled with the weaker docs that were promoted into
# their slots. A fixture with four distinctive docs cannot express that — the second load comes back
# empty and the test passes with the mechanism removed (verified: it did). Same lesson the file's own
# header records about #3028, one layer along.
BACKFILL = [
    {
        "path": "docs/architecture/domain/invoicing-blueprint.md",
        "title": "Invoicing blueprint",
        "flowosArea": "domain",
        "relevantTo": ["domain"],
        "sourceOfTruthRank": 1,
        "traceIds": [],
    },
    {
        "path": "docs/process/refund-policy.md",
        "title": "Refund policy",
        "flowosArea": "process",
        "relevantTo": ["process"],
        "sourceOfTruthRank": 3,
        "traceIds": [],
    },
    {
        "path": "docs/ui/blueprints/onboarding-blueprint.md",
        "title": "Onboarding blueprint",
        "flowosArea": "ui",
        "relevantTo": ["ui"],
        "sourceOfTruthRank": 1,
        "traceIds": [],
    },
    {
        "path": "docs/architecture/timezone-handling.md",
        "title": "Timezone handling",
        "flowosArea": "architecture",
        "relevantTo": ["architecture"],
        "sourceOfTruthRank": 3,
        "traceIds": [],
    },
    {
        "path": "docs/ui/components/AvatarBadge/spec.md",
        "title": "AvatarBadge component spec",
        "flowosArea": "ui",
        "relevantTo": ["ui"],
        "sourceOfTruthRank": 3,
        "traceIds": [],
    },
    {
        "path": "docs/process/kanban-board.md",
        "title": "Kanban board",
        "flowosArea": "process",
        "relevantTo": ["process"],
        "sourceOfTruthRank": 3,
        "traceIds": [],
    },
]
INDEX = _noise(200) + DISTINCT + BACKFILL


def paths(hits):
    return [e["path"] for _s, _r, e in hits]


def blank():
    return {"recent": [], "surfaced": {}, "last_task": ""}


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    # ── #3028: the block must be silent when it has nothing to say ──────────────────
    # A structural token matches most of the index and discriminates nothing. Before the
    # IDF rewrite each of these emitted a full eight-pointer block on the real index.
    for word in ("docs", "architecture", "domain", "blueprint"):
        check(f"structural word {word!r} → silent", cs.rank_entries(word, INDEX) == [])

    # Several generic words together must not sum their way over the threshold either.
    check(
        "many structural words → still silent",
        cs.rank_entries("docs architecture domain blueprint trc", INDEX) == [],
    )

    # ── distinctive words still surface their document ──────────────────────────────
    hits = cs.rank_entries("add a waitlist when the class is full", INDEX)
    check(
        "waitlist prompt → booking blueprint first",
        paths(hits)[:1] == ["docs/architecture/domain/scheduling-booking-blueprint.md"],
    )

    check(
        "one highly distinctive token is enough",
        "docs/operations/liqpay-setup.md"
        in paths(cs.rank_entries("liqpay prepay fails on staging", INDEX)),
    )

    # A CamelCase component name must be reachable by the words a human types for it.
    check(
        "human wording → CamelCase component canon",
        "docs/ui/components/SettingsCategoryDrum/spec.md"
        in paths(
            cs.rank_entries("the settings drum label wraps onto a second line", INDEX)
        ),
    )

    # ── the rank boost breaks ties; it must not promote an off-topic doc ────────────
    # NOTE: characterization, not a regression catch. This also passes on the pre-#3028
    # scorer, because no token in the prompt matches deployment.md there either. It pins
    # intent going forward; it is NOT evidence that the flat +5 was fixed. The evidence
    # for that is the structural-word block above, which does fail on the old code.
    check(
        "rank-1 boost does not promote an unrelated doc (characterization)",
        "docs/architecture/deployment.md"
        not in paths(cs.rank_entries("the settings drum label wraps", INDEX)),
    )

    # ── filler ──────────────────────────────────────────────────────────────────────
    check(
        "filler prompt → nothing", cs.rank_entries("да, давай продовжуй", INDEX) == []
    )
    check("empty prompt → nothing", cs.rank_entries("", INDEX) == [])

    # ── harness scaffolding is not a prompt ─────────────────────────────────────────
    # Caught live while fixing #3028: a Telegram read-receipt notification scored 18 hits
    # against the real index on the boilerplate's OWN words — notification, event, task,
    # background, system, monitor, deploy, alerts. IDF cannot damp those and should not:
    # they are genuinely discriminating index words. The input just was not a person
    # describing a task. A session with a coordination watch produces dozens of these.
    NOTIFICATION = """[SYSTEM NOTIFICATION - NOT USER INPUT]
This is an automated background-task event, NOT a message from the user.
Do NOT interpret this as user acknowledgement, confirmation, or response.

<task-notification>
<task-id>bdym2pixe</task-id>
<summary>Monitor event: "Telegram team chat - peer coordination + CI/deploy alerts"</summary>
<event>read by Tesseract</event>
If this event is something the user would act on now, send a PushNotification.
</task-notification>"""
    check(
        "a background task-notification surfaces nothing",
        cs.rank_entries(NOTIFICATION, INDEX) == [],
    )
    check(
        "a system-reminder block surfaces nothing",
        cs.rank_entries(
            "<system-reminder>architecture domain docs blueprint deployment"
            "</system-reminder>",
            INDEX,
        )
        == [],
    )
    # …but scaffolding APPENDED to a real prompt must not silence the real prompt.
    check(
        "a real prompt survives an appended system-reminder",
        "docs/operations/liqpay-setup.md"
        in paths(
            cs.rank_entries(
                "liqpay prepay fails on staging\n<system-reminder>be concise</system-reminder>",
                INDEX,
            )
        ),
    )

    # ── thresholds scale with index size ────────────────────────────────────────────
    # Absolute floors calibrated on N=454 made the hook incapable of emitting ANYTHING
    # below N≈90 — a mute hook is indistinguishable from a correctly-silent one, so this
    # would have been invisible. The floors are fractions of ln(N) for this reason.
    small = _noise(20) + DISTINCT
    check(
        "small index can still surface a distinctive match",
        "docs/operations/liqpay-setup.md"
        in paths(cs.rank_entries("liqpay staging", small)),
    )
    check(
        "small index still rejects structural words",
        cs.rank_entries("docs architecture domain", small) == [],
    )
    check(
        "degenerate index (1 entry) → silent, no crash",
        cs.rank_entries("liqpay", DISTINCT[:1]) == [],
    )
    check("empty index → silent, no crash", cs.rank_entries("liqpay", []) == [])

    # ── repetition cap ──────────────────────────────────────────────────────────────
    prompt = "add a waitlist when the class is full"
    first = cs.rank_entries(prompt, INDEX)
    seen = {e["path"]: s for s, _r, e in first}
    again = cs.rank_entries(prompt, INDEX, suppressed=seen)
    check(
        "an identical prompt does not repeat its pointers",
        not (set(paths(again)) & set(seen)),
    )
    check("suppressed count is reported, not hidden", again.held_back == len(first))
    check("render names the suppressed count", "not repeated" in cs.render(again))

    # An entry whose score has materially RISEN comes back: "shown and not read" often
    # means "not relevant yet", and the score rising is the signal it now is.
    faint = {e["path"]: s / 10 for s, _r, e in first}
    check(
        "a materially stronger match resurfaces despite the cap",
        set(paths(cs.rank_entries(prompt, INDEX, suppressed=faint))) & set(seen),
    )

    state = blank()
    for _ in range(cs.REPEAT_WINDOW + 2):
        cs.record_surfaced(state, [("docs/architecture/deployment.md", 9.0)])
    check("repeat window is bounded", len(state["recent"]) == cs.REPEAT_WINDOW)

    # ── hit-rate signal ─────────────────────────────────────────────────────────────
    state = blank()
    cs.record_surfaced(
        state,
        [
            ("docs/architecture/deployment.md", 9.0),
            ("docs/operations/liqpay-setup.md", 5.0),
        ],
    )
    check(
        "a read of a surfaced pointer is counted",
        cs.record_read(state, "/abs/repo/docs/architecture/deployment.md") is True,
    )
    check(
        "a read of an unsurfaced file is not counted",
        cs.record_read(state, "/abs/repo/src/Web/Program.cs") is False,
    )
    # Suffix matching without a path boundary inflates the one metric that decides
    # whether this hook survives.
    st2 = blank()
    cs.record_surfaced(st2, [("docs/README.md", 5.0)])
    # A boundary-aware suffix test is NOT sufficient here: /repo/vendor/docs/README.md
    # really does end with /docs/README.md. Only resolving against the repo root is.
    check(
        "a same-named file elsewhere is NOT counted as read",
        cs.record_read(st2, "/repo/vendor/docs/README.md", "/repo") is False,
    )
    check(
        "the genuine repo-relative read IS counted",
        cs.record_read(st2, "/repo/docs/README.md", "/repo") is True,
    )
    check(
        "a file outside the repo is NOT counted as read",
        cs.record_read(
            blank() | {"surfaced": {"docs/README.md": {"shown": 1, "read": False}}},
            "/elsewhere/docs/README.md",
            "/repo",
        )
        is False,
    )
    check(
        "a sibling with a shared suffix is NOT counted as read",
        cs.record_read(
            blank() | {"surfaced": {"AGENTS.md": {"shown": 1, "read": False}}},
            "/repo/docs/MY-AGENTS.md",
            "/repo",
        )
        is False,
    )
    check("report states the ratio", "1/2" in cs.format_report(state))
    check(
        "report flags the English-only-index caveat",
        "English-only" in cs.format_report(state),
    )

    # ── a Bash read counts too (FlowOS#4716) ───────────────────────────────────────
    # The readback answers "did the pointer reach anyone", not "which tool opened it".
    # Before this, only `tool_input.file_path` was inspected, so `cat docs/x.md` — the
    # way auto-mode sessions read files BY INSTRUCTION — marked nothing, and the 0/14
    # hit rate the harness audit was about to act on was measured through that blind spot.
    rb = cs.hook_readback

    def bash_paths(command, cwd="/repo"):
        return rb.read_paths_from_payload(
            {"tool_name": "Bash", "cwd": cwd, "tool_input": {"command": command}},
            "/repo",
        )

    for label, command, expected in (
        ("cat", "cat docs/README.md", ["/repo/docs/README.md"]),
        ("sed -n range", "sed -n '1,80p' docs/README.md", ["/repo/docs/README.md"]),
        ("head with a flag", "head -30 docs/README.md", ["/repo/docs/README.md"]),
        ("grep names the file", "grep -n foo docs/README.md", ["/repo/docs/README.md"]),
        ("absolute path", "cat /repo/docs/README.md", ["/repo/docs/README.md"]),
        (
            "second pipeline segment",
            "true | cat docs/README.md",
            ["/repo/docs/README.md"],
        ),
        # The other direction: a command that WRITES or DELETES the file did not open it,
        # and counting it would inflate the one number that decides these hooks' fate.
        # `cat foo > docs/README.md` reads foo and WRITES docs/README.md; only the
        # operand before the redirect reached the transcript.
        ("redirect target is a write", "cat foo > docs/README.md", ["/repo/foo"]),
        ("rm is not a read", "rm docs/README.md", []),
        ("sed -i is an edit", "sed -i s/a/b/ docs/README.md", []),
        (
            "grep pattern is not a path",
            "grep docs/README.md src/*.cs",
            ["/repo/src/*.cs"],
        ),
    ):
        check(f"bash read extraction — {label}", bash_paths(command) == expected)

    check(
        "a Read payload still yields its file_path",
        rb.read_paths_from_payload(
            {"tool_name": "Read", "tool_input": {"file_path": "/repo/docs/README.md"}},
            "/repo",
        )
        == ["/repo/docs/README.md"],
    )
    check(
        "a non-reading Bash call yields nothing",
        rb.read_paths_from_payload(
            {
                "tool_name": "Bash",
                "cwd": "/repo",
                "tool_input": {"command": "dotnet build"},
            },
            "/repo",
        )
        == [],
    )
    # Relative operands resolve against the SHELL's cwd, not the hook process's: a hook
    # does not inherit the Bash tool's directory, and resolving against its own would
    # mis-resolve every relative path.
    check(
        "a relative operand resolves against the payload cwd",
        bash_paths("cat README.md", cwd="/repo/docs") == ["/repo/docs/README.md"],
    )

    st3 = blank()
    cs.record_surfaced(st3, [("docs/README.md", 5.0)])
    check(
        "a bash-opened pointer is marked read end to end",
        any(
            cs.record_read(st3, rp, "/repo") for rp in bash_paths("cat docs/README.md")
        ),
    )

    merged = cs.merge_states([state, st2])
    check("states merge for a cross-session report", len(merged["surfaced"]) == 3)

    # ── fail-open: a corrupt state file must never reach the user's prompt ──────────
    for bad in (
        {"recent": "notalist", "surfaced": {}},
        {"recent": [None, "x"], "surfaced": "nope"},
        ["not", "a", "dict"],
        {"surfaced": {"docs/a.md": "not-a-dict"}},
        {"recent": [["docs/a.md"]], "surfaced": {}},
    ):  # pre-#3028 list shape
        with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False) as fh:
            json.dump(bad, fh)
            tmp = fh.name
        try:
            st = cs.load_state(tmp)
            cs.record_surfaced(st, [("docs/a.md", 5.0)])
            cs.record_read(st, "/repo/docs/a.md")
            cs.suppressed_paths(st)
            cs.format_report(st)
            ok = True
        except Exception:
            ok = False
        finally:
            os.unlink(tmp)
        check(f"corrupt state {str(bad)[:26]}… → no throw", ok)

    check(
        "missing state file → empty state",
        cs.load_state("/nonexistent/dir/state.json") == blank(),
    )

    # ── DELIVERY + fail-open, driven as a real subprocess (#2545) ───────────────────
    with tempfile.TemporaryDirectory() as root:
        idx = pathlib.Path(root, ".tmp/flowos/context-index")
        idx.mkdir(parents=True)
        index_file = idx / "flowos-context-index.json"
        index_file.write_text(
            json.dumps({"repositoryRoot": root, "entries": INDEX}), encoding="utf-8"
        )
        env = dict(os.environ, CLAUDE_PROJECT_DIR=root, TMPDIR=root)

        # The checkout is deliberately NOT named after the repo. A `--repo` argument carries a
        # GitHub name and the directory carries a local one; the first version of the cross-repo
        # check compared the two as if they were the same string, and the test could not catch it
        # because the fixture built its expectation from the same basename — asserting the
        # assumption instead of checking it (Tesseract, review of FlowOS#3559). Here the two differ,
        # so anything that reads the directory where it should read the remote goes red.
        REPO_NAME = "FlowOS"
        assert os.path.basename(root).lower() != REPO_NAME.lower(), (
            "fixture must not name the dir after the repo"
        )

        # A REAL repository, not a hand-written `.git/config`: the linked-worktree case below depends on
        # a layout that is git's to define, and a fixture shaped to our own parser would prove only that
        # the parser parses itself. `have_git` is checked, never assumed — a silently skipped case is a
        # false green.
        # Every GIT_* variable is stripped. Git EXPORTS `GIT_DIR`/`GIT_INDEX_FILE` to its hooks, and the
        # pre-commit hook runs this suite — so inheriting them points the fixture's `git init` and
        # `worktree add` at the REAL repository. Found by the pre-commit run failing while the same
        # suite passed standalone; it failed loudly only because the not-run case is reported rather
        # than skipped. A test that shells out to git and inherits the ambient git environment is not
        # isolated, and the direction that environment sends it is the working tree you are committing.
        git_env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}

        def git(*args, cwd=root):
            return subprocess.run(
                ["git", "-c", "user.email=t@e.st", "-c", "user.name=t", *args],
                cwd=cwd,
                capture_output=True,
                text=True,
                env=git_env,
            )

        have_git = git("init", "-q", "-b", "main").returncode == 0
        if have_git:
            git(
                "remote",
                "add",
                "origin",
                f"git@github.com:DMykhalchenko/{REPO_NAME}.git",
            )
            git("commit", "-q", "--allow-empty", "-m", "root")
        else:
            gitdir = pathlib.Path(root, ".git")
            gitdir.mkdir(exist_ok=True)
            (gitdir / "config").write_text(
                f'[remote "origin"]\n\turl = git@github.com:DMykhalchenko/{REPO_NAME}.git\n',
                encoding="utf-8",
            )

        def hook(payload, *args, text=None):
            return subprocess.run(
                [sys.executable, str(HOOK), *args],
                input=json.dumps(payload) if text is None else text,
                capture_output=True,
                text=True,
                env=env,
            )

        r = hook(
            {"prompt": "add a waitlist when the class is full", "session_id": "s1"}
        )
        check(
            "UserPromptSubmit actually WRITES the block to stdout",
            r.returncode == 0 and "scheduling-booking-blueprint.md" in r.stdout,
        )

        r = hook({"prompt": "docs architecture domain", "session_id": "s1"})
        check(
            "a generic prompt writes nothing at all",
            r.returncode == 0 and r.stdout == "",
        )

        r = hook(
            {
                "session_id": "s1",
                "tool_input": {
                    "file_path": os.path.join(
                        root, "docs/architecture/domain/scheduling-booking-blueprint.md"
                    )
                },
            },
            "--record-read",
        )
        check(
            "--record-read prints NOTHING (it is a PostToolUse sink)",
            r.returncode == 0 and r.stdout == "",
        )

        r = hook({}, "--report", "s1")
        check("--report reads back the recorded hit", "READ" in r.stdout)

        r = hook({}, "--report")
        check(
            "--report with NO session id aggregates instead of a false zero",
            "recorded session(s)" in r.stdout and "READ" in r.stdout,
        )

        # Every one of these must exit 0 with nothing on stderr: this hook runs on every
        # prompt, and a context aid that can fail a prompt is worse than none.
        malformed = [
            ("not json at all", None, "malformed stdin"),
            (None, {"prompt": 123, "session_id": {}}, "wrong-typed payload fields"),
        ]
        for text, payload, label in malformed:
            r = hook(payload or {}, text=text)
            check(
                f"fail-open: {label} → exit 0, silent stderr",
                r.returncode == 0 and r.stderr == "",
            )

        for broken, label in (
            ({"entries": ["a string, not an entry"]}, "index entries are strings"),
            ({"entries": {"not": "a list"}}, "index entries is a dict"),
            ({"no_entries_key": []}, "index missing entries key"),
            ("[]", "index is a bare list"),
            ("{ truncated", "index is truncated JSON"),
        ):
            index_file.write_text(
                broken if isinstance(broken, str) else json.dumps(broken),
                encoding="utf-8",
            )
            r = hook(
                {"prompt": "add a waitlist when the class is full", "session_id": "s2"}
            )
            check(
                f"fail-open: {label} → exit 0, silent stderr",
                r.returncode == 0 and r.stderr == "",
            )
        index_file.write_text(
            json.dumps({"repositoryRoot": root, "entries": INDEX}), encoding="utf-8"
        )

        # The __main__ guard itself: corrupt state that survives load_state cannot be
        # constructed, so prove the guard by making the file unreadable as JSON *and*
        # the state dir a file, which breaks makedirs inside save_state's own try.
        state_dir = pathlib.Path(root, "flowos-context-surface")
        if state_dir.exists():
            for f in state_dir.iterdir():
                f.unlink()
            state_dir.rmdir()
        state_dir.write_text("i am a file, not a directory", encoding="utf-8")
        r = hook(
            {"prompt": "add a waitlist when the class is full", "session_id": "s3"}
        )
        check(
            "fail-open: unwritable state location → exit 0, silent stderr",
            r.returncode == 0 and r.stderr == "",
        )
        # …and give it back, or every later case runs against a hook that cannot persist state and
        # a repeat-suppression test would pass for the wrong reason.
        state_dir.unlink()

        # flowos-ops#916 — the rehung trigger. The hook's problem was never its ranking; it was that
        # `UserPromptSubmit` gave it a handful of chances per shift while the work happened in
        # between. It now also fires when a task is LOADED, where the pointers are worth reading.
        r = hook(
            {
                "session_id": "s4",
                "tool_input": {"command": "flowos issue get 3391 --diff"},
                "tool_response": {
                    "stdout": "Title: add a waitlist when the class is full\n"
                    "Labels: domain:scheduling"
                },
            }
        )
        out = r.stdout.strip()
        check("task-load command surfaces pointers", r.returncode == 0 and out != "")

        # #2545, the failure this move would otherwise have walked straight into: a PostToolUse hook's
        # plain stdout reaches the USER and is dropped before the agent sees it. Assert the CHANNEL,
        # not the text — a hook that says the right thing to nobody is the bug being fixed.
        try:
            delivered = json.loads(out)["hookSpecificOutput"]["additionalContext"]
        except Exception:
            delivered = ""
        check(
            "delivered via hookSpecificOutput.additionalContext, not bare stdout",
            bool(delivered),
        )

        # Found live while building this: the pattern was searched against the WHOLE command line, so
        # a `python3 - <<PY` heredoc whose body merely contained the phrase made the hook speak. A
        # guard that matches embedded text speaks on the wrong turns, which is the failure this rehang
        # exists to fix, not a cosmetic one.
        r = hook(
            {
                "session_id": "s4",
                "tool_input": {
                    "command": 'python3 - <<PY\nx = "flowos issue get 3391"\nPY'
                },
                "tool_response": {"stdout": "done"},
            }
        )
        check(
            "the phrase inside a heredoc is not a task load",
            r.returncode == 0 and r.stdout.strip() == "",
        )

        # …but a real invocation behind env assignments still counts.
        r = hook(
            {
                "session_id": "s6",
                "tool_input": {"command": "FLOWOS_GUARD_OFF=1 flowos issue get 3391"},
                "tool_response": {"stdout": "Title: liqpay prepay fails on staging"},
            }
        )
        check(
            "an env-prefixed task load still surfaces",
            r.returncode == 0 and r.stdout.strip() != "",
        )

        # Silence is the default, and a PostToolUse matcher sees every Bash call — so anything that is
        # not a task load must say nothing at all, or this becomes the block everyone learns to skip.
        r = hook(
            {
                "session_id": "s4",
                "tool_input": {"command": "git status"},
                "tool_response": {"stdout": "clean"},
            }
        )
        check(
            "an unrelated Bash command stays silent",
            r.returncode == 0 and r.stdout.strip() == "",
        )

        # flowos-ops#916, second pass — the rehang fixed the starvation and bought the opposite
        # problem: 0 of 38 pointers read across 12 emissions, because the trigger fires on loads the
        # index cannot possibly serve. Both silences below are asserted against the SAME payload that
        # emitted a moment earlier, so each one is proved by the contrast, not by a lone empty stdout
        # (an empty stdout is also what a broken hook produces).
        WIDE = (
            "Title: waitlist, invoice, refund, onboarding, timezone, avatar and kanban all move "
            "together in this slice — liqpay included"
        )
        load = {
            "session_id": "s7",
            "tool_input": {"command": "flowos issue get 3391 --diff"},
            "tool_response": {"stdout": WIDE},
        }
        check("a first task load speaks", hook(load).stdout.strip() != "")
        # The slice re-read comes FIRST of the two repeats, because it is the one with unshown docs
        # still available to backfill — it is the case that goes red when the check is removed.
        check(
            "reading the same issue in slices is still the same task",
            hook(
                {
                    **load,
                    "tool_input": {
                        "command": "flowos issue get 3391 --diff | sed -n '1,80p'"
                    },
                }
            ).stdout.strip()
            == "",
        )
        check("…and so is an identical re-run", hook(load).stdout.strip() == "")
        check(
            "a DIFFERENT issue in the same session speaks again",
            hook(
                {
                    **load,
                    "tool_input": {"command": "flowos issue get 4102"},
                    "tool_response": {
                        "stdout": "Title: the settings drum label wraps onto two lines"
                    },
                }
            ).stdout.strip()
            != "",
        )

        # A cross-repo load: this index describes one repository's docs, so an issue belonging to
        # another repo has no matching document by construction — a misfit list, not a ranking.
        crossrepo = {
            "session_id": "s8",
            "tool_input": {
                "command": "flowos issue get 916 --repo DMykhalchenko/flowos-ops"
            },
            "tool_response": {"stdout": "Title: add a waitlist when the class is full"},
        }
        check(
            "an issue from another repo surfaces nothing",
            hook(crossrepo).stdout.strip() == "",
        )
        check(
            "…and the identical text loaded from THIS repo still does",
            hook(
                {
                    **crossrepo,
                    "session_id": "s9",
                    "tool_input": {"command": "flowos issue get 916"},
                }
            ).stdout.strip()
            != "",
        )
        # The GIT REMOTE decides what "this repo" means, not the folder it was cloned into. This is
        # the case that goes red if the check compares against the directory: the fixture's clone is
        # a tempdir, and its remote says FlowOS.
        check(
            "--repo naming this repo by its REMOTE name is not silenced",
            hook(
                {
                    **crossrepo,
                    "session_id": "s10",
                    "tool_input": {
                        "command": f"flowos issue get 916 --repo DMykhalchenko/{REPO_NAME}"
                    },
                }
            ).stdout.strip()
            != "",
        )
        # …and the directory name may still MATCH — it is a name, never a reason to refuse.
        check(
            "--repo naming the checkout directory is also accepted",
            hook(
                {
                    **crossrepo,
                    "session_id": "s11",
                    "tool_input": {
                        "command": f"flowos issue get 916 --repo Owner/{os.path.basename(root)}"
                    },
                }
            ).stdout.strip()
            != "",
        )

        # A LINKED WORKTREE has `.git` as a FILE, so `<root>/.git/config` raises NotADirectoryError and
        # the remotes go unread — in exactly the checkouts whose directory name is a generated string
        # (`isolation: worktree`). Two independent requirements, and the first version failed both:
        # resolve the file so the remotes ARE read, and never spend an unread config as a refusal.
        # Driven against a REAL `git worktree add`, not a hand-written `.git` file, because the layout
        # is git's to define and a fixture shaped to our own parser would prove only that it parses
        # itself. Skipped, loudly, if git is unavailable — a silently skipped case is a false green.
        wt_root = pathlib.Path(root, "linked-worktree-2f9a")
        made = (
            git("worktree", "add", "-q", "--detach", str(wt_root)) if have_git else None
        )
        if made is None or made.returncode != 0:
            detail = "git unavailable" if made is None else made.stderr.strip()[:60]
            check(
                f"linked-worktree cases NOT RUN ({detail}) — reported, not skipped silently",
                False,
            )
        else:
            (wt_root / ".tmp/flowos/context-index").mkdir(parents=True, exist_ok=True)
            (
                wt_root / ".tmp/flowos/context-index/flowos-context-index.json"
            ).write_text(
                json.dumps({"repositoryRoot": str(wt_root), "entries": INDEX}),
                encoding="utf-8",
            )
            check(
                "fixture sanity: the worktree's .git really is a file, not a directory",
                (wt_root / ".git").is_file(),
            )
            wt_env = dict(env, CLAUDE_PROJECT_DIR=str(wt_root))

            def wt_hook(payload):
                return subprocess.run(
                    [sys.executable, str(HOOK)],
                    input=json.dumps(payload),
                    capture_output=True,
                    text=True,
                    env=wt_env,
                )

            # The remote is reachable through the worktree's `gitdir:` pointer, so this repo's own
            # issue speaks — the directory is named nothing like the repo, which is the whole point.
            check(
                "in a linked worktree, --repo naming this repo by its REMOTE speaks",
                wt_hook(
                    {
                        **crossrepo,
                        "session_id": "w1",
                        "tool_input": {
                            "command": f"flowos issue get 916 --repo DMykhalchenko/{REPO_NAME}"
                        },
                    }
                ).stdout.strip()
                != "",
            )
            # …and the control: the check is resolved, not switched off in worktrees.
            check(
                "in a linked worktree, a genuinely cross-repo load is still silenced",
                wt_hook({**crossrepo, "session_id": "w2"}).stdout.strip() == "",
            )
            subprocess.run(
                ["git", "worktree", "remove", "--force", str(wt_root)],
                cwd=root,
                capture_output=True,
            )

        # No readable remotes at all → no evidence, so nothing is refused. An unknown spent as a
        # refusal is what made the worktree case silent, and it is the unrecoverable direction:
        # a permanently mute hook is indistinguishable from a correctly quiet one.
        bare_root = pathlib.Path(root, "no-git-here")
        (bare_root / ".tmp/flowos/context-index").mkdir(parents=True)
        (bare_root / ".tmp/flowos/context-index/flowos-context-index.json").write_text(
            json.dumps({"repositoryRoot": str(bare_root), "entries": INDEX}),
            encoding="utf-8",
        )
        check(
            "with no readable remotes, a cross-repo --repo is NOT silenced (unknown is not a claim)",
            subprocess.run(
                [sys.executable, str(HOOK)],
                input=json.dumps({**crossrepo, "session_id": "w3"}),
                capture_output=True,
                text=True,
                env=dict(env, CLAUDE_PROJECT_DIR=str(bare_root)),
            ).stdout.strip()
            != "",
        )

        # Both spellings of the same task are one task: the repeat between the two forms is exactly
        # what a session does when it re-reads an issue after adding an explicit --repo.
        bare = {
            "session_id": "s12",
            "tool_input": {"command": "flowos issue get 4242"},
            "tool_response": {"stdout": WIDE},
        }
        check("a bare task load speaks", hook(bare).stdout.strip() != "")
        check(
            "the same issue re-loaded WITH --repo on this repo is still the same task",
            hook(
                {
                    **bare,
                    "tool_input": {
                        "command": f"flowos issue get 4242 --repo DMykhalchenko/{REPO_NAME}"
                    },
                }
            ).stdout.strip()
            == "",
        )

        # A real user prompt still takes the plain-stdout path: UserPromptSubmit was not removed, only
        # supplemented, and its delivery contract is different.
        r = hook(
            {"prompt": "add a waitlist when the class is full", "session_id": "s5"}
        )
        check(
            "a user prompt still emits on plain stdout",
            r.returncode == 0 and not r.stdout.strip().startswith("{"),
        )

    check(
        "Cyrillic inflections of one word are one token",
        cs.tokenize("маршрутов") == cs.tokenize("маршрута") == cs.tokenize("маршрутах"),
    )
    check(
        "a Latin word is not stemmed",
        cs.tokenize("booking") == {"booking"} and "book" not in cs.tokenize("booking"),
    )

    return failures


if __name__ == "__main__":
    _fails = run()
    print(f"\n{'ALL PASSED' if not _fails else str(len(_fails)) + ' FAILURE(S)'}")
    for f in _fails:
        print(f"  ✗ {f}")
    sys.exit(1 if _fails else 0)
