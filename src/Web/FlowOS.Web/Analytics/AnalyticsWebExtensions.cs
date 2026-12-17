// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Analytics;

/// <summary>The host-only registrations of the Analytics area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class AnalyticsWebExtensions
{
    public static IServiceCollection AddAnalyticsWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #5628 — IndexNow. Inert unless Seo:IndexNow:Key is a well-formed key: the options bind either way, the
        // key endpoint is not mapped without one, and the submitter returns before any HTTP call. The two
        // handlers are registered unconditionally so that turning the key on is a configuration change and not a
        // deployment shape change — a handler that exists and does nothing is cheaper to reason about than a
        // registration that silently differs between stands.
        // #11962 — conversions counted from the server for visitors who consented (GA4 Measurement Protocol). Inert without
        // Analytics:Ga4:MeasurementId and the ApiSecret from the stand's secret store: TryCount answers false and the browser markers count.
        services.Configure<FlowOS.Web.Analytics.Ga4Options>(configuration.GetSection(FlowOS.Web.Analytics.Ga4Options.SectionName));

        // Sent on the shared IDeferredWork queue (#5249), never in the request.
        services.AddSingleton<FlowOS.Web.Analytics.IServerConversions, FlowOS.Web.Analytics.ServerConversions>();

        services.AddSingleton<FlowOS.Web.Analytics.Ga4ConversionSender>();

        services.AddHttpClient(FlowOS.Web.Analytics.Ga4ConversionSender.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(10));

        // #12756 — a subscription checkout's consented analytics visitor, captured at circuit open, and the purchase it becomes once paid.
        services.AddScoped<FlowOS.Web.Analytics.CheckoutConversionVisitor>();

        return services;
    }
}
