// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Payments.Application.Audit;
using FlowOS.Modules.Payments.Infrastructure.Analytics;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Registry;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Infrastructure.LiqPay;
using FlowOS.Modules.Payments.Infrastructure.Registry;
using FlowOS.Modules.Payments.Infrastructure.Monobank;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Payments.Infrastructure;

public static class PaymentsInfrastructureExtensions
{
    // #3991 — `announcedSubjectPrefixes` is a REQUIRED parameter, not an optional one with a sensible
    // default: the subject kinds anyone listens for are knowledge this module may not hold (ADR-0004), and
    // any default it could pick would be either the platform-wide sweep this scoping exists to end or an
    // empty list that silently sweeps nothing. A compile error is the only version of this the next caller
    // cannot miss.
    public static IServiceCollection AddPaymentsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IReadOnlyList<string> announcedSubjectPrefixes)
    {
        // Constructed eagerly, so a missing or blank prefix list fails at STARTUP rather than at the first
        // sweep tick fifteen minutes later, into a log nobody is reading.
        services.AddSingleton(new UnattemptedOrderSweepOptions(announcedSubjectPrefixes));

        var connectionString = configuration.GetConnectionString("Payments")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Payments' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<PaymentsDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddSingleton<ILiqPaySignatureService, LiqPaySignatureService>();

        // #2874 — the payment provider registry (mirrors Integrations): the enabled-provider list lives here,
        // config-shaped, instead of a hardcoded array in PaymentsSettingsBody. Singleton like Integrations'.
        services.AddSingleton<IPaymentFeatureFlags, StaticPaymentFeatureFlags>();
        services.AddSingleton<IPaymentProviderRegistry, PaymentProviderRegistry>();

        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IPaymentOrderSubjectLookup, PaymentOrderSubjectLookup>();
        services.AddScoped<OrderProvisioner>();
        // D52-X66 / DEC-433 (#12216) — the online-payment limit; needs IPlanQuotaQuery (Platform), IReleaseFlagGate and IPaymentsTimeZone (Web).
        services.AddScoped<FlowOS.Modules.Payments.Application.Quotas.OnlinePaymentQuota>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Entitlements.INewPrepayClassGate, FlowOS.Modules.Payments.Application.Quotas.NewPrepayClassGate>();
        services.AddScoped<GenerateLiqPayCheckoutHandler>();
        services.AddScoped<GenerateOnlineCheckoutHandler>();
        // #10937 B11 — a LiqPay `sandbox` status settles a payment only where the environment says so (Payments:LiqPay:AllowSandboxSuccess; off by default, never on in production).
        services.AddSingleton(new LiqPayCallbackPolicy(configuration.GetValue<bool>("Payments:LiqPay:AllowSandboxSuccess")));
        services.AddScoped<ProcessLiqPayCallbackHandler>();
        services.AddScoped<GetTenantPaymentsQueryHandler>();
        services.AddScoped<GetTenantPaymentsInWindowQueryHandler>();
        services.AddScoped<GetTenantReceivedInWindowQueryHandler>();
        services.AddScoped<GetPayeeReceivedInWindowQueryHandler>();
        // #3478 — what the studio is OWED in the same window, derived from each order's settlements.
        services.AddScoped<GetOutstandingOrdersInWindowQueryHandler>();
        services.AddScoped<GetOverSettledOrdersQueryHandler>();
        // #6293 — the Teacher facet's payee-scoped twins of the three tenant-scoped handlers above.
        services.AddScoped<GetPayeePaymentsInWindowQueryHandler>();
        services.AddScoped<GetPersonPaymentsQueryHandler>();
        services.AddScoped<GetOutstandingOrdersByPayeeInWindowQueryHandler>();
        services.AddScoped<GetOverSettledOrdersByPayeeQueryHandler>();
        // #5797 — the retroactive half of #5739, invoked lazily from the Web-layer read path.
        services.AddScoped<BackfillOrderClientDisplayNameHandler>();
        services.AddScoped<GetPendingPaymentsForHostQueryHandler>();
        services.AddScoped<AcceptPaymentHandler>();
        services.AddScoped<RefundPaymentHandler>();
        services.AddScoped<CreditLateSettlementHandler>();
        services.AddScoped<RecordRefundHandler>();
        services.AddScoped<MarkMergeDuplicateRefundOwedHandler>();
        // DEC-069-A (#3419) — LiqPay-only v1 behind the IRefundProvider seam (ruling #3). #5054 made the
        // seam per-RAIL rather than per-process: the registry keys these by IRefundProvider.Provider and
        // SettleRefundHandler resolves the one that took the money (DEC-094 rule 1). A rail with no entry
        // is refused explicitly; it is never quietly sent to whichever implementation happens to exist.
        //
        // Registered as the CONCRETE type and then mapped to the interface, rather than
        // AddHttpClient<IRefundProvider, LiqPayRefundProvider>(). A typed client takes its name from
        // TClient, so the interface form names every rail's client "IRefundProvider" — and a second rail
        // added the obvious way would then share one HttpClient configuration with this one, silently
        // applying monobank's BaseAddress and handler chain to LiqPay. Adding a rail is therefore these
        // two lines, not one, and each rail keeps its own client.
        services.AddHttpClient<LiqPayRefundProvider>();
        services.AddTransient<IRefundProvider>(sp => sp.GetRequiredService<LiqPayRefundProvider>());
        // #5057 — the monobank rail. NO AddHttpClient here, and the difference from LiqPay above is not an
        // oversight: this one talks through IMonobankApiClient, which is already a typed client of its own,
        // so giving it a second HttpClient would hand it an unconfigured one it never uses.
        services.AddTransient<IRefundProvider, MonobankRefundProvider>();

        services.AddScoped<IRefundProviderRegistry>(sp =>
            new RefundProviderRegistry(sp.GetServices<IRefundProvider>()));
        services.AddScoped<SettleRefundHandler>();
        services.AddScoped<RefundByChosenWayHandler>();
        services.AddScoped<GetRefundAvailabilityHandler>();
        services.AddScoped<SetCashAcceptedHandler>();
        services.AddScoped<SetPractitionerPaymentPolicyHandler>();
        services.AddScoped<GetPractitionerPaymentPolicyQueryHandler>();
        services.AddScoped<SetRefundDestinationHandler>();
        services.AddScoped<GetTenantPaymentSettingsQueryHandler>();
        // Ruling #6 — resolves an ambiguous provider outcome that SettleRefundHandler deliberately left
        // Pending, the same "handler + its only caller registered together" shape as ExpireStalePaymentsHandler.
        services.AddScoped<ReconcileStuckRefundsHandler>();
        // #10937 layer 7 — the host's choice on a refund the provider could not confirm.
        services.AddScoped<ResolveUnconfirmedRefundHandler>();
        services.AddHeartbeatWorker<RefundReconciliationWorker>(
            "payments-refund-reconciliation", RefundReconciliationWorker.SweepInterval);
        // #5053 — the charge-side sibling of the pair above: an `expired` invoice is never delivered by
        // webhook at all (Acquiring doc), so without this sweep the callback handler's expired branch is
        // unreachable and a lost callback waits out the full 24h TTL. Same "handler + its only caller
        // registered together" shape.
        services.AddScoped<ReconcileMonobankInvoicesHandler>();
        services.AddHeartbeatWorker<MonobankInvoiceReconciliationWorker>(
            "payments-monobank-invoice-reconciliation", MonobankInvoiceReconciliationWorker.SweepInterval);
        // #10937 B6 — the replay of a LiqPay callback that arrived while its payee's credential could not be resolved.
        services.AddScoped<ReplayQueuedLiqPayCallbacksHandler>();
        services.AddHeartbeatWorker<LiqPayCallbackReplayWorker>(
            "payments-liqpay-callback-replay", LiqPayCallbackReplayWorker.SweepInterval);
        services.AddScoped<RecordOfflinePaymentHandler>();
        services.AddScoped<RecordCompHandler>();
        // #8074 — the discount coupon a studio's reward rule gives, and the order that takes it.
        services.AddScoped<IDiscountCouponRepository, DiscountCouponRepository>();
        services.AddScoped<CouponOrderProvisioner>();
        services.AddScoped<IssueDiscountCouponHandler>();
        services.AddScoped<ReleaseDiscountCouponHandler>();
        // #3443 — resolved by RescheduleClient, which moves the order onto the new booking instead of
        // recording a second settled row against it.
        services.AddScoped<RepointOrderSubjectHandler>();
        // #6093, DEC-137 §4/§6 — this module's own step of the orchestrated account merge (#5975):
        // re-point every order/payment billed under the retired account's PaymentClientId.
        services.AddScoped<RepointPaymentRecordsOnMergeHandler>();
        services.AddScoped<RepointPaymentRecordsOnClientsMergedHandler>();
        // #3417 — the handler and the only thing that resolves it, registered together (see the note below
        // on orphaned handlers).
        // #12366 — both sweeps below ask LiqPay before they give up on its charge.
        services.AddHttpClient<ILiqPayStatusClient, LiqPayStatusClient>(client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<CheckLiqPayChargeHandler>();
        services.AddScoped<ExpireStalePaymentsHandler>();
        // #3832 — the refusal-grace sibling of the sweep above, resolved by the same worker on the same
        // tick, so the pair cannot drift apart into "registered but nobody sweeps it".
        services.AddScoped<LapseFailedPaymentsHandler>();
        // #3988 — the third sweep on that same tick: the orders that never got a payment row at all, which
        // neither predicate above can reach.
        services.AddScoped<LapseUnattemptedOrdersHandler>();
        services.AddScoped<RemindToPayHandler>();
        services.AddScoped<DismissUnpaidOrderHandler>();
        services.AddScoped<WriteOffRemainderHandler>();
        services.AddScoped<HideDebtHandler>();
        services.AddHeartbeatWorker<PaymentExpiryWorker>(
            "payments-expiry", PaymentExpiryWorker.SweepInterval);
        // #2872/#6407/#6424 — the in-person charge START handlers now have their caller: the Web-layer desk charge
        // UI (EventDetail's phase 3, RecordPaymentSheet's «Термінал» method, #6359/#6424). Registered together with
        // it, per the rule OrphanedHandlerGuardTests exists to enforce — see KnownOrphans in that test for the
        // matching removal.
        services.AddScoped<InitiatePosChargeHandler>();
        services.AddScoped<StartMonobankTerminalChargeHandler>();
        services.AddScoped<IMonobankTerminalDeeplinkBuilder, MonobankTerminalDeeplinkBuilder>();
        //
        // #6408 — the SETTLEMENT half now has its caller: the monobank Tap-to-Phone callback endpoint resolves
        // ConfirmTerminalChargeHandler, which settles through MarkPosChargeCompleted / MarkPosChargeFailed on
        // monobank's authenticated status answer (INV-PAY-023). The status client is its own typed HttpClient
        // (registered by concrete type, see the refund note above), and its per-payment rate limit is process-wide.
        services.AddScoped<MarkPosChargeCompletedHandler>();
        services.AddScoped<MarkPosChargeFailedHandler>();
        services.AddScoped<ConfirmTerminalChargeHandler>();
        // #6409 — the lost-callback sweep over the same status read, handler and worker registered together.
        services.AddScoped<ReconcileTerminalChargesHandler>();
        services.AddHeartbeatWorker<TerminalChargeReconciliationWorker>(
            "payments-terminal-charge-reconciliation", TerminalChargeReconciliationWorker.SweepInterval);
        services.AddSingleton<MonobankTerminalStatusThrottle>(sp =>
            new MonobankTerminalStatusThrottle(sp.GetService<TimeProvider>()));
        services.AddHttpClient<MonobankTerminalApiClient>();
        services.AddTransient<IMonobankTerminalApiClient>(sp => sp.GetRequiredService<MonobankTerminalApiClient>());

        // #6425 — the T2P refund's SETTLEMENT half, registered now: ReconcileTerminalRefundsHandler is a real
        // caller of ConfirmMonobankTerminalRefundHandler (the reconciliation sweep resolves an attempt whose
        // callback never arrived), independent of any UI. StartMonobankTerminalRefundHandler is deliberately
        // NOT registered here — it has no caller yet (OrphanedHandlerGuardTests.KnownOrphans, #6530), and per
        // #6424's own precedent a Start handler is registered together with its entry point, not before it.
        services.AddScoped<ConfirmMonobankTerminalRefundHandler>();
        services.AddScoped<ReconcileTerminalRefundsHandler>();
        services.AddHeartbeatWorker<TerminalRefundReconciliationWorker>(
            "payments-terminal-refund-reconciliation", TerminalRefundReconciliationWorker.SweepInterval);

        services.AddHttpClient<MonobankPublicKeyCache>();
        services.AddSingleton<IMonobankPublicKeyCache>(sp =>
            sp.GetRequiredService<MonobankPublicKeyCache>());
        services.AddSingleton<IMonobankSignatureService, MonobankSignatureService>();

        services.AddHttpClient<IMonobankApiClient, MonobankApiClient>();

        services.AddScoped<CreateMonobankInvoiceHandler>();
        services.AddScoped<ProcessMonobankCallbackHandler>();

        var dpKeyPath = configuration["DataProtection:KeyPath"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "flowos", "dp-keys");

        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(dpKeyPath))
            .SetApplicationName("FlowOS");
        services.AddScoped<ICredentialEncryptionService, DataProtectionCredentialEncryptionService>();
        services.AddScoped<IPaymentProviderCredentialResolver, PaymentProviderCredentialResolver>();

        services.AddScoped<IPaymentProviderConnectionRepository, PaymentProviderConnectionRepository>();
        services.AddScoped<ConnectPaymentProviderHandler>();
        services.AddScoped<RotatePaymentProviderCredentialHandler>();
        services.AddScoped<UpdatePayoutDestinationHandler>();
        services.AddScoped<DisconnectPaymentProviderHandler>();
        services.AddScoped<GetPaymentProviderConnectionsQueryHandler>();

        // #6427/DEC-151 point 8 — MonobankTerminal's own connect/rotate, verified via terminal/list.
        services.AddScoped<IMonobankTerminalCredentialVerifier, MonobankTerminalCredentialVerifier>();
        services.AddScoped<ConnectMonobankTerminalHandler>();
        services.AddScoped<RotateMonobankTerminalCredentialHandler>();

        // #6026 — the studio detail's payment section: a cross-tenant read, reachable only from PlatformAdmin/.
        services.AddScoped<FlowOS.Modules.Payments.Application.PlatformAdmin.IPlatformAdminPaymentConnectionRepository,
            FlowOS.Modules.Payments.Infrastructure.PlatformAdmin.PlatformAdminPaymentConnectionRepository>();
        services.AddScoped<FlowOS.Modules.Payments.Application.PlatformAdmin.GetStudioPaymentConnectionsForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Payments.Application.PlatformAdmin.IPlatformAdminPaymentActivityRepository,
            FlowOS.Modules.Payments.Infrastructure.PlatformAdmin.PlatformAdminPaymentActivityRepository>();
        services.AddScoped<FlowOS.Modules.Payments.Application.PlatformAdmin.GetPaymentProviderActivityForOperatorHandler>();

        // #2949 — per-studio booking payment-timing policy (required/optional/off).
        services.AddScoped<ITenantPaymentPolicyRepository, TenantPaymentPolicyRepository>();
        services.AddScoped<IPractitionerPaymentPolicyRepository, PractitionerPaymentPolicyRepository>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IEmptinessProbe, FlowOS.Modules.Payments.Infrastructure.PlatformAdmin.PractitionerPaymentPolicyEmptinessProbe>();
        services.AddScoped<SetPaymentTimingPolicyHandler>();
        services.AddScoped<GetPaymentTimingPolicyQueryHandler>();
        // #3639 — the payment-expiry seat policy, second field on the same aggregate. Get is
        // registered because ReleaseSeatOnPaymentExpiryHandler consumes it; Set has no caller yet
        // (no admin UI to configure this policy in this PR) and stays unregistered until one exists —
        // same register-what-you-consume discipline as the trial-policy Set handler below.
        // #3239/#3257 — the per-studio trial-class policy. A3 (Web trial eligibility) is the first consumer,
        // of the GET side, so the repo + Get handler are registered here alongside their caller
        // (TrialEligibilityLookup). The Set handler stays unregistered until A4 registers it with its
        // provider-settings caller — register-what-you-consume keeps each PR's OrphanedHandlerGuardTests
        // green on its own.
        services.AddScoped<ITenantTrialPolicyRepository, TenantTrialPolicyRepository>();
        services.AddScoped<GetTrialClassPolicyQueryHandler>();
        // #3262 — A4 (provider trial toggle) is the first SET consumer, via PaymentProviderConnectionsClient.
        services.AddScoped<SetTrialClassPolicyHandler>();
        // #3250 — the trial-policy-change audit sink, written by the Web outbox consumer of
        // TrialClassPolicySet (TrialClassPolicyAuditHandler). Registered alongside the policy it audits.
        services.AddScoped<ITrialPolicyChangeAuditWriter, TrialPolicyChangeAuditWriter>();

        // #2982 — reading one payment's state by order id, for the return-from-hosted-checkout surface.
        services.AddScoped<GetPaymentStatusByOrderIdQueryHandler>();
        services.AddScoped<GetPaymentReceiptQueryHandler>();

        // #3637 — handing that same checkout back to a payer who left the page. Registered next to the query
        // above because the two are asked in sequence: CanResumeCheckout decides, this one delivers.
        services.AddScoped<ResumeLiqPayCheckoutHandler>();
        services.AddScoped<ResumeMonobankCheckoutHandler>();

        services.AddScoped<IStoredPaymentMethodRepository, StoredPaymentMethodRepository>();
        services.AddScoped<IProviderTokenHasher, Sha256ProviderTokenHasher>();

        // #5887 — the credential-resolve queue ProcessMonobankCallbackHandler writes to and
        // ReconcileMonobankInvoicesHandler's replay sweep reads from.
        services.AddScoped<IQueuedMonobankCallbackRepository, QueuedMonobankCallbackRepository>();
        services.AddScoped<IQueuedLiqPayCallbackRepository, QueuedLiqPayCallbackRepository>();
        services.AddScoped<SaveStoredPaymentMethodHandler>();
        services.AddScoped<RevokeStoredPaymentMethodHandler>();
        services.AddScoped<EraseStoredPaymentTokensHandler>();
        services.AddScoped<ErasePaymentRecordsForClientHandler>();
        services.AddScoped<GetStoredPaymentMethodsByClientQueryHandler>();
        services.AddScoped<GetHasActiveStoredPaymentMethodQueryHandler>();

        // #4634 — the Payments funnel provider/outcome classification lives here, next to the events it
        // classifies, instead of in the shared-kernel analytics infrastructure that reads it.
        services.AddSingleton<IAnalyticsDimensionExtractor, PaymentsFunnelDimensionExtractor>();

        return services;
    }
}
