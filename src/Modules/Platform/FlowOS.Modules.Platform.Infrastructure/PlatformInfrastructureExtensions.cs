// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Auth;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Modules.Platform.Infrastructure.Conversion;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Places;
using FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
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

        // ADR-0027 — the system reference catalogue. Contract in BuildingBlocks; this is its only implementation.
        services.AddSingleton<ICatalogueReader>(_ =>
        {
            string[] relative =
            [
                Path.Combine("config", "disciplines", "taxonomy.json"),
                Path.Combine("config", "catalogues", "amenities.json"),
            ];
            var documents = relative.Select(r =>
            {
                var path = Path.Combine(AppContext.BaseDirectory, r);
                return File.Exists(path)
                    ? File.ReadAllText(path)
                    : throw new InvalidOperationException(
                        $"Catalogue document not found at '{path}'. Ensure config/ ships to the app output directory.");
            });

            return JsonCatalogueReader.FromJson(documents);
        });

        // #9976 — the cities that have a class-catalogue page; same shape, same fail-fast on a missing document.
        services.AddSingleton<ICityReference>(_ =>
        {
            var path = Path.Combine(AppContext.BaseDirectory, "config", "catalogues", "cities.json");
            return File.Exists(path)
                ? JsonCityReference.FromJson(File.ReadAllText(path))
                : throw new InvalidOperationException(
                    $"Cities document not found at '{path}'. Ensure config/ ships to the app output directory.");
        });

        services.AddDbContext<PlatformDbContext>(options =>
        {
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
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
            // #5135 — OFF, and not as a relaxation: with it ON, Identity's own UserValidator refuses a
            // user whose email is empty (it validates the email whenever this flag is set), so an
            // optional email is impossible while it is true. The email is a contact field and a reserve
            // authenticator now; the ACCOUNT KEY is the phone in UserName, whose uniqueness comes from
            // Identity's existing unique index on NormalizedUserName.
            //
            // Email uniqueness is not abandoned with it — it moves to a FILTERED unique index on
            // NormalizedEmail (PlatformDbContext), which two accounts without an email do not collide
            // in, because NULLs do not collide in a unique index the way '' would. That distinction is
            // load-bearing: an empty string is an ordinary value there and would let exactly one
            // email-less account exist.
            options.User.RequireUniqueEmail = false;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.MaxFailedAccessAttempts = 5;

            // #5325 — Identity's own schema version, and the switch that makes passkeys EXIST at all.
            // `IdentityUserContext.OnModelCreating` dispatches on it, and only version 3 configures
            // `IdentityUserPasskey`. Left at the default, every passkey API compiles and runs against a
            // model that holds no such entity — a registered passkey would be stored nowhere and read
            // back as none, with no error at either end. Measured: without this line `dotnet ef
            // migrations add` produces an EMPTY migration, which is the whole defect visible in one
            // artefact.
            options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        })
        .AddEntityFrameworkStores<PlatformDbContext>()
        .AddClaimsPrincipalFactory<FlowOsUserClaimsPrincipalFactory>()
        .AddDefaultTokenProviders();

        services.AddScoped<FlowOS.Modules.Platform.Infrastructure.Identity.IdentityTokenDiagnosis>();
        services.AddScoped<FlowOS.Modules.Platform.Infrastructure.Identity.IOtherSessionsRevoker, FlowOS.Modules.Platform.Infrastructure.Identity.OtherSessionsRevoker>();

        // #5325 — passkey / Face ID, the reserve authenticator (DEC-116). Identity 10 owns the WebAuthn
        // ceremony, the public key and the signature counter; what is decided here is the option a wrong
        // default would quietly break.
        services.Configure<IdentityPasskeyOptions>(options =>
        {
            // DISCOVERABLE, and this is the option the whole feature stands on. Identity's default is
            // "discouraged", which produces a credential the browser can only find when the server first
            // names it — and naming it requires knowing WHICH account is signing in, i.e. a second field
            // asking for the number. That is exactly the door DEC-121 forbids. A resident credential is
            // what lets `navigator.credentials.get()` run with no user at all, so Face ID opens the door
            // without the person typing anything.
            options.ResidentKeyRequirement = "required";

            // UserVerificationRequirement is left at Identity's own default ("required") deliberately:
            // the feature the owner asked for is Face ID, and user verification is the option that makes
            // the gesture a BIOMETRIC one rather than mere possession of an unlocked device.

            // Null unless a stand overrides it: the relying-party id then follows the request's own
            // origin, which is the right answer per stand (localhost, staging, flowos.in.ua) and the one
            // a single hard-coded domain would get wrong on two of the three. A passkey is bound to the
            // RP id it was created under, so changing this value later invalidates every passkey already
            // registered — it belongs in configuration, where that is a deliberate act.
            var serverDomain = configuration["Passkey:ServerDomain"];
            if (!string.IsNullOrWhiteSpace(serverDomain))
                options.ServerDomain = serverDomain;
        });

        services.AddOpenIddict()
            .AddCore(options =>
            {
                options.UseEntityFrameworkCore()
                       .UseDbContext<PlatformDbContext>();
            })
            .AddServer(options =>
            {
                // /connect/* belongs to the first-party grant of the native shell (ADR-0032, #11867); this unused skeleton must not answer there.
                options.SetTokenEndpointUris("/oidc/token")
                       .SetAuthorizationEndpointUris("/oidc/authorize")
                       .SetIntrospectionEndpointUris("/oidc/introspect");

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
        services.AddScoped<IWithheldTenants, FlowOS.Modules.Platform.Infrastructure.Tenants.WithheldTenants>();
        services.AddScoped<IEmptinessProbe, OpenIddictSubjectEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, SubjectHidingEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, DataExportPackageEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PrivacyRequestEmptinessProbe>();
        services.AddScoped<ITenantStatusQuery, TenantRepository>();
        services.AddScoped<ITenantSuspensionReasonQuery, TenantRepository>();
        services.AddScoped<RenameTenantHandler>();
        services.AddScoped<SuspendTenantHandler>();
        services.AddScoped<ActivateTenantHandler>();
        services.AddScoped<DeactivateTenantHandler>();
        services.AddScoped<UpdateStudioSettingsHandler>();
        services.AddScoped<ChangeStudioAddressHandler>();
        services.AddScoped<ChangeStudioDistrictHandler>();
        services.AddScoped<SetGoogleSignInEnabledHandler>();
        services.AddScoped<SetFacebookSignInEnabledHandler>();
        services.AddScoped<SetTenantBookingGateHandler>();
        services.AddScoped<SetTenantCancellationWindowHandler>();
        services.AddScoped<SetTenantClassDefaultsHandler>();
        services.AddScoped<SetTenantMinBookingsDefaultHandler>();
        services.AddScoped<SetTenantLowAttendanceHoursHandler>();
        services.AddScoped<SetPremisesProfileHandler>();
        services.AddScoped<GetPremisesProfileHandler>();
        services.AddScoped<IsStudioSlugAvailableHandler>();
        services.AddScoped<SetTenantLogoHandler>();
        services.AddScoped<AddTenantGalleryItemHandler>();
        services.AddScoped<RemoveTenantGalleryItemHandler>();
        services.AddScoped<ReorderTenantGalleryHandler>();
        services.AddScoped<SetTenantCoverFocusHandler>();
        services.AddScoped<SetBillingContactEmailHandler>();
        services.AddScoped<SetStudioAboutHandler>();
        services.AddScoped<UpdateTenantAccentHandler>();
        services.AddScoped<SetTenantSocialLinkHandler>();
        services.AddScoped<GetNearbyTenantsHandler>();

        services.AddScoped<IPlaceCharacteristicsRepository, PlaceCharacteristicsRepository>();
        services.AddScoped<SetDisciplinesWelcomedHandler>();
        services.AddScoped<GetPlaceCharacteristicsHandler>();
        services.AddScoped<SetPlaceAmenitiesHandler>();
        services.AddScoped<SetPlacePowerOutageQueueHandler>();
        services.AddScoped<SetPlaceUnderNameLineHandler>();
        services.AddScoped<GetPlacePowerOutageHandler>();
        services.AddScoped<GetPlaceAmenitiesHandler>();
        services.AddScoped<SetPlaceNearbyHandler>();
        services.AddScoped<GetPlaceNearbyHandler>();
        services.AddScoped<GetPlaceConditionsHandler>();
        services.AddScoped<SearchSpacesByDisciplinesHandler>();

        services.AddScoped<IPrivacyRequestRepository, PrivacyRequestRepository>();
        services.AddScoped<RequestDataExportHandler>();
        services.AddScoped<RequestDataCorrectionHandler>();
        services.AddScoped<RequestAccountDeletionHandler>();
        // #3855 — the idempotent variant the Meta data-deletion callback needs (Meta retries).
        services.AddScoped<EnsureAccountDeletionRequestedHandler>();
        services.AddScoped<AdvancePrivacyRequestStepHandler>();
        services.AddScoped<RemindPrivacySpacesHandler>();
        services.AddScoped<EraseDeletedAccountHandler>();
        services.AddScoped<ErasePersonBillingMethodsHandler>();
        services.AddScoped<CancelMyPrivacyRequestHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Merges.NotifyMergeSurvivorHandler>();
        services.AddScoped<GetMyPrivacyRequestsQueryHandler>();
        services.AddScoped<GetPrivacyRequestByIdQueryHandler>();
        // #3860 — the operator queue and the human resolution it records.
        services.AddScoped<GetPrivacyRequestQueueQueryHandler>();
        // #5986 — the machine half of an export request, read for the operator: state and metadata only.
        services.AddScoped<IDataExportPackageOperatorReader, DataExportPackageOperatorReader>();
        services.AddScoped<GetDataExportPackagesForOperatorQueryHandler>();
        services.AddScoped<ResolvePrivacyRequestHandler>();
        // #3915 — the sweep that re-alerts a request nobody answered, and the stamp that stops it
        // alerting about the same one on every tick.
        services.AddScoped<GetUnalertedPrivacyRequestsQueryHandler>();
        services.AddScoped<MarkPrivacyRequestAlertedHandler>();
        services.AddScoped<GetPrivacyRequestsAwaitingEscalationQueryHandler>();
        services.AddScoped<MarkPrivacyRequestEscalatedHandler>();
        // #4678 — the sweep that begins assembly for a request the automation never covered.
        services.AddScoped<GetOrphanedDataExportRequestsQueryHandler>();

        // #4617 — the automated data-export path: the package aggregate's persistence, and the store its
        // archive lives in. The commands are Scoped like every handler above; the store is stateless and
        // holds one client, so it is a singleton.
        services.AddScoped<IDataExportPackageRepository, DataExportPackageRepository>();
        services.AddScoped<BuildDataExportPackageHandler>();
        services.AddScoped<RecordDataExportPackageDeliveredHandler>();
        services.AddScoped<ConsumeDataExportLinkHandler>();
        services.AddScoped<TakeOwnDataExportHandler>();
        services.AddScoped<GetMyDataExportQueryHandler>();
        services.AddScoped<FailDataExportPackageHandler>();
        services.AddScoped<GetDataExportPackageByIdQueryHandler>();
        services.AddPrivacyExportStore(configuration);

        // #4666 — collecting the archive once it is no longer owed: the clock-driven sweep, and the
        // Art. 17 half an erasure command calls directly (Web wires the outbox handler that invokes it).
        services.AddScoped<CollectExpiredDataExportArchivesHandler>();
        services.AddScoped<CollectDataExportArchivesForErasureHandler>();
        // #4668 — the sweep's other pass: a Built package whose delivery never got a verdict at all.
        services.AddScoped<FailStalledDataExportPackagesHandler>();
        services.AddHeartbeatWorker<FlowOS.Modules.Platform.Infrastructure.Privacy.DataExportArchiveCollectionWorker>(
            "platform-data-export-archive-collection",
            FlowOS.Modules.Platform.Infrastructure.Privacy.DataExportArchiveCollectionWorker.SweepInterval);

        // #5879 — the platform-admin Users page: read-only person lookup, plus the audit its every read owes.
        services.AddScoped<IPersonAccountReader, FlowOS.Modules.Platform.Infrastructure.Identity.PersonAccountReader>();
        services.AddScoped<IAccountControlStore, FlowOS.Modules.Platform.Infrastructure.Identity.AccountControlStore>();
        services.AddScoped<IReviewAccountStore, FlowOS.Modules.Platform.Infrastructure.Identity.ReviewAccountStore>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IStudioHostProbe, FlowOS.Modules.Platform.Infrastructure.Identity.StudioHostProbe>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.ISpaceAuthority, FlowOS.Modules.Platform.Infrastructure.Identity.SpaceAuthority>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.ISpaceOwnership, FlowOS.Modules.Platform.Infrastructure.Identity.SpaceAuthority>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.ISpaceAccessStore, FlowOS.Modules.Platform.Infrastructure.Identity.SpaceAccessStore>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.InviteSpaceAdministratorHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.AcceptSpaceInvitationHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.RemoveSpaceAdministratorHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.OfferSpaceOwnershipHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.WithdrawSpaceOwnershipOfferHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.AcceptSpaceOwnershipHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.DeclineSpaceOwnershipHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.GetSpaceOwnershipOfferHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.ListSpaceAccessHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Access.GetSpaceInvitationHandler>();
        // #5975, action A / DEC-137 — the account merge.
        services.AddScoped<FlowOS.Modules.Platform.Application.Merges.IAccountMergeStore,
            FlowOS.Modules.Platform.Infrastructure.Merges.AccountMergeStore>();
        services.AddScoped<FlowOS.Modules.Platform.Application.SignInProviders.ISignInProviderVerificationStore, FlowOS.Modules.Platform.Infrastructure.SignInProviders.SignInProviderVerificationStore>();
        services.AddScoped<FlowOS.Modules.Platform.Application.SignInProviders.SignInProviderVerificationHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IPlatformAdminSignInProviderRepository, FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.PlatformAdminSignInProviderRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetSignInProvidersForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.SearchEngines.ISearchAnnouncementStore, FlowOS.Modules.Platform.Infrastructure.SearchEngines.SearchAnnouncementStore>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Hiding.ISubjectHidingStore, FlowOS.Modules.Platform.Infrastructure.Hiding.SubjectHidingStore>();
        services.AddScoped<IPlatformAdminLookupAuditRepository, FlowOS.Modules.Platform.Infrastructure.Audit.PlatformAdminLookupAuditRepository>();
        services.AddScoped<RecordPlatformAdminLookupHandler>();
        services.AddScoped<PurgeExpiredPlatformAdminLookupsHandler>();
        services.AddHeartbeatWorker<FlowOS.Modules.Platform.Infrastructure.Audit.PlatformAdminLookupRetentionWorker>(
            "platform-admin-lookup-audit-retention",
            FlowOS.Modules.Platform.Infrastructure.Audit.PlatformAdminLookupRetentionWorker.SweepInterval);

        // #12717 — the known-device record of a sign-in and its 90-day sweep (DEC-337 item 5).
        services.AddScoped<FlowOS.Modules.Platform.Application.KnownDevices.IKnownDeviceRepository, FlowOS.Modules.Platform.Infrastructure.KnownDevices.KnownDeviceRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.KnownDevices.PurgeExpiredKnownDevicesHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.KnownDevices.RecordKnownDeviceSignInHandler>();
        services.AddHeartbeatWorker<FlowOS.Modules.Platform.Infrastructure.KnownDevices.KnownDeviceRetentionWorker>(
            "known-device-retention",
            FlowOS.Modules.Platform.Infrastructure.KnownDevices.KnownDeviceRetentionWorker.SweepInterval);

        // ADR-0032 (#11867) — the native shell's device sessions and their tokens.
        services.AddScoped<FlowOS.Modules.Platform.Application.DeviceSessions.IDeviceSessionRepository, FlowOS.Modules.Platform.Infrastructure.DeviceSessions.DeviceSessionRepository>();
        services.AddOptions<FlowOS.Modules.Platform.Infrastructure.DeviceSessions.FirstPartyClientsOptions>()
            .Bind(configuration.GetSection(FlowOS.Modules.Platform.Infrastructure.DeviceSessions.FirstPartyClientsOptions.SectionName));
        services.AddSingleton<FlowOS.Modules.Platform.Application.DeviceSessions.IFirstPartyClientRegistry, FlowOS.Modules.Platform.Infrastructure.DeviceSessions.ConfiguredFirstPartyClientRegistry>();
        services.AddScoped<FlowOS.Modules.Platform.Application.DeviceSessions.IFirstPartyAccountReader, FlowOS.Modules.Platform.Infrastructure.DeviceSessions.FirstPartyAccountReader>();
        services.AddScoped<FlowOS.Modules.Platform.Application.DeviceSessions.AuthorizeFirstPartyHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.DeviceSessions.IssueFirstPartyTokensHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.DeviceSessions.RevokeFirstPartyTokenHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.DeviceSessions.ResolveFirstPartyCallerHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.DeviceSessions.MyDevicesHandler>();

        // ADR-0022 (#5971) — the central operator audit trail, its list query and its 24-month sweep.
        services.AddScoped<IOperatorAuditRepository, FlowOS.Modules.Platform.Infrastructure.Audit.OperatorAuditRepository>();
        services.AddScoped<OperatorAuditTrail>();
        services.AddScoped<ListOperatorAuditEntriesHandler>();

        // #5978 — the studio directory: the first Application/PlatformAdmin/ reads (ADR-0022 §3).
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IPlatformAdminStudioRepository, FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.PlatformAdminStudioRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.ListStudiosForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetStudioForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetStudioOwnerNameForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.WriteToStudioOwnersHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.WriteToPractitionerHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.ReplyToSupportThreadHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.OperatorCloseSupportThreadHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.OperatorLinkSupportTaskHandler>();

        // #5988 — SMS issuance count for the operator operability view.
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IPlatformAdminSmsRepository, FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.PlatformAdminSmsRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetSmsSpendForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetSmsLastIssuedForOperatorHandler>();

        // #7553 — the platform home's weekly numbers: new accounts (sums only) and the configured price of an SMS.
        services.Configure<FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.SmsPricingOptions>(
            configuration.GetSection(FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.SmsPricingOptions.SectionName));
        services.AddSingleton<FlowOS.Modules.Platform.Application.PlatformAdmin.ISmsPriceSource, FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.ConfiguredSmsPriceSource>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IPlatformAdminAccountsRepository, FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.PlatformAdminAccountsRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetNewAccountCountsHandler>();

        // #5990 — the metrics page's current-state studio counts, unaudited (no subject named).
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetStudioStatusCountsQueryHandler>();

        // #7581 (DEC-316) — the metrics by city: sums per city, never a studio.
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetMetricsByCityQueryHandler>();

        // #5987 — the stuck-outbox-events operator surface: list + Admin-only requeue, atomic with its
        // audit entry (ADR-0022). OutboxRequeueSafetyRegistry is built from every registered
        // IOutboxEventHandler, same grouping OutboxDrainer itself uses.
        services.AddScoped<FlowOS.BuildingBlocks.Infrastructure.Outbox.OutboxRequeueSafetyRegistry>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Outbox.IOutboxAdminRepository,
            FlowOS.Modules.Platform.Infrastructure.Outbox.OutboxAdminRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Outbox.ListStuckOutboxMessagesQueryHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Outbox.RequeueOutboxMessageHandler>();
        services.AddScoped<PurgeExpiredOperatorAuditEntriesHandler>();
        services.AddHeartbeatWorker<FlowOS.Modules.Platform.Infrastructure.Audit.OperatorAuditRetentionWorker>(
            "operator-audit-retention",
            FlowOS.Modules.Platform.Infrastructure.Audit.OperatorAuditRetentionWorker.SweepInterval);

        services.AddScoped<IConversionLeadRepository, ConversionLeadRepository>();
        services.AddScoped<CaptureConversionLeadHandler>();
        // #4076/#5982 — the operator queue, its resolved history, and the terminal state both record.
        services.AddScoped<GetConversionLeadsByStatusQueryHandler>();
        services.AddScoped<ResolveConversionLeadHandler>();
        services.AddScoped<AdvanceConversionLeadHandler>();
        services.AddScoped<RevealConversionLeadContactHandler>();
        services.AddScoped<GetConversionLeadsInStatesQueryHandler>();
        services.AddScoped<GetConversionLeadCitiesQueryHandler>();

        // #4153 — the public /feedback form's write path.
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.IFeedbackSubmissionRepository,
            FlowOS.Modules.Platform.Infrastructure.Feedback.FeedbackSubmissionRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.SubmitFeedbackHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.GetOpenFeedbackSubmissionsQueryHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.CountOpenFeedbackSubmissionsQueryHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.StartFeedbackSubmissionHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.ResolveFeedbackSubmissionHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.ReplyToFeedbackSubmissionHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.HandOverFeedbackSubmissionHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.AttachFeedbackSupportThreadHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.GetFeedbackForSupportThreadHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Releases.IReleasePublicationRepository,
            FlowOS.Modules.Platform.Infrastructure.Releases.ReleasePublicationRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Releases.PublishReleaseWindowsHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.LinkFeedbackSubmissionIssueHandler>();
        // #6977 — the delivery-confirmed clear of SubmittedBy, called by the resolved-without-issue submitter
        // notification handler after the terminal note is accepted.
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.MarkFeedbackSubmitterNotifiedHandler>();
        // #6977 / DEC-160 — resolves the reach-back actor from the aggregate at handle time, so the id never
        // rides (and is never stranded in) a never-purged outbox event payload.
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.GetFeedbackSubmitterActorQueryHandler>();
        // #6977 released leg — resolves the opt-in submissions whose linked issue is in a just-released window.
        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.GetOptedInSubmittersForReleasedIssuesQueryHandler>();

        // #3178 — Pro subscription/entitlement persistence.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.ISubscriptionRepository,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.SubscriptionRepository>();
        // #5990 — the metrics page's current-state subscription counts, unaudited (no subject named).
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.GetSubscriptionStatusCountsQueryHandler>();
        // #3179 — the cross-module Pro-entitlement gate (BuildingBlocks contract, Platform reads GrantsPro).
        services.AddScoped<FlowOS.BuildingBlocks.Application.Entitlements.IProEntitlementQuery,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.ProEntitlementQuery>();
        // #7340 — the count limits that go with it; the numbers are configuration (PlanQuotaOptions), none in a handler.
        services.Configure<FlowOS.Modules.Platform.Infrastructure.Subscriptions.PlanQuotaOptions>(
            configuration.GetSection(FlowOS.Modules.Platform.Infrastructure.Subscriptions.PlanQuotaOptions.SectionName));
        services.AddScoped<FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.PlanQuotaQuery>();

        // #7347 / DEC-359 — the shelter rule of a place, read by Scheduling through the BuildingBlocks contract; the rule itself stays in the place's amenities.
        services.AddScoped<FlowOS.BuildingBlocks.Application.Places.IShelterRuleQuery,
            FlowOS.Modules.Platform.Infrastructure.Places.ShelterRuleQuery>();

        // #5423 — which accounts are the platform's own, for every surface that lists people.
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IInternalActorDirectory,
            FlowOS.Modules.Platform.Infrastructure.Identity.InternalActorDirectory>();

        // #3185 — one-time Pro cutover backfill: grandfathers existing Shop/Gamification studios into a Pro
        // trial. The Web composition root enumerates the affected subjects (cross-schema) and calls this.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.GrandfatherProTrialHandler>();

        // #4901 — the live, act-triggered sibling of the backfill above: grants the SAME trial the moment a
        // subject first meets a Pro gate, instead of only at registration or at the next deploy's backfill.
        services.AddScoped<FlowOS.BuildingBlocks.Application.Entitlements.IProTrialGrantService,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.ProTrialGrantService>();

        // #4482 — the self-service cancel action; SubscriptionBillingClient resolves this per-operation
        // from a fresh scope (ADR-0014), so it is Scoped like every other handler here.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.RequestSubscriptionCancellationHandler>();
        // #6036 — the self-service counterpart: who signs on the subject's behalf.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.SetSignerIdentityHandler>();

        // #3180c/#5031 — the platform-billing acquirer (signer + callback verifier + charge transport) and
        // its single merchant credential (config, not per-tenant): LiqPay unless PlatformBilling:Provider
        // names another. A separate context from the client→studio Payments module.
        services.AddPlatformBillingProvider(configuration);

        // #3180d — webhook reconciliation: the authoritative async result path. The token hasher is
        // stateless (singleton); the repositories and callback log share the scoped PlatformDbContext so the
        // handler commits the transition, the new payment method, and the dedup row in one transaction.
        services.AddSingleton<FlowOS.Modules.Platform.Application.Billing.IBillingTokenHasher,
            FlowOS.Modules.Platform.Infrastructure.Billing.Sha256BillingTokenHasher>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.IBillingPaymentMethodRepository,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.BillingPaymentMethodRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.IBillingCallbackLog,
            FlowOS.Modules.Platform.Infrastructure.Billing.BillingCallbackLog>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.ReconcileBillingWebhookHandler>();

        // #3180f — the renewal scheduler + trial-lapse worker: the FIRST real outbound HTTP in platform
        // billing. The charge parameters (price, description, callback URL) come from PlatformBillingOptions;
        // the transport that posts the charge is registered with the acquirer above; the scheduler is a
        // hosted service driving InitiateSubscriptionChargeHandler per due subject in its own scope.
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FlowOS.Modules.Platform.Infrastructure.Billing.PlatformBillingOptions>>().Value;
            return new FlowOS.Modules.Platform.Application.Billing.SubscriptionChargeOptions(o.Description, o.ServerCallbackUrl);
        });
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.IBillingReceiptEmailResolver,
            FlowOS.Modules.Platform.Infrastructure.Billing.BillingReceiptEmailResolver>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.InitiateSubscriptionChargeHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.GetCardlessProEndHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.ListCardlessProEndsHandler>();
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
        // #5983 — the invoice detail: one Application/PlatformAdmin/ query composing this module's own
        // aggregates (unlike the studio detail, no other module is involved).
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.GetSubscriptionForOperatorHandler>();
        // #5163 — the no-acquirer, bank-transfer settlement path (ADR-0020): issues an invoice, then a
        // separate human confirmation drives Activate/Renew through the same door the acquirer uses.
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.IssueSubscriptionInvoiceHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.ConfirmSubscriptionInvoiceSettlementHandler>();
        // #5985/DEC-140 — extend trial, retry a charge, stop/restart dunning, cancel on the subject's own
        // request. Subject notification is a new SubscriptionSubjectNotificationHandler consumer (Web host,
        // #4631's own pattern) reacting to the events these methods already raise — no notifier port here.
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.SubscriptionOperatorActionHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.ResolveUnansweredChargeHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Billing.OperatorProHandler>();

        // #5356 — closes the verification gap #5354 deliberately left open on DocumentSigningRequest:
        // ISignatureVerificationService dispatches by provider to whichever IQualifiedSignatureVerifier is
        // registered. Only FileKeyVerifier is wired today — DiiaSignatureVerifier is blocked on the
        // integration.diia.gov.ua third-party approval process and tracked separately, per #5356's own
        // acceptance criteria.
        services.Configure<FlowOS.Modules.Platform.Infrastructure.Subscriptions.FileKeyVerifierOptions>(
            configuration.GetSection(FlowOS.Modules.Platform.Infrastructure.Subscriptions.FileKeyVerifierOptions.SectionName));
        services.AddSingleton<FlowOS.Modules.Platform.Infrastructure.Subscriptions.IQualifiedSignatureVerifier,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.FileKeyVerifier>();
        services.AddSingleton<FlowOS.Modules.Platform.Application.Subscriptions.ISignatureVerificationService,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.SignatureVerificationService>();
        services.AddSignedArtifactStore(configuration);
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.IDocumentSigningRequestRepository,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.DocumentSigningRequestRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.StartSigningSessionHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.SubmitSignedArtifactHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.RetrySigningHandler>();
        // #6035 — Act/licence-contract PDF rendering. Stateless (holds only the embedded fonts), so a
        // singleton, like the verification service above.
        services.AddSingleton<FlowOS.Modules.Platform.Application.Subscriptions.ISigningDocumentRenderer,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.PdfSharpSigningDocumentRenderer>();
        // #6036 — the "Замовник" name a rendered signing document prints.
        services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.ISubscriptionSubjectDisplayNameResolver,
            FlowOS.Modules.Platform.Infrastructure.Subscriptions.SubscriptionSubjectDisplayNameResolver>();

        services.AddHeartbeatWorker<FlowOS.Modules.Platform.Infrastructure.Billing.SubscriptionBillingScheduler>(
            "platform-subscription-billing",
            FlowOS.Modules.Platform.Infrastructure.Billing.SubscriptionBillingScheduler.SweepInterval);

        AddSocialProviders(services, configuration);

        // #5147 — DEC-117's SMS reserve channel: the OTP entity's persistence, the TurboSMS transport
        // behind ISmsSender, and the send/verify handlers. AddHttpClient<TInterface, TImplementation>
        // mirrors the LiqPay transport above — a typed client pointed at the configured base address.
        services.Configure<FlowOS.Modules.Platform.Infrastructure.Identity.TurboSmsOptions>(
            configuration.GetSection(FlowOS.Modules.Platform.Infrastructure.Identity.TurboSmsOptions.SectionName));
        services.AddHttpClient<
            FlowOS.Modules.Platform.Application.Identity.ISmsSender,
            FlowOS.Modules.Platform.Infrastructure.Identity.TurboSmsSender>((sp, client) =>
        {
            var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FlowOS.Modules.Platform.Infrastructure.Identity.TurboSmsOptions>>().Value;
            // #5344 — the blank fallback is NOT defensive noise, it is what keeps a missing SMS setting
            // from taking down the sign-in doors. This lambda runs when the typed client is CONSTRUCTED,
            // so `new Uri("")` throws during the DI resolve of ISmsSender — before TurboSmsSender exists
            // and long before its IsConfigured guard can refuse. SendPhoneVerificationCodeHandler is a
            // parameter of both doors (#5147, #5322), so an unset key answered every sign-in with a 500.
            // Mirrors the LiqPay and Monobank transports, which have resolved blank this way all along.
            var baseUrl = string.IsNullOrWhiteSpace(o.BaseUrl)
                ? FlowOS.Modules.Platform.Infrastructure.Identity.TurboSmsOptions.DefaultBaseUrl
                : o.BaseUrl;
            client.BaseAddress = new Uri(baseUrl);
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        // #5355 — the capability question, answered WITHOUT constructing the transport above. A surface
        // that asks ISmsSender instead would resolve the typed client just to read a bool, and that
        // resolve can throw on a malformed BaseUrl (see ISmsChannelAvailability).
        services.AddSingleton<FlowOS.Modules.Platform.Application.Identity.ISmsChannelAvailability,
            FlowOS.Modules.Platform.Infrastructure.Identity.TurboSmsChannelAvailability>();

        // DEC-321 (#7585 layer 4) — «Перевірити зʼєднання» and the SMS row's «баланс ≈ N днів». The balance reader shares the sender's
        // options and base-address rule; the held reading is a singleton so the table does not call TurboSMS on every page load.
        services.AddSingleton<FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections.SmsBalanceHold>();
        services.AddHttpClient<
            FlowOS.Modules.Platform.Application.PlatformAdmin.Connections.ISmsBalanceReader,
            FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections.TurboSmsBalanceReader>((sp, client) =>
        {
            var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FlowOS.Modules.Platform.Infrastructure.Identity.TurboSmsOptions>>().Value;
            client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(o.BaseUrl)
                ? FlowOS.Modules.Platform.Infrastructure.Identity.TurboSmsOptions.DefaultBaseUrl
                : o.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddHttpClient(FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections.MonobankConnectionProbe.HttpClientName, (sp, client) =>
        {
            var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<
                FlowOS.Modules.Platform.Infrastructure.Billing.PlatformBillingOptions>>().Value;
            client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(o.MonobankApiBaseUrl) ? "https://api.monobank.ua/" : o.MonobankApiBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.Connections.IProviderConnectionProbe,
            FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections.MonobankConnectionProbe>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.Connections.IProviderConnectionProbe,
            FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections.SmsConnectionProbe>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.Connections.CheckProviderConnectionHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.Connections.GetSmsRunwayForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.IPhoneVerificationCodeRepository,
            FlowOS.Modules.Platform.Infrastructure.Identity.PhoneVerificationCodeRepository>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.IAccountPhoneConfirmation,
            FlowOS.Modules.Platform.Infrastructure.Identity.AccountPhoneConfirmationService>();
        // #5408/DEC-126 — actor-keyed, unlike IAccountPhoneConfirmation above.
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.IAccountKeyPhoneChange,
            FlowOS.Modules.Platform.Infrastructure.Identity.AccountKeyPhoneChangeService>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.SendPhoneVerificationCodeHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.VerifyPhoneVerificationCodeHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.ChangeAccountKeyPhoneConfirmHandler>();
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.RedeemAccountEmailChangeCodeHandler>();

        return services;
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

                    ExternalLoginClaims.MapGoogleEmailVerified(options.ClaimActions);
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
