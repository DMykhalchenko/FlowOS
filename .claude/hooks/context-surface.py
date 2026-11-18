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

Repetition cap: an entry surfaced in any of the last REPEAT_WINDOW *emitting* prompts is
suppressed — emitting, not elapsed, since most prompts now emit nothing at all, so the
window can span a whole session. An entry is let through anyway once it scores materially
more than when last shown, because "shown and not read" often means "not relevant yet".
On the task-load trigger the cap is not enough on its own: a cross-repo load and a repeat
load of the same issue are both silenced outright, since neither has anything new to rank
(flowos-ops#916 — see the note at _TASK_LOAD_RE).

Hit-rate signal: every surfaced path is logged, and `--record-read <path>` (wired as a
PostToolUse Read hook) marks the ones subsequently opened. `--report` prints the ratio,
so "does this help?" is answerable with a number instead of an impression. Read that
number with one caveat in mind: the index is English-only, so prompts written in
Ukrainian or Russian — a large share of this project's — match nothing by construction,
and a low rate is partly a statement about the index, not only about the ranking.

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

try:
    import hook_readback  # same directory; sys.path[0] is the script's dir
except Exception:  # pragma: no cover - fail-open: this hook also runs on every prompt
    hook_readback = None

MAX_HITS = 5
# Score is a sum of ln(N/df) token weights. Measured against the real index (N=454):
# 'docs' scores 0.07, 'trc' 0.66, 'architecture' 1.64 — the structural tokens that used
# to fire the block on every prompt are now worth almost nothing — while 'liqpay' and
# 'waitlist' score 4.73 and 'drum' 6.12. This floor admits one distinctive word (df ≲ 5)
# or two moderately specific ones, and rejects any amount of generic overlap.
#
# Both floors are expressed as FRACTIONS of ln(N), never as absolutes, because the score
# scale is itself ln(N): the most a perfect single-token match can ever score is ln(N).
# Absolute floors calibrated on N=454 (4.5 and 3.0) silently made the hook incapable of
# emitting anything at all below N≈90 — a partial daemon rebuild, a fresh clone mid-sync,
# or a smaller multi-repo docs tree would produce a permanently mute hook. Since silence
# is now the *designed* default, that failure would be indistinguishable from correct
# operation, which is the exact invisible-failure class #2545 was about.
MIN_SCORE_FRACTION = 0.735  # ≈4.5 at N=454
MIN_TOKEN_IDF_FRACTION = 0.49  # ≈3.0 at N=454 (df ≲ N/20)
REPEAT_WINDOW = 5  # suppress an entry surfaced in any of the last N *emitting* prompts
RANK_BOOST = {1: 1.15, 2: 1.05}  # tie-breaker between comparable docs, not a promoter
# An entry suppressed by the repetition cap is let through anyway once it scores this
# much more than it did when last surfaced — see suppression note in rank_entries.
RESURFACE_RATIO = 1.25

# Per-session state lives in $TMPDIR alongside every other session-scoped hook
# (canon-remind, diagram-remind, suite-reach, notify-attention, flowos-heartbeat).
# NOT under .tmp/flowos/: that tree is daemon-owned — `flowos context rebuild` and
# `flowos sync` manage it — so session state there risks being wiped by a rebuild and is
# never OS-cleaned.
STATE_DIR = os.path.join(os.environ.get("TMPDIR", "/tmp"), "flowos-context-surface")

# Frequent filler that would over-match; kept small on purpose (English + the Ukrainian
# words that recur in this project's prompts). IDF handles topical noise — this list only
# removes words too common to be worth weighting at all.
_STOP = {
    "the",
    "and",
    "for",
    "you",
    "with",
    "this",
    "that",
    "from",
    "into",
    "have",
    "has",
    "are",
    "was",
    "will",
    "can",
    "add",
    "fix",
    "use",
    "make",
    "need",
    "want",
    "should",
    "please",
    "let",
    "lets",
    "давай",
    "нужно",
    "треба",
    "щоб",
    "але",
    "для",
    "как",
    "что",
    "это",
    "или",
    "все",
    "так",
    "там",
    "тут",
    "его",
    "как",
    "код",
    "app",
}


# Harness-injected scaffolding that arrives through the same UserPromptSubmit payload as
# a real prompt. Caught live while fixing #3028: a Telegram read-receipt notification
# scored EIGHTEEN hits — notification-pipeline-blueprint, notification-architecture,
# intent-commitment-event-spec — on the boilerplate's own words ("notification", "event",
# "task", "background", "system", "monitor", "deploy", "alerts"). IDF cannot help here and
# should not: those are genuinely rare, genuinely discriminating index words. The input
# simply was not a person describing a task. A session with a coordination watch produces
# dozens of these, so without this the hook goes straight back to speaking constantly
# about documents nobody asked for — the exact complaint #3028 was filed about.
_INJECTED_BLOCK = re.compile(
    r"<(task-notification|system-reminder|local-command-stdout|command-name|command-message|command-args)\b.*?</\1>",
    re.DOTALL | re.IGNORECASE,
)
_INJECTED_MARKER = re.compile(
    r"^\s*\[SYSTEM NOTIFICATION - NOT USER INPUT\].*?(?=\n\s*\n|\Z)",
    re.DOTALL | re.IGNORECASE | re.MULTILINE,
)


def strip_injected(text):
    """Remove harness scaffolding, leaving only what a person actually typed.

    Strips the blocks rather than rejecting the whole payload, because a real prompt can
    arrive with a system-reminder appended — in that case the human's words survive and
    are scored on their own, which is the point.
    """
    text = _INJECTED_BLOCK.sub(" ", text)
    text = _INJECTED_MARKER.sub(" ", text)
    return text


_CYR = re.compile(r"[Ѐ-ӿ]")
_STEM = 5


def _stem(w):
    # Cyrillic inflection (маршрут/маршрута/маршрутов/маршруты) made the same word four tokens, so a
    # prompt in another case matched nothing. Keep the first 5 letters of a longer Cyrillic word, on both
    # sides (index and prompt use this one function). Latin words are left whole: the index is IDF-scored
    # and an English prefix would merge unrelated words (booking/book).
    return w[:_STEM] if len(w) > _STEM and _CYR.search(w) else w


def tokenize(text):
    return {
        _stem(w)
        for w in re.findall(r"[a-zЀ-ӿ0-9]+", text.lower())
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
    return tokenize(
        split_camel(
            " ".join(
                [
                    e.get("title", ""),
                    e.get("flowosArea", ""),
                    " ".join(e.get("relevantTo", []) or []),
                    " ".join(e.get("traceIds", []) or []),
                    e.get("path", "")
                    .replace("/", " ")
                    .replace("-", " ")
                    .replace(".", " "),
                ]
            )
        )
    )


def idf_weights(token_sets):
    """ln(N/df) per token: rare tokens discriminate, structural ones do not."""
    n = len(token_sets)
    df = {}
    for toks in token_sets:
        for t in toks:
            df[t] = df.get(t, 0) + 1
    return {t: math.log(n / c) for t, c in df.items()}


def rank_entries(prompt, entries, suppressed=None):
    """Pure scorer: return [(score, rank, entry), …] above threshold, best first.

    Score = Σ idf(matched token) × rank multiplier, admitted only if some matched token
    is discriminating enough. `suppressed` maps a recently-surfaced path → the score it
    last scored, so the same pointers do not repeat prompt after prompt.

    A suppressed entry is let through anyway when it now scores RESURFACE_RATIO× more
    than it did when last shown. The cap's premise — "if it was shown and not read,
    showing it again adds nothing" — is exactly wrong in the case that matters: a
    blueprint mentioned in passing ("quick question about the waitlist") and skipped,
    then withheld one prompt later when the real task arrives ("implement the Waitlist
    aggregate"), is withheld precisely when it became relevant. A materially higher score
    IS the signal that the topic moved to the centre.
    """
    prompt_tokens = tokenize(strip_injected(prompt))
    if not prompt_tokens:
        return []

    token_sets = [entry_tokens(e) for e in entries]
    weights = idf_weights(token_sets)
    if not weights:
        return []
    suppressed = suppressed or {}

    # Floors scale with the index: ln(N) is the ceiling any single token can score.
    ceiling = math.log(len(token_sets)) if len(token_sets) > 1 else 0.0
    min_score = MIN_SCORE_FRACTION * ceiling
    min_token_idf = MIN_TOKEN_IDF_FRACTION * ceiling
    if ceiling <= 0:
        return []

    scored, held_back = [], 0
    for e, toks in zip(entries, token_sets):
        matched = prompt_tokens & toks
        if not matched:
            continue
        if max(weights.get(t, 0.0) for t in matched) < min_token_idf:
            continue
        rank = e.get("sourceOfTruthRank", 3)
        score = sum(weights.get(t, 0.0) for t in matched) * RANK_BOOST.get(rank, 1.0)
        if score < min_score:
            continue
        previous = suppressed.get(e.get("path"))
        if previous is not None and score < previous * RESURFACE_RATIO:
            held_back += 1
            continue
        scored.append((score, rank, e))
    scored.sort(key=lambda s: (-s[0], s[1], s[2].get("path", "")))
    return _Ranked(scored, held_back)


class _Ranked(list):
    """The ranked hits, carrying how many were withheld by the repetition cap.

    Suppression drops entries BEFORE the top-N cut, so weaker docs get promoted into
    their slots under an unchanged "likely-relevant sources" header. Without this count
    the reader cannot tell "these are the top five" from "the best were suppressed, here
    are five worse ones" — so render() states it.
    """

    def __init__(self, items, held_back=0):
        super().__init__(items)
        self.held_back = held_back


def render(hits):
    lines = [
        "📎 FlowOS context-index — likely-relevant sources for this task (load rank-1 first, ignore misfits):"
    ]
    for _score, rank, e in hits[:MAX_HITS]:
        lines.append(
            f"  [r{rank}·{e.get('flowosArea', '?')}] {e['path']} — {e['title']}"
        )
    held = getattr(hits, "held_back", 0)
    if held:
        lines.append(f"  (+{held} already surfaced earlier this session, not repeated)")
    lines.append(
        "(auto-surfaced by the context-surface hook, #2249; regenerated each commit)"
    )
    return "\n".join(lines)


# ── session state: repetition cap + hit-rate signal ──────────────────────────────────


def _state_path(session_id):
    safe = re.sub(r"[^A-Za-z0-9_-]", "", session_id or "nosession")[:64] or "nosession"
    return os.path.join(STATE_DIR, f"{safe}.json")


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
    recent = s.get("recent")  # list of per-emission dicts: path → score
    surfaced = s.get("surfaced")  # path → {"shown": n, "read": bool}

    def clean_batch(b):
        if isinstance(b, dict):
            return {k: float(v) for k, v in b.items() if isinstance(v, (int, float))}
        if isinstance(b, list):  # pre-#3028 shape: a bare list of paths
            return {p: 0.0 for p in b if isinstance(p, str)}
        return {}

    return {
        "recent": [clean_batch(b) for b in recent] if isinstance(recent, list) else [],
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
        # The task this session last SPOKE about. Each hook invocation is its own process, so a
        # repeat-load check has nowhere else to live.
        "last_task": s.get("last_task") if isinstance(s.get("last_task"), str) else "",
    }


def save_state(path, state):
    """Atomic write: two hooks (UserPromptSubmit and PostToolUse-on-Read) write this
    file, so a truncate-in-place could be observed torn by the other."""
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        tmp = f"{path}.{os.getpid()}.tmp"
        with open(tmp, "w", encoding="utf-8") as fh:
            json.dump(state, fh, ensure_ascii=False)
        os.replace(tmp, path)
    except Exception:
        pass  # a context aid must never fail a prompt


def suppressed_paths(state):
    """path → the best score it scored while being surfaced in the recent window."""
    out = {}
    for batch in state["recent"][-REPEAT_WINDOW:]:
        for path, score in batch.items():
            out[path] = max(out.get(path, 0.0), score)
    return out


def record_surfaced(state, scored_paths):
    """scored_paths: an iterable of (path, score) for what was just shown."""
    batch = {p: float(s) for p, s in scored_paths}
    state["recent"] = (state["recent"] + [batch])[-REPEAT_WINDOW:]
    for p in batch:
        entry = state["surfaced"].setdefault(p, {"shown": 0, "read": False})
        entry["shown"] += 1


def record_read(state, read_path, root=None):
    """Mark a surfaced pointer as actually opened. Returns True if it was one of ours.

    Surfaced paths are repo-relative, so when the repo root is known the read path is
    resolved against it and compared EXACTLY. A boundary-aware suffix test is not enough:
    `/repo/vendor/docs/README.md` genuinely ends with `/docs/README.md`, and would be
    counted as a read of the surfaced `docs/README.md`. That inflates in only one
    direction, and the metric it inflates is the one that decides this hook's fate.
    """
    if not read_path:
        return False
    norm = read_path.replace("\\", "/")
    if root:
        # Root known: resolve and compare exactly. A file outside the repo is simply not
        # one of ours — falling back to a suffix test here would re-admit exactly the
        # false positives this resolution exists to exclude.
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
    """Aggregate several sessions' states into one for reporting."""
    merged = {"recent": [], "surfaced": {}}
    for s in states:
        merged["recent"].extend(s["recent"])
        for p, e in s["surfaced"].items():
            got = merged["surfaced"].setdefault(p, {"shown": 0, "read": False})
            got["shown"] += e["shown"]
            got["read"] = got["read"] or e["read"]
    return merged


def all_session_states():
    """Every session's state, for a `--report` with no session id given."""
    out = []
    try:
        names = sorted(os.listdir(STATE_DIR))
    except Exception:
        return out
    for name in names:
        if name.endswith(".json"):
            out.append(load_state(os.path.join(STATE_DIR, name)))
    return out


def format_report(state, scope="this session"):
    surfaced = state["surfaced"]
    if not surfaced:
        return f"context-surface: nothing surfaced ({scope})."
    shown = len(surfaced)
    read = sum(1 for e in surfaced.values() if e["read"])
    emissions = len(state["recent"])
    lines = [
        f"context-surface hit rate: {read}/{shown} surfaced pointers were subsequently read "
        f"({read * 100 // shown}%), across {emissions} emitting prompt(s) — {scope}.",
        "Note: a low rate is not by itself a verdict on the ranking — the index is "
        "English-only, so Ukrainian/Russian prompts match nothing by construction.",
    ]
    for p, e in sorted(surfaced.items(), key=lambda kv: (-kv[1]["read"], kv[0])):
        lines.append(f"  {'READ ' if e['read'] else '     '} shown×{e['shown']}  {p}")
    return "\n".join(lines)


# flowos-ops#916 — WHERE this hook fires was its whole problem, not how it ranked. Bound to
# `UserPromptSubmit`, it got a handful of chances per shift: measured across two hosts, a seven-hour
# session carried 4 real user prompts against 110 system injections, and the work — and the spend —
# happens in the long autonomous stretches between them. Ranking was tuned twice (#3028) against a
# trigger that was starving it.
#
# So it now also fires where a task is LOADED: `flowos issue get|start`, whose output names the
# module, component or route the work is about. That text is richer and more specific than a prompt,
# and it arrives exactly when the canon pointers are worth reading — before anything is written.
# `clear-remind` is the shape that works, for the same reason: it hangs on a task-closing command,
# so it speaks where the decision is.
_TASK_LOAD_RE = re.compile(r"\bflowos\s+issue\s+(get|start)\b")

# Two ways the rehung trigger speaks with nothing to say, both measured on the first session that
# ran it (flowos-ops#916, 0 of 38 pointers read across 12 emissions):
#
#  * A CROSS-REPO load. `flowos issue get 916 --repo DMykhalchenko/flowos-ops` loads an issue about
#    the ops daemon, and what gets ranked is that issue's own title and body — the vocabulary of the
#    other repo's subject matter, which this index does not describe. Observed: ~20 pointers across
#    four emissions, none about the loaded task, two of them at retired stubs. Note this ALSO
#    silences an ops issue whose work happens in THIS repo (flowos-ops#916 itself is one). That case
#    is silenced on the same evidence — the ranked text is still the other repo's subject — but the
#    reason is empirical, not structural, so it is written here as such rather than dressed up.
#  * A REPEAT load of the SAME issue. Reading one issue in slices (`| head`, `| sed -n …`) is four
#    Bash calls, and the repetition cap made each block WORSE than the last: the good hits were
#    suppressed as already-shown and weaker docs were promoted into their slots, so one task
#    produced four blocks that descended the ranking. Nothing new was loaded; there was nothing new
#    to say. Suppression was designed for a stream of DIFFERENT prompts; on a task-load trigger the
#    same task is the same subject.
_REPO_ARG_RE = re.compile(r"--repo[=\s]+([^\s'\"]+)")
_TASK_NUM_RE = re.compile(r"\bflowos\s+issue\s+(?:get|start)\s+(\d+)")


def _repo_of(head):
    """The bare repo name of an explicit `--repo owner/name`, or "" when none is given."""
    m = _REPO_ARG_RE.search(head)
    return m.group(1).rstrip("/").split("/")[-1].lower() if m else ""


_REMOTE_URL_RE = re.compile(r"^\s*url\s*=\s*(\S+)", re.M)


def _git_config_path(root):
    """`root/.git/config`, resolving the LINKED-WORKTREE form where `.git` is a FILE.

    In a linked worktree (`git worktree add`, and every agent run with `isolation: worktree`) `.git`
    is a one-line file `gitdir: <main>/.git/worktrees/<name>`, so opening `<root>/.git/config`
    raises NotADirectoryError and the remotes go unread — in exactly the checkouts whose directory
    name is a generated string bearing no resemblance to the repo.
    """
    dot_git = os.path.join(root, ".git")
    if os.path.isdir(dot_git):
        return os.path.join(dot_git, "config")
    try:
        with open(dot_git, encoding="utf-8", errors="replace") as fh:
            head = fh.read(4096).strip()
    except Exception:
        return ""
    if not head.startswith("gitdir:"):
        return ""
    gitdir = head.split(":", 1)[1].strip()
    if not os.path.isabs(gitdir):
        gitdir = os.path.join(root, gitdir)
    # <main>/.git/worktrees/<name> → the shared config two levels up. `commondir` names it when
    # present; the fixed relative path is the fallback for a layout that omits it.
    try:
        with open(
            os.path.join(gitdir, "commondir"), encoding="utf-8", errors="replace"
        ) as fh:
            common = fh.read().strip()
        common = common if os.path.isabs(common) else os.path.join(gitdir, common)
    except Exception:
        common = os.path.join(gitdir, "..", "..")
    return os.path.normpath(os.path.join(common, "config"))


def own_repo_names(root, repository_root=""):
    """(names that mean "this repository", whether the REMOTES were actually read).

    `--repo` carries a GITHUB repo name; a checkout directory is a LOCAL name, and nothing keeps
    the two equal. Comparing the argument against the directory alone works only while the clone
    happens to be named after the repo — rename it and every `--repo` load of THIS repo is silenced
    forever, invisibly, because a mute hook and a correctly quiet one look identical (caught in
    review by Tesseract on FlowOS#3559; the first test could not catch it because the fixture built
    its expectation from the same basename, asserting the assumption instead of checking it).

    The second flag is why this returns a pair. Silencing on an unread config would treat "I could
    not determine the repo" as "this is a different repo" — turning an unknown into a claim, and in
    the direction this whole comparison is supposed to avoid, contradicting the very rule the first
    version wrote down ("must fail toward SPEAKING") one line below writing it. So the caller
    silences only on POSITIVE evidence of a cross-repo load. The directory stays a name that may
    MATCH, never a reason to refuse (Tesseract again, second pass on the same PR).
    """
    names = set()
    remotes_read = False
    config = _git_config_path(root)
    try:
        with open(config, encoding="utf-8", errors="replace") as fh:
            for url in _REMOTE_URL_RE.findall(fh.read()):
                tail = url.rstrip("/").rsplit("/", 1)[-1].rsplit(":", 1)[-1]
                if tail.endswith(".git"):
                    tail = tail[:-4]
                if tail:
                    names.add(tail.lower())
                    remotes_read = True
    except Exception:
        pass  # unreadable config (bare, fresh dir, permissions) → say nothing about the repo
    for path in (repository_root, root):
        base = os.path.basename(str(path or "").rstrip("/\\")).lower()
        if base and base not in (".", ".."):
            names.add(base)
    return names, remotes_read


def _task_key(head, own=()):
    """Identity of the task being loaded, so re-reading one issue in slices is one task.

    Every name for this repository collapses to one token, because `flowos issue get 3391` and
    `flowos issue get 3391 --repo Owner/FlowOS` are the same task and must not key two different
    ways — the repeat between the two forms would go uncaught otherwise.
    """
    m = _TASK_NUM_RE.search(head)
    if not m:
        return ""
    repo = _repo_of(head)
    return f"{'self' if not repo or repo in own else repo}#{m.group(1)}"


# How much of the command's output to rank against. The issue body's opening carries the title,
# labels and objective; the rest is comments and diffs, which drag in every token they mention.
_OUTPUT_BUDGET = 4000


def _response_text(payload):
    tr = payload.get("tool_response")
    if isinstance(tr, str):
        return tr
    if isinstance(tr, dict):
        return "\n".join(
            v
            for k, v in tr.items()
            if k in ("stdout", "stderr", "output", "content") and isinstance(v, str)
        )
    return ""


def _first_command(command):
    """The command actually being run, not text that merely appears inside it.

    Found live: this hook fired on a `python3 - <<PY ...` heredoc whose *body* contained the string
    `flowos issue get`, because the pattern was searched against the whole command line. A guard that
    matches embedded text speaks on the wrong turns, and a hook that speaks on the wrong turns is the
    block everyone learns to skip — the exact failure this rehang exists to fix.
    """
    head = command.lstrip().split("\n", 1)[0]
    # Strip leading env assignments (FOO=bar cmd) so `FLOWOS_X=1 flowos issue get 3` still matches.
    while re.match(r"^[A-Za-z_][A-Za-z0-9_]*=\S*\s+", head):
        head = head.split(None, 1)[1] if " " in head else ""
    return head


def _query_of(payload):
    """(text to rank, is_post_tool). Empty text means "say nothing", which is the default."""
    prompt = str(payload.get("prompt") or "")
    if prompt:
        return prompt, False

    command = str((payload.get("tool_input") or {}).get("command") or "")
    if not _TASK_LOAD_RE.match(_first_command(command)):
        return "", True
    return command + "\n" + _response_text(payload)[:_OUTPUT_BUDGET], True


def _emit(text, post_tool):
    # #2545: a PostToolUse hook's plain stdout reaches the USER and is dropped before the agent sees
    # it. Rehanging this hook onto PostToolUse without this branch would have made it mute in exactly
    # the way it was already failing — and its tests would have stayed green throughout.
    if post_tool:
        json.dump(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PostToolUse",
                    "additionalContext": text,
                }
            },
            sys.stdout,
        )
        sys.stdout.write("\n")
    else:
        sys.stdout.write(text + "\n")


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
        # Every path this call opened — a Read's `file_path`, or a Bash reading command's
        # operands. Not `file_path` alone: that counted only the Read tool (FlowOS#4716).
        read_paths = (
            hook_readback.read_paths_from_payload(payload, root)
            if hook_readback is not None
            else [str((payload.get("tool_input") or {}).get("file_path") or "")]
        )
        path = _state_path(session_id)
        state = load_state(path)
        if any(record_read(state, rp, root) for rp in read_paths):
            save_state(path, state)
        return 0

    # `--report` with no session id aggregates EVERY session rather than reading an
    # empty `nosession.json`. It previously fell back to a CLAUDE_SESSION_ID env var
    # that does not exist — Claude Code passes session_id in the payload, not the
    # environment — so the exact invocation the docs recommend answered "nothing
    # surfaced" no matter how much had been. A confident zero from the command that
    # decides whether this hook earns its place is the worst possible failure here.
    if len(argv) > 1 and argv[1] == "--report":
        if len(argv) > 2:
            state, scope = load_state(_state_path(argv[2])), f"session {argv[2]}"
        else:
            states = all_session_states()
            state, scope = (
                merge_states(states),
                f"all {len(states)} recorded session(s)",
            )
        sys.stdout.write(format_report(state, scope) + "\n")
        return 0

    try:
        payload = json.load(sys.stdin)
        session_id = str(payload.get("session_id") or "")
    except Exception:
        return 0

    query, post_tool = _query_of(payload)
    if not query.strip():
        return 0
    prompt = query

    index_path = os.path.join(
        root, ".tmp/flowos/context-index/flowos-context-index.json"
    )
    try:
        with open(index_path, encoding="utf-8") as fh:
            index = json.load(fh)
        entries = index["entries"]
    except Exception:
        return 0  # no index (fresh clone / not rebuilt) → surface nothing

    state_file = _state_path(session_id)
    state = load_state(state_file)

    # The two task-load silences (see _task_key above). Both are answered from the command alone,
    # before ranking, because no score can rescue an index that does not cover the subject.
    task_key = ""
    if post_tool:
        head = _first_command(
            str((payload.get("tool_input") or {}).get("command") or "")
        )
        own, remotes_read = own_repo_names(root, index.get("repositoryRoot") or "")
        repo = _repo_of(head)
        # Positive evidence only: a `--repo` that the READ remotes do not name. Without readable
        # remotes there is no evidence either way, and an unknown must not be spent as a refusal.
        if repo and remotes_read and repo not in own:
            return 0
        task_key = _task_key(head, own)
        if task_key and task_key == state["last_task"]:
            return 0

    hits = rank_entries(prompt, entries, suppressed=suppressed_paths(state))
    if not hits:
        return 0

    record_surfaced(state, [(e["path"], score) for score, _r, e in hits[:MAX_HITS]])
    if task_key:
        state["last_task"] = task_key
    save_state(state_file, state)
    _emit(render(hits), post_tool)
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
