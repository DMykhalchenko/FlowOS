# SPDX-License-Identifier: Apache-2.0
"""Partner PRs awaiting this session's review — one reader for two moments (flowos-ops#2904).

In pair mode a partner's PR waited for a review until the owner wrote a reminder in chat (three times on
2026-11-20). The instruction gave the agent no moment at which to look, so the hooks supply two:

  --prompt-line   UserPromptSubmit: one line per PR, author and age, silent when none are pending.
  --banner        SessionStart: the count with the oldest age, after a `/clear` or a resume.

The source is `flowos review list`, whose reviewer cell reads `to review · opened by <agent>` for a PR some
other agent opened (flowos-ops#2906) and `your PR` for this session's own. The table wraps long cells over
several physical lines, so rows are rebuilt from the box before they are read. The list cannot say whether
this session already reviewed (GitHub keeps the request until the PR merges), so a row counts as pending
only while no review by anyone other than the owner and the PR's author exists — a heuristic stated here,
because an over-count costs a glance and an under-count is the failure the task exists to remove.

Fail-open throughout: an unreachable daemon, a missing `gh` or an unreadable table prints nothing. A cached
answer (90 s) keeps a prompt from paying for the list and one `gh` call per row every time.
"""

import json
import os
import re
import subprocess
import sys
import time
from datetime import datetime, timezone
from pathlib import Path

OWNER_LOGIN = "DMykhalchenko"
CACHE_SECONDS = 90
LIST_TIMEOUT = 8
GH_TIMEOUT = 6
UNKNOWN_AUTHORS = {"unknown", "?", "-", "—"}
ROW_RE = re.compile(r"to review\s*·?\s*opened by\s+(\S+)", re.IGNORECASE)


def flowos_env():
    """The environment `flowos` is run in here: this hook parses its BOXED output, and flowos prints plain output by itself in an agent session (flowos-ops#2928), so the boxed form is asked for by name."""
    return {**os.environ, "FLOWOS_OUTPUT": "decorated"}


def parse_review_table(text):
    """Rows of the box-drawn `flowos review list` as dicts: repo, pr, reviewer. A cell wrapped over several
    lines is joined back (the repo without a space — it breaks mid-word; the rest with one)."""
    rows = []
    group = []

    def flush():
        if not group:
            return
        cols = len(group[0])
        cells = []
        for c in range(cols):
            parts = [g[c].strip() for g in group if c < len(g) and g[c].strip()]
            cells.append(("" if c == 0 else " ").join(parts))
        if len(cells) >= 5:
            number = re.match(r"\d+", cells[2])
            rows.append(
                {
                    "repo": cells[0],
                    "pr": int(number.group(0)) if number else None,
                    "reviewer": cells[4],
                }
            )
        group.clear()

    for line in text.splitlines():
        stripped = line.strip()
        if stripped.startswith("│"):
            group.append([c for c in stripped.strip("│").split("│")])
        elif stripped[:1] in "├└┌":
            flush()
    flush()
    return [r for r in rows if r["pr"] is not None and r["repo"] != "Repo"]


def awaiting_rows(table_text):
    out = []
    for row in parse_review_table(table_text):
        m = ROW_RE.search(row["reviewer"])
        # An author the daemon could not name (`unknown`) is not a partner: the list reads `your PR` only when it knows who opened it, so an
        # unknown opener may well be this session's own — reported 2026-11-21 on flowos-ops#2931, the first PR to carry the unknown author.
        if m and m.group(1).lower() not in UNKNOWN_AUTHORS:
            out.append({"repo": row["repo"], "pr": row["pr"], "author": m.group(1)})
    return out


def _gh_pr(repo, number):
    try:
        res = subprocess.run(
            [
                "gh",
                "pr",
                "view",
                str(number),
                "--repo",
                repo,
                "--json",
                "createdAt,state,author,reviews,title,isDraft",
            ],
            capture_output=True,
            text=True,
            timeout=GH_TIMEOUT,
        )
        return json.loads(res.stdout) if res.returncode == 0 else None
    except Exception:
        return None


def _age_seconds(created_at, now):
    try:
        created = datetime.strptime(created_at, "%Y-%m-%dT%H:%M:%SZ").replace(
            tzinfo=timezone.utc
        )
        return max(0, int(now - created.timestamp()))
    except Exception:
        return None


# A PR that says in its own title that nobody is to review or merge it (a scratch repro, a measurement) is not waiting on anyone: the line «review it
# this turn, before other work» for it invites exactly the reply flowos-ops#2942 counts (measured: 9 injections each for two «not for merge» PRs in one session).
NOT_FOR_REVIEW = re.compile(r"not for merge|\bscratch\b|delete me", re.IGNORECASE)


def is_unreviewed(pr):
    """No review by anyone other than the owner and the PR's author, still open, and not a draft or a scratch PR."""
    if pr.get("state") != "OPEN":
        return False
    if pr.get("isDraft") or NOT_FOR_REVIEW.search(pr.get("title") or ""):
        return False
    author = ((pr.get("author") or {}).get("login")) or ""
    for review in pr.get("reviews") or []:
        login = ((review.get("author") or {}).get("login")) or ""
        if login and login not in (OWNER_LOGIN, author):
            return False
    return True


