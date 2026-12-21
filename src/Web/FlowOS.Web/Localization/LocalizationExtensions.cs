// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Localization;

/// <summary>
/// Composition-root wiring for UI localization (epic #942): resource-backed <c>IStringLocalizer</c>
/// plus a <see cref="RequestLocalizationOptions"/> whose provider chain is
/// user setting → cookie → default (Ukrainian). The browser <c>Accept-Language</c> header is
/// deliberately NOT a provider: this is a Ukrainian-market product where English is the opt-in
/// second language (#2909), so an unresolved visitor sees Ukrainian rather than whatever the
/// browser advertises. English is reachable in one tap via the switcher, which persists a cookie.
/// </summary>
internal static class LocalizationExtensions
{
    internal static IServiceCollection AddFlowOsLocalization(this IServiceCollection services)
    {
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.Configure<RequestLocalizationOptions>(ConfigureRequestLocalization);
        services.AddHttpContextAccessor();
        services.AddScoped<FlowOS.Web.Shell.ICultureSource, WebCultureSource>();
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

        // Order is precedence. The signed-in user's culture claim wins, then the cookie the switcher
        // sets, then DefaultRequestCulture (Ukrainian). The Accept-Language and query-string providers
        // are intentionally omitted: an en-locale browser must not silently override the uk default —
        // English is a deliberate opt-in via the switcher (#2909), not a browser-header side effect.
        // #7250 — first, and silent outside /embed: a framed page has no cookie and no signed-in user, so
        // its language is the frame URL's own `lang` (ADR-0024 §6). It is not the general query-string
        // provider the paragraph above keeps out — it answers on one path prefix only.
        options.RequestCultureProviders =
        [
            new FlowOS.Web.Embed.EmbedRequestCultureProvider(),
            // DEC-412 item 3: the URL of a public page that has both languages decides, above the user setting and the cookie.
            new PublicPathCultureProvider(),
            new UserSettingRequestCultureProvider(),
            new CookieRequestCultureProvider(),
        ];
    }

    /// <summary>Applies <see cref="RequestLocalizationOptions"/> from DI. Called twice in Program.cs
    /// (#4380): once, scoped to the public-surface route prefixes, before any middleware that can
    /// short-circuit those requests (where only the cookie provider can apply — no user is authenticated
    /// yet), and once unscoped after authentication so the user-setting provider can read the signed-in
    /// user's culture claim for every request that reaches it. Takes <see cref="IApplicationBuilder"/>
    /// rather than <see cref="WebApplication"/> so it can be called on a <c>UseWhen</c> branch too.</summary>
    internal static IApplicationBuilder UseFlowOsRequestLocalization(this IApplicationBuilder app)
    {
        var options = app.ApplicationServices.GetRequiredService<IOptions<RequestLocalizationOptions>>().Value;
        return app.UseRequestLocalization(options);
    }
}
