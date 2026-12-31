// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Privacy;

/// <summary>The host-only registrations of the Privacy area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class PrivacyWebExtensions
{
    public static IServiceCollection AddPrivacyWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Privacy.IPrivacyRequestClient, FlowOS.Web.Privacy.PrivacyRequestClient>();
        services.AddScoped<FlowOS.Web.Privacy.IMyPrivacyClient, FlowOS.Web.Privacy.MyPrivacyClient>();

        // #3860 — the PlatformAdmin operator queue; separate from the self-service client above because every
        // read on it names other people.
        services.AddScoped<FlowOS.Web.Privacy.IPrivacyRequestAdminClient, FlowOS.Web.Privacy.PrivacyRequestAdminClient>();

        services.AddScoped<FlowOS.Web.Privacy.PrivacyRequestAdminAlerter>();

        // #4619 — the automated data-export path, choreographed over the outbox: assemble on request, hand the
        // link over, record delivery only when the transport accepted the message, and complete the privacy
        // request off that. Each hop is its own consumer because each is triggered by a different fact.
        //
        // The two delivery trackers subscribe to NotificationSent/NotificationFailed, which EVERY notification in
        // the platform raises — they read the notification back and return immediately unless it is the
        // export-ready one. That is the price of taking the transport's own verdict rather than an enqueue.
        services.AddScoped<FlowOS.Web.Privacy.IAccountProfileSource, FlowOS.Web.Privacy.IdentityAccountProfileSource>();

        services.AddScoped<FlowOS.Web.Privacy.DataExportPackageAssembler>();

        // Registered under its own concrete type as well (#4678): the sweep worker below resolves it directly
        // to reuse the same assembly attempt for a request the outbox never delivered to. A second scoped
        // instance per request is a stateless extra allocation, not a correctness issue — the handler carries
        // no state between calls.
        services.AddScoped<FlowOS.Web.Privacy.BeginDataExportPackageAssemblyHandler>();

        services.AddScoped<FlowOS.Web.Privacy.ErasePersonClientsHandler>();

        return services;
    }
}
