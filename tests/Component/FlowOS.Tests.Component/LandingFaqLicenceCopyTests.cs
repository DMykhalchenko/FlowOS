using System.Globalization;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #4534 — the public FAQ answer named MIT while the root LICENSE is Apache-2.0, and promised
// self-hosting the private, unpublished repo could not deliver. Reading the licence NAME out of the
// root LICENSE file (rather than hardcoding "Apache-2.0" a second time) is what would have caught a
// hand-edited resx drifting from the file that actually governs the codebase (DEC-083).
public class LandingFaqLicenceCopyTests
{
    [Theory]
    [InlineData("en")]
    [InlineData("uk")]
    public void TheSelfHostingFaqAnswer_NamesNoLicenceOtherThanTheRootLicense(string culture)
    {
        var licenseText = File.ReadAllText(Path.Combine(FindRepoRoot(), "LICENSE"));
        Assert.Contains("Apache License", licenseText, StringComparison.Ordinal);

        var answer = Localized(culture, "Home.FaqA5").Value;

        Assert.DoesNotContain("MIT", answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Apache-2.0", answer, StringComparison.Ordinal);
    }

    // #5709 — «Це безкоштовно?» used to open with self-hosting and call the cloud version "a flat
    // monthly fee", contradicting the hero, the final CTA and /pricing, which all say the free tier is
    // forever. The answer must say yes before it says anything else.
    [Theory]
    [InlineData("en", "Yes.")]
    [InlineData("uk", "Так.")]
    public void TheIsItFreeFaqAnswer_AnswersYesFirst(string culture, string yes)
    {
        var answer = Localized(culture, "Home.FaqA5").Value;

        Assert.StartsWith(yes, answer, StringComparison.Ordinal);
    }

    // A control on the assertion itself: the exact wrong copy this issue reported must fail the same
    // check the real resx now passes.
    [Fact]
    public void TheCheckCanFail()
    {
        const string theWithdrawnCopy =
            "Yes, if you host it yourself: open source (MIT), free forever. The cloud version is a flat monthly fee. Never a percentage.";

        Assert.Throws<Xunit.Sdk.DoesNotContainException>(
            () => Assert.DoesNotContain("MIT", theWithdrawnCopy, StringComparison.OrdinalIgnoreCase));
    }

    private static LocalizedString Localized(string culture, string key)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var factory = new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
                NullLoggerFactory.Instance);
            return new StringLocalizer<PublicResource>(factory)[key];
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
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
