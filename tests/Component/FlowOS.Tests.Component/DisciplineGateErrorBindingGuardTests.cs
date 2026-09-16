namespace FlowOS.Tests.Component;

// Guard for #1778 follow-on: DisciplineGate.Error is a string parameter, so binding it as
// `Error="_error"` passes the literal text "_error" (which the gate then renders in its rose error
// <p> on every load) instead of the field value. The expression form `Error="@_error"` is required.
// This guards the disciplines settings surfaces against re-regressing to the literal form.
// #1890: Admin's instance moved from a standalone @page route into the settings-drum body
// component under Components/Shared/Settings/. Practitioner's moved into its facet-drum page
// (Pages/Practitioner/SettingsPage.razor, disciplines category — DisciplineChips, not DisciplineGate).
// #5611: Admin's and Practitioner's Error binding is now conditional on hard-gate state (only the
// gate submit path surfaces a rejection inline via DisciplineMultiSelect's own Error prop — outside
// the gate a rejection shows as the settings row's own flow-inline-message instead), so their
// expected form is `@(<gate> ? _error : null)` rather than the bare `@_error` the standalone gate
// route (Student/DisciplinesSettingsPage.razor) still uses. Either way it MUST be a Razor expression
// (leading `@`), never the literal string "_error".
public sealed class DisciplineGateErrorBindingGuardTests
{
    public static TheoryData<string, string> Cases => new()
    {
        { "Shared/Settings/AdminDisciplinesSettingsBody.razor", "Error=\"@(_hardGateActive ? _error : null)\"" },
        { "Pages/Practitioner/SettingsPage.razor", "Error=\"@(ShellGate.HardGateActive ? _error : null)\"" },
        { "Pages/Student/DisciplinesSettingsPage.razor", "Error=\"@_error\"" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void DisciplinesSurface_BindsGateError_AsExpression_NotLiteral(string relativePath, string expectedBinding)
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components",
            Path.Combine(relativePath.Split('/')));
        var markup = File.ReadAllText(path);

        Assert.DoesNotContain("Error=\"_error\"", markup);
        Assert.Contains(expectedBinding, markup);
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
