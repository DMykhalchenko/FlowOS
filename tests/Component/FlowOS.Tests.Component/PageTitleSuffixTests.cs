// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #4495 — /practitioner/settings rendered «Налаштування акаунту — FlowOS — FlowOS»: the product suffix
// was in the RESOURCE and appended again in the markup. Both locales, and the same resource is what
// /me/settings renders too, so the defect was on two pages while the report named one.
//
// This guards the CLASS rather than the row. The pair is invisible from either side alone — a resx value
// reads fine on its own, and `@Localizer["X.PageTitle"] — FlowOS` reads fine on its own — so the only
// place the duplication exists is in the join, which no reviewer sees in one file. It is also a defect
// that cannot fail a build, cannot fail a render, and looks like nothing in a screenshot at the width a
// browser tab truncates to.
//
// Scoped deliberately to keys the MARKUP already appends a suffix to: a page that appends nothing may
// legitimately carry the product name in its resource (several do), and asserting over every PageTitle
// key would fail on those for being correct.
public sealed class PageTitleSuffixTests
{
    private const string ProductName = "FlowOS";

    // page-canon §1: one separator for the whole product, and it is the em dash.
    private const string CanonicalSuffix = " \u2014 " + ProductName;

    [Fact]
    public void NoPageTitleResource_CarriesTheProductName_WhenTheMarkupAlreadyAppendsIt()
    {
        var root = FindRepoRoot();
        var web = Path.Combine(root, "src", "Web");

        var appended = KeysWhoseMarkupAppendsTheProductName(web);
        Assert.NotEmpty(appended);

        var offenders = new List<string>();
        foreach (var resx in Directory.EnumerateFiles(web, "*.resx", SearchOption.AllDirectories))
        {
            foreach (var data in XDocument.Load(resx).Root!.Elements("data"))
            {
                var key = data.Attribute("name")?.Value;
                var value = data.Element("value")?.Value;

                if (key is null || value is null || !appended.Contains(key))
                    continue;

                if (value.Contains(ProductName, StringComparison.Ordinal))
                    offenders.Add($"{Path.GetFileName(resx)} :: {key} = \"{value}\"");
            }
        }

        Assert.True(offenders.Count == 0,
            "A <PageTitle> appends \"" + ProductName + "\" to these keys, so the resource must not carry it "
            + "too — the tab would read it twice:" + Environment.NewLine
            + string.Join(Environment.NewLine, offenders));
    }

    // The scan above reads .resx files off DISK, which proves the SOURCE is right and nothing more. This
    // one resolves the key through the real compiled resource set the app itself uses, so the satellite
    // assembly is what is asserted — the one place the rendered tab title actually comes from.
    [Theory]
    [InlineData("uk", "Налаштування акаунту")]
    [InlineData("en", "Account Settings")]
    public void TheSettingsTitle_ResolvesToTheBareName_InBothLocales(string culture, string expected)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var value = Localizer()["Settings.PageTitle"].Value;

            Assert.Equal(expected, value);
            Assert.DoesNotContain(ProductName, value, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }


    // #4568 — the SAME join, one habit further out. #4495 asked whether the product name appears twice;
    // this asks which character puts it there. Measured 2026-08-27: 19 pages rendered "<title> - FlowOS"
    // and 25 "<title> — FlowOS", so the tab punctuation changed under a visitor moving between two
    // screens, and it was not the admin/public split it looks like — CreateHallPage took the hyphen while
    // PractitionerSchedulePage took the em dash, both Practitioner surfaces. There was no rule being
    // followed, only two habits, which is exactly what a guard is for: page 45 cannot reintroduce the
    // other one by copying the wrong neighbour. The em dash is canon (page-canon §1, "Browser tab title").
    [Fact]
    public void EveryPageTitle_SeparatesTheProductName_WithTheEmDash()
    {
        var web = Path.Combine(FindRepoRoot(), "src", "Web");
        var offenders = new List<string>();
        var inspected = 0;
        var joinedProductName = new Regex(@"[\p{Pd}]\s*" + ProductName + @"\s*$");

        foreach (var razor in Directory.EnumerateFiles(web, "*.razor", SearchOption.AllDirectories))
        {
            foreach (Match block in Regex.Matches(
                File.ReadAllText(razor), "<PageTitle>(.*?)</PageTitle>", RegexOptions.Singleline))
            {
                var inner = block.Groups[1].Value.Trim();
                if (!joinedProductName.IsMatch(inner))
                    continue;

                inspected++;
                if (!inner.EndsWith(CanonicalSuffix, StringComparison.Ordinal))
                    offenders.Add($"{Path.GetFileName(razor)} :: {inner}");
            }
        }

        // A scan that matched nothing would pass this test for the wrong reason — the same silent-zero
        // shape a filter that matches no test has (AGENTS.md → Evidence). 44 titles join the product name
        // today, and the floor sits at half of that on purpose: a control tight against the current count
        // fires on somebody legitimately dropping a suffix and blames the scan for their own edit.
        Assert.True(inspected >= 20, $"Only {inspected} <PageTitle> blocks joined \"{ProductName}\" — "
            + "the scan is looking at the wrong tree or the regex stopped matching, so a green here proves nothing.");
        Assert.True(offenders.Count == 0,
            "A <PageTitle> must separate \"" + ProductName + "\" with an em dash, never a hyphen "
            + "— page-canon §1:" + Environment.NewLine
            + string.Join(Environment.NewLine, offenders));
    }

