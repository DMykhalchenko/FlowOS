#!/usr/bin/env python3
"""Regression tests for flowos-edit-guard.py. Run: python3 flowos-edit-guard.test.py

Each case runs check(file_path, added_content) and asserts whether it blocks. Cases
marked `# fp:` are the false-positive-safe cases from the #2252 DoD.
"""
import importlib.util
import pathlib
import sys

_spec = importlib.util.spec_from_file_location(
    "flowos_edit_guard", pathlib.Path(__file__).with_name("flowos-edit-guard.py")
)
guard = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(guard)


def blocks(file_path, content):
    return guard.check(file_path, content) is not None


# (label, file_path, content, should_block)
CASES = [
    ("razor inline style", "src/Web/Foo.razor", '<div style="color: red">x</div>', True),
    ("razor dynamic-ish style", "src/Web/Foo.razor", '<div style="width: 50%">x</div>', True),
    ("using Moq", "tests/Unit/BarTests.cs", "using Moq;\nusing Xunit;", True),
    ("new Mock<T>", "tests/Unit/BarTests.cs", "var m = new Mock<IThing>();", True),
    ("domain generic throw", "src/Modules/Booking/Domain/Class.cs",
     'throw new Exception("full");', True),
    ("domain ArgumentException", "src/Modules/Booking/Domain/Class.cs",
     'throw new ArgumentException("bad");', True),
    ("skip without issue", "tests/Unit/BarTests.cs", '[Fact(Skip="flaky")]', True),
    # review: an unrelated #N/hex elsewhere in the edit must NOT satisfy the ref check
    ("skip untracked, hash elsewhere", "tests/Unit/BarTests.cs",
     '[Fact(Skip="flaky")]\n// palette #ff0088', True),
    # review: THROW broadened beyond Exception/ArgumentException
    ("domain ArgumentNullException", "src/Modules/Booking/Domain/Class.cs",
     'throw new ArgumentNullException("x");', True),
    ("domain NotSupportedException", "src/Modules/Booking/Domain/Class.cs",
     'throw new NotSupportedException();', True),

    # false-positive-safe (must NOT block)
    ("razor class ok", "src/Web/Foo.razor", '<div class="foo">x</div>', False),  # fp
    ("razor style no css", "src/Web/Foo.razor", '<div data-style="x">y</div>', False),  # fp
    # review: PascalCase Blazor component Style="…" param is not an HTML inline style
    ("blazor component Style param", "src/Web/Foo.razor", '<MyComp Style="width:50%" />', False),  # fp
    # review: sanctioned domain error is fine
    ("domain InvalidOperationException", "src/Modules/Booking/Domain/Class.cs",
     'throw new InvalidOperationException("booking.full");', False),  # fp
    ("Moq only in a string", "tests/Unit/BarTests.cs", 'var s = "we do not use Moq";', False),  # fp
    ("Moq mentioned in comment", "src/App/Svc.cs", "// prefer NSubstitute over Moq", False),  # fp
    ("generic throw outside domain", "src/Modules/Booking/Infrastructure/Repo.cs",
     'throw new Exception("io");', False),  # fp
    ("skip with issue ref", "tests/Unit/BarTests.cs", '[Fact(Skip="blocked by #1234")]', False),  # fp
    ("plain domain code", "src/Modules/Booking/Domain/Class.cs",
     'throw new InvalidOperationException("booking.class_is_full");', False),
    ("normal cs edit", "src/App/Svc.cs", "public int X => 1;", False),
]


def run():
    failures = []
    for label, fp, content, expected in CASES:
        actual = blocks(fp, content)
        mark = "✓" if actual == expected else "✗"
        verb = "BLOCK" if expected else "allow"
        print(f"  {mark} [{verb}] {label}")
        if actual != expected:
            failures.append(label)
    print(f"\n{len(CASES) - len(failures)}/{len(CASES)} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
