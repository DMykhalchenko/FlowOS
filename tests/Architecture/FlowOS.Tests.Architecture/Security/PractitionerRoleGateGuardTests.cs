using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// Regression guard for #1831: the <c>/practitioner/*</c> surface must be role-gated. Those pages
/// inherit authorization from <c>Components/Pages/Practitioner/_Imports.razor</c>; before #1831 that
/// file carried only <c>@layout</c> (no policy), so any authenticated user — including a Student with
/// no practitioner profile — could reach practitioner pages by direct URL. PractitionerGateLayout only
/// gates on discipline-setup completeness (<c>IsGateActiveAsync</c> is false when there is no Draft
/// profile), not on holding the Teacher role. This test fails if the practitioner <c>_Imports</c> stops
/// requiring a policy/role-based authorization (mirrors Admin/_Imports.razor's StudioStaff gate).
/// </summary>
public sealed class PractitionerRoleGateGuardTests
{
    [Fact]
    public void PractitionerPages_AreRoleGated_ViaImports()
    {
        var imports = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", "_Imports.razor");

        Assert.True(File.Exists(imports), $"Expected {imports} to exist.");

        var text = File.ReadAllText(imports);

        // Must carry a policy- or role-based [Authorize] — not just [Authorize] (any authenticated user)
        // or no attribute at all.
        Assert.Matches(@"\[Authorize\s*\(\s*(Policy|Roles)\s*=", text);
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
