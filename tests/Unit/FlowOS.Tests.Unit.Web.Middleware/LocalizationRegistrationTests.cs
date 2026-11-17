using System.Globalization;
using System.Security.Claims;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class LocalizationRegistrationTests
{
    [Fact]
    public void ConfigureRequestLocalization_SupportsEnAndUk_DefaultsToUk()
    {
        var options = new RequestLocalizationOptions();

        LocalizationExtensions.ConfigureRequestLocalization(options);

        Assert.Equal("uk", options.DefaultRequestCulture.Culture.Name);
        Assert.Equal(["en", "uk"], options.SupportedCultures!.Select(c => c.Name));
        Assert.Equal(["en", "uk"], options.SupportedUICultures!.Select(c => c.Name));
    }

    [Fact]
    public void ConfigureRequestLocalization_ProviderOrder_IsUserSettingThenCookie_NoAcceptLanguage()
    {
        var options = new RequestLocalizationOptions();

        LocalizationExtensions.ConfigureRequestLocalization(options);

        // Accept-Language is intentionally NOT a provider (#2909): an en-locale browser must not
        // override the uk default. English is opt-in via the switcher's cookie.
        // #7250 — the embed provider is first, and answers only under /embed (EmbedCultureTests).
        // DEC-412 item 3 — then the URL of a public page that has both languages, above the user setting and the cookie.
        Assert.Collection(options.RequestCultureProviders,
            p => Assert.IsType<FlowOS.Web.Embed.EmbedRequestCultureProvider>(p),
            p => Assert.IsType<PublicPathCultureProvider>(p),
            p => Assert.IsType<UserSettingRequestCultureProvider>(p),
            p => Assert.IsType<CookieRequestCultureProvider>(p));
        Assert.DoesNotContain(options.RequestCultureProviders, p => p is AcceptLanguageHeaderRequestCultureProvider);
    }

    [Theory]
    [InlineData("Common.Save", "en", "Save")]
    [InlineData("Common.Save", "uk", "Зберегти")]
    [InlineData("Common.Confirm", "en", "Confirm")]
    [InlineData("Common.Confirm", "uk", "Підтвердити")]
    public void SharedResource_ResolvesLocalizedText_PerCulture(string key, string culture, string expected)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        using var provider = services.BuildServiceProvider();
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();

        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var value = localizer[key];
            Assert.False(value.ResourceNotFound, $"missing resource for culture '{culture}'");
            Assert.Equal(expected, value.Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task UserSettingProvider_ReturnsSupportedClaimCulture()
    {
        var context = ContextWithCultureClaim("uk");

        var result = await new UserSettingRequestCultureProvider().DetermineProviderCultureResult(context);

        Assert.NotNull(result);
        Assert.Equal("uk", result!.Cultures[0].Value);
    }

    [Theory]
    [InlineData("fr")]   // unsupported culture must not pin the UI
    [InlineData("")]
    public async Task UserSettingProvider_IgnoresUnsupportedOrMissingClaim(string claim)
    {
        var context = ContextWithCultureClaim(claim);

        var result = await new UserSettingRequestCultureProvider().DetermineProviderCultureResult(context);

        Assert.Null(result);
    }

    private static DefaultHttpContext ContextWithCultureClaim(string culture)
    {
        var claims = string.IsNullOrEmpty(culture)
            ? []
            : new[] { new Claim(UserSettingRequestCultureProvider.CultureClaim, culture) };
        return new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "test")),
        };
    }
}
