// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Auth;
using FlowOS.Modules.Platform.Infrastructure.Conversion;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Places;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Platform.Infrastructure;

public static class PlatformInfrastructureExtensions
{
    public static IServiceCollection AddPlatformInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Platform' is required but not configured.");

        services.AddDbContext<PlatformDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"));
            options.UseOpenIddict();
        });

        services.AddIdentity<FlowOSUser, FlowOSRole>(options =>
        {
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 10;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireNonAlphanumeric = true;
            options.User.RequireUniqueEmail = true;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.MaxFailedAccessAttempts = 5;
        })
        .AddEntityFrameworkStores<PlatformDbContext>()
        .AddClaimsPrincipalFactory<FlowOsUserClaimsPrincipalFactory>()
        .AddDefaultTokenProviders();

        services.AddOpenIddict()
            .AddCore(options =>
            {
                options.UseEntityFrameworkCore()
                       .UseDbContext<PlatformDbContext>();
            })
            .AddServer(options =>
            {
                options.SetTokenEndpointUris("/connect/token")
                       .SetAuthorizationEndpointUris("/connect/authorize")
                       .SetIntrospectionEndpointUris("/connect/introspect");

                // Authorization code + PKCE is the required flow for all public clients.
                options.AllowAuthorizationCodeFlow()
                       .RequireProofKeyForCodeExchange();

                options.AllowRefreshTokenFlow();

                // Ephemeral keys for development; replace with persistent keys before production.
                options.AddEphemeralEncryptionKey()
                       .AddEphemeralSigningKey();

                options.UseAspNetCore()
                       .EnableTokenEndpointPassthrough()
                       .EnableAuthorizationEndpointPassthrough();
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
            });

        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<ITenantStatusQuery, TenantRepository>();
        services.AddScoped<SuspendTenantHandler>();
        services.AddScoped<ActivateTenantHandler>();
        services.AddScoped<DeactivateTenantHandler>();
        services.AddScoped<UpdateStudioSettingsHandler>();
        services.AddScoped<SetGoogleSignInEnabledHandler>();
        services.AddScoped<SetFacebookSignInEnabledHandler>();
        services.AddScoped<SetTenantBookingGateHandler>();
        services.AddScoped<SetTenantLogoHandler>();
        services.AddScoped<SetBillingContactEmailHandler>();
        services.AddScoped<GetNearbyTenantsHandler>();

        services.AddScoped<IPlaceCharacteristicsRepository, PlaceCharacteristicsRepository>();
        services.AddScoped<SetDisciplinesWelcomedHandler>();
        services.AddScoped<GetPlaceCharacteristicsHandler>();
        services.AddScoped<SearchSpacesByDisciplinesHandler>();

        services.AddScoped<IPrivacyRequestRepository, PrivacyRequestRepository>();
        services.AddScoped<RequestDataExportHandler>();
        services.AddScoped<RequestAccountDeletionHandler>();
        // #3855 — the idempotent variant the Meta data-deletion callback needs (Meta retries).
        services.AddScoped<EnsureAccountDeletionRequestedHandler>();
        services.AddScoped<GetMyPrivacyRequestsQueryHandler>();
        services.AddScoped<GetPrivacyRequestByIdQueryHandler>();
        // #3860 — the operator queue and the human resolution it records.
        services.AddScoped<GetPrivacyRequestQueueQueryHandler>();
        services.AddScoped<ResolvePrivacyRequestHandler>();
        // #3915 — the sweep that re-alerts a request nobody answered, and the stamp that stops it
        // alerting about the same one on every tick.
        services.AddScoped<GetUnalertedPrivacyRequestsQueryHandler>();
        services.AddScoped<MarkPrivacyRequestAlertedHandler>();

        // #4617 — the automated data-export path: the package aggregate's persistence, and the store its
        // archive lives in. The commands are Scoped like every handler above; the store is stateless and
        // holds one client, so it is a singleton.
        services.AddScoped<IDataExportPackageRepository, DataExportPackageRepository>();
        services.AddScoped<BuildDataExportPackageHandler>();
        services.AddScoped<RecordDataExportPackageDeliveredHandler>();
        services.AddScoped<ConsumeDataExportLinkHandler>();
        services.AddScoped<FailDataExportPackageHandler>();
        services.AddScoped<GetDataExportPackageByIdQueryHandler>();
        AddPrivacyExportStore(services, configuration);

        services.AddScoped<IConversionLeadRepository, ConversionLeadRepository>();
        services.AddScoped<CaptureConversionLeadHandler>();
        // #4076 — the operator queue and the terminal state it records.
        services.AddScoped<GetUnansweredConversionLeadsQueryHandler>();
        services.AddScoped<ResolveConversionLeadHandler>();

        // #4153 — the public /feedback form's write path.
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.IFeedbackSubmissionRepository,
            FlowOS.Modules.Platform.Infrastructure.Feedback.FeedbackSubmissionRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.SubmitFeedbackHandler>();

        // #3178 — Pro subscription/entitlement persistence.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.ISubscriptionRepository,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.SubscriptionRepository>();
        // #3179 — the cross-module Pro-entitlement gate (BuildingBlocks contract, Platform reads GrantsPro).
        services.AddScoped<FlowOS.BuildingBlocks.Application.Entitlements.IProEntitlementQuery,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.ProEntitlementQuery>();

        // #3185 — one-time Pro cutover backfill: grandfathers existing Shop/Gamification studios into a Pro
        // trial. The Web composition root enumerates the affected subjects (cross-schema) and calls this.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.GrandfatherProTrialHandler>();

        // #4482 — the self-service cancel action; SubscriptionBillingClient resolves this per-operation
        // from a fresh scope (ADR-0014), so it is Scoped like every other handler here.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.RequestSubscriptionCancellationHandler>();

        // #3180c — the platform-billing LiqPay provider + its single merchant credential (config, not
        // per-tenant). Stateless (only IOptions), so a singleton; a separate context from client→studio Payments.
        services.Configure<FlowOS.Modules.Platform.Infrastructure.Billing.PlatformBillingOptions>(
            configuration.GetSection(FlowOS.Modules.Platform.Infrastructure.Billing.PlatformBillingOptions.SectionName));
        services.AddSingleton<FlowOS.Modules.Platform.Application.Billing.IBillingProvider,
            FlowOS.Modules.Platform.Infrastructure.Billing.LiqPayBillingProvider>();

        // #3180d — webhook reconciliation: the authoritative async result path. Verifier + token hasher are
        // stateless (singleton); the repositories and callback log share the scoped PlatformDbContext so the
        // handler commits the transition, the new payment method, and the dedup row in one transaction.
        services.AddSingleton<FlowOS.Modules.Platform.Application.Billing.IBillingSignatureVerifier,
            FlowOS.Modules.Platform.Infrastructure.Billing.LiqPayBillingSignatureVerifier>();
        services.AddSingleton<FlowOS.Modules.Platform.Application.Billing.IBillingTokenHasher,
            FlowOS.Modules.Platform.Infrastructure.Billing.Sha256BillingTokenHasher>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.IBillingPaymentMethodRepository,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.BillingPaymentMethodRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.IBillingCallbackLog,
            FlowOS.Modules.Platform.Infrastructure.Billing.BillingCallbackLog>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.ReconcileBillingWebhookHandler>();
        // #3211 — the sandbox-gating flag the reconcile handler reads (default false → prod-safe).
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FlowOS.Modules.Platform.Infrastructure.Billing.PlatformBillingOptions>>().Value;
            return new FlowOS.Modules.Platform.Application.Billing.BillingReconcileOptions(o.AllowSandboxSuccess);
        });

        // #3180f — the renewal scheduler + trial-lapse worker: the FIRST real outbound HTTP in platform
        // billing. The charge parameters (price, description, callback URL) come from PlatformBillingOptions;
        // the transport is a typed HttpClient pointed at the configured LiqPay API base; the scheduler is a
        // hosted service driving InitiateSubscriptionChargeHandler per due subject in its own scope.
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FlowOS.Modules.Platform.Infrastructure.Billing.PlatformBillingOptions>>().Value;
            return new FlowOS.Modules.Platform.Application.Billing.SubscriptionChargeOptions(o.Description, o.ServerCallbackUrl);
        });
        services.AddHttpClient<FlowOS.Modules.Platform.Application.Billing.IBillingHttpTransport,
            FlowOS.Modules.Platform.Infrastructure.Billing.LiqPayBillingHttpTransport>((sp, client) =>
        {
            var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FlowOS.Modules.Platform.Infrastructure.Billing.PlatformBillingOptions>>().Value;
            var baseUrl = string.IsNullOrWhiteSpace(o.ApiBaseUrl) ? "https://www.liqpay.ua/" : o.ApiBaseUrl;
            client.BaseAddress = new Uri(baseUrl);
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.IBillingReceiptEmailResolver,
            FlowOS.Modules.Platform.Infrastructure.Billing.BillingReceiptEmailResolver>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.InitiateSubscriptionChargeHandler>();
        // #3216 (3180g) — the stuck-in-flight recovery handler the scheduler's status-recheck sweep drives.
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.ResolveStuckChargeHandler>();
        // #4477 — the Старт/Бізнес purchase path: creates the subject's Subscription row and the hosted-
        // capture request; reuses the same IBillingProvider/IBillingReceiptEmailResolver/SubscriptionChargeOptions
        // already registered above for the renewal scheduler.
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.StartSubscriptionPurchaseHandler>();
        // #4537 — grants/replaces a subject's discount (100% = comp); admin-only, gated at the caller.
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.GrantSubscriptionDiscountHandler>();
        // #4575 — lifts one before it ran out on its own; without it a comp can be replaced but never ended.
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.RemoveSubscriptionDiscountHandler>();
        // #4571 — the ledger the comp surface reads: every subscription and the discount on it.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.ListSubscriptionsQueryHandler>();
        services.AddHeartbeatWorker<FlowOS.Modules.Platform.Infrastructure.Billing.SubscriptionBillingScheduler>(
            "platform-subscription-billing",
            FlowOS.Modules.Platform.Infrastructure.Billing.SubscriptionBillingScheduler.SweepInterval);

        AddSocialProviders(services, configuration);

        return services;
    }

    // #4617. Selected by Privacy:Export:Store — `r2` for the durable private bucket, the filesystem
    // adapter otherwise. One line of config switches them; nothing above IPrivacyExportStore knows which
    // is in place (ADR-0011's arrangement, applied to this feature's own port).
    private static void AddPrivacyExportStore(IServiceCollection services, IConfiguration configuration)
    {
        if (!string.Equals(configuration["Privacy:Export:Store"], "r2", StringComparison.OrdinalIgnoreCase))
        {
            services.Configure<FilesystemPrivacyExportStoreOptions>(configuration.GetSection("Privacy:Export:Filesystem"));
            services.AddSingleton<IPrivacyExportStore, FilesystemPrivacyExportStore>();
            return;
        }

        var section = configuration.GetSection("Privacy:Export:R2");

        // Fail fast at startup on an incomplete r2 selection rather than on the first export — which is a
        // legal deadline, not a page view, and would fail hours after the misconfiguration was deployed.
        var configured = section.Get<R2PrivacyExportStoreOptions>() ?? new R2PrivacyExportStoreOptions();
        if (string.IsNullOrWhiteSpace(configured.ServiceUrl)
            || string.IsNullOrWhiteSpace(configured.BucketName)
            || string.IsNullOrWhiteSpace(configured.AccessKeyId)
            || string.IsNullOrWhiteSpace(configured.SecretAccessKey))
            throw new InvalidOperationException("privacy.export_r2_configuration_required");

        services.Configure<R2PrivacyExportStoreOptions>(section);
        services.AddSingleton<IPrivacyExportStore>(sp =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<R2PrivacyExportStoreOptions>>();
            var o = options.Value;
            var config = new Amazon.S3.AmazonS3Config
            {
                ServiceURL = o.ServiceUrl,
                ForcePathStyle = true,
                // #2751 — the SDK's WHEN_SUPPORTED default streams PutObject with a trailing checksum,
                // which R2 does not implement; every upload 500'd. WHEN_REQUIRED only sends one when the
                // caller opts in, which this adapter never does.
                RequestChecksumCalculation = Amazon.Runtime.RequestChecksumCalculation.WHEN_REQUIRED,
            };

            // The client is built HERE rather than resolved from the container: the media capability
            // registers its own IAmazonS3 against its own bucket and credentials, and resolving that one
            // would quietly write every personal dossier into the avatar bucket.
            var client = new Amazon.S3.AmazonS3Client(
                new Amazon.Runtime.BasicAWSCredentials(o.AccessKeyId, o.SecretAccessKey), config);

            return new R2PrivacyExportStore(client, options);
        });
    }

    private static void AddSocialProviders(IServiceCollection services, IConfiguration configuration)
    {
        var social = configuration.GetSection("Auth:Social").Get<SocialAuthOptions>() ?? new();

        // Social providers are registered only when credentials are configured.
        // Set Auth:Social:Google:ClientId and Auth:Social:Google:ClientSecret via
        // environment variables or secrets to enable Google login.
        if (!string.IsNullOrWhiteSpace(social.Google?.ClientId))
        {
            services.AddAuthentication()
                .AddGoogle(options =>
                {
                    options.ClientId = social.Google.ClientId;
                    options.ClientSecret = social.Google.ClientSecret ?? string.Empty;

                    // Claim only the minimum profile data required (GDPR data minimization).
                    options.Scope.Clear();
                    options.Scope.Add("openid");
                    options.Scope.Add("email");
                    options.Scope.Add("profile");

                    // External identities must be confirmed before account linking.
                    options.SaveTokens = false;
                });
        }

        if (!string.IsNullOrWhiteSpace(social.Facebook?.AppId))
        {
            services.AddAuthentication()
                .AddFacebook(options =>
                {
                    options.AppId = social.Facebook.AppId;
                    options.AppSecret = social.Facebook.AppSecret ?? string.Empty;

                    options.Fields.Clear();
                    options.Fields.Add("email");
                    options.Fields.Add("name");

                    options.SaveTokens = false;
                });
        }
    }
}
