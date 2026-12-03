#!/usr/bin/env python3
"""Regression tests for board-gate.py (#8412). Run: python3 board-gate.test.py

Drives the hook as a subprocess (the fail-open guard lives under __main__, #2545) against a
throwaway repo with a small board-index.md, and unit-tests the PR verdict with the git and #8226
reads stubbed.
"""

import importlib.util
import json
import os
import pathlib
import subprocess
import sys
import tempfile

HERE = pathlib.Path(__file__).parent
HOOK = HERE / "board-gate.py"
_spec = importlib.util.spec_from_file_location("board_gate", HOOK)
bg = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(bg)

INDEX = """# Индекс
| Маршрут | Телефон | Десктоп | Состояния | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `/settings` | [`Settings`](canvas/Settings.html) | [`DeskSettings`](canvas/DeskSettings.html) | — | D34 | s | — |
| `/me/event/{SlotId}` | [`Detail`](canvas/Detail.html) | — | — | — | s | — |
| `/account/sign-out` | **нет доски** | — | — | — | s | — |
| `/me/membership` | переадресация на `/me/account`, своих досок нет | — | — | — | s | — |
| Компонент | Телефон | Десктоп | Состояния | D | Спека | Заметка |
| `FlowCard` | **нет доски** | — | — | — | s | — |
| `FlowChip` | [`Chips`](canvas/Chips.html) | — | — | — | s | — |
| `FlowShared` | [`Shared`](canvas/Shared.html) | — | — | — | s | Маршруты: [`RouteA`](canvas/RouteA.html), [`RouteB`](canvas/RouteB.html) |
"""

WEB = "src/Web/FlowOS.Web/Components/Pages"


def _env_seen_by_flowos(call):
    """Run `call` with FLOWOS_OUTPUT=plain in the environment and subprocess.run stubbed; return the env the hook handed to flowos (None when it passed none)."""
    seen = {}

    def fake(*args, **kwargs):
        seen["env"] = kwargs.get("env")
        return subprocess.CompletedProcess(args, 0, stdout="", stderr="")

    real_run, real_env = subprocess.run, os.environ.get("FLOWOS_OUTPUT")
    subprocess.run, os.environ["FLOWOS_OUTPUT"] = fake, "plain"
    try:
        call()
    finally:
        subprocess.run = real_run
        if real_env is None:
            del os.environ["FLOWOS_OUTPUT"]
        else:
            os.environ["FLOWOS_OUTPUT"] = real_env
    return seen.get("env")


