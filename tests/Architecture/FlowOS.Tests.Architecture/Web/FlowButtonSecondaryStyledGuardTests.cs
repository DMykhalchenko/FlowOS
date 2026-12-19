namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #819: the FlowButton Secondary variant had no rule in app.css, so it fell
/// back to the browser-default &lt;button&gt; (grey, outset bevel border) — louder than the primary
/// action. This test fails if the secondary variant styling is removed.
/// </summary>
public sealed class FlowButtonSecondaryStyledGuardTests
{
    private static readonly string AppCss = File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));

    [Fact]
    public void FlowButtonSecondaryVariant_IsStyled()
    {
        // FlowButton is now a native <button> (#839); the secondary variant is .flow-button-secondary.
        Assert.Contains(".flow-button-secondary", AppCss);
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
