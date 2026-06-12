using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Localization;

/// <summary>
/// Composition-root wiring for UI localization (epic #942): resource-backed <c>IStringLocalizer</c>
/// plus a <see cref="RequestLocalizationOptions"/> whose provider chain is
/// user setting → cookie → <c>Accept-Language</c> → default.
/// </summary>
internal static class LocalizationExtensions
{
    internal static IServiceCollection AddFlowOsLocalization(this IServiceCollection services)
    {
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.Configure<RequestLocalizationOptions>(ConfigureRequestLocalization);
        return services;
    }

    /// <summary>
    /// Pure configuration of the request-localization options — separated so it is unit-testable
    /// without a host. Cultures come from <see cref="SupportedCultures"/>; an unsupported resolved
    /// culture falls back to the default via <see cref="RequestLocalizationOptions.DefaultRequestCulture"/>.
    /// </summary>
    internal static void ConfigureRequestLocalization(RequestLocalizationOptions options)
    {
        var cultures = SupportedCultures.Codes.Select(c => new CultureInfo(c)).ToArray();

        options.DefaultRequestCulture = new RequestCulture(SupportedCultures.Default);
        options.SupportedCultures = cultures;
        options.SupportedUICultures = cultures;
        options.ApplyCurrentCultureToResponseHeaders = true;

        // Order is precedence. The user setting wins, then the cookie, then the browser's
        // Accept-Language, then DefaultRequestCulture. Query-string provider is intentionally omitted.
        options.RequestCultureProviders =
        [
            new UserSettingRequestCultureProvider(),
            new CookieRequestCultureProvider(),
            new AcceptLanguageHeaderRequestCultureProvider(),
        ];
    }

    /// <summary>Applies <see cref="RequestLocalizationOptions"/> from DI. Place after authentication so
    /// the user-setting provider can read the signed-in user's culture claim.</summary>
    internal static IApplicationBuilder UseFlowOsRequestLocalization(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<RequestLocalizationOptions>>().Value;
        return app.UseRequestLocalization(options);
    }
}
