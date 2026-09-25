#!/usr/bin/env python3
"""Regression tests for filter-build-output.py. Run: python3 filter-build-output.test.py

Two layers, matching the other hook suites:
  (1) unit cases against filtered_command(); and
  (2) a SUBPROCESS layer piping real hook JSON through filter-build-output.sh — the only way to
      exercise the wrapper, which is where flowos-ops#1594's second defect lived (the .sh delegated
      to the .ps1 whenever pwsh was installed, so the unit layer alone would have stayed green while
      every Linux agent host got PowerShell handed to bash).
"""

import importlib.util
import json
import os
import pathlib
import subprocess
import sys

_HOOK = pathlib.Path(__file__).with_name("filter-build-output.py")
_SH = pathlib.Path(__file__).with_name("filter-build-output.sh")
_spec = importlib.util.spec_from_file_location("filter_build_output", _HOOK)
hook = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hook)

failures = []


def check(label, condition):
    if not condition:
        failures.append(label)


def rewrites(command):
    return hook.filtered_command(command) is not None


# --- the hook's actual purpose: verbose build/test commands ARE filtered -------------------------
check("dotnet build is filtered", rewrites("dotnet build FlowOS.sln"))
check("dotnet test is filtered", rewrites("dotnet test tests/Unit/X.csproj"))
check("./dev.ps1 ci is filtered", rewrites("./dev.ps1 ci"))
check("pwsh ./dev.ps1 fast is filtered", rewrites("pwsh ./dev.ps1 fast"))
check(
    "timeout-wrapped build is filtered", rewrites("timeout 900 dotnet build FlowOS.sln")
)
check("env-prefixed build is filtered", rewrites("FLOWOS_X=1 dotnet test X.csproj"))
# A wrapper's own flags and duration must be skipped too — a fixed token count mis-counts as soon as
# a flag appears, which is what the PowerShell twin got wrong.
check(
    "timeout with a flag is filtered",
    rewrites("timeout -k 5 900 dotnet build FlowOS.sln"),
)
check("nice -n 10 build is filtered", rewrites("nice -n 10 dotnet build FlowOS.sln"))
check("env FOO=bar build is filtered", rewrites("env FOO=bar dotnet test X.csproj"))

# --- defect 1: quoted ARGUMENT prose must never decide (flowos-ops#1594) ------------------------
check(
    "commit message naming dev.ps1 ci is NOT rewritten",
    not rewrites('git commit -m "reformat X (dev.ps1 ci red)"'),
)
check(
    "chat prose naming dotnet test is NOT rewritten",
    not rewrites('flowos msg send "we ran dotnet test and it passed"'),
)
check(
    "issue body naming dotnet build is NOT rewritten",
    not rewrites('gh issue comment 5 --body "dotnet build failed here"'),
)

# --- unrelated commands, and the cases where we deliberately decline ----------------------------
check("plain git status untouched", not rewrites("git status"))
check("piped build untouched", not rewrites("dotnet build FlowOS.sln | tail -3"))
check("redirected build untouched", not rewrites("dotnet build FlowOS.sln > log.txt"))
check("chained build untouched", not rewrites("dotnet build FlowOS.sln && echo ok"))
check("dotnet restore is not a filtered verb", not rewrites("dotnet restore"))
check("bare dotnet untouched", not rewrites("dotnet"))
check("unbalanced quote untouched", not rewrites('dotnet build "unterminated'))
# A multi-line command: PIPESTATUS[0] would be the GROUP's status, i.e. the LAST command in it, so a
# failing build followed by anything would report success — the one thing the docstring promises never
# happens.
check(
    "multi-line command untouched",
    not rewrites("dotnet build FlowOS.sln\necho done"),
)
# Degenerate inputs that must terminate rather than spin (the PowerShell twin looped forever here).
check("bare wrapper terminates", not rewrites("env env"))
check("wrapper with only an assignment terminates", not rewrites("env FOO=bar"))
check("lone timeout terminates", not rewrites("timeout"))

# --- the rewrite must be BASH, not PowerShell (flowos-ops#1594 defect 2) -------------------------
built = hook.filtered_command("dotnet build FlowOS.sln")
check(
    "rewrite is bash, not PowerShell", built is not None and not built.startswith("&")
)
check("rewrite preserves the exit code", built is not None and "PIPESTATUS" in built)
check(
    "rewrite contains the original command",
    built is not None and "dotnet build FlowOS.sln" in built,
)

