// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture;

// DEC-414 — every slug comes from SlugDerivation. There were four derivations (a Cyrillic table twice, a ToSlug, and a Slugify that kept Cyrillic); a fifth is how a studio named in Ukrainian
// gets a different address from its teacher. Two shapes give one away: a Cyrillic→Latin table (a dictionary that maps 'ж' to a string), and a method that derives a slug from a name by its own hand.
public sealed class SlugDerivationGuardTests
{
    private const string TheOneDerivation = "SlugDerivation.cs";

    private static readonly Regex CyrillicTable = new(@"\[\s*'ж'\s*\]\s*=", RegexOptions.Compiled);

    // A method declared to answer a slug under one of the names the four old ones had.
    private static readonly Regex OwnDerivation = new(
        @"\bstatic\s+(?:string|string\?)\s+(?:Slugify|ToSlug|DeriveSlug|BuildSlug|MakeSlug)\s*\(", RegexOptions.Compiled);

    [Fact]
    public void NoFileButTheOneDerivation_HoldsACyrillicToLatinTable()
    {
        var offenders = SourceFiles().Where(f => !f.EndsWith(TheOneDerivation, StringComparison.Ordinal) && CyrillicTable.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();

        Assert.True(offenders.Count == 0, "A second transliteration table (DEC-414 allows one, SlugDerivation): " + string.Join(", ", offenders));
    }

    [Fact]
    public void NoMethodDerivesASlugByItsOwnHand()
    {
        var offenders = SourceFiles()
            .Select(f => (File: f, Text: File.ReadAllText(f)))
            .Where(x => OwnDerivation.IsMatch(x.Text))
            // A one-line forwarder to SlugDerivation is the sanctioned shape (AccountEndpoints.Slugify); anything else has its own body.
            .Where(x => OwnDerivation.Matches(x.Text).Any(m => !ForwardsToTheOneDerivation(x.Text, m.Index)))
            .Select(x => Path.GetFileName(x.File))
            .ToList();

        Assert.True(offenders.Count == 0, "A slug derived by a method's own body (DEC-414: call SlugDerivation.Derive): " + string.Join(", ", offenders));
    }

    // The control: the guard must be able to answer yes — the real derivation holds the table, so the first rule's pattern matches it.
    [Fact]
    public void TheControl_TheOneDerivationHoldsTheTable()
    {
        var text = File.ReadAllText(SourceFiles().Single(f => f.EndsWith(TheOneDerivation, StringComparison.Ordinal)));

        Assert.Matches(CyrillicTable, text);
    }

    private static bool ForwardsToTheOneDerivation(string text, int declarationIndex)
    {
        var end = text.IndexOf(';', declarationIndex);
        return end > 0 && text[declarationIndex..end].Contains("SlugDerivation.Derive", StringComparison.Ordinal) && !text[declarationIndex..end].Contains('{');
    }

    private static IEnumerable<string> SourceFiles()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        var sep = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(dir!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal));
    }
}