def run():
    failures, total = [], [0]

    def check(name, cond):
        total[0] += 1
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    seen = _env_seen_by_flowos(lambda: bg.fetch_table("."))
    check(
        "flowos is run with FLOWOS_OUTPUT=decorated even when the session says plain (the hook reads boxed output, flowos-ops#2928)",
        seen is not None
        and seen.get("FLOWOS_OUTPUT") == "decorated"
        and "PATH" in seen,
    )

    with tempfile.TemporaryDirectory() as tmp:
        root = os.path.join(tmp, "repo")
        os.makedirs(os.path.join(root, "docs/ui/redesign/canvas"))
        os.makedirs(os.path.join(root, WEB))
        with open(
            os.path.join(root, "docs/ui/redesign/board-index.md"), "w", encoding="utf-8"
        ) as fh:
            fh.write(INDEX)
        page = f"{WEB}/SettingsPage.razor"
        with open(os.path.join(root, page), "w", encoding="utf-8") as fh:
            fh.write('@page "/settings"\n<p/>')
        event = f"{WEB}/EventPage.razor"
        with open(os.path.join(root, event), "w", encoding="utf-8") as fh:
            fh.write('@page "/me/event/{SlotId:guid}"\n')
        signout = f"{WEB}/SignOut.razor"
        with open(os.path.join(root, signout), "w", encoding="utf-8") as fh:
            fh.write('@page "/account/sign-out"\n')
        membership = f"{WEB}/MyMembershipPage.razor"
        with open(os.path.join(root, membership), "w", encoding="utf-8") as fh:
            fh.write('@page "/me/membership"\n')
        state_dir = os.path.join(tmp, "tmp")
        os.makedirs(state_dir)

        def hook(mode, payload, **extra_env):
            env = {
                **os.environ,
                "CLAUDE_PROJECT_DIR": root,
                "TMPDIR": state_dir,
                **extra_env,
            }
            env.pop(
                "FLOWOS_BOARD_GATE_OFF", None
            ) if "FLOWOS_BOARD_GATE_OFF" not in extra_env else None
            args = [sys.executable, str(HOOK)] + ([mode] if mode else [])
            return subprocess.run(
                args, input=json.dumps(payload), capture_output=True, text=True, env=env
            )

        def edit(session, path, content=""):
            ti = {"file_path": os.path.join(root, path)}
            if content:
                ti["content"] = content
            return hook("", {"session_id": session, "tool_input": ti})

        def read(session, path):
            return hook(
                "--record-read",
                {
                    "session_id": session,
                    "tool_name": "Read",
                    "tool_input": {"file_path": os.path.join(root, path)},
                },
            )

        # --- edit gate
        check(
            "a redirect row with no board to open → allowed (flowos-ops#2777)",
            edit("rd1", membership).returncode == 0,
        )
        r = edit("s1", page)
        check("UI file, board not opened → blocked", r.returncode == 2)
        check(
            "block names the expected board",
            "Settings.html" in r.stderr and "DeskSettings.html" in r.stderr,
        )
        check(
            "block says to use the Read tool, and that a restart forgets (flowos-ops#2727)",
            "with the Read tool" in r.stderr and "restart" in r.stderr,
        )
        read("s1", "docs/ui/redesign/canvas/Settings.html")
        check("after opening the board → allowed", edit("s1", page).returncode == 0)
        read("s6", ".claude/worktrees/wt1/docs/ui/redesign/canvas/Settings.html")
        check(
            "a board opened in a worktree under .claude/worktrees counts (flowos-ops#3191)",
            edit("s6", page).returncode == 0,
        )
        check("a second session starts empty", edit("s2", page).returncode == 2)
        read("s3", "docs/ui/redesign/canvas/Chips.html")
        check("an unrelated board does not unblock", edit("s3", page).returncode == 2)
        r = hook(
            "--record-read",
            {
                "session_id": "s4",
                "tool_name": "Bash",
                "cwd": root,
                "tool_input": {
                    "command": "cat docs/ui/redesign/canvas/DeskSettings.html | head -5"
                },
            },
        )
        check(
            "a board opened with cat through Bash counts",
            edit("s4", page).returncode == 0,
        )
        check(
            "route constraint {SlotId:guid} resolves to {SlotId}",
            edit("s5", event).returncode == 2
            and "Detail.html" in edit("s5", event).stderr,
        )
        check(
            "a placeholder's case does not split one route in two (#8390)",
            bg.norm_route("/s/{Slug}") == bg.norm_route("/s/{slug}")
            and bg.norm_route("/s/{Slug}/book/{SlotId:guid}")
            == "/s/{slug}/book/{slotid}"
            and bg.norm_route("/s/{Slug}") != bg.norm_route("/p/{Slug}"),
        )
        check(
            "component row resolves by file stem",
            edit("s6", f"{WEB}/FlowChip.razor").returncode == 2,
        )
        check(
            "scoped .razor.css resolves through its .razor sibling",
            edit("s7", f"{WEB}/SettingsPage.razor.css").returncode == 2,
        )
        check(
            "non-UI path (.cs) → no check",
            edit("s8", "src/Web/FlowOS.Web/Program.cs").returncode == 0,
        )
        check("outside src/Web → no check", edit("s8", "docs/x.css").returncode == 0)
        check(
            "UI file absent from the index → allowed",
            edit("s8", f"{WEB}/Unlisted.razor", '@page "/nowhere"').returncode == 0,
        )

        # --- «нет доски» route
        r = edit("n1", signout)
        check(
            "«нет доски» row blocks until the chat line",
            r.returncode == 2 and "нет доски" in r.stderr,
        )
        hook(
            "--record-read",
            {
                "session_id": "n1",
                "tool_name": "Bash",
                "tool_input": {
                    "command": "flowos msg send 'нет доски: /account/sign-out · sign-out · SignOut.razor'"
                },
            },
        )
        check(
            "after the «нет доски:» line naming it → allowed",
            edit("n1", signout).returncode == 0,
        )
        hook(
            "--record-read",
            {
                "session_id": "n2",
                "tool_name": "Bash",
                "tool_input": {
                    "command": "flowos msg send 'нет доски: /other · x · y'"
                },
            },
        )
        check(
            "a «нет доски:» line for another screen does not unblock",
            edit("n2", signout).returncode == 2,
        )

        # --- Bash writes (#8889)
        def bash(session, command):
            return hook(
                "--bash-gate",
                {
                    "session_id": session,
                    "cwd": root,
                    "tool_name": "Bash",
                    "tool_input": {"command": command},
                },
            )

        target = f"{WEB}/SettingsPage.razor"
        for label, cmd in {
            "python3 -I open(..., 'w')": f"python3 -I -c \"open('{target}','w').write('x')\"",
            "python3 write_text": f"python3 -c \"import pathlib; pathlib.Path('{target}').write_text('x')\"",
            "sed -i": f"sed -i 's/a/b/' {target}",
            "tee": f"echo x | tee {target}",
            "redirect >": f"echo x > {target}",
            "redirect >>": f"echo x >> {target}",
            "cp into the tree": f"cp /tmp/new.razor {target}",
            "heredoc redirect": f"cat > {target} <<'EOF'\n@page \"/settings\"\nEOF",
        }.items():
            r = bash("b1", cmd)
            check(
                f"Bash write ({label}), board not opened → blocked", r.returncode == 2
            )
        r = bash("b1", f"sed -i 's/a/b/' {target}")
        check(
            "Bash block carries the same board message as the Edit path",
            "Settings.html" in r.stderr and "approved board" in r.stderr,
        )
        check(
            "Bash write to a scoped .razor.css resolves through its sibling",
            bash("b1", f"sed -i 's/a/b/' {WEB}/SettingsPage.razor.css").returncode == 2,
        )
        check(
            "Bash write OUTSIDE src/Web → passes",
            bash("b1", "sed -i 's/a/b/' docs/x.css").returncode == 0
            and bash("b1", "echo x > .tmp/out.txt").returncode == 0,
        )
        check(
            "Bash write to a non-UI .cs under src/Web → passes",
            bash("b1", "sed -i 's/a/b/' src/Web/FlowOS.Web/Program.cs").returncode == 0,
        )
        check(
            "Bash READ of a UI file → passes",
            bash("b1", f"cat {target}").returncode == 0
            and bash("b1", f"grep -n page {target}").returncode == 0
            and bash("b1", f"sed -n 1,5p {target}").returncode == 0,
        )
        check(
            "Bash write to an unindexed UI file → passes (index gap is not a wedge)",
            bash("b1", f"sed -i 's/a/b/' {WEB}/Unlisted.razor").returncode == 0,
        )
        read("b2", "docs/ui/redesign/canvas/Settings.html")
        check(
            "after opening the board, the same Bash write → allowed",
            bash("b2", f"sed -i 's/a/b/' {target}").returncode == 0,
        )
        check(
            "a Bash write is gated per session",
            bash("b3", f"sed -i 's/a/b/' {target}").returncode == 2,
        )
        check(
            "leading FLOWOS_BOARD_GATE_OFF=1 → allowed",
            bash("b4", f"FLOWOS_BOARD_GATE_OFF=1 sed -i 's/a/b/' {target}").returncode
            == 0,
        )
        check(
            "«нет доски» row gates a Bash write too",
            bash("b5", f"sed -i 's/a/b/' {signout}").returncode == 2,
        )

        # --- override
        r = edit("o1", page)
        check("control: blocked without override", r.returncode == 2)
        env_r = hook(
            "",
            {"session_id": "o1", "tool_input": {"file_path": os.path.join(root, page)}},
            FLOWOS_BOARD_GATE_OFF="1",
        )
        check("FLOWOS_BOARD_GATE_OFF=1 → allowed", env_r.returncode == 0)
        log = os.path.join(state_dir, "flowos-board-gate", "override.log")
        check(
            "override is logged",
            os.path.exists(log) and page in open(log, encoding="utf-8").read(),
        )

        # --- fail-open
        r = subprocess.run(
            [sys.executable, str(HOOK)],
            input="not json",
            capture_output=True,
            text=True,
        )
        check("unparseable payload → fail-open", r.returncode == 0)

    # --- PR gate (stubbed git + #8226)
    root2 = "/nonexistent"
    cmd = "flowos issue finish 8412 --body-file {f}"
    with tempfile.TemporaryDirectory() as tmp:
        bg.changed_ui_files = lambda cwd, base="main", head="HEAD": [
            f"{WEB}/SettingsPage.razor"
        ]
        bg.surface_of = lambda root, f, content="": (["/settings"], "SettingsPage")
        bg.fetch_table = lambda cwd: {"/settings": "совпадает", "/me/feed": "—"}

        def verdict(body, files=None):
            f = os.path.join(tmp, "body.md")
            with open(f, "w", encoding="utf-8") as fh:
                fh.write(body)
            if files is not None:
                bg.changed_ui_files = lambda cwd, base="main", head="HEAD": files
            c = cmd.format(f=f)
            return bg.pr_verdict(root2, tmp, c, bg.pr_command(c))

        check(
            "base_of: no --base → main", bg.base_of(["flowos", "pr", "open"]) == "main"
        )
        check(
            "base_of: --base X → X",
            bg.base_of(["flowos", "pr", "open", "--base", "task/layer-4"])
            == "task/layer-4",
        )
        check(
            "base_of: --base=X → X",
            bg.base_of(["flowos", "pr", "open", "--base=task/layer-4"])
            == "task/layer-4",
        )
        seen = []
        bg.changed_ui_files = lambda cwd, base="main", head="HEAD": (
            seen.append(base) or []
        )
        stacked = os.path.join(tmp, "stacked.md")
        with open(stacked, "w", encoding="utf-8") as fh:
            fh.write("## Summary\nx\n")
        c2 = f"flowos pr open --stack 5/5 --base task/layer-4 --body-file {stacked}"
        bg.pr_verdict(root2, tmp, c2, bg.pr_command(c2))
        check(
            "PR gate: diff is taken against the PR's own --base",
            seen == ["task/layer-4"],
        )
        check(
            "head_of: no --branch → HEAD",
            bg.head_of(["flowos", "pr", "open"]) == "HEAD",
        )
        check(
            "head_of: --branch X and --branch=X → X",
            bg.head_of(["flowos", "pr", "open", "--branch", "docs/x"]) == "docs/x"
            and bg.head_of(["flowos", "pr", "open", "--branch=docs/x"]) == "docs/x",
        )
        heads = []
        bg.changed_ui_files = lambda cwd, base="main", head="HEAD": (
            heads.append(head) or []
        )
        c3 = f"flowos pr open --branch docs/canvas-x --body-file {stacked}"
        bg.pr_verdict(root2, tmp, c3, bg.pr_command(c3))
        check(
            "PR gate: the diff is the PR's --branch, not the checked-out one (#2868)",
            heads == ["docs/canvas-x"],
        )
        bg.changed_ui_files = lambda cwd, base="main", head="HEAD": [
            f"{WEB}/SettingsPage.razor"
        ]
        c4 = f"flowos pr open --body-file {os.path.join(tmp, 'not-yet.md')}"
        msg = bg.pr_verdict(root2, tmp, c4, bg.pr_command(c4)) or ""
        check(
            "PR gate: a body file not written yet says so, not «no Board line» (#2868)",
            "not found" in msg and "no `Board:`" not in msg,
        )

        bg.changed_ui_files = lambda cwd, base="main", head="HEAD": [
            f"{WEB}/SettingsPage.razor"
        ]

        good = "## Summary\nBoard: Settings.html, DeskSettings.html\nTable: #8226 · /settings · совпадает\n"
        check("PR gate: Board + matching Table → passes", verdict(good) is None)
        bg.surface_of = lambda root, f, content="": (["/me/feed"], "FeedPage")
        unchecked = "## Summary\nBoard: Feed.html\nTable: #8226 · /me/feed · —\n"
        check(
            "PR gate: a row not checked yet («—») can be named as it is",
            verdict(unchecked) is None,
        )
        bg.surface_of = lambda root, f, content="": (["/settings"], "SettingsPage")
        check(
            "PR gate: no Board line → refused",
            "no `Board:`" in (verdict("## Summary\nx") or ""),
        )
        check(
            "PR gate: no Table line → refused",
            "no `Table:" in (verdict("Board: Settings.html\n") or ""),
        )
        check(
            "PR gate: `Table: none` with a route in the diff → refused, naming the route (#3132)",
            "/settings"
            in (verdict("Board: Settings.html\nTable: none - SettingsPage\n") or ""),
        )
        bg.surface_of = lambda root, f, content="": ([], "FlowGallery")
        check(
            "PR gate: a component-only diff with `Table: none - <component>` → passes (#3132)",
            verdict("Board: Gallery.html\nTable: none - FlowGallery\n") is None,
        )
        check(
            "PR gate: a component-only diff with no Table line → refused, and the message names `Table: none` (#3132)",
            "Table: none" in (verdict("Board: Gallery.html\n") or ""),
        )
        bg.surface_of = lambda root, f, content="": (["/settings"], "SettingsPage")
        check(
            "PR gate: a route diff with no Table line does not get the component hint (#3132)",
            "Table: none" not in (verdict("Board: Settings.html\n") or ""),
        )
        check(
            "PR gate: stale Table state → refused",
            "says" in (verdict(good.replace("совпадает", "сверяется")) or ""),
        )
        check(
            "PR gate: invalid state → refused",
            "not one of" in (verdict(good.replace("совпадает", "ok")) or ""),
        )
        check(
            "PR gate: route missing from #8226 → refused",
            "no row"
            in (
                verdict(
                    good.replace("/settings", "/zzz").replace("совпадает", "нет доски")
                )
                or ""
            )
            or "no `Table:` line for the routes"
            in (verdict(good.replace("/settings", "/zzz")) or ""),
        )
        surface_before = bg.surface_of
        bg.surface_of = lambda root, f, content="": (["/zzz"], "ZzzPage")
        no_row = (
            verdict(
                "## Summary\nBoard: Settings.html\nTable: #8226 · /zzz · сверяется\n"
            )
            or ""
        )
        bg.surface_of = surface_before
        check(
            "PR gate: the no-row refusal names table-set.js --add (flowos-ops#3184)",
            "has no row" in no_row and "table-set.js --add '/zzz'" in no_row,
        )
        check(
            "PR gate: Board: N/A with reason → exempt",
            verdict("Board: N/A — middleware only\n") is None,
        )
        check(
            "PR gate: Board: N/A without reason → refused",
            "reason" in (verdict("Board: N/A\n") or ""),
        )
        na = verdict("Board: N/A\n") or ""
        check(
            "PR gate: the N/A refusal prints both accepted forms and the 3-character rule (#3073)",
            "Board: N/A - <reason>" in na
            and "Board: <board file>" in na
            and "at least 3 characters" in na,
        )
        check(
            "PR gate: the N/A refusal says the whole Bash call was refused (#3073)",
            "whole Bash call" in na,
        )
        check(
            "PR gate: the example the refusal calls rejected IS rejected, and the one it calls accepted passes (#3073)",
            "reason" in (verdict("Board: N/A - no pixel change\n") or "")
            and verdict("Board: N/A - pixel-free, tooling only\n") is None,
        )
        check(
            "PR gate: Board: нет доски with its Table state passes",
            verdict("Board: нет доски\nTable: #8226 · /settings · совпадает\n") is None,
        )
        gidx = os.path.join(tmp, "docs/ui/redesign")
        os.makedirs(gidx)
        with open(os.path.join(gidx, "board-index.md"), "w", encoding="utf-8") as fh:
            fh.write(INDEX)

        def gverdict(body):
            f = os.path.join(tmp, "gbody.md")
            with open(f, "w", encoding="utf-8") as fh:
                fh.write(body)
            c = cmd.format(f=f)
            return bg.pr_verdict(tmp, tmp, c, bg.pr_command(c))

        check(
            "PR gate: Board · global with a listed board, no Table → passes",
            gverdict("Board: Settings, DeskSettings · global\n") is None,
        )
        check(
            "PR gate: global without a board name → refused",
            "must name" in (gverdict("Board: global\n") or ""),
        )
        check(
            "PR gate: global with an unknown board → refused",
            "does not list" in (gverdict("Board: Nowhere · global\n") or ""),
        )
        check(
            "PR gate: no UI file touched → no check",
            verdict("anything", files=[]) is None,
        )
        bg.changed_ui_files = lambda cwd, base="main", head="HEAD": [
            f"{WEB}/SettingsPage.razor"
        ]

        def boom(cwd):
            raise RuntimeError("daemon down")

        bg.fetch_table = boom
        check(
            "PR gate: unreadable #8226 → refused, not passed",
            "could not read" in (verdict(good) or ""),
        )

        c = "flowos issue finish 8412"
        check(
            "PR gate: no body in the command → refused",
            "cannot be read" in (bg.pr_verdict(root2, tmp, c, bg.pr_command(c)) or ""),
        )
        check(
            "pr_command: matches `flowos pr open`",
            bg.pr_command("flowos pr open --title x") is not None,
        )
        check(
            "pr_command: ignores other flowos verbs",
            bg.pr_command("flowos issue get 8412") is None,
        )
        # flowos-ops#2913 — a help call is not a PR open; each negative has its positive half above.
        check(
            "pr_command: `flowos pr open --help` is not an open",
            bg.pr_command("flowos pr open --help") is None,
        )
        check(
            "pr_command: `flowos issue finish -h` is not an open",
            bg.pr_command("flowos issue finish 8412 -h") is None,
        )
        check(
            "pr_command: a --help inside a quoted title does not exempt the open",
            bg.pr_command('flowos pr open --title "explain --help output"') is not None,
        )
        check(
            "pr_command: `--help` chained after a real open still finds the open",
            bg.pr_command("flowos pr open --help && flowos pr open --title x")
            is not None,
        )

    # #9318 — the CLI box wraps at 80 columns; a wrap between two words of the state cell joined with a space
    # and left «P2  #9309» (two spaces), which STATE_RE refuses, so no PR body could match that row.
    wrapped = (
        "| `/data-deletion` | DataDeletion, DataDeletionStatus | 5 | Zenbook | дефект P2\n"
        "#9309 | 02.11 local, 390 и 1440: текст-инструкция вместо экрана действий |\n"
        "| `/contacts` | Contacts | 5 | Zenbook | совпадает | note |\n"
    )
    rows = bg.parse_table(wrapped)
    # flowos-ops#2672: the wrap can also fall right AFTER the space («нет \nдоски»), which joins as two spaces.
    trailing = "| `/practitioner/profile/edit` | ProfileEdit | 5 | Zenbook | нет \nдоски | 23.10 local: x |\n"
    check(
        "parse_table: a wrap after the space inside «нет доски» is one-spaced",
        bg.parse_table(trailing).get("/practitioner/profile/edit") == "нет доски",
    )
    check(
        "parse_table: a wrapped state is one-spaced",
        rows.get("/data-deletion") == "дефект P2 #9309",
    )
    check(
        "parse_table: the one-spaced state passes STATE_RE",
        bool(bg.STATE_RE.match(rows.get("/data-deletion", ""))),
    )
    check(
        "parse_table: the next row is untouched", rows.get("/contacts") == "совпадает"
    )

    with tempfile.TemporaryDirectory() as t2:
        os.makedirs(os.path.join(t2, "docs/ui/redesign"))
        with open(
            os.path.join(t2, "docs/ui/redesign/board-index.md"), "w", encoding="utf-8"
        ) as fh:
            fh.write(INDEX)
        idx = bg.parse_index(t2)
    root = "."
    check(
        "parse_index: «Маршруты:» in a component note adds route boards",
        idx["FlowShared"]["boards"] == ["Shared", "RouteA", "RouteB"],
    )
    check(
        "parse_index: a component without the marker keeps its own boards",
        idx["FlowChip"]["boards"] == ["Chips"],
    )
    shared = f"{WEB}/FlowShared.razor"
    fresh = importlib.util.module_from_spec(_spec)
    _spec.loader.exec_module(fresh)
    check(
        "edit_verdict: a route board of a shared component opens the gate",
        fresh.edit_verdict(
            root, shared, "<p/>", {"boards": ["RouteB"], "no_board_lines": []}, idx
        )
        is None,
    )
    check(
        "edit_verdict: an unrelated board still refuses",
        fresh.edit_verdict(
            root, shared, "<p/>", {"boards": ["Chips"], "no_board_lines": []}, idx
        )
        is not None,
    )

    # flowos-ops#3226 — the project dir is the MAIN checkout, parked on a branch whose index says
    # «нет доски» for /account/sign-out; the session works in a linked worktree (`.git` is a FILE)
    # on current main, whose index has the board. The worktree's index decides.
    with tempfile.TemporaryDirectory() as t3:
        main_co = os.path.join(t3, "main")
        wt = os.path.join(main_co, ".claude/worktrees/w1")
        for co, index in (
            (main_co, INDEX),
            (
                wt,
                INDEX.replace(
                    "| `/account/sign-out` | **нет доски** |",
                    "| `/account/sign-out` | [`SignOut`](canvas/SignOut.html) |",
                ),
            ),
        ):
            os.makedirs(os.path.join(co, "docs/ui/redesign/canvas"))
            os.makedirs(os.path.join(co, WEB))
            with open(
                os.path.join(co, "docs/ui/redesign/board-index.md"),
                "w",
                encoding="utf-8",
            ) as fh:
                fh.write(index)
            with open(
                os.path.join(co, f"{WEB}/SignOut.razor"), "w", encoding="utf-8"
            ) as fh:
                fh.write('@page "/account/sign-out"\n')
        os.makedirs(os.path.join(main_co, ".git"))
        with open(os.path.join(wt, ".git"), "w", encoding="utf-8") as fh:
            fh.write("gitdir: ../../../.git/worktrees/w1\n")
        st3 = os.path.join(t3, "tmp")
        os.makedirs(st3)

        def hook3(mode, payload):
            env = {**os.environ, "CLAUDE_PROJECT_DIR": main_co, "TMPDIR": st3}
            env.pop("FLOWOS_BOARD_GATE_OFF", None)
            args = [sys.executable, str(HOOK)] + ([mode] if mode else [])
            return subprocess.run(
                args, input=json.dumps(payload), capture_output=True, text=True, env=env
            )

        wt_page = os.path.join(wt, WEB, "SignOut.razor")
        r = hook3("", {"session_id": "w1", "tool_input": {"file_path": wt_page}})
        check(
            "a worktree edit is judged by the WORKTREE's index: its board is named, not «нет доски» (#3226)",
            r.returncode == 2 and "SignOut" in r.stderr and "нет доски" not in r.stderr,
        )
        hook3(
            "--record-read",
            {
                "session_id": "w1",
                "tool_name": "Read",
                "tool_input": {
                    "file_path": os.path.join(
                        wt, "docs/ui/redesign/canvas/SignOut.html"
                    )
                },
            },
        )
        r = hook3("", {"session_id": "w1", "tool_input": {"file_path": wt_page}})
        check(
            "…and once that board is opened, the worktree edit passes (#3226)",
            r.returncode == 0,
        )
        r = hook3(
            "--bash-gate",
            {
                "session_id": "w2",
                "cwd": wt,
                "tool_input": {"command": f"sed -i 's/a/b/' {WEB}/SignOut.razor"},
            },
        )
        check(
            "a Bash write in the worktree is judged by the worktree's index too (#3226)",
            r.returncode == 2 and "SignOut" in r.stderr and "нет доски" not in r.stderr,
        )
        main_page = os.path.join(main_co, WEB, "SignOut.razor")
        r = hook3("", {"session_id": "w3", "tool_input": {"file_path": main_page}})
        check(
            "control: the main checkout's own edit still reads ITS index («нет доски»)",
            r.returncode == 2 and "нет доски" in r.stderr,
        )

    print(f"\n{total[0] - len(failures)}/{total[0]} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
