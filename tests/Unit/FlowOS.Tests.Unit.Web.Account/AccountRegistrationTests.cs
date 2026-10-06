using System.Globalization;
using FlowOS.Web.Account;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class AccountRegistrationTests
{
    private static readonly IStringLocalizer<PublicResource> Localizer = BuildLocalizer();

    private static IStringLocalizer<PublicResource> BuildLocalizer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFlowOsLocalization();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<PublicResource>>();
    }

    [Theory]
    [InlineData("Jane Doe", "jane@example.com", "jane-doe")]
    [InlineData("  Jane   Doe  ", "jane@example.com", "jane-doe")]
    [InlineData("Café & Co!!", "x@example.com", "café-co")]
    public void BuildStudioSlug_Slugifies_Full_Name(string fullName, string email, string expected)
        => Assert.Equal(expected, AccountEndpoints.BuildStudioSlug(fullName, email));

    [Theory]
    [InlineData("", "jane.doe@example.com", "jane-doe")]
    [InlineData("   ", "owner@example.com", "owner")]
    public void BuildStudioSlug_Falls_Back_To_Email_Local_Part(string fullName, string email, string expected)
        => Assert.Equal(expected, AccountEndpoints.BuildStudioSlug(fullName, email));

    [Theory]
    [InlineData("", "")]
    [InlineData("   ", "  ")]
    [InlineData("!!!", "@@@")]
    public void BuildStudioSlug_Defaults_When_Nothing_Slugifiable(string fullName, string email)
        => Assert.Equal("studio", AccountEndpoints.BuildStudioSlug(fullName, email));

    // #4734 — BuildStudioName used to hardcode an English template ("{0}'s Studio" / "My Studio"), so a
    // studio provisioned while browsing in Ukrainian (the platform's DEFAULT culture — see
    // LocalizationExtensions) got its permanently-persisted Name written with an untranslated English
    // possessive suffix appended to a Ukrainian display name ("Синтез Йога's Studio", reported live via
    // a community screenshot). Localized via the current UI culture at provisioning time, since this
    // name is written once and there is no later render pass that could apply the right locale instead.
    [Theory]
    [InlineData("en", "Jane Doe", "Jane Doe's Studio")]
    [InlineData("en", "  Jane  ", "Jane's Studio")]
    [InlineData("uk", "Марта", "Простір «Марта»")]
    public void BuildStudioName_Derives_Studio_From_Full_Name(string culture, string fullName, string expected)
        => WithCulture(culture, () => Assert.Equal(expected, AccountEndpoints.BuildStudioName(fullName, Localizer)));

    [Theory]
    [InlineData("en", "", "My Studio")]
    [InlineData("en", "   ", "My Studio")]
    [InlineData("uk", "", "Мій простір")]
    [InlineData("uk", "   ", "Мій простір")]
    public void BuildStudioName_Defaults_When_Full_Name_Blank(string culture, string fullName, string expected)
        => WithCulture(culture, () => Assert.Equal(expected, AccountEndpoints.BuildStudioName(fullName, Localizer)));

    private static void WithCulture(string culture, Action assert)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            assert();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
