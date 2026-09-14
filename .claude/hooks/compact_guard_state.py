"""Shared state for skill-invoke-log.py and compact-skill-guard.py (FlowOS#5646).

Two tiny stores, factored out so the invoked-skill log and the pre/post compaction guard
agree on one format and one location — the same role hook_readback.py plays for
canon-remind.py/diagram-remind.py/context-surface.py. Underscore filename (not hyphenated
like the two hook scripts) so it can be imported normally: `import compact_guard_state as cgs`.

The 5,000-token re-attach budget and the bytes/4 estimate both come from FlowOS#4713, which
measured `.claude/skills/verify/SKILL.md` (47,760 bytes) as ~11,940 tokens by that same
division and found ~41% of it survives Claude Code's post-compaction skill re-attach
(code.claude.com/docs/en/skills) — the rest, silently, is gone.
"""

import json
import os
from pathlib import Path

RE_ATTACH_TOKEN_BUDGET = 5000
BYTES_PER_TOKEN = 4  # the estimate #4713 itself used: 47,760 bytes / 4 = 11,940 tokens


def _base() -> Path:
    return Path(os.environ.get("TMPDIR", "/tmp"))


def invoked_log_path(session: str) -> Path:
    return _base() / "flowos-skills-invoked" / f"{session}.jsonl"


def snapshot_path(session: str) -> Path:
    return _base() / "flowos-compact-guard" / f"{session}.json"


def invoked_skills(session: str) -> set:
    """Skill names this session's PostToolUse(Skill) firings have recorded."""
    f = invoked_log_path(session)
    out = set()
    if not f.is_file():
        return out
    for line in f.read_text(encoding="utf-8", errors="replace").splitlines():
        try:
            row = json.loads(line)
        except json.JSONDecodeError:
            continue
        name = row.get("skill")
        if name:
            out.add(name)
    return out


def estimate_tokens(byte_size: int) -> int:
    return byte_size // BYTES_PER_TOKEN


def over_budget_skills(root: str, session: str) -> list:
    """[{skill, path, tokens, survive_pct}] for each invoked skill whose SKILL.md exceeds
    the re-attach budget right now, worst (most tokens) first.

    Measures the file fresh on disk rather than trusting a size cached at invocation time —
    a skill can be edited mid-session, and the number that matters is what will actually be
    re-attached, not what was true when it was first invoked.
    """
    out = []
    for name in sorted(invoked_skills(session)):
        path = os.path.join(root, ".claude", "skills", name, "SKILL.md")
        try:
            size = os.path.getsize(path)
        except OSError:
            continue
        tokens = estimate_tokens(size)
        if tokens > RE_ATTACH_TOKEN_BUDGET:
            out.append(
                {
                    "skill": name,
                    "path": os.path.relpath(path, root),
                    "tokens": tokens,
                    "survive_pct": round(RE_ATTACH_TOKEN_BUDGET / tokens * 100),
                }
            )
    return sorted(out, key=lambda r: -r["tokens"])


def write_snapshot(session: str, over_budget: list) -> None:
    p = snapshot_path(session)
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(json.dumps({"over_budget": over_budget}), encoding="utf-8")


def read_and_consume_snapshot(session: str) -> list:
    """Read --pre's snapshot for this session and delete it, so a later compaction in the
    same session re-measures fresh instead of re-reporting stale findings."""
    p = snapshot_path(session)
    if not p.is_file():
        return []
    try:
        data = json.loads(p.read_text(encoding="utf-8", errors="replace"))
    except (json.JSONDecodeError, OSError):
        data = {}
    try:
        p.unlink()
    except OSError:
        pass
    return data.get("over_budget") or []
