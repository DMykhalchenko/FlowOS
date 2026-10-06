namespace FlowOS.Tests.Component;

// Guard for #1778 follow-on: DisciplineGate.Error is a string parameter, so binding it as
// `Error="_error"` passes the literal text "_error" (which the gate then renders in its rose error
// <p> on every load) instead of the field value. The binding must be a Razor expression (leading `@`).
// This guards the disciplines settings surfaces against re-regressing to the literal form.
// #1890: Admin's instance moved from a standalone @page route into the settings-drum body component under
// Components/Shared/Settings/. #6951: Student's and Practitioner's moved there too, into their own bodies,
// when the three per-facet settings pages became the one unified /settings tree.
// #5611: every one of the three is conditional on hard-gate state (only the gate submit path surfaces a
// rejection inline via DisciplineMultiSelect's own Error prop — outside the gate a rejection shows as the
// settings row's own flow-inline-message instead), so the expected form is `@(<gate> ? _error : null)`.
public sealed class DisciplineGateErrorBindingGuardTests
{
    public static TheoryData<string, string> Cases => new()
    {
        { "Shared/Settings/AdminDisciplinesSettingsBody.razor", "Error=\"@(_hardGateActive ? _error : null)\"" },
        { "Shared/Settings/TeacherDisciplinesSettingsBody.razor", "Error=\"@(GateActive ? _error : null)\"" },
        { "Shared/Settings/StudentDisciplinesSettingsBody.razor", "Error=\"@(GateActive ? _error : null)\"" },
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
