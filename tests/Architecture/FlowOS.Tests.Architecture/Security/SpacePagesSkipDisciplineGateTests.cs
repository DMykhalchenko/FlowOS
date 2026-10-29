namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// Regression guard for #9075: hosting a place is not teaching, so the pages of the space — instructors
/// and halls — must open without a chosen discipline. The folder's <c>_Imports.razor</c> puts every page
/// behind <c>PractitionerGateLayout</c> (the discipline gate); these pages opt out with their own
/// <c>@layout MainLayout</c>, and this test fails if one of them loses it.
/// </summary>
public sealed class SpacePagesSkipDisciplineGateTests
{
    [Theory]
    [InlineData("InstructorsPage.razor")]
    [InlineData("VenuesPage.razor")]
    [InlineData("CreateHallPage.razor")]
    [InlineData("CreateStudioInstructorPage.razor")]
    public void SpacePage_DeclaresItsOwnLayout_OutsideTheDisciplineGate(string page)
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", page);

        var text = File.ReadAllText(path);

        Assert.Matches(@"(?m)^@layout\s+MainLayout\s*$", text);
        Assert.DoesNotMatch(@"@layout\s+PractitionerGateLayout", text);
    }

    [Fact]
    public void TeachingPages_StayBehindTheGate_ViaImports()
    {
        var imports = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", "_Imports.razor");

        Assert.Matches(@"(?m)^@layout\s+PractitionerGateLayout\s*$", File.ReadAllText(imports));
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
