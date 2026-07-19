#!/usr/bin/env python3
"""UserPromptSubmit hook — surface the daemon context-index's most relevant sources
for the user's prompt, so the agent loads the right canon/docs before acting instead
of relying on remembering to read the context guide (#2249).

The daemon regenerates `.tmp/flowos/context-index/flowos-context-index.json` every
commit (454 entries: path/title/flowosArea/relevantTo/sourceOfTruthRank/traceIds,
rank 1 = canonical source of truth). This hook scores each entry against the prompt and
prints a short ranked POINTER list (paths + titles) that UserPromptSubmit injects as
context. It never dumps full docs — the agent reads the ones that fit.

Scoring: IDF, not raw overlap (#3028). The original scorer counted matched tokens and
added a flat rank boost, which made it speak on every prompt with the same documents.
The mechanism, measured against the real index: an entry's haystack absorbs STRUCTURAL
tokens from its own path and trace-ID — `docs`, `architecture`, `domain`, `adr`, `trc`,
`001`, `spec`, `blueprint` — none of which say anything about its topic. So the single
word "docs" in a prompt matched 143 of 454 entries, and a rank-1 entry needed exactly
ONE such word (10 + 5 = 15) to clear the old threshold of 12. Worse, those 143 hits
carried only two distinct scores — 107 tied at 15 — so the leading eight were chosen by
file order, alphabetically, and the same ADRs led every time regardless of the task.

The fix is to weight each matched token by how much it discriminates: idf = ln(N/df).
A token in 143 entries is worth ~1.2; a token in one entry is worth ~6.1. Generic
structural words then cost nothing to match, and no hand-maintained stopword list has to
be kept in sync with the index — the weighting self-updates as the index changes, which
is the same property that made index-driven scoring the right call in the first place.
Two further guards, both from #3028's definition of done:
  * an entry must match at least one genuinely discriminating token (MIN_TOKEN_IDF), so
    three generic words cannot sum their way onto the list;
  * the rank boost is a small MULTIPLIER, not an additive that can carry an off-topic
    doc over the line — it now breaks ties between comparably relevant docs, which is
    all it was ever meant to do.
Silence is the default: below threshold the hook prints nothing. A block that appears on
every prompt trains the reader to skip the block, so the one time it matters looks
identical to the two hundred times it did not.

Repetition cap: an entry surfaced in any of the last REPEAT_WINDOW prompts of this
session is suppressed. If it was shown and not read, showing it again adds nothing.

Hit-rate signal: every surfaced path is logged, and `--record-read <path>` (wired as a
PostToolUse Read hook) marks the ones subsequently opened. `--report` prints the ratio,
so "does this help?" is answerable with a number instead of an impression.

Fail-open throughout: any parse/IO problem prints nothing and exits 0.

Diagram index: the local JSON currently holds only `kind: "doc"` entries; when the
daemon surfaces diagram pointers in the same index (a `diagram` kind), they flow through
this same scorer automatically — no code change needed here.
"""
import json
import math
import os
import re
import sys

MAX_HITS = 5
# Score is a sum of ln(N/df) token weights. Measured against the real index (N=454):
# 'docs' scores 0.07, 'trc' 0.66, 'architecture' 1.64 — the structural tokens that used
# to fire the block on every prompt are now worth almost nothing — while 'liqpay' and
# 'waitlist' score 4.73 and 'drum' 6.12. This floor admits one distinctive word (df ≲ 5)
# or two moderately specific ones, and rejects any amount of generic overlap.
MIN_SCORE = 4.5
# At least one matched token must be this discriminating (df ≲ N/20, i.e. ~22 of 454
# entries). Blocks entries that qualify only by accumulating common words.
MIN_TOKEN_IDF = 3.0
REPEAT_WINDOW = 5  # suppress an entry surfaced in any of the last N prompts
RANK_BOOST = {1: 1.15, 2: 1.05}  # tie-breaker between comparable docs, not a promoter

STATE_DIR = ".tmp/flowos/context-surface"

