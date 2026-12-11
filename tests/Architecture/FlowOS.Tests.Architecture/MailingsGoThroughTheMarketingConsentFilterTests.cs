// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture;

// DEC-281 item 2 (D28-B2) — «checked before every mailing of the space». A mailing of a space's own news to its clients must hand its candidates to one filter, FilterMarketingRecipientsHandler:
// no type may decide who gets «Новини простору» by reading Client.MarketingConsent itself, and a sender named like a mailing must reference the filter. There is no such sender yet, and the filter was
// deleted with no caller (#11313, owner 11.12): the first mailing writes it back in MarketingConsentQueries.cs (consent given, not erased, not blocked) — this guard fails until it does.
public sealed class MailingsGoThroughTheMarketingConsentFilterTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void OnlyTheFilterTheBookingDoorsAndTheExportReadTheConsentOffAClient()
    {
        var allowed = new[]
        {
            "Client.cs", "MarketingConsentQueries.cs", "MarketingConsentCommands.cs", "CrmDbContext.cs", "ClientTests.cs", "ClientDto.cs",
        };
        var offenders = Sources("src")
            .Where(f => !allowed.Any(a => f.EndsWith("/" + a, StringComparison.Ordinal)) && !f.Contains("/Migrations/", StringComparison.Ordinal))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\.MarketingConsent\b"))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToList();

        Assert.True(offenders.Count == 0, "These read Client.MarketingConsent outside MarketingConsentQueries.cs — route the decision through FilterMarketingRecipientsHandler there (DEC-281):\n  " + string.Join("\n  ", offenders));
    }

    [Fact]
    public void AMailingSender_ReferencesTheFilter()
    {
        var senders = Sources("src")
            .Where(f => Path.GetFileName(f).Contains("Mailing", StringComparison.Ordinal) && !f.Contains("/Migrations/", StringComparison.Ordinal))
            .ToList();

        foreach (var sender in senders)
            Assert.Contains("FilterMarketingRecipientsHandler", File.ReadAllText(sender), StringComparison.Ordinal);
    }

    [Fact]
    public void TheGuardSeesTheFilter()
        => Assert.Contains(Sources("src"), f => f.EndsWith("/MarketingConsentQueries.cs", StringComparison.Ordinal));

    private static IEnumerable<string> Sources(string root) =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, root), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains("/obj/", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal));

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
