using FlowOS.Tests.Architecture.Web;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;

namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// Guards #7397 / DEC-248 D20-R7 / RES-007 — a trust signal is never a reward trigger: trust is not gamification, and a rule that
/// paid for one would turn a relationship signal into a score. It holds structurally, and this guard fails the build if any of the
/// three structures is undone: the trigger set is closed and has no member for a signal; Gamification references no Attendance,
/// Relationships or Trust assembly (so it cannot even name one); and nothing in the Gamification slice of the Web host consumes a trust
/// event or reads an occurrence's issued signals.
/// </summary>
public sealed class GamificationNeverRewardsTrustGuardTests
{
    private static readonly string[] ForbiddenTriggerWords = ["Trust", "Signal", "Sentiment", "Довіра"];

    private static readonly string[] ForbiddenAssemblyWords = ["Attendance", "Relationships", "Trust"];

    // The things that carry a trust signal in this codebase: the events, the surrogate subject, and the occurrence's own list.
    private static readonly string[] ForbiddenSourceTokens =
        ["TrustSignal", "TrustEdge", "TrustSubjectRef", "IssuedSignals", "TrustEligibility"];

    [Fact]
    public void TheTriggerSet_HasNoMemberThatNamesATrustSignal()
    {
        var names = Enum.GetNames<RewardTrigger>();

        Assert.Empty(OffendingNames(names, ForbiddenTriggerWords));
    }

    [Fact]
    public void TheGuardsOwnScan_CanAnswerNo_ItNamesAPlantedTrustTrigger()
    {
        // The control: an instrument that has not shown it can say «found» says nothing when it says «clean».
        Assert.Equal(["TrustSignalIssued"], OffendingNames(["PlanCompleted", "TrustSignalIssued"], ForbiddenTriggerWords));
        Assert.Equal(["ChecksIn"], OffendingNames(["ChecksIn", "Attendances"], ["ChecksIn"]));
        Assert.Equal(["x.TrustEdge.y"], OffendingTokens("var a = x.TrustEdge.y;", ForbiddenSourceTokens).Select(_ => "x.TrustEdge.y"));
        Assert.Empty(OffendingTokens("var a = occurrence.Parts.Count(p => p.Present);", ForbiddenSourceTokens));
    }

    [Fact]
    public void Gamification_ReferencesNoAttendanceRelationshipsOrTrustAssembly()
    {
        var assemblies = new[]
        {
            typeof(RewardTrigger).Assembly,
            typeof(IRewardRuleSource).Assembly,
            typeof(GamificationDbContext).Assembly,
        };

        foreach (var assembly in assemblies)
        {
            var referenced = assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty);
            Assert.Empty(OffendingNames(referenced, ForbiddenAssemblyWords));
        }
    }

    [Fact]
    public void TheGamificationSlices_OfTheModuleAndTheWebHost_NeverTouchATrustSignal()
    {
        var root = FindRepoRoot();
        var roots = new[]
        {
            Path.Combine(root, "src", "Modules", "Gamification"),
            Path.Combine(root, "src", "Web", "FlowOS.Web", "Gamification"),
        };

        var files = roots
            .SelectMany(r => WebSources.Enumerate(r, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}"))
            .ToList();
        Assert.NotEmpty(files);

        var offences = files
            .SelectMany(f => OffendingTokens(File.ReadAllText(f), ForbiddenSourceTokens).Select(t => $"{Path.GetFileName(f)}: {t}"))
            .ToList();

        Assert.Empty(offences);
    }

    private static IReadOnlyList<string> OffendingNames(IEnumerable<string> names, string[] words) =>
        [.. names.Where(n => words.Any(w => n.Contains(w, StringComparison.OrdinalIgnoreCase)))];

    private static IEnumerable<string> OffendingTokens(string source, string[] tokens) =>
        tokens.Where(t => source.Contains(t, StringComparison.Ordinal));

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
