using FlowOS.Modules.Payments.Application.Commands;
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
    public static IServiceCollection AddPaymentsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Payments")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Payments' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<PaymentsDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddSingleton<ILiqPaySignatureService, LiqPaySignatureService>();

        // #2874 — the payment provider registry (mirrors Integrations): the enabled-provider list lives here,
        // config-shaped, instead of a hardcoded array in PaymentsSettingsBody. Singleton like Integrations'.
        services.AddSingleton<IPaymentFeatureFlags, StaticPaymentFeatureFlags>();
        services.AddSingleton<IPaymentProviderRegistry, PaymentProviderRegistry>();

        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<GenerateLiqPayCheckoutHandler>();
        services.AddScoped<ProcessLiqPayCallbackHandler>();
        services.AddScoped<GetTenantPaymentsQueryHandler>();
        services.AddScoped<GetTenantPaymentsInWindowQueryHandler>();
        services.AddScoped<GetPendingPaymentsForHostQueryHandler>();
        services.AddScoped<AcceptPaymentHandler>();
        services.AddScoped<RefundPaymentHandler>();
        services.AddScoped<RecordOfflinePaymentHandler>();
        // #2872 — the PrivatBank «Термінал» (NFC POS) charge handlers (InitiatePosCharge /
        // MarkPosChargeCompleted / MarkPosChargeFailed) are intentionally NOT registered here yet: their
        // production caller is the Web-layer NFC POS client (#2871). Registering them now would make them
        // orphaned handlers — the exact "registered but nobody resolves it" defect OrphanedHandlerGuardTests
        // guards against — so #2871 registers them together with the caller that resolves them.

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
        services.AddScoped<GetPaymentProviderConnectionQueryHandler>();

        // #2949 — per-studio booking payment-timing policy (required/optional/off).
        services.AddScoped<ITenantPaymentPolicyRepository, TenantPaymentPolicyRepository>();
        services.AddScoped<SetPaymentTimingPolicyHandler>();
        services.AddScoped<GetPaymentTimingPolicyQueryHandler>();
        // #3239: the TenantTrialPolicy repo + Set/Get handlers are NOT registered here — they have no caller
        // until the provider settings UI (A4, #3238). Registering them now would make orphan handlers
        // (OrphanedHandlerGuardTests). A4 adds the DI registration together with the caller that resolves them.

        // #2982 — reading one payment's state by order id, for the return-from-hosted-checkout surface.
        services.AddScoped<GetPaymentStatusByOrderIdQueryHandler>();

        services.AddScoped<IStoredPaymentMethodRepository, StoredPaymentMethodRepository>();
        services.AddScoped<IProviderTokenHasher, Sha256ProviderTokenHasher>();
        services.AddScoped<SaveStoredPaymentMethodHandler>();
        services.AddScoped<RevokeStoredPaymentMethodHandler>();
        services.AddScoped<EraseStoredPaymentTokensHandler>();
        services.AddScoped<GetStoredPaymentMethodsByClientQueryHandler>();
        services.AddScoped<GetHasActiveStoredPaymentMethodQueryHandler>();

        return services;
    }
}
