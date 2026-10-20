using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #7244 — a <c>Meter</c> that is created but never passed to <c>AddMeter(...)</c> exports nothing: its counters count into the void and every
/// dashboard or alert built on them reads zero. <c>FlowOS.Telegram</c> was exactly that — added as a tracing SOURCE, created as a METER by the
/// update dispatcher and the Mini App auth endpoint, exported by neither — and nothing said so, because an absent series cannot be observed.
/// So this reads the source: every meter a project under <c>src/</c> creates must be named in <c>ObservabilityExtensions</c>'s <c>AddMeter</c> calls.
/// </summary>
public sealed class MeterRegistrationGuardTests
{
    private const string RegistrationPath = "src/Web/FlowOS.Web/Observability/ObservabilityExtensions.cs";

    // `new Meter(X)` / `new(X)` assigned to a Meter, and `meterFactory.Create(X)` — X is a literal or a `...MeterName` constant.
    private static readonly Regex Created = new(
        @"(?:Meter\s+\w+\s*=\s*new(?:\s+Meter)?\s*\(|[Mm]eterFactory\.Create\()\s*(?<arg>[^,)]+)", RegexOptions.Compiled);

    private static readonly Regex Registered = new(@"\.AddMeter\(\s*(?<arg>[^)]+)\)", RegexOptions.Compiled);
    private static readonly Regex NameConstant = new(@"const\s+string\s+MeterName\s*=\s*""(?<v>[^""]+)""", RegexOptions.Compiled);

    [Fact]
    public void EveryMeterTheSourceCreates_IsRegisteredForExport()
    {
        var root = RepoRoot();
        var files = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();

        // Class name -> the value of the `MeterName` constant it declares, so `OutboxDrainer.MeterName` resolves.
        var constants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            if (NameConstant.Match(text) is { Success: true } m)
                constants[Path.GetFileNameWithoutExtension(file)] = m.Groups["v"].Value;
        }

        string? Resolve(string arg, string ownFile)
        {
            arg = arg.Trim();
            if (arg.StartsWith('"'))
                return arg.Trim('"');

            var owner = arg.Contains('.') ? arg[..arg.LastIndexOf('.')].Split('.')[^1] : ownFile;
            return constants.TryGetValue(owner, out var value) ? value : null;
        }

        var created = new Dictionary<string, string>(StringComparer.Ordinal);
        var unresolved = new List<string>();
        foreach (var file in files.Where(f => !f.EndsWith("ObservabilityExtensions.cs", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Created.Matches(text))
            {
                var name = Resolve(m.Groups["arg"].Value, Path.GetFileNameWithoutExtension(file));
                if (name is null)
                    unresolved.Add($"{Path.GetRelativePath(root, file)}: {m.Groups["arg"].Value.Trim()}");
                else
                    created[name] = Path.GetRelativePath(root, file);
            }
        }

        var registrationText = File.ReadAllText(Path.Combine(root, RegistrationPath));
        var registered = Registered.Matches(registrationText)
            .Select(m => Resolve(m.Groups["arg"].Value, "ObservabilityExtensions"))
            .Where(v => v is not null)
            .ToHashSet(StringComparer.Ordinal);

        // The controls: the scan found meters at all, and it found one we know is registered AND the one that was not (Telegram, #7244).
        Assert.True(created.Count >= 4, $"only {created.Count} meter(s) were found — the scan has lost the creation shapes, so 'all registered' means nothing.");
        Assert.Contains("FlowOS.Outbox", created.Keys);
        Assert.Contains("FlowOS.Telegram", created.Keys);
        Assert.Empty(unresolved);

        var missing = created.Where(c => !registered.Contains(c.Key)).Select(c => $"{c.Key} (created in {c.Value})").ToList();
        Assert.True(missing.Count == 0,
            "Created but never passed to AddMeter in ObservabilityExtensions — it exports nothing:\n  " + string.Join("\n  ", missing));
    }

    private static string RepoRoot()
    {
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
