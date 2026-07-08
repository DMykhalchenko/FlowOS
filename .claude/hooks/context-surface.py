#!/usr/bin/env python3
"""UserPromptSubmit hook — surface the daemon context-index's most relevant sources
for the user's prompt, so the agent loads the right canon/docs before acting instead
of relying on remembering to read the context guide (#2249).

The daemon regenerates `.tmp/flowos/context-index/flowos-context-index.json` every
commit (420 entries: path/title/flowosArea/relevantTo/sourceOfTruthRank/traceIds,
rank 1 = canonical source of truth). This hook scores each entry by how much the
prompt overlaps its title/area/path/trace-ids, boosts canonical (rank-1) entries, and
prints a short ranked POINTER list (paths + titles) that UserPromptSubmit injects as
context. It never dumps full docs — the agent reads the ones that fit.

Design (see PR / docs): UserPromptSubmit is chosen over SessionStart (fires before the
task is known) and PreToolUse (fires per-file, too often; the index is area-keyed, not
file-keyed). Index-driven scoring means no hand-maintained keyword map — it self-updates
as the index changes. Fail-open: any parse/IO problem prints nothing (exit 0), and a
short/filler prompt with no keyword overlap injects nothing, so the per-turn cost is a
handful of lines only when there's a real match.

Diagram index: the local JSON currently holds only `kind: "doc"` entries; when the
daemon surfaces diagram pointers in the same index (a `diagram` kind), they flow through
this same scorer automatically — no code change needed here.
"""
import json
import os
import re
import sys

MAX_HITS = 8
MIN_SCORE = 12  # ≥1 keyword overlap on a rank-1 entry (10 + 5) clears this; noise doesn't

# Frequent filler that would over-match; kept small on purpose (English + the Ukrainian
# words that recur in this project's prompts).
_STOP = {
    "the", "and", "for", "you", "with", "this", "that", "from", "into", "have", "has",
    "are", "was", "will", "can", "add", "fix", "use", "make", "need", "want", "should",
    "please", "let", "lets", "давай", "нужно", "треба", "щоб", "але", "для", "как", "что",
    "это", "или", "все", "так", "там", "тут", "его", "как", "код", "the", "app",
}


def tokenize(text):
    return {
        w for w in re.findall(r"[a-zЀ-ӿ0-9]+", text.lower())
        if len(w) > 2 and w not in _STOP
    }


def rank_entries(prompt, entries):
    """Pure scorer: return [(score, rank, entry), …] above threshold, best first.

    Score = 10·(prompt↔entry token overlap) + rank boost (rank-1 +5, rank-2 +2), so a
    canonical doc outranks a rank-3 one at equal overlap but a strongly-matching rank-3
    still beats a weakly-matching rank-1.
    """
    prompt_tokens = tokenize(prompt)
    if not prompt_tokens:
        return []
    scored = []
    for e in entries:
        haystack = " ".join([
            e.get("title", ""),
            e.get("flowosArea", ""),
            " ".join(e.get("relevantTo", []) or []),
            " ".join(e.get("traceIds", []) or []),
            e.get("path", "").replace("/", " ").replace("-", " ").replace(".", " "),
        ])
        overlap = len(prompt_tokens & tokenize(haystack))
        if overlap == 0:
            continue
        rank = e.get("sourceOfTruthRank", 3)
        score = overlap * 10 + {1: 5, 2: 2}.get(rank, 0)
        if score >= MIN_SCORE:
            scored.append((score, rank, e))
    scored.sort(key=lambda s: (-s[0], s[1]))
    return scored


def render(hits):
    lines = ["📎 FlowOS context-index — likely-relevant sources for this task (load rank-1 first, ignore misfits):"]
    for _score, rank, e in hits[:MAX_HITS]:
        lines.append(f"  [r{rank}·{e.get('flowosArea', '?')}] {e['path']} — {e['title']}")
    lines.append("(auto-surfaced by the context-surface hook, #2249; regenerated each commit)")
    return "\n".join(lines)


def main():
    try:
        payload = json.load(sys.stdin)
        prompt = str(payload.get("prompt") or "")
    except Exception:
        return 0
    if not prompt.strip():
        return 0

    root = os.environ.get("CLAUDE_PROJECT_DIR", ".")
    index_path = os.path.join(root, ".tmp/flowos/context-index/flowos-context-index.json")
    try:
        with open(index_path, encoding="utf-8") as fh:
            entries = json.load(fh)["entries"]
    except Exception:
        return 0  # no index (fresh clone / not rebuilt) → surface nothing

    hits = rank_entries(prompt, entries)
    if not hits:
        return 0
    sys.stdout.write(render(hits) + "\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
