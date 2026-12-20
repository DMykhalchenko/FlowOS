using System.Globalization;
using System.Resources;
using FlowOS.Web.Platform;
using Xunit;

namespace FlowOS.Tests.Component;

// #8401. The two platform legal pages read the document names through AdminResource, but «Public Offer» and
// «Refund Policy» lived only in PublicResource, so the list headed two groups with the raw key. A page that
// looks up a name the wrong resource holds renders the key, and under `en` that is easy to miss.
public sealed class LegalKindNamesLocalizationTests
{
    private static readonly ResourceManager Admin = new(
        "FlowOS.Web.Resources.Localization.AdminResource", typeof(FlowOS.Web.Localization.AdminResource).Assembly);

    [Theory]
    [InlineData("Legal.KindPrivacyPolicy", "en")]
    [InlineData("Legal.KindTermsOfService", "en")]
    [InlineData("Legal.KindPublicOffer", "en")]
    [InlineData("Legal.KindRefundPolicy", "en")]
    [InlineData("Legal.KindPrivacyPolicy", "uk")]
    [InlineData("Legal.KindTermsOfService", "uk")]
    [InlineData("Legal.KindPublicOffer", "uk")]
    [InlineData("Legal.KindRefundPolicy", "uk")]
    public void EveryDocumentKindTheLegalPagesNameIsInAdminResource(string key, string culture)
    {
        var name = Admin.GetString(key, CultureInfo.GetCultureInfo(culture));

        Assert.False(string.IsNullOrWhiteSpace(name));
        Assert.NotEqual(key, name);
    }

    [Fact]
    public void TheUkrainianNamesAreTheDocumentNames()
    {
        var uk = CultureInfo.GetCultureInfo("uk");

        Assert.Equal("Публічна оферта", Admin.GetString("Legal.KindPublicOffer", uk));
        Assert.Equal("Політика повернення коштів", Admin.GetString("Legal.KindRefundPolicy", uk));
    }
}
