using System.Globalization;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #4534, #5709, #11809 — the FAQ answer «Is it free?» agrees with /pricing: free for students, free with limits for teachers and
// spaces, Pro lifts the limits and opens online payment. It names no licence (D35-Q4: nothing about open source) and promises nothing
// «forever».
public class LandingFaqLicenceCopyTests
{
    [Theory]
    [InlineData("en", "free", "Pro")]
    [InlineData("uk", "безкоштовно", "Pro")]
    public void TheIsItFreeFaqAnswer_NamesTheFreeTierAndPro_AndNoLicence(string culture, string free, string pro)
    {
        var answer = Localized(culture, "Home.FaqA5").Value;

        Assert.Contains(free, answer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(pro, answer, StringComparison.Ordinal);
        Assert.DoesNotContain("Apache", answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("MIT", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("licen", answer, StringComparison.OrdinalIgnoreCase);
    }

    // A control on the assertion itself: the withdrawn copy must fail the same check the real resx passes.
    [Fact]
    public void TheCheckCanFail()
    {
        const string theWithdrawnCopy =
            "Yes, if you host it yourself: open source (MIT), free forever. The cloud version is a flat monthly fee. Never a percentage.";

        Assert.Throws<Xunit.Sdk.DoesNotContainException>(
            () => Assert.DoesNotContain("MIT", theWithdrawnCopy, StringComparison.Ordinal));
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
}
