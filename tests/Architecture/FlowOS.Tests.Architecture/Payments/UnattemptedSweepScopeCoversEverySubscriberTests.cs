using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Payments;

/// <summary>
/// #3991 — the sweep announces only subject kinds listed at the composition root, and this is what keeps
/// that list honest in both directions.
/// </summary>
/// <remarks>
/// <para>Scoping the sweep bought a new way to be silently wrong. A subscriber registered for
/// <c>OrderAbandonedWithoutAttempt</c> whose prefix is missing from the list never fires — and that failure
/// is indistinguishable from "nothing of that kind was ever abandoned", which is exactly what a healthy
/// platform looks like. The comment above the call in <c>Program.cs</c> says to add both; a comment is not
/// a mechanism, and the empty-guard-reads-as-protection shape is the one this codebase keeps being caught
/// by.</para>
///
/// <para><b>The other direction matters too:</b> a prefix for a kind nobody subscribes to restores the
/// defect this scoping removed — an outbox row per order of that kind, forever, claimed by no one. So the
/// two sets must be EQUAL, not merely overlapping.</para>
///
/// <para>The sibling of <see cref="MembershipCancellationCoversEveryAbandonmentEventTests"/>, which asks
/// whether every abandonment event has a subscriber; this asks whether every subscriber can actually be
/// REACHED by the sweep that raises it.</para>
/// </remarks>
public sealed class UnattemptedSweepScopeCoversEverySubscriberTests
{
    private const string UnattemptedEvent = "FlowOS.Modules.Payments.Domain.Events.OrderAbandonedWithoutAttempt";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string WebPaymentsDir = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Payments");

    /// <summary>
    /// #5566 — the subscribers are not all in one folder. A booking's unattempted order releases a SEAT, so
    /// its handler lives beside the other seat-release handlers in <c>Web/Booking</c>, not in
    /// <c>Web/Payments</c>. Scanning one folder made this guard read a subscriber that exists as absent —
    /// which is the exact failure mode it was written to prevent, one directory over.
    /// </summary>
    private static readonly string[] SubscriberDirs =
    [
        WebPaymentsDir,
        Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Booking"),
    ];

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    [Fact]
    public void EverySubscribedSubjectConvention_IsInTheConfiguredPrefixList()
        => Assert.Equal(
            SubjectConventionsOfRegisteredSubscribers().OrderBy(c => c),
            ConfiguredPrefixSymbols().OrderBy(c => c));

    // The guard's own control: both parses must find the known pair, or the assertion above passes by
    // matching one empty set against another — the failure that reads exactly like coverage.
    [Fact]
    public void BothParses_FindTheKnownSubscriberAndPrefix()
    {
        Assert.Contains("MembershipPurchaseOrderId", SubjectConventionsOfRegisteredSubscribers());
        Assert.Contains("MembershipPurchaseOrderId", ConfiguredPrefixSymbols());
    }

    /// <summary>
    /// #5566 — and the control for the second folder specifically. Without this, a subscriber directory
    /// dropped from <see cref="SubscriberDirs"/> would take its prefix out of the expected set along with
    /// it, and the equality above would go on holding while the sweep stopped announcing that kind at all.
    /// </summary>
    [Fact]
    public void TheBookingSubscriber_IsFoundOutsideThePaymentsFolder()
        => Assert.Contains("BookingPaymentOrderId", SubjectConventionsOfRegisteredSubscribers());

    // A symbol in that list is only worth anything if it resolves to a real prefix constant. `X.Prefix`
    // compiles or it does not, but the parse above reads TEXT, so it would happily match a name that no
    // longer declares one.
    [Fact]
    public void EveryConfiguredSymbol_DeclaresAPrefixConstant()
    {
        foreach (var symbol in ConfiguredPrefixSymbols())
        {
            var file = SubscriberDirs
                .Select(dir => Path.Combine(dir, symbol + ".cs"))
                .FirstOrDefault(File.Exists);

            Assert.True(file is not null, $"{symbol}.Prefix is configured but {symbol}.cs does not exist.");
            Assert.Matches(@"public const string Prefix = ""[^""]+"";", File.ReadAllText(file!));
        }
    }

    /// <summary>
    /// The subject-ref convention each REGISTERED <c>OrderAbandonedWithoutAttempt</c> subscriber reads its
    /// events through — the <c>*OrderId</c> helper that owns the prefix. An unregistered handler subscribes
    /// to nothing and is not counted, however complete it looks in the folder.
    /// </summary>
    private static HashSet<string> SubjectConventionsOfRegisteredSubscribers()
    {
        var program = WithoutComments(File.ReadAllText(ProgramFile));
        var conventions = new HashSet<string>();

        foreach (var file in SubscriberDirs.SelectMany(dir => Directory.EnumerateFiles(dir, "*.cs")))
        {
            var source = WithoutComments(File.ReadAllText(file));

            // #4632 replaced the hand-typed string literal with typeof(X).FullName! for compile-time
            // safety; match the typeof(...) form instead of the quoted string.
            if (!source.Contains($@"EventType => typeof({UnattemptedEvent}).FullName!", StringComparison.Ordinal))
                continue;

            var handler = Regex.Match(source, @"class (\w+) :").Groups[1].Value;

            if (!Regex.IsMatch(program, @"AddScoped<IOutboxEventHandler, [\w.]*\." + handler + @">\(\)"))
                continue;

            var used = Regex.Matches(source, @"\b(\w+OrderId)\.").Select(m => m.Groups[1].Value).Distinct().ToList();

            Assert.True(
                used.Count == 1,
                $"{handler} reads {used.Count} subject conventions ({string.Join(", ", used)}); "
                + "this guard maps one subscriber to one prefix and cannot decide which belongs in the list.");

            conventions.Add(used[0]);
        }

        return conventions;
    }

    /// <summary>
    /// The prefixes handed to <c>AddPaymentsInfrastructure</c>, read as the <c>X.Prefix</c> symbols in that
    /// call's arguments. Comments are stripped first, because a commented-out prefix is not configured and
    /// a regex over raw text cannot tell the difference.
    /// </summary>
    private static HashSet<string> ConfiguredPrefixSymbols()
    {
        var program = WithoutComments(File.ReadAllText(ProgramFile));
        var call = Regex.Match(program, @"AddPaymentsInfrastructure\((.*?)\);", RegexOptions.Singleline);

        Assert.True(call.Success, "Program.cs no longer calls AddPaymentsInfrastructure — this guard reads nothing.");

        return [.. Regex.Matches(call.Groups[1].Value, @"\b(\w+)\.Prefix\b").Select(m => m.Groups[1].Value)];
    }

    private static string WithoutComments(string source)
    {
        var withoutBlocks = Regex.Replace(source, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        return string.Join('\n', withoutBlocks.Split('\n').Select(line =>
        {
            var comment = line.IndexOf("//", StringComparison.Ordinal);
            return comment < 0 ? line : line[..comment];
        }));
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FlowOS.sln")))
            directory = directory.Parent;

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