# --- env override -------------------------------------------------------------------------------
os.environ["FLOWOS_BUILD_FILTER"] = "off"
check(
    "FLOWOS_BUILD_FILTER=off disables the rewrite",
    not rewrites("dotnet build FlowOS.sln"),
)
del os.environ["FLOWOS_BUILD_FILTER"]


# --- subprocess layer: the wrapper itself --------------------------------------------------------
def through_wrapper(command):
    payload = json.dumps({"tool_input": {"command": command}})
    result = subprocess.run(
        ["bash", str(_SH)], input=payload, capture_output=True, text=True, timeout=30
    )
    return result.stdout.strip()


emitted = through_wrapper("dotnet build FlowOS.sln")
check("wrapper emits JSON", emitted.startswith("{"))
parsed = json.loads(emitted) if emitted.startswith("{") else {}
rewritten = (
    parsed.get("hookSpecificOutput", {}).get("updatedInput", {}).get("command", "")
)
check("wrapper rewrites a real build", bool(rewritten))
# #6259: an optimisation hook must not grant permission. With `updatedInput` alone, the rewritten
# command still goes through normal permission evaluation.
check(
    "wrapper does not self-approve",
    "permissionDecision" not in parsed.get("hookSpecificOutput", {}),
)
# The whole point: on a host WITH pwsh installed, the bash wrapper must still emit bash.
check(
    "wrapper emits bash even where pwsh exists",
    not rewritten.startswith("&") and "ForEach-Object" not in rewritten,
)
check(
    "wrapper leaves a commit message alone",
    through_wrapper('git commit -m "note about dev.ps1 ci"') == "{}",
)
check("wrapper leaves unrelated commands alone", through_wrapper("git status") == "{}")

# --- the PowerShell twin, where a host can run it -----------------------------------------------
# Windows agent sessions go through filter-build-output.ps1 under settings.json's `PowerShell`
# matcher, and it carried defect 1 independently. Skipped LOUDLY where pwsh is absent: a layer that
# silently reports nothing is indistinguishable from one that passed.
_PS1 = pathlib.Path(__file__).with_name("filter-build-output.ps1")
_has_pwsh = bool(
    subprocess.run(["bash", "-c", "command -v pwsh"], capture_output=True).stdout
)

if _has_pwsh:

    def through_ps1(command):
        payload = json.dumps({"tool_input": {"command": command}})
        result = subprocess.run(
            ["pwsh", "-NoProfile", "-NonInteractive", "-File", str(_PS1)],
            input=payload,
            capture_output=True,
            text=True,
            timeout=20,
        )
        return result.stdout.strip()

    # The wrapper and degenerate cases are asserted HERE as well, not only against the Python twin:
    # the two implementations parse differently (shlex vs PSParser), and the .ps1's own bugs were
    # invisible precisely because this layer only covered the bare forms.
    check(
        "ps1 filters a timeout-wrapped build",
        '"updatedInput"' in through_ps1("timeout 900 dotnet build FlowOS.sln"),
    )
    check(
        "ps1 filters a flagged timeout",
        '"updatedInput"' in through_ps1("timeout -k 5 900 dotnet build FlowOS.sln"),
    )
    check("ps1 terminates on a bare wrapper", through_ps1("env env") == "{}")
    check("ps1 terminates on a lone assignment", through_ps1("env FOO=bar") == "{}")

    ps_build = through_ps1("dotnet build FlowOS.sln")
    check("ps1 rewrites a real build", '"updatedInput"' in ps_build)
    check("ps1 does not self-approve", "permissionDecision" not in ps_build)
    # The PowerShell tool runs PowerShell, so `& { ... }` is CORRECT here — the bug was the bash
    # wrapper emitting it, not this file.
    check("ps1 emits PowerShell", "ForEach-Object" in ps_build)
    check(
        "ps1 leaves a commit message alone",
        through_ps1('git commit -m "reformat X (dev.ps1 ci red)"') == "{}",
    )
    check("ps1 leaves unrelated commands alone", through_ps1("git status") == "{}")
else:
    print(
        "NOTE: pwsh absent — the filter-build-output.ps1 layer did not run on this host."
    )

if failures:
    print("FAILED:")
    for f in failures:
        print(f"  - {f}")
    sys.exit(1)

print(
    f"filter-build-output: all checks passed (pwsh present: {bool(subprocess.run(['bash', '-c', 'command -v pwsh'], capture_output=True).stdout)})"
)
