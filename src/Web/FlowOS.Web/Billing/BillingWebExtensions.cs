// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Billing;

/// <summary>The host-only registrations of the Billing area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class BillingWebExtensions
{
    public static IServiceCollection AddBillingWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Billing.IProCardMissingRowClient, FlowOS.Web.Billing.ProCardMissingRowClient>();

        // #3221 (3184a) — the subject's own «Підписка» read (platform subscription). Scope-isolated (ADR-0014): the
        // settings body shares the circuit's PlatformDbContext with its sibling bodies + the shell's gate query.
        services.AddScoped<FlowOS.Web.Billing.ISubscriptionBillingClient, FlowOS.Web.Billing.SubscriptionBillingClient>();

        // #5363 — the subject's own «Документи до підпису» section on the same body: the only caller of
        // StartSigningSessionCommand/SubmitSignedArtifactCommand. Scope-isolated for the same #2453 reason.
        services.AddScoped<FlowOS.Web.Billing.ISigningClient, FlowOS.Web.Billing.SigningClient>();

        // #4890 — the acceptance snapshot a purchase records. Registered HERE, not in PlatformInfrastructure,
        // because it is the only place ContentHub (publisher) and Platform (subscription) are both visible.
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.IAcceptedTermsResolver,
            FlowOS.Web.Billing.AcceptedTermsResolver>();

        // #6035 — the licence-contract text a signing request pins, for the same ContentHub/Platform-visibility
        // reason as IAcceptedTermsResolver immediately above.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.ILicenceContractTextResolver,
            FlowOS.Web.Billing.LicenceContractTextResolver>();

        // #4571 — the PlatformAdmin subscription ledger + comp surface. Same split again: the subject's own
        // read of its subscription is ISubscriptionBillingClient, and only this one may grant a discount.
        services.AddScoped<FlowOS.Web.Billing.ISubscriptionAdminClient, FlowOS.Web.Billing.SubscriptionAdminClient>();

        services.AddScoped<FlowOS.Web.Billing.ProCardMissingReminderSweeper>();

        return services;
    }
}
