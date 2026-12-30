using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #13841: a <button> does not inherit the page font, so the payment choices of seven sheets were drawn in the browser's own. Every <button role="radio"> whose class has a rule in the component's own stylesheet
// must take a font there. Not seen: a class with no rule of its own in that file (styled by app.css or by a parent).
public sealed partial class RadioButtonFontGuardTests
{
    // The text inside carries the font itself: .fcal-hours-name and .fcal-hours-hint.
    private static readonly string[] FontOnTheText = ["fcal-hours-opt"];

    [Fact]
    public void ARadioButton_TakesThePageFont()
    {
        var root = FindRepoRoot();
        var seen = new List<string>();
        var bare = new List<string>();

        foreach (var razor in Directory.EnumerateFiles(Path.Combine(root, "src", "Web"), "*.razor", SearchOption.AllDirectories))
        {
            var stylesheet = razor + ".css";
            if (!File.Exists(stylesheet))
                continue;

            var css = File.ReadAllText(stylesheet);
            foreach (var name in RadioButtonClasses(File.ReadAllText(razor)))
            {
                if (TakesAFont(css, name) is not { } takes)
                    continue;

                seen.Add(name);
                if (!takes && !FontOnTheText.Contains(name))
                    bare.Add($"{Path.GetRelativePath(root, stylesheet)}: .{name}");
            }
        }

        Assert.Contains("tsd-opt", seen);
        Assert.Contains("tgr-opt", seen);
        Assert.True(
            bare.Count == 0,
            $"A <button role=\"radio\"> in the browser's font, not the page's; add `font: inherit;` to its rule:{Environment.NewLine}{string.Join(Environment.NewLine, bare)}");
    }

    [Fact]
    public void TheGuardSeesABareButton_SoItsSilenceMeansSomething()
    {
        Assert.Equal(["a-opt"], RadioButtonClasses("<button type=\"button\" class=\"a-opt @(_on ? \"a-opt--on\" : \"\")\"\n role=\"radio\" @onclick=\"@(() => Pick(id))\">"));
        Assert.Empty(RadioButtonClasses("<button class=\"a-opt\">x</button><div class=\"a-b\" role=\"radio\">"));
        Assert.False(TakesAFont(".a-opt { padding: 0; }\n.a-opt-label { font-size: 17px; }", "a-opt"));
        Assert.False(TakesAFont(".a-opt { font-size: 17px; /* font: inherit; */ }", "a-opt"));
        Assert.True(TakesAFont(".a-opt { font: inherit; }", "a-opt"));
        Assert.True(TakesAFont(".a-x, .a-opt { font-family: var(--sans); }", "a-opt"));
        Assert.Null(TakesAFont(".a-opt-label { font: inherit; }", "a-opt"));
    }

    // The first class of each button that carries role="radio"; the tag ends where the next one starts, because a lambda in @onclick holds a `>` of its own.
    private static List<string> RadioButtonClasses(string razor) =>
        ButtonTags().Matches(razor)
            .Select(tag => tag.Value)
            .Where(tag => tag.Contains("role=\"radio\"", StringComparison.Ordinal))
            .Select(tag => FirstClass().Match(tag))
            .Where(match => match.Success)
            .Select(match => match.Groups["name"].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    // null: the stylesheet has no rule for the class itself.
    private static bool? TakesAFont(string css, string name)
    {
        var bodies = Rules().Matches(Comments().Replace(css, string.Empty))
            .Where(rule => rule.Groups["sel"].Value.Split(',', StringSplitOptions.TrimEntries).Contains("." + name))
            .Select(rule => rule.Groups["body"].Value)
            .ToList();

        return bodies.Count == 0 ? null : bodies.Any(body => Font().IsMatch(body));
    }

    [GeneratedRegex(@"<button\b[^<]*", RegexOptions.Singleline)]
    private static partial Regex ButtonTags();

    [GeneratedRegex(@"\bclass=""(?<name>[\w-]+)")]
    private static partial Regex FirstClass();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}")]
    private static partial Regex Rules();

    [GeneratedRegex(@"(?<![\w-])font(-family)?\s*:")]
    private static partial Regex Font();

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries.");
    }
}