    // The markup half above cannot see the other place a tab title is assembled: several pages build the
    // suffix inside the RESOURCE instead (Booking.PageTitleDefault, PractitionerPublic.PageTitleSuffix,
    // StudioClasses.NotFoundPageTitle...). Guarding only the markup would leave the hyphen a legal habit
    // one indirection away — the same blind spot that let two separators coexist in the first place.
    //
    // It matches a SEPARATOR before the product name, never the product name alone. The first draft asked
    // only whether a value ended in "FlowOS" and failed on nine innocent strings — "Відкрити у FlowOS",
    // "Тарифи FlowOS", "Open in FlowOS" — which are prose that happens to end on the brand, not a title
    // join. A guard that fires on correct copy is a guard someone deletes.
    [Fact]
    public void NoResourceValue_EndsWithAHyphenatedProductName()
    {
        var web = Path.Combine(FindRepoRoot(), "src", "Web");
        var offenders = new List<string>();
        var inspected = 0;
        var joinedProductName = new Regex(@"([\p{Pd}])\s*" + ProductName + @"\s*$");

        foreach (var resx in Directory.EnumerateFiles(web, "*.resx", SearchOption.AllDirectories))
        {
            foreach (var data in XDocument.Load(resx).Root!.Elements("data"))
            {
                var key = data.Attribute("name")?.Value;
                var value = data.Element("value")?.Value;

                if (key is null || value is null || !joinedProductName.IsMatch(value))
                    continue;

                inspected++;
                if (!value.EndsWith(CanonicalSuffix, StringComparison.Ordinal))
                    offenders.Add($"{Path.GetFileName(resx)} :: {key} = \"{value}\"");
            }
        }

        Assert.True(inspected >= 5, $"Only {inspected} resource values joined a separator to \"{ProductName}\" — "
            + "the .resx scan found nothing to check, which is not the same as finding nothing wrong.");
        Assert.True(offenders.Count == 0,
            "A resource that ends in the product name must separate it with an em dash — page-canon §1:"
            + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    // The REAL resource set, same shape AchievementsFeedSourceTests uses — a stub dictionary would agree
    // with whatever the test asked for and prove nothing about what ships.
    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private static HashSet<string> KeysWhoseMarkupAppendsTheProductName(string webRoot)
    {
        // A trailing dash + "FlowOS" outside the interpolation. Deliberately a SUPERSET of what canon
        // allows: #4568 made the em dash the only legal separator, but this helper feeds the DUPLICATION
        // check, and a page that reintroduced the hyphen must still be caught doubling the product name
        // rather than slipping past on a separator this scan refused to recognise.
        var appendsSuffix = new Regex(@"(—|-)\s*" + ProductName + @"\s*$");
        var localizerKey = new Regex(@"\[""([^""]+)""\]");
        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var razor in Directory.EnumerateFiles(webRoot, "*.razor", SearchOption.AllDirectories))
        {
            var markup = File.ReadAllText(razor);
            foreach (Match block in Regex.Matches(markup, "<PageTitle>(.*?)</PageTitle>", RegexOptions.Singleline))
            {
                var inner = block.Groups[1].Value.Trim();
                if (!appendsSuffix.IsMatch(inner))
                    continue;

                foreach (Match key in localizerKey.Matches(inner))
                    keys.Add(key.Groups[1].Value);
            }
        }

        return keys;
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
