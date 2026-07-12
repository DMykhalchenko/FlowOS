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

    // #2571 — «Оплата» IS NOT GATED ON ALREADY HAVING A CARD, and must never be again.
    //
    // This test used to assert the OPPOSITE. #2272 gated both the ring entry and the render branch on
    // `_hasStoredPaymentMethods`, and a code review then added a guard test to make sure the gate was
    // applied in BOTH places — so the suite pinned the gate in place and called it correctness.
    //
    // But a card is saved by PAYING FOR A CLASS, and the only screen that shows your cards lived behind
    // that very tab. So the tab was a room whose door is inside the room: visible only to someone who
    // already had a card, and there was nowhere else to get one. No live user could ever open it, and
    // the guard test made sure it stayed that way. A gate that is airtight is not the same as a gate
    // that should exist.
    //
    // The condition it guarded is gone; this asserts it stays gone, at the source, because that is where
    // the defect can come back.
    [Fact]
    public void PaymentsCategory_IsNotGatedOnAlreadyHavingACard()
    {
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "SettingsPage.razor"));

        Assert.DoesNotContain("_hasStoredPaymentMethods", markup);
        Assert.Contains("case \"payments\":", markup);
        Assert.Contains("ids.Add((\"payments\"", markup);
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
