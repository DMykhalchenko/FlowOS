using Xunit;

namespace FlowOS.Tests.Component;

// #2231 — the Student /me/settings page had the same literal `Error="_error"` binding bug the
// Practitioner page already carried a guard for (#1890). A literal binding always renders the text
// "_error" as a role=alert instead of the field's value. This guard mirrors that regression test.
public sealed class StudentSettingsPageTests
{
    [Fact]
    public void DisciplinesChips_BindsErrorAsExpression_NotLiteralString()
    {
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "SettingsPage.razor"));

        Assert.DoesNotContain("Error=\"_error\"", markup);
        Assert.Contains("Error=\"@_error\"", markup);
    }

    // #2272 / DEC-067 — RequestedActive is a raw query-string parameter (?active=payments) that flows
    // straight into `_active` with no validation against `_categories`. Without a case guard, the switch
    // still matches "payments" and renders the «Оплата» panel even though `_hasStoredPaymentMethods` is
    // false and the category is excluded from the ring — a gate that only filters the category list, not
    // the render branch, is not actually a gate. Caught by code review (high-effort pass) on the initial
    // #2272 implementation.
    [Fact]
    public void PaymentsCategory_RenderGuardedByHasStoredPaymentMethods_NotOnlyExcludedFromRing()
    {
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "SettingsPage.razor"));

        Assert.Contains("case \"payments\" when _hasStoredPaymentMethods:", markup);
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
