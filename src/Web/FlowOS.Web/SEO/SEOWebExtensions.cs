// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO;

/// <summary>The host-only registrations of the SEO area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class SEOWebExtensions
{
    public static IServiceCollection AddSEOWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #7545 (D52-X20) — the link cards: drawn on the first request, named by the hash of what they show, kept in the media store. The sources of the three page types are registered with their pages (ISocialCardSource).
        services.AddSingleton<FlowOS.Web.SEO.SocialCards.SocialCardService>();

        services.AddSingleton<FlowOS.Web.SEO.SocialCards.ISocialCardSource, FlowOS.Web.SEO.SocialCards.SpaceSocialCardSource>();

        services.AddSingleton<FlowOS.Web.SEO.SocialCards.ISocialCardSource, FlowOS.Web.SEO.SocialCards.InstructorSocialCardSource>();

        services.AddSingleton<FlowOS.Web.SEO.SocialCards.ISocialCardSource, FlowOS.Web.SEO.SocialCards.EventSocialCardSource>();

        // #10314 — who has a public class in the ±30-day window: the one read behind «may /p and /s be indexed».
        services.AddSingleton<FlowOS.Web.SEO.IPublicClassActivity, FlowOS.Web.SEO.PublicClassActivityReader>();

        services.Configure<FlowOS.Web.SEO.IndexNow.IndexNowOptions>(
            configuration.GetSection(FlowOS.Web.SEO.IndexNow.IndexNowOptions.SectionName));

        services.AddHttpClient<FlowOS.Web.SEO.IndexNow.IIndexNowSubmitter, FlowOS.Web.SEO.IndexNow.IndexNowSubmitter>(
            http => http.Timeout = TimeSpan.FromSeconds(10));

        services.AddScoped<FlowOS.Web.SEO.IndexNow.IndexNowSitemapAnnouncer>();

        return services;
    }
}
