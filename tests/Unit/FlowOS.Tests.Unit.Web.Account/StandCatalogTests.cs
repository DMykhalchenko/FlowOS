// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// FlowOS#11048, layer 1 — the catalogue of stand states holds only if nothing escapes it: every scenario that can seed is placed in exactly one state (or named cross-cutting with its reason),
// every state's scenarios are real, no two states claim the same space or account, and a state is either backed by data or says which layer builds it.
public sealed partial class StandCatalogTests
{
    private static readonly string[] Profiles = ["demo", "dev-rich", "multi-tenant", "reference", "mockups"];

    private static IReadOnlyList<string> AllScenarioNames() =>
        typeof(ISeedScenario).Assembly.GetTypes()
            .Where(t => typeof(ISeedScenario).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false })
            .Select(t => ((ISeedScenario)Activator.CreateInstance(t, nonPublic: true)!).Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    private static IEnumerable<string> ScenariosOfAnyProfile() => Profiles.SelectMany(SeedProfile.ScenariosFor).Distinct();

    [Fact]
    public void EveryScenarioThatCanSeed_IsPlacedInExactlyOneState_OrNamedCrossCutting()
    {
        var scenarios = AllScenarioNames();
        Assert.True(scenarios.Count >= 30, $"the reflection found only {scenarios.Count} scenarios, so this guard would pass over nothing");

        var unplaced = scenarios.Where(n => StandCatalog.StateOf(n) is null && !StandCatalog.CrossCutting.ContainsKey(n)).ToList();
        Assert.True(unplaced.Count == 0, "scenarios in no state: " + string.Join(", ", unplaced));

        var twice = scenarios.Where(n => StandCatalog.All.Count(s => s.Scenarios.Contains(n)) > 1 || (StandCatalog.StateOf(n) is not null && StandCatalog.CrossCutting.ContainsKey(n))).ToList();
        Assert.True(twice.Count == 0, "scenarios placed more than once: " + string.Join(", ", twice));
    }

    [Fact]
    public void EveryNameTheCatalogueUses_IsARealScenario()
    {
        var real = AllScenarioNames().ToHashSet();
        var unknown = StandCatalog.All.SelectMany(s => s.Scenarios).Concat(StandCatalog.CrossCutting.Keys).Where(n => !real.Contains(n)).ToList();

        Assert.True(unknown.Count == 0, "the catalogue names scenarios that do not exist: " + string.Join(", ", unknown));
    }

    [Fact]
    public void StateNames_AreUnique_KebabCase_AndStartWithTheirRole()
    {
        Assert.Equal(StandCatalog.All.Count, StandCatalog.All.Select(s => s.Name).Distinct().Count());
        foreach (var state in StandCatalog.All)
        {
            Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)+$", state.Name);
            Assert.StartsWith(state.Role.ToString().ToLowerInvariant() + "-", state.Name, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(state.Summary), state.Name);
        }
    }

    // «Declared» and «available» are two different words: a state either lists the scenarios that provide it or says which layer of the issue builds it, never neither and never both.
    [Fact]
    public void AStateHasDataOrNamesTheLayerThatBuildsIt_NeverNeitherAndNeverBoth()
    {
        foreach (var state in StandCatalog.All)
        {
            Assert.True(state.HasData ^ state.PendingLayer is not null, state.Name);
            if (state.PendingLayer is not null)
            {
                Assert.Empty(state.Spaces);
                Assert.Empty(state.Accounts);
                Assert.Equal(2, state.PendingLayer);
            }
        }

        Assert.Contains(StandCatalog.All, s => s.Name == "host-first-day" && s.HasData);
        Assert.Equal(0, StandCatalog.All.Count(s => s.PendingLayer is not null));   // D4a: every declared state has its data
    }

    [Fact]
    public void NoTwoStatesClaimTheSameSpaceOrAccount()
    {
        var spaces = StandCatalog.All.SelectMany(s => s.Spaces.Select(x => (x, s.Name))).GroupBy(t => t.x).Where(g => g.Count() > 1).ToList();
        var accounts = StandCatalog.All.SelectMany(s => s.Accounts.Select(x => (x, s.Name))).GroupBy(t => t.x).Where(g => g.Count() > 1).ToList();

        Assert.True(spaces.Count == 0, "spaces claimed twice: " + string.Join("; ", spaces.Select(g => $"{g.Key} in {string.Join(" and ", g.Select(t => t.Name))}")));
        Assert.True(accounts.Count == 0, "accounts claimed twice: " + string.Join("; ", accounts.Select(g => $"{g.Key} in {string.Join(" and ", g.Select(t => t.Name))}")));
    }

    [Fact]
    public void SpacesAreSlugs_AndAccountsAreAddresses()
    {
        foreach (var state in StandCatalog.All)
        {
            foreach (var space in state.Spaces)
                Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", space);
            foreach (var account in state.Accounts)
                Assert.Matches(@"^[a-z0-9._+-]+@[a-z0-9.-]+\.[a-z]{2,}$", account);
            foreach (var domain in state.AccountDomains)
                Assert.Matches(@"^[a-z0-9.-]+\.[a-z]{2,}$", domain);
        }
    }

    // A profile selects scenarios by name; a scenario a profile selects but the catalogue does not place would seed data no state describes.
    [Fact]
    public void EveryScenarioAProfileSelects_IsInTheCatalogue()
    {
        var outside = ScenariosOfAnyProfile().Where(n => StandCatalog.StateOf(n) is null && !StandCatalog.CrossCutting.ContainsKey(n)).ToList();

        Assert.True(outside.Count == 0, "profile scenarios outside the catalogue: " + string.Join(", ", outside));
    }

    // The opposite direction, with an explicit exception: a state's scenario that no profile selects is never run by a boot. The exception list is held to be true, so a scenario that later joins
    // a profile makes the list stale and fails here instead of lingering.
    [Fact]
    public void EveryStateScenario_IsInSomeProfile_ExceptTheNamedOnes_AndTheNamedOnesAreInNone()
    {
        var inProfile = ScenariosOfAnyProfile().ToHashSet();
        var unreachable = StandCatalog.All.SelectMany(s => s.Scenarios).Where(n => !inProfile.Contains(n)).ToHashSet();

        Assert.True(unreachable.SetEquals(StandCatalog.InNoProfile), "state scenarios in no profile: " + string.Join(", ", unreachable) + " — the named exceptions are: " + string.Join(", ", StandCatalog.InNoProfile));
    }

    // D3 — a state's dates are relative to today. A literal year in a constructor is a date that was true on the day it was written; the clock itself is held by the wall-clock guard (TIME-003).
    [Fact]
    public void NoScenarioBuildsADateFromALiteralYear()
    {
        var folder = Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "Seeding");
        var offenders = Directory.EnumerateFiles(folder, "*.cs", SearchOption.TopDirectoryOnly)
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (File: Path.GetFileName(f), Line: i + 1, Text: line)))
            .Where(t => !t.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && LiteralDate().IsMatch(t.Text))
            .ToList();

        Assert.True(offenders.Count == 0, "literal dates in scenarios: " + string.Join("; ", offenders.Select(o => $"{o.File}:{o.Line}")));
    }

    // FlowOS#11048 layer 2 — an archive takes only what the catalogue declares, so an account a scenario creates and the catalogue does not name would survive a reset and make the fresh
    // generation collide with it. Every e-mail written as a literal in a scenario must therefore be a declared account of some state, or sit on a declared account domain.
    [Fact]
    public void EveryEmailAScenarioWritesAsALiteral_IsOwnedByAState()
    {
        var folder = Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "Seeding");
        var declared = StandCatalog.All.SelectMany(s => s.Accounts).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var domains = StandCatalog.All.SelectMany(s => s.AccountDomains).ToList();
        // Names a state keeps by configuration or that no scenario creates an account for: the reference studio's founder is a config value, and a unit test of one scenario's helper writes fixtures.
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folder, "*Scenario.cs", SearchOption.TopDirectoryOnly))
        {
            var text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match m in EmailLiteral().Matches(text))
            {
                var email = m.Groups[1].Value;
                if (!declared.Contains(email) && !StandCatalog.ContactsNotAccounts.Contains(email)
                    && !StandCatalog.AccountsAResetKeeps.Contains(email) && !domains.Any(d => email.EndsWith("@" + d, StringComparison.OrdinalIgnoreCase)))
                    offenders.Add($"{Path.GetFileName(file)}: {email}");
            }
        }

        // The list of non-accounts is held to be true as well: an address that is also a declared account, or that no scenario writes any more, is a stale entry.
        var written = Directory.EnumerateFiles(folder, "*Scenario.cs", SearchOption.TopDirectoryOnly).Select(File.ReadAllText).ToList();
        foreach (var contact in StandCatalog.ContactsNotAccounts)
        {
            Assert.DoesNotContain(contact, declared);
            Assert.True(written.Any(t => t.Contains("\"" + contact + "\"", StringComparison.OrdinalIgnoreCase)), $"{contact} is listed as a non-account but no scenario writes it");
        }

        foreach (var kept in StandCatalog.AccountsAResetKeeps)
        {
            Assert.DoesNotContain(kept, declared);
            Assert.True(written.Any(t => t.Contains("\"" + kept + "\"", StringComparison.OrdinalIgnoreCase)), $"{kept} is listed as kept by a reset but no scenario writes it");
        }

        Assert.True(offenders.Count == 0, "e-mails written in scenarios that no state owns: " + string.Join("; ", offenders.Distinct()));
    }

    [GeneratedRegex("\"([a-z0-9._+-]+@[a-z0-9-]+(?:\\.[a-z0-9-]+)+)\"")]
    private static partial Regex EmailLiteral();

    [GeneratedRegex(@"new\s+(DateTime|DateTimeOffset|DateOnly)\s*\(\s*(19|20)\d\d\b|(DateTime|DateTimeOffset|DateOnly)\.Parse(Exact)?\(")]
    private static partial Regex LiteralDate();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".git")) && !File.Exists(Path.Combine(dir.FullName, ".git")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("the repository root was not found from " + AppContext.BaseDirectory);
    }
}
