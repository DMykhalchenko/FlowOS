using System.Globalization;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #8286 — the «Звідки» chip's text is looked up by `Feed.ClientsOrigin.<member>`, built at runtime from the enum. Nothing else ties a member to its two resource entries, and a missing key does not
// fail: IStringLocalizer hands the key back as the text, so a new member (D27-S4's import) would put «Feed.ClientsOrigin.Import» in a chip.
public sealed class ClientOriginChipResourceTests
{
    [Theory]
    [InlineData("en")]
    [InlineData("uk")]
    public void EveryOriginMember_HasAChipText_InEachLanguage(string culture)
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        var localizer = new StringLocalizer<PublicResource>(factory);
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);

            foreach (var origin in Enum.GetValues<ClientOrigin>())
            {
                var key = $"Feed.ClientsOrigin.{origin}";
                var text = localizer[key];
                Assert.False(text.ResourceNotFound, $"{key} has no entry for '{culture}'");
                Assert.NotEqual(key, text.Value);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
