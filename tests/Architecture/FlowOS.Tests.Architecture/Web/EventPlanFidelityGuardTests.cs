using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #7608 (DEC-332 / D40-A4) — the plan of events in seo-analytics-attribution.md and the emitters under src/Web are one list:
// an event emitted but not planned, or planned but not emitted, fails; so does a parameter the plan does not name, or one
// whose name is personal data (DEC-332 item 1). The set comparison runs both ways, so a scan that matched nothing cannot
// pass: it would leave every planned event unemitted.
public sealed partial class EventPlanFidelityGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string WebRoot = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web");

    // The mechanism itself pushes whatever name it is handed; it is not an emitter.
    private static readonly string[] Mechanism = ["gtm-loader.js"];

    private static readonly HashSet<string> PersonalData = new(StringComparer.Ordinal)
    {
        "name", "phone", "email", "e_mail", "mail", "contact", "person", "user", "actor", "traceid", "trace_id", "trace", "id", "client_id",
    };

    [GeneratedRegex(@"data-track-(?:event|click|view)=""([a-z_]+)""")]
    private static partial Regex LiteralMarker();

    [GeneratedRegex(@"data-track-(?:event|click|view)=""@\((.*?)\)""(?=[\s>/])")]
    private static partial Regex ExpressionMarker();

    [GeneratedRegex(@"data-track-(?:event|click|view)=""@([A-Za-z_][A-Za-z0-9_]*)""")]
    private static partial Regex IdentifierMarker();

    [GeneratedRegex(@"fos_evt=(?:\{([A-Za-z_][A-Za-z0-9_]*)\}|([a-z_]+))")]
    private static partial Regex RedirectMarker();

    [GeneratedRegex(@"\btrack\(\s*'([a-z_]+)'")]
    private static partial Regex ScriptCall();

    [GeneratedRegex(@"""([a-z_]+)""")]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"const string ([A-Za-z_][A-Za-z0-9_]*) = ""([a-z_]+)""")]
    private static partial Regex StringConstant();

    [GeneratedRegex(@"data-track-(?:click-|view-)?([a-z_]+)=")]
    private static partial Regex MarkupParameter();

    [GeneratedRegex(@"fos_ep_([a-z_]+)=")]
    private static partial Regex RedirectParameter();

    [GeneratedRegex(@"`([a-z_]+)`")]
    private static partial Regex Backticked();

    [Fact]
    public void EveryEmittedEvent_IsInThePlan_AndEveryPlannedEventIsEmitted()
    {
        var planned = Plan().Select(r => r.Event).ToHashSet(StringComparer.Ordinal);
        var emitted = Emitted();

        Assert.Empty(emitted.Keys.Except(planned).Select(e => $"{e} (emitted by {string.Join(", ", emitted[e])}, not in the plan)"));
        Assert.Empty(planned.Except(emitted.Keys).Select(e => $"{e} (in the plan, emitted by nothing)"));
    }

    [Fact]
    public void EveryParameter_IsNamedInThePlan_AndNoneIsPersonalData()
    {
        var vocabulary = Plan().SelectMany(r => Backticked().Matches(r.Parameters).Select(m => m.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);
        var used = Sources()
            .SelectMany(f => MarkupParameter().Matches(f.Text).Select(m => m.Groups[1].Value)
                .Concat(RedirectParameter().Matches(f.Text).Select(m => m.Groups[1].Value))
                .Select(p => (Parameter: p, f.Path)))
            .Where(x => x.Parameter is not ("event" or "click" or "view" or "tracked" or "watched"))
            .ToList();

        Assert.NotEmpty(used);
        Assert.Empty(used.Where(x => !vocabulary.Contains(x.Parameter)).Select(x => $"{x.Parameter} in {x.Path}").Distinct());
        Assert.Empty(used.Where(x => PersonalData.Contains(x.Parameter) || x.Parameter.EndsWith("_id", StringComparison.Ordinal))
            .Select(x => $"{x.Parameter} in {x.Path}").Distinct());
    }

    private static Dictionary<string, SortedSet<string>> Emitted()
    {
        var emitted = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        void Add(string name, string path)
        {
            if (!emitted.TryGetValue(name, out var where))
                emitted[name] = where = [];
            where.Add(path);
        }

        foreach (var (path, text) in Sources())
        {
            var constants = StringConstant().Matches(text).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal);
            string Resolve(string identifier) => constants.TryGetValue(identifier, out var value)
                ? value
                : throw new InvalidOperationException($"{path}: an event named by `{identifier}` that is not a string constant of the same file — name it literally or as a const.");

            foreach (Match m in LiteralMarker().Matches(text))
                Add(m.Groups[1].Value, path);
            foreach (Match m in ExpressionMarker().Matches(text))
                foreach (Match literal in StringLiteral().Matches(m.Groups[1].Value))
                    Add(literal.Groups[1].Value, path);
            foreach (Match m in IdentifierMarker().Matches(text))
                Add(Resolve(m.Groups[1].Value), path);
            foreach (Match m in RedirectMarker().Matches(text))
                Add(m.Groups[1].Success ? Resolve(m.Groups[1].Value) : m.Groups[2].Value, path);
            foreach (Match m in ScriptCall().Matches(text))
                Add(m.Groups[1].Value, path);
        }

        return emitted;
    }

    private static IEnumerable<(string Path, string Text)> Sources() =>
        Directory.EnumerateFiles(WebRoot, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".js", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !Mechanism.Contains(Path.GetFileName(f)))
            .Select(f => (Path.GetRelativePath(RepoRoot, f), File.ReadAllText(f)));

    private static List<(string Event, string Parameters)> Plan()
    {
        var doc = File.ReadAllText(Path.Combine(RepoRoot, "docs", "architecture", "seo-analytics-attribution.md"));
        var start = doc.IndexOf("<!-- event-plan:start -->", StringComparison.Ordinal);
        var end = doc.IndexOf("<!-- event-plan:end -->", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "seo-analytics-attribution.md lost the event-plan markers");

        var rows = doc[start..end].Split('\n')
            .Where(l => l.StartsWith("| `", StringComparison.Ordinal))
            .Select(l => l.Split('|', StringSplitOptions.TrimEntries))
            .Select(c => (Event: c[1].Trim('`'), Parameters: c[3]))
            .ToList();
        Assert.NotEmpty(rows);
        return rows;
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
