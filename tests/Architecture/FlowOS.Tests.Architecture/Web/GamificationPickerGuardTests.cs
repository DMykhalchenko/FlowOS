namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #866 (brief TRC-UI-FORMS-FIX-001 §5, GUID elimination): the Gamification page filters by a
/// client picked through <c>FlowClientPicker</c>, never a raw "Client GUID" input, and the achievements
/// grid no longer surfaces a raw "Client ID" GUID column.
/// </summary>
public sealed class GamificationPickerGuardTests
{
    private static readonly string GamificationPage = File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Admin", "Gamification", "GamificationPage.razor"));

    [Fact]
    public void Gamification_FiltersWithClientPicker()
    {
        Assert.Contains("<FlowClientPicker", GamificationPage);
    }

    [Fact]
    public void Gamification_HasNoRawGuidInputOrColumn()
    {
        Assert.DoesNotContain("Client GUID", GamificationPage);
        Assert.DoesNotContain("\"Client ID\"", GamificationPage);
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