# Frequent filler that would over-match; kept small on purpose (English + the Ukrainian
# words that recur in this project's prompts). IDF handles topical noise — this list only
# removes words too common to be worth weighting at all.
_STOP = {
    "the", "and", "for", "you", "with", "this", "that", "from", "into", "have", "has",
    "are", "was", "will", "can", "add", "fix", "use", "make", "need", "want", "should",
    "please", "let", "lets", "давай", "нужно", "треба", "щоб", "але", "для", "как", "что",
    "это", "или", "все", "так", "там", "тут", "его", "как", "код", "app",
}


def tokenize(text):
    return {
        w for w in re.findall(r"[a-zЀ-ӿ0-9]+", text.lower())
        if len(w) > 2 and w not in _STOP
    }


def split_camel(text):
    """SettingsCategoryDrum → 'SettingsCategoryDrum settings category drum'.

    Component canon lives at docs/ui/components/<Name>/spec.md with <Name> in CamelCase,
    so without this a prompt naming the component the way a human does ("the settings
    drum label wraps") matches nothing — the one token in the path is the whole run-on
    name. Keeps the original too, so an exact "SettingsCategoryDrum" still matches.
    """
    return text + " " + re.sub(r"(?<=[a-z0-9])(?=[A-Z])", " ", text)


def entry_tokens(e):
    return tokenize(split_camel(" ".join([
        e.get("title", ""),
        e.get("flowosArea", ""),
        " ".join(e.get("relevantTo", []) or []),
        " ".join(e.get("traceIds", []) or []),
        e.get("path", "").replace("/", " ").replace("-", " ").replace(".", " "),
    ])))


def idf_weights(token_sets):
    """ln(N/df) per token: rare tokens discriminate, structural ones do not."""
    n = len(token_sets)
    df = {}
    for toks in token_sets:
        for t in toks:
            df[t] = df.get(t, 0) + 1
    return {t: math.log(n / c) for t, c in df.items()}


def rank_entries(prompt, entries, suppressed=()):
    """Pure scorer: return [(score, rank, entry), …] above threshold, best first.

    Score = Σ idf(matched token) × rank multiplier, admitted only if some matched token
    clears MIN_TOKEN_IDF. `suppressed` is a set of paths recently surfaced in this
    session; they are dropped so the same pointers do not repeat prompt after prompt.
    """
    prompt_tokens = tokenize(prompt)
    if not prompt_tokens:
        return []

    token_sets = [entry_tokens(e) for e in entries]
    weights = idf_weights(token_sets)

    scored = []
    for e, toks in zip(entries, token_sets):
        matched = prompt_tokens & toks
        if not matched:
            continue
        if e.get("path") in suppressed:
            continue
        best_token_idf = max(weights.get(t, 0.0) for t in matched)
        if best_token_idf < MIN_TOKEN_IDF:
            continue
        rank = e.get("sourceOfTruthRank", 3)
        score = sum(weights.get(t, 0.0) for t in matched) * RANK_BOOST.get(rank, 1.0)
        if score >= MIN_SCORE:
            scored.append((score, rank, e))
    scored.sort(key=lambda s: (-s[0], s[1], s[2].get("path", "")))
    return scored


def render(hits):
    lines = ["📎 FlowOS context-index — likely-relevant sources for this task (load rank-1 first, ignore misfits):"]
    for _score, rank, e in hits[:MAX_HITS]:
        lines.append(f"  [r{rank}·{e.get('flowosArea', '?')}] {e['path']} — {e['title']}")
    lines.append("(auto-surfaced by the context-surface hook, #2249; regenerated each commit)")
    return "\n".join(lines)


# ── session state: repetition cap + hit-rate signal ──────────────────────────────────

def _state_path(root, session_id):
    safe = re.sub(r"[^A-Za-z0-9_-]", "", session_id or "nosession")[:64] or "nosession"
    return os.path.join(root, STATE_DIR, f"{safe}.json")


def load_state(path):
    """Always returns a well-typed state. A half-written or hand-edited file must not
    reach the scorer as the wrong type: `setdefault` alone would leave a string `recent`
    in place, and appending to it throws — which would surface a traceback on the user's
    prompt, exactly what a fail-open context aid must never do.
    """
    try:
        with open(path, encoding="utf-8") as fh:
            s = json.load(fh)
    except Exception:
        s = {}
    if not isinstance(s, dict):
        s = {}
    recent = s.get("recent")       # list of per-prompt lists of surfaced paths
    surfaced = s.get("surfaced")   # path → {"shown": n, "read": bool}
    return {
        "recent": [list(b) for b in recent if isinstance(b, list)] if isinstance(recent, list) else [],
        "surfaced": {
            k: {"shown": int(v.get("shown", 0)), "read": bool(v.get("read", False))}
            for k, v in surfaced.items() if isinstance(v, dict)
        } if isinstance(surfaced, dict) else {},
    }


