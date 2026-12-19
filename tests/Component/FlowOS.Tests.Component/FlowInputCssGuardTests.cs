using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// Guard for #2058 / component-canon §2 (line field): form inputs sit on page tone as a single bottom
// hairline that grows to the take colour on focus — never the old filled --paper-deep well or a
// rounded box (§0 lines-not-boxes). bUnit has no layout engine, so this asserts the committed CSS.
public sealed class FlowInputCssGuardTests
{
    [Fact]
    public void FlowInput_IsOnToneBottomLine_NotAFilledWell()
    {
        var rule = ExtractRuleBlock(ReadAppCss(), ".flow-input");

        Assert.Contains("background: transparent", rule);   // on page tone — no fill
        Assert.Contains("border-bottom:", rule);            // a single bottom hairline
        Assert.Contains("border-radius: 0", rule);          // not a rounded box
        Assert.DoesNotContain("paper-deep", rule);          // not the retired inset well
    }

    private static string ReadAppCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css");
        Assert.True(File.Exists(path), $"app.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        // Anchor on the selector at the start of a rule so `.flow-input` does not match
        // `.flow-input:focus` or `.flow-field-error .flow-input`.
        var match = Regex.Match(css, @"(?<![\w.\-\]])" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found in app.css");
        return match.Groups["body"].Value;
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
