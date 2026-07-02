namespace FlowOS.Tests.Component;

// Guard for #1778 follow-on: DisciplineGate.Error is a string parameter, so binding it as
// `Error="_error"` passes the literal text "_error" (which the gate then renders in its rose error
// <p> on every load) instead of the field value. The expression form `Error="@_error"` is required.
// This guards the disciplines settings surfaces against re-regressing to the literal form.
// #1890: Admin's instance moved from a standalone @page route into the settings-drum body
// component under Components/Shared/Settings/. Practitioner's moved into its facet-drum page
// (Pages/Practitioner/SettingsPage.razor, disciplines category — DisciplineChips, not DisciplineGate).
public sealed class DisciplineGateErrorBindingGuardTests
{
    [Theory]
    [InlineData("Shared/Settings/AdminDisciplinesSettingsBody.razor")]
    [InlineData("Pages/Practitioner/SettingsPage.razor")]
    [InlineData("Pages/Student/DisciplinesSettingsPage.razor")]
    public void DisciplinesSurface_BindsGateError_AsExpression_NotLiteral(string relativePath)
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components",
            Path.Combine(relativePath.Split('/')));
        var markup = File.ReadAllText(path);

        Assert.DoesNotContain("Error=\"_error\"", markup);
        Assert.Contains("Error=\"@_error\"", markup);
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
