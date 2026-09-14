// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Component;

// #5606 — bUnit has no layout engine, so the Опис/Обкладинка 50/50 split (owner review 2026-09-14)
// can't be asserted by measuring pixels in a component test the way it was live-verified in a real
// browser. What CAN be guarded statically is the exact defect that shipped first: Опис renders as
// FlowTextarea's OWN scoped root (.lfa) — a CHILD COMPONENT, not plain markup in this page's file — so
// a same-scope selector like ".cs-desc-cover-row > :first-child" compiles to require THIS page's scope
// attribute and silently never matches it (flex-grow stayed 0, one column stayed narrow, the other
// wide — measured live, no build error, no test failure, because nothing but a rendered browser could
// see it). "::deep" is the fix, matching FlowFieldRow.razor.css's own ::deep .lf/.dtf pattern for the
// identical reason. This guard fails loud if a future edit reintroduces the same-scope selector.
public sealed class CreateSlotPageCssGuardTests
{
    [Fact]
    public void DescCoverRow_TargetsFlowTextareasScopedRoot_WithDeep_NotASameScopeSelector()
    {
        var css = ReadCss();

        Assert.Contains("::deep .lfa", css);
        // The exact same-scope shape that silently failed to match live — never a valid replacement.
        Assert.DoesNotContain(".cs-desc-cover-row > :first-child", css);
    }

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages",
            "Scheduling", "CreateSlotPage.razor.css");
        Assert.True(File.Exists(path), $"CreateSlotPage.razor.css not found at {path}");
        return File.ReadAllText(path);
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
