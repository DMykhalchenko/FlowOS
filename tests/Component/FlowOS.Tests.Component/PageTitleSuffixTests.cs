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
        // A trailing "— FlowOS" or "- FlowOS" outside the interpolation: both separators ship today.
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
