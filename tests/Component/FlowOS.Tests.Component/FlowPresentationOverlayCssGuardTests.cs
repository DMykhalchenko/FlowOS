// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6486 — a source-text guard, not a bUnit render test: bUnit never applies CSS, so the specificity bug
// this closes cannot be caught by rendering the component. Blazor's CSS isolation appends the scope
// attribute to a rule's LAST simple selector (`.fp-overlay[b-xyz]`), which raises an unqualified
// `.fp-overlay { display: flex; ... }` rule's specificity to (0,2,0) — above the browser's own
// `dialog:not([open]) { display: none }` (0,1,1) — so the override wins and the dialog renders even
// before showModal() ever sets [open]. That is what made the checkout page's success-state QR plate read
// as "visually detached … offset toward the bottom-right of the viewport": FlowPresentationOverlay's own
// duplicate amount+QR was sitting in-flow, always on, underneath the trigger that was meant to reveal it.
// The fix gates the layout rule on [open] so the scoped selector simply does not match while closed.
public sealed class FlowPresentationOverlayCssGuardTests
{
    [Fact]
    public void FpOverlay_LayoutRule_IsGatedOnOpenAttribute_NotBareOnTheClass()
    {
        var cssPath = Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/Components/Shared/FlowPresentationOverlay.razor.css");
        var content = File.ReadAllText(cssPath);

        // The rule that sets `display` (and the full-viewport sizing that only matters once shown) must
        // be written as `.fp-overlay[open] { ... }` — never a bare `.fp-overlay { ... }`, which Blazor's
        // scoped-CSS attribute would let outrank the browser's own closed-dialog default.
        Assert.DoesNotMatch(new Regex(@"(?<!\[open\])\n\.fp-overlay\s*\{[^}]*\bdisplay\s*:"), content);

        var openRule = Regex.Match(content, @"\.fp-overlay\[open\]\s*\{([^}]*)\}");
        Assert.True(openRule.Success, "expected a `.fp-overlay[open] { ... }` rule carrying the overlay's layout");
        Assert.Contains("display", openRule.Groups[1].Value);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
