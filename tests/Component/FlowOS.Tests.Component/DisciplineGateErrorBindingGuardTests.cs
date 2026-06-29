namespace FlowOS.Tests.Component;

// Guard for #1778 follow-on: DisciplineGate.Error is a string parameter, so binding it as
// `Error="_error"` passes the literal text "_error" (which the gate then renders in its rose error
// <p> on every load) instead of the field value. The expression form `Error="@_error"` is required.
// This guards all three disciplines settings pages against re-regressing to the literal form.
public sealed class DisciplineGateErrorBindingGuardTests
{
    [Theory]
    [InlineData("Admin/Settings/DisciplinesSettingsPage.razor")]
    [InlineData("Practitioner/DisciplinesSettingsPage.razor")]
    [InlineData("Student/DisciplinesSettingsPage.razor")]
    public void DisciplinesPage_BindsGateError_AsExpression_NotLiteral(string relativePath)
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages",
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
