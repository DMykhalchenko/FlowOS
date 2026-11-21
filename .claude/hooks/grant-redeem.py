#!/usr/bin/env python3
"""grant-redeem — the owner's one-shot phrase becomes a grant for THIS session (flowos-ops#2993/#2916, layer 3).

`UserPromptSubmit`. The owner pastes a line that STARTS `grant:` — minted by `flowos grant mint` on a host
no agent runs under, signed with a secret this host does not have, naming this session, good for about two
minutes and for ONE redemption. This hook hands that line to `flowos grant redeem --session <id>` through
STDIN (an argument would sit in the process list) and tells the agent what came back, never the line itself.

What it will not do, each a test:

* **A prompt that wears the harness wrapper** (a Monitor event, a background-task notification — both reach
  this event, measured in flowos-ops#2886) redeems nothing, and neither does a prompt when the shared marker
  list `harness_turn.py` cannot be loaded: a prompt that cannot be judged is not the owner's.
* **A mention is not a phrase.** Only a LINE that starts `grant:` counts; `here is grant:…` and a quoted or
  fenced line do not.
* **At most three lines per prompt**, so a pasted wall of text cannot become a loop of daemon calls.
* **No session id, no redemption** — a grant is bound to the session, and the daemon refuses an empty one.

The phrase is in the prompt, and so in the transcript, and that is why it is one-shot: by the time anything
reads it, it has been spent. A line that is exactly `grant:revoke` ends this session's grants (it only takes
rights away, so it needs no signature).

Fail-open: a missing `flowos`, a CLI without `grant` (before flowos-ops#2997 ships), a slow daemon or a crash
costs the redemption and says so; it never blocks the prompt. The phrase stays valid for its two minutes, so
the owner can paste it again.

Settings wiring is protected core and the owner's; this file does nothing until `settings.json` calls it.
"""

import json
import os
import shutil
import subprocess
import sys
import time

PREFIX = "grant:"
REVOKE = "grant:revoke"
MAX_LINES = 3
TIMEOUT = float(os.environ.get("FLOWOS_GRANT_REDEEM_TIMEOUT", "15"))
MAX_OUTPUT = 300


def state_dir():
    base = os.environ.get("TMPDIR") or "/tmp"
    return os.path.join(base, "flowos-grant-redeem")


def log(outcome, session):
    """One row per attempt: when, which session (first 8 characters), what came of it. Never the phrase."""
    try:
        os.makedirs(state_dir(), exist_ok=True)
        with open(os.path.join(state_dir(), "log.jsonl"), "a", encoding="utf-8") as fh:
            row = {"at": time.time(), "session": session[:8], "outcome": outcome}
            fh.write(json.dumps(row) + "\n")
    except OSError:
        pass


def harness_turn(text):
    """True for a prompt that wears the harness wrapper, and also when the shared list cannot be loaded."""
    try:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        from harness_turn import is_harness_turn

        return is_harness_turn(text)
    except Exception:
        return True


def phrase_lines(text):
    """The lines that start with the prefix, stripped. `grant:revoke` is returned as a line of its own."""
    found = [line.strip() for line in text.splitlines()]
    return [line for line in found if line.startswith(PREFIX)][:MAX_LINES]


def scrub(output, secrets):
    """Whatever the CLI printed, without any of the lines it was given and cut short."""
    for secret in secrets:
        output = output.replace(secret, "[phrase]")
    output = " ".join(output.split())
    return output[:MAX_OUTPUT]


def call(args, stdin_text=None):
    """Runs `flowos`. Returns (exit code, output) — exit code None when it could not run at all."""
    exe = shutil.which("flowos")
    if exe is None:
        return None, "the flowos CLI is not on PATH"
    try:
        done = subprocess.run(
            [exe, *args],
            input=stdin_text,
            capture_output=True,
            text=True,
            timeout=TIMEOUT,
            env={**os.environ, "NO_COLOR": "1"},
        )
    except subprocess.TimeoutExpired:
        return None, f"flowos did not answer within {TIMEOUT:g}s"
    except OSError as err:
        return None, f"flowos could not run ({err.__class__.__name__})"
    return done.returncode, (done.stdout or "") + " " + (done.stderr or "")


def redeem(line, session):
    if line == REVOKE:
        code, out = call(["grant", "revoke", "--session", session])
        verb = "revoke"
    else:
        code, out = call(["grant", "redeem", "--session", session], line + "\n")
        verb = "redeem"
    text = scrub(out, [line])
    if code is None:
        log(f"{verb}-error", session)
        return f"grant NOT {verb}ed: {text}. The phrase is good for about two minutes; paste it again."
    if code != 0:
        log(f"{verb}-refused", session)
        return f"grant {verb} refused: {text}"
    log(f"{verb}-ok", session)
    return f"grant {verb} ok: {text}"


def prompt_main(payload):
    text = payload.get("prompt")
    if not isinstance(text, str) or PREFIX not in text:
        return 0
    if harness_turn(text):
        return 0
    session = str(payload.get("session_id") or "").strip()
    lines = phrase_lines(text)
    if not session or not lines:
        return 0
    notes = [redeem(line, session) for line in lines]
    body = "grant-redeem (the hook, not the owner's words): " + " | ".join(notes)
    print(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "UserPromptSubmit",
                    "additionalContext": body,
                }
            }
        )
    )
    return 0


def main(argv=None):
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    return prompt_main(payload)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
