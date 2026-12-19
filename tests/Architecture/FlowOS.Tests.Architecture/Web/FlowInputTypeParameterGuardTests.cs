namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #833: <c>StudioSettingsPage</c> (<c>Type="tel"</c>) and
/// <c>TelegramSettingsPage</c> (<c>Type="password"</c>) pass a <c>Type</c> parameter to
/// <c>FlowInput</c>. <c>FlowInput</c> originally had no such parameter, so Blazor threw
/// <c>InvalidOperationException</c> at render and both settings pages crashed behind the error
/// boundary. These tests fail if <c>FlowInput</c> stops declaring <c>Type</c> while a page passes it.
/// </summary>
public sealed class FlowInputTypeParameterGuardTests
{
    private static readonly string ComponentsRoot = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    private static string FlowInputSource =>
        File.ReadAllText(Path.Combine(ComponentsRoot, "..", "..", "FlowOS.Web.UI", "Components", "Shared", "FlowInput.razor"));

    [Fact]
    public void FlowInput_DeclaresTypeParameter()
    {
        Assert.Contains("public string? Type", FlowInputSource);
    }

    [Fact]
    public void EveryFlowInputTypeUsage_IsBackedByTheParameter()
    {
        var passesType = Directory
            .EnumerateFiles(ComponentsRoot, "*.razor", SearchOption.AllDirectories)
            .Any(f => System.Text.RegularExpressions.Regex.IsMatch(
                File.ReadAllText(f), @"<FlowInput\b[^>]*\bType="));

        if (passesType)
            Assert.Contains("public string? Type", FlowInputSource);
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
