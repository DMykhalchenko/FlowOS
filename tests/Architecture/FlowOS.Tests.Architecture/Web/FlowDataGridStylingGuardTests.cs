namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #816: the FlowDataGrid washi styling in app.css targeted Radzen's old
/// <c>.rz-datatable-thead</c>/<c>.rz-datatable-tbody</c> classes, which the current Radzen version
/// no longer emits (it renders class-less <c>thead</c>/<c>tbody</c> under a <c>rz-grid-table</c>).
/// The selectors matched nothing, so headers rendered unstyled and columns collapsed. This test
/// keeps the styling on version-resilient element selectors.
/// </summary>
public sealed class FlowDataGridStylingGuardTests
{
    private static readonly string AppCss = File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));

    [Fact]
    public void FlowDataGridHeader_IsStyledViaPlainThead()
    {
        Assert.Contains(".flow-data-grid thead th", AppCss);
        Assert.Contains(".flow-data-grid tbody tr", AppCss);
    }

    [Fact]
    public void FlowDataGridStyling_DoesNotTargetStaleRadzenClasses()
    {
        Assert.DoesNotContain(".rz-datatable-thead", AppCss);
        Assert.DoesNotContain(".rz-datatable-tbody", AppCss);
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
