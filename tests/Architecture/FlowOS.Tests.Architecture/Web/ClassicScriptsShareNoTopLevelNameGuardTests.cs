using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #10959 — circuit-reconnect.js and circuit-telemetry.js both declared `const BAND_EVENT`. Classic
// scripts share ONE global lexical scope, so the second one threw SyntaxError on load and its
// listeners never ran, on every page, with nothing failing in a build or a component render.
public sealed class ClassicScriptsShareNoTopLevelNameGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void ClassicScriptsOfAppRazorDeclareNoTopLevelNameTwice()
    {
        var web = Path.Combine(RepoRoot, "src/Web/FlowOS.Web");
        var app = File.ReadAllText(Path.Combine(web, "Components/App.razor"));
        var scripts = Regex.Matches(app, @"<script\s+src=""js/([^""?]+\.js)")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .ToList();
        Assert.NotEmpty(scripts);

        var declared = scripts
            .Select(name => (name, path: Path.Combine(web, "wwwroot/js", name)))
            .Where(s => File.Exists(s.path))
            .SelectMany(s => Regex.Matches(File.ReadAllText(s.path), @"^(?:const|let|var|class|function)\s+([A-Za-z_$][\w$]*)", RegexOptions.Multiline)
                .Select(m => (symbol: m.Groups[1].Value, s.name)))
            .GroupBy(d => d.symbol)
            .Where(g => g.Select(d => d.name).Distinct().Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(d => d.name).Distinct())}")
            .ToList();

        Assert.Empty(declared);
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

        throw new InvalidOperationException("FlowOS.sln not found");
    }
}
