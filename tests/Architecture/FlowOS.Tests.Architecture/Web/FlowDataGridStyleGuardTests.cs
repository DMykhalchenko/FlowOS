namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #816: FlowDataGrid washi CSS must target the version-resilient
/// plain <c>thead</c>/<c>tbody</c> elements, not the stale <c>rz-datatable-thead</c>/
/// <c>rz-datatable-tbody</c> wrapper classes that Radzen 10.x no longer emits.
/// </summary>
public sealed class FlowDataGridStyleGuardTests
{
    private static readonly string AppCss =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css");

    [Fact]
    public void FlowDataGrid_DoesNotTargetStaleRzDatatableTheadClass()
    {
        var css = File.ReadAllText(AppCss);
        Assert.DoesNotContain("rz-datatable-thead", css, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FlowDataGrid_DoesNotTargetStaleRzDatatableTbodyClass()
    {
        var css = File.ReadAllText(AppCss);
        Assert.DoesNotContain("rz-datatable-tbody", css, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FlowDataGrid_HeaderSelector_TargetsPlainThead()
    {
        var css = File.ReadAllText(AppCss);
        Assert.Contains(".flow-data-grid thead th", css, StringComparison.Ordinal);
    }

    [Fact]
    public void FlowDataGrid_RowSelector_TargetsPlainTbody()
    {
        var css = File.ReadAllText(AppCss);
        Assert.Contains(".flow-data-grid tbody tr", css, StringComparison.Ordinal);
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
