// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-336 items 1–2 (D42-C2, #7621): the message catalogue is ONE source — a letter's key, its text in uk and en, and whether it is mandatory — and
// this is the join that keeps it one. The classification lives in NotificationTaxonomy; the texts in the Email.<key>.* resources. A letter with
// no classification would fall to the Operational default, which a person may switch off: a billing or privacy letter that can be muted.
public sealed partial class MessageCatalogueTests
{
    private static readonly string Localization = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization");

    [GeneratedRegex("<data name=\"(Email\\.[^\"]+)\"[^>]*>\\s*<value>(.*?)</value>", RegexOptions.Singleline)]
    private static partial Regex EmailEntry();

    private static IReadOnlyDictionary<string, string> Entries(string file) =>
        EmailEntry().Matches(File.ReadAllText(Path.Combine(Localization, file)))
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal);

    // A letter is a template key with a subject: Email.<key>.Subject. The rest of Email.* are the shared pieces (mood, call to action, facts, footer).
    private static IReadOnlyList<string> Letters() =>
        [.. Entries("SharedResource.resx").Keys
            .Where(k => k.EndsWith(".Subject", StringComparison.Ordinal))
            .Select(k => k["Email.".Length..^".Subject".Length])
            .Order(StringComparer.Ordinal)];

    [Fact]
    public void EveryEmailKey_HasATextInUkrainianAndInEnglish_AndNoneIsEmpty()
    {
        var en = Entries("SharedResource.resx");
        var uk = Entries("SharedResource.uk.resx");

        Assert.Empty(en.Keys.Except(uk.Keys));
        Assert.Empty(uk.Keys.Except(en.Keys));
        Assert.Empty(en.Where(e => string.IsNullOrWhiteSpace(e.Value)).Select(e => "en " + e.Key));
        Assert.Empty(uk.Where(e => string.IsNullOrWhiteSpace(e.Value)).Select(e => "uk " + e.Key));
    }

    [Fact]
    public void EveryLetter_HasAClassification_NotTheOperationalDefault()
    {
        var unclassified = Letters().Where(k => !NotificationTaxonomy.IsRegistered(k)).ToList();

        Assert.True(
            unclassified.Count == 0,
            "These letters have no entry in NotificationTaxonomy, so they fall to the Operational default that a person can switch off — "
            + "classify each as Transactional (mandatory) or Operational:\n  " + string.Join("\n  ", unclassified));
    }

    [Fact]
    public void TheCatalogue_IsNotEmpty_SoTheScansAboveCannotPassVacuously()
    {
        Assert.True(Letters().Count >= 50, $"found {Letters().Count} letters");
        Assert.True(NotificationTaxonomy.RegisteredKeys.Count >= 30);
        Assert.Contains("booking.confirmed", Letters());
    }

    private static string FindRepoRoot()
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
