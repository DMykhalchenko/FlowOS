"""Shared surfaced→read tracking + `--report` machinery for PostToolUse reminder hooks
(canon-remind, diagram-remind — flowos-ops#955).

`context-surface` already has this signal (flowos-ops#916/#3028): every pointer it prints is
logged, a PostToolUse(Read) hook marks the ones subsequently opened, and `--report` turns "does
this help?" into a number instead of an impression. canon-remind and diagram-remind were kept in
the same #916 decision on a WEAKER basis — a raw fire count (canon-remind 1/2 sessions,
diagram-remind 0) that answers "did it speak", not "did it reach anyone" — which is exactly the
standard that let `canon-remind` stay mute for months before #2545: it printed correctly and its
own test suite stayed green throughout, because the suite asserted what the hook SAYS and never
that anyone HEARS it.

This module is that signal, generalised so a second (and third) hook does not reimplement it.
Not shared with context-surface.py itself: that hook additionally scores/ranks/suppresses, none
of which applies here — canon-remind and diagram-remind each name AT MOST one concrete path per
firing, so there is nothing to rank.

A firing that names no trackable file (diagram-remind's behaviour half, or a canon/diagram pointer
that could not be resolved to a concrete path) is counted separately, by REASON, rather than
folded into the read-rate ratio — a ratio that includes unmeasurable firings as permanent
"unread" misrepresents them as failures of the signal they were never part of.
"""

import json
import os
import re


def state_dir(hook_name):
    # Per-session state lives in $TMPDIR alongside context-surface's own state (not under
    # .tmp/flowos/: that tree is daemon-owned and can be wiped by a rebuild; see context-surface.py).
    return os.path.join(os.environ.get("TMPDIR", "/tmp"), f"flowos-{hook_name}")


def state_path(hook_name, session_id):
    safe = re.sub(r"[^A-Za-z0-9_-]", "", session_id or "nosession")[:64] or "nosession"
    return os.path.join(state_dir(hook_name), f"{safe}.json")


def load_state(path):
    """Always returns a well-typed state — a half-written or hand-edited file must not reach the
    caller as the wrong type (see context-surface.py's load_state for why: a reminder hook must
    never fail a tool result over a corrupt state file)."""
    try:
        with open(path, encoding="utf-8") as fh:
            s = json.load(fh)
    except Exception:
        s = {}
    if not isinstance(s, dict):
        s = {}
    surfaced = s.get("surfaced")
    untracked = s.get("untracked")
    return {
        "surfaced": {
            k: {
                "shown": int(v.get("shown", 0) or 0),
                "read": bool(v.get("read", False)),
            }
            for k, v in surfaced.items()
            if isinstance(v, dict)
        }
        if isinstance(surfaced, dict)
        else {},
        # reason → count, e.g. "behaviour half (no file to name)" → 3
        "untracked": {
            str(k): int(v) for k, v in untracked.items() if isinstance(v, (int, float))
        }
        if isinstance(untracked, dict)
        else {},
    }


def save_state(path, state):
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        tmp = f"{path}.{os.getpid()}.tmp"
        with open(tmp, "w", encoding="utf-8") as fh:
            json.dump(state, fh, ensure_ascii=False)
        os.replace(tmp, path)
    except Exception:
        pass  # a reminder hook must never fail a tool result over its own measurement


def record_surfaced(state, path):
    """Mark that this firing named `path` as the canon/diagram to read."""
    entry = state["surfaced"].setdefault(path, {"shown": 0, "read": False})
    entry["shown"] += 1


def record_untracked(state, reason):
    """Mark that this firing named no trackable file, and why."""
    state["untracked"][reason] = state["untracked"].get(reason, 0) + 1


def record_read(state, read_path, root=None):
    """Mark a surfaced path as actually opened. Returns True if it was one of ours.

    Same resolution rule as context-surface.record_read: with a known repo root, resolve and
    compare EXACTLY (a suffix test would count `/repo/vendor/docs/README.md` as a read of the
    surfaced `docs/README.md`); without one, fall back to an exact-or-suffix match.
    """
    if not read_path:
        return False
    norm = read_path.replace("\\", "/")
    if root:
        try:
            rel = os.path.relpath(norm, root).replace("\\", "/")
        except Exception:
            return False
        if rel.startswith(".."):
            return False
        candidates = (rel,)
    else:
        candidates = None

    for p, entry in state["surfaced"].items():
        hit = p in candidates if candidates else (norm == p or norm.endswith("/" + p))
        if hit:
            entry["read"] = True
            return True
    return False


def merge_states(states):
    merged = {"surfaced": {}, "untracked": {}}
    for s in states:
        for p, e in s["surfaced"].items():
            got = merged["surfaced"].setdefault(p, {"shown": 0, "read": False})
            got["shown"] += e["shown"]
            got["read"] = got["read"] or e["read"]
        for reason, n in s["untracked"].items():
            merged["untracked"][reason] = merged["untracked"].get(reason, 0) + n
    return merged


def all_session_states(hook_name):
    out = []
    try:
        names = sorted(os.listdir(state_dir(hook_name)))
    except Exception:
        return out
    for name in names:
        if name.endswith(".json"):
            out.append(load_state(os.path.join(state_dir(hook_name), name)))
    return out


def format_report(state, scope, hook_label):
    surfaced, untracked = state["surfaced"], state["untracked"]
    lines = []
    if surfaced:
        shown = len(surfaced)
        read = sum(1 for e in surfaced.values() if e["read"])
        lines.append(
            f"{hook_label} hit rate: {read}/{shown} named path(s) were subsequently read "
            f"({read * 100 // shown}%) — {scope}."
        )
        for p, e in sorted(surfaced.items(), key=lambda kv: (-kv[1]["read"], kv[0])):
            lines.append(
                f"  {'READ ' if e['read'] else '     '} shown×{e['shown']}  {p}"
            )
    else:
        lines.append(f"{hook_label}: no trackable path was ever named ({scope}).")
    total_untracked = sum(untracked.values())
    if total_untracked:
        lines.append(
            f"  + {total_untracked} firing(s) named no trackable file — counted, not folded into "
            f"the ratio above, because they were never part of what it measures:"
        )
        for reason, n in sorted(untracked.items(), key=lambda kv: -kv[1]):
            lines.append(f"      {n}×  {reason}")
    return "\n".join(lines)