def save_state(path, state):
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as fh:
            json.dump(state, fh, ensure_ascii=False)
    except Exception:
        pass  # a context aid must never fail a prompt


def suppressed_paths(state):
    return {p for batch in state["recent"][-REPEAT_WINDOW:] for p in batch}


def record_surfaced(state, paths):
    state["recent"] = (state["recent"] + [list(paths)])[-REPEAT_WINDOW:]
    for p in paths:
        entry = state["surfaced"].setdefault(p, {"shown": 0, "read": False})
        entry["shown"] += 1


def record_read(state, read_path):
    """Mark a surfaced pointer as actually opened. Returns True if it was one of ours."""
    if not read_path:
        return False
    norm = read_path.replace("\\", "/")
    for p, entry in state["surfaced"].items():
        if norm.endswith(p):
            entry["read"] = True
            return True
    return False


def format_report(state):
    surfaced = state["surfaced"]
    if not surfaced:
        return "context-surface: nothing surfaced this session."
    shown = len(surfaced)
    read = sum(1 for e in surfaced.values() if e["read"])
    prompts = len(state["recent"])
    lines = [
        f"context-surface hit rate: {read}/{shown} surfaced pointers were subsequently read "
        f"({read * 100 // shown}%), across {prompts} prompt(s) that emitted.",
    ]
    for p, e in sorted(surfaced.items(), key=lambda kv: (-kv[1]["read"], kv[0])):
        lines.append(f"  {'READ ' if e['read'] else '     '} shown×{e['shown']}  {p}")
    return "\n".join(lines)


def main(argv):
    root = os.environ.get("CLAUDE_PROJECT_DIR", ".")

    # PostToolUse(Read) mode: mark a surfaced pointer as opened. Prints nothing — a
    # PostToolUse hook's stdout never reaches the agent anyway (#2545); this is a
    # measurement sink, read back later via --report.
    if len(argv) > 1 and argv[1] == "--record-read":
        try:
            payload = json.load(sys.stdin)
        except Exception:
            return 0
        session_id = str(payload.get("session_id") or "")
        read_path = str((payload.get("tool_input") or {}).get("file_path") or "")
        path = _state_path(root, session_id)
        state = load_state(path)
        if record_read(state, read_path):
            save_state(path, state)
        return 0

    if len(argv) > 1 and argv[1] == "--report":
        session_id = argv[2] if len(argv) > 2 else os.environ.get("CLAUDE_SESSION_ID", "")
        sys.stdout.write(format_report(load_state(_state_path(root, session_id))) + "\n")
        return 0

    try:
        payload = json.load(sys.stdin)
        prompt = str(payload.get("prompt") or "")
        session_id = str(payload.get("session_id") or "")
    except Exception:
        return 0
    if not prompt.strip():
        return 0

    index_path = os.path.join(root, ".tmp/flowos/context-index/flowos-context-index.json")
    try:
        with open(index_path, encoding="utf-8") as fh:
            entries = json.load(fh)["entries"]
    except Exception:
        return 0  # no index (fresh clone / not rebuilt) → surface nothing

    state_file = _state_path(root, session_id)
    state = load_state(state_file)

    hits = rank_entries(prompt, entries, suppressed=suppressed_paths(state))
    if not hits:
        return 0

    shown = [e["path"] for _s, _r, e in hits[:MAX_HITS]]
    record_surfaced(state, shown)
    save_state(state_file, state)
    sys.stdout.write(render(hits) + "\n")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv))
    except SystemExit:
        raise
    except BaseException:
        # Last resort. This hook runs on every prompt; a context aid that can fail a
        # prompt is worse than no context aid, so nothing escapes here — not a corrupt
        # state file, not a malformed index, not an index schema that changed shape.
        sys.exit(0)
