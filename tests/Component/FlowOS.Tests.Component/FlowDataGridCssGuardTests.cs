using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// Guard for #897: a too-wide FlowDataGrid must scroll horizontally within its own card on narrow
// viewports, not clip its columns and drag the whole page into horizontal scroll. bUnit has no
// layout engine, so this asserts the committed CSS rule rather than computed layout.
public sealed class FlowDataGridCssGuardTests
{
    [Fact]
    public void FlowDataGrid_RootRule_ScrollsHorizontally_WithinOwnBox()
    {
        // Radzen puts the flow-data-grid class on the grid's own root (it also carries rz-data-grid),
        // so the scroll container must target that compound selector. See #897.
        var rule = ExtractRuleBlock(ReadAppCss(), ".flow-data-grid.rz-data-grid");

        Assert.Contains("overflow-x: auto", rule);
        Assert.Contains("max-width: 100%", rule);
    }

    [Fact]
    public void AdminPage_GridChildren_CanShrinkBelowContent()
    {
        // The grid's overflow-x:auto only engages if the panel holding it can shrink to the page grid
        // track. flow-admin-page is display:grid, whose items default to min-width:auto and refuse to
        // shrink below a wide table — so the page, not the grid, overflows. See #938, #944.
        var rule = ExtractRuleBlock(ReadAppCss(), ".flow-admin-page > *");

        Assert.Contains("min-width: 0", rule);
    }

    private static string ReadAppCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css");
        Assert.True(File.Exists(path), $"app.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        // Anchored so `selector` must be a whole selector in the rule's comma list, not a substring
        // of a longer compound/descendant selector (e.g. `.flow-client-picker .flow-data-grid.rz-data-grid`
        // contains `.flow-data-grid.rz-data-grid` verbatim — an unanchored match picked up a narrow-viewport
        // override rule scoped to the pickers instead of the grid's own root rule, #5798).
        var pattern = @"(?<=^|[,}])\s*" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}";
        var match = Regex.Match(css, pattern, RegexOptions.Multiline);
        Assert.True(match.Success, $"CSS rule '{selector}' not found in app.css");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
    {
        // Honour REPO_ROOT first: under the CI container's --artifacts-path the test binaries live
        // outside the source tree, so walking up from BaseDirectory can't find FlowOS.sln (#918).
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
