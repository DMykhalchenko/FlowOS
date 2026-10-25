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
| Компонент | Телефон | Десктоп | Состояния | D | Спека | Заметка |
| `FlowCard` | **нет доски** | — | — | — | s | — |
| `FlowChip` | [`Chips`](canvas/Chips.html) | — | — | — | s | — |
"""

WEB = "src/Web/FlowOS.Web/Components/Pages"


def run():
    failures, total = [], [0]

    def check(name, cond):
        total[0] += 1
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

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
        r = edit("s1", page)
        check("UI file, board not opened → blocked", r.returncode == 2)
        check(
            "block names the expected board",
            "Settings.html" in r.stderr and "DeskSettings.html" in r.stderr,
        )
        read("s1", "docs/ui/redesign/canvas/Settings.html")
        check("after opening the board → allowed", edit("s1", page).returncode == 0)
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
        bg.changed_ui_files = lambda cwd: [f"{WEB}/SettingsPage.razor"]
        bg.surface_of = lambda root, f, content="": (["/settings"], "SettingsPage")
        bg.fetch_table = lambda cwd: {"/settings": "совпадает", "/me/feed": "—"}

        def verdict(body, files=None):
            f = os.path.join(tmp, "body.md")
            with open(f, "w", encoding="utf-8") as fh:
                fh.write(body)
            if files is not None:
                bg.changed_ui_files = lambda cwd: files
            c = cmd.format(f=f)
            return bg.pr_verdict(root2, tmp, c, bg.pr_command(c))

        good = "## Summary\nBoard: Settings.html, DeskSettings.html\nTable: #8226 · /settings · совпадает\n"
        check("PR gate: Board + matching Table → passes", verdict(good) is None)
        check(
            "PR gate: no Board line → refused",
            "no `Board:`" in (verdict("## Summary\nx") or ""),
        )
        check(
            "PR gate: no Table line → refused",
            "no `Table:" in (verdict("Board: Settings.html\n") or ""),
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
        check(
            "PR gate: Board: N/A with reason → exempt",
            verdict("Board: N/A — middleware only\n") is None,
        )
        check(
            "PR gate: Board: N/A without reason → refused",
            "reason" in (verdict("Board: N/A\n") or ""),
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
        bg.changed_ui_files = lambda cwd: [f"{WEB}/SettingsPage.razor"]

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

    print(f"\n{total[0] - len(failures)}/{total[0]} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