def fmt_age(seconds):
    if seconds is None:
        return "?"
    if seconds < 3600:
        return f"{max(1, seconds // 60)} min"
    if seconds < 86400:
        return f"{seconds // 3600} h"
    return f"{seconds // 86400} d"


def pending(table_text, now=None, fetch=_gh_pr):
    """The PRs awaiting a review from this session: [{repo, pr, author, age_seconds}], oldest first."""
    now = time.time() if now is None else now
    out = []
    for row in awaiting_rows(table_text):
        info = fetch(row["repo"], row["pr"])
        if info is None or not is_unreviewed(info):
            continue
        out.append({**row, "age_seconds": _age_seconds(info.get("createdAt", ""), now)})
    out.sort(key=lambda r: -(r["age_seconds"] or 0))
    return out


def prompt_lines(items):
    return [
        f"📬 review waiting on you: {i['repo']}#{i['pr']} · opened by {i['author']} · {fmt_age(i['age_seconds'])} — "
        "review it this turn, before other work (`flowos review list`; AGENTS.md → A requested review is blocking work)"
        for i in items
    ]


DENIED_TTL_SECONDS = 12 * 3600


def _state_dir():
    return Path(os.environ.get("TMPDIR") or "/tmp") / "flowos-reviews"


def read_denied(session, now):
    """{(repo, pr): reason} of the reviews this session tried to submit and the classifier refused (`review-denied-log.py`, flowos-ops#3151).
    A row with no repo (the log could not read the working directory's remote) matches by number alone: a quiet nag for the wrong repo's PR of the
    same number costs one missed line, and the banner at the next session start still counts it."""
    out = {}
    if not session:
        return out
    try:
        lines = (_state_dir() / "denied.jsonl").read_text(encoding="utf-8").splitlines()
    except OSError:
        return out
    for line in lines:
        try:
            row = json.loads(line)
        except ValueError:
            continue
        if (
            row.get("session") == session[:8]
            and now - row.get("at", 0) < DENIED_TTL_SECONDS
        ):
            out[(row.get("repo"), row.get("pr"))] = row.get("reason") or ""
    return out


def _was_told(session, key):
    try:
        told = (_state_dir() / f"denied-told-{session[:8]}.txt").read_text(
            encoding="utf-8"
        )
    except OSError:
        return False
    return key in told.split()


def _tell(session, key):
    try:
        _state_dir().mkdir(mode=0o700, exist_ok=True)
        with open(
            _state_dir() / f"denied-told-{session[:8]}.txt", "a", encoding="utf-8"
        ) as fh:
            fh.write(key + "\n")
    except OSError:
        pass


def prompt_output(items, session, now=None):
    """The lines for one prompt. A PR whose review this session already tried and the classifier refused is NOT repeated as «review it this turn» —
    the session can neither obey that nor silence it — but is said ONCE, with the reason and who can unblock it."""
    now = time.time() if now is None else now
    denied = read_denied(session, now)
    live, notices = [], []
    for item in items:
        reason = denied.get((item["repo"], item["pr"]), denied.get((None, item["pr"])))
        if reason is None:
            live.append(item)
            continue
        key = f"{item['repo']}#{item['pr']}"
        if not _was_told(session, key):
            _tell(session, key)
            notices.append(
                f"🚫 review of {key} (opened by {item['author']}) was refused by the permission classifier"
                + (f" ({reason})" if reason else "")
                + " — this session cannot submit it. Post the findings to the owner in chat, or the owner approves or reviews it; not repeated this session."
            )
    return notices + prompt_lines(live)


def banner(items):
    if not items:
        return ""
    oldest = max((i["age_seconds"] or 0) for i in items)
    return (
        f"  ⚠ {len(items)} partner PR(s) awaiting YOUR review, the oldest {fmt_age(oldest)}: "
        + ", ".join(f"#{i['pr']} ({i['author']})" for i in items)
        + " — 'flowos review list'. Someone is blocked on each; a requested review is not background work."
    )


def _cache_path():
    base = Path(os.environ.get("TMPDIR") or "/tmp") / "flowos-reviews"
    try:
        base.mkdir(mode=0o700, exist_ok=True)
    except OSError:
        return None
    return base / f"{os.getuid()}-{os.getppid()}.json"


def load_pending():
    cache = _cache_path()
    now = time.time()
    if cache is not None:
        try:
            data = json.loads(cache.read_text(encoding="utf-8"))
            if now - data["at"] < CACHE_SECONDS:
                return data["items"]
        except Exception:
            pass
    try:
        res = subprocess.run(
            ["flowos", "review", "list"],
            capture_output=True,
            text=True,
            timeout=LIST_TIMEOUT,
            env=flowos_env(),
        )
    except Exception:
        return []
    if res.returncode not in (0, 2):
        return []
    items = pending(res.stdout, now)
    if cache is not None:
        try:
            cache.write_text(json.dumps({"at": now, "items": items}), encoding="utf-8")
        except OSError:
            pass
    return items


def main(argv=None):
    mode = (argv or sys.argv)[1:2]
    try:
        items = load_pending()
        if mode == ["--prompt-line"]:
            print("\n".join(prompt_lines(items)))
        elif mode == ["--banner"]:
            print(banner(items))
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
