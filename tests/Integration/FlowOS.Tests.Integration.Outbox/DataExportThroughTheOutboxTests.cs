using System.Diagnostics.Metrics;
using System.Text.Json;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Audit;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Privacy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4619 — the automated data-export path, driven end to end over the REAL outbox: a person asks, and the
// request comes back Completed with an artefact reference, with no operator having touched it.
//
// Against a real database because every hop's correctness lives there. The package is one row held by a
// unique index; the privacy request's terminal guard is what makes a redelivery safe; and the events that
// join the two aggregates are written by the interceptor inside the aggregates' own transactions. An
// in-memory double would have all three and prove none of them.
//
// The Notifications module is the one faked boundary, at its repositories: its own delivery machinery is
// a worker, a transport and a provider, and what this test is about is the CHOREOGRAPHY — that a
// transport verdict, and nothing earlier, is what discharges the obligation.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class DataExportThroughTheOutboxTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly Dictionary<string, byte[]> _archives = new(StringComparer.Ordinal);

    // #4698 — this suite is about the DRAIN, so the account section is deliberately absent here: its
    // content is asserted where the assembler itself is (DataExportPackageAssemblerTests).
    private readonly IAccountProfileSource _accountProfile = new NoAccount();
    private readonly List<NotificationRequest> _notifications = [];

    private string _connectionString = "";
    private bool _storeRefuses;

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_data_export_{Guid.NewGuid():N}";
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = _postgres.GetConnectionString(databaseName);

        // PlatformDbContext owns the migrations for all three tables this exercises — the privacy request,
        // the export package, and the outbox with the personal-data projection beside it.
        await using var platform = Platform();
        await platform.Database.MigrateAsync();

        // #7845 — the archive now reads Conversations too (a person's own messages), so its tables must exist here.
        await using var conversations = new ConversationsDbContext(
            new DbContextOptionsBuilder<ConversationsDbContext>().UseNpgsql(_connectionString).Options);
        await conversations.Database.MigrateAsync();

        // #7465 — and CRM's, for the private notes each space keeps about the person.
        await using var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_connectionString).Options);
        await crm.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => _postgres.DisposeAsync();

    private PlatformDbContext Platform() => new(new DbContextOptionsBuilder<PlatformDbContext>()
        .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
        .AddInterceptors(_interceptor)
        .Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_connectionString).Options);

    // ---- the wiring under test -------------------------------------------------------------------

    private INotificationRepository Notifications()
    {
        var repository = Substitute.For<INotificationRepository>();

        repository.ExistsForCorrelationAsync(
                Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(),
                Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);

        repository.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _notifications.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });

        repository.FindAsync(Arg.Any<NotificationId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var id = ci.ArgAt<NotificationId>(0);
                return Task.FromResult(_notifications.FirstOrDefault(n => n.Id == id));
            });

        return repository;
    }

    private RequestNotificationHandler RequestNotification(INotificationRepository notifications) => new(
        notifications,
        Substitute.For<INotificationPreferenceRepository>(),
        Substitute.For<IPlatformNotificationPreferenceRepository>(),
        Substitute.For<IQuietHoursRepository>(),
        Substitute.For<IDigestPreferenceRepository>(),
        Substitute.For<ITenantNotificationDefaultsRepository>(),
        TimeProvider.System);

    private async Task<int> DrainAsync(params IOutboxEventHandler[] handlers)
    {
        await using var log = Log();
        return await new OutboxDrainer(log, handlers, TimeProvider.System, NullLogger<OutboxDrainer>.Instance)
            .DrainAsync(batchSize: 50, CancellationToken.None);
    }

    // Each hop is resolved against its own context, the way the drainer resolves a scoped handler per
    // message — sharing one context across the chain would hide a change that only ever works because
    // something upstream had already tracked the entity.
    // The interceptor is what writes these in production; a test that publishes one by hand must use the
    // same (event type name, JSON payload) shape, because that pair is the entire contract a handler reads.
    private static OutboxMessage Published(object domainEvent) => OutboxMessage.For(
        null,
        domainEvent.GetType().FullName!,
        JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
        DateTimeOffset.UtcNow);

    private async Task PublishAsync(object domainEvent)
    {
        await using var log = Log();
        log.Messages.Add(Published(domainEvent));
        await log.SaveChangesAsync();
    }

    private BeginDataExportPackageAssemblyHandler Assembly(
        INotificationRepository notifications, string? baseUrl = "https://flowos.example", bool cardDeliveryRecorded = true)
    {
        var db = Platform();
        var log = Log();

        return new BeginDataExportPackageAssemblyHandler(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Account:BaseUrl"] = baseUrl })
                .Build(),
            new DataExportPackageAssembler(
                log, new ExportTrustHistoryHandler(new NoTrustLedger()), NoConversations(), NoClientNotes(), NoMarketingConsents(), NoStudentProfile(), _accountProfile, TimeProvider.System),
            new RecordingStore(_archives, () => _storeRefuses),
            new DataExportPackageRepository(db),
            new BuildDataExportPackageHandler(new DataExportPackageRepository(db), new RecordingStore(_archives, () => false)),
            // A REAL scope factory, because the handler creating its own child scope for the failure record
            // is the fix for a defect a hand-written double would not have: the shared context still holds
            // the uncommitted package, and the failing command must not be able to see it.
            OwnScopes(cardDeliveryRecorded),
            RequestNotification(notifications),
            NullLogger<BeginDataExportPackageAssemblyHandler>.Instance);
    }

    // #7845 — the export reads Conversations too; this world has none, so it reads an empty store.
    private ExportConversationsHandler NoConversations() => new(
        new EfConversationRepository(Ctx(_connectionString)),
        new EfUserMessageTemplateRepository(Ctx(_connectionString)));

    // #7465 — the export reads CRM's private notes too; this world holds none.
    private ExportClientNotesHandler NoClientNotes() => new(new ClientRepository(
        new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_connectionString).Options)));

    private static ExportStudentProfileHandler NoStudentProfile() => new(new StudentProfileRepositoryDouble());

    private ExportMarketingConsentsHandler NoMarketingConsents() => new(new ClientRepository(
        new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_connectionString).Options)));

    private static ConversationsDbContext Ctx(string connectionString) =>
        new(new DbContextOptionsBuilder<ConversationsDbContext>().UseNpgsql(connectionString).Options);

    // #12191 — the card's delivery is recorded in a child scope too. Without that handler the record throws, is logged, and the
    // package stays Built: the shape in which the e-mail tracker's own verdicts still decide, which the tests below need.
    private IServiceScopeFactory OwnScopes(bool cardDeliveryRecorded)
    {
        var services = new ServiceCollection()
            .AddScoped<IDataExportPackageRepository>(_ => new DataExportPackageRepository(Platform()))
            .AddScoped<FailDataExportPackageHandler>();
        if (cardDeliveryRecorded)
            services.AddScoped<RecordDataExportPackageDeliveredHandler>();
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    private DataExportPackageDeliveredHandler Delivered(INotificationRepository notifications) => new(
        notifications,
        new RecordDataExportPackageDeliveredHandler(new DataExportPackageRepository(Platform())),
        NullLogger<DataExportPackageDeliveredHandler>.Instance);

    private DataExportPackageUndeliverableHandler Undeliverable(INotificationRepository notifications) => new(
        notifications,
        new GetDataExportPackageByIdQueryHandler(new DataExportPackageRepository(Platform())),
        new FailDataExportPackageHandler(new DataExportPackageRepository(Platform())),
        NullLogger<DataExportPackageUndeliverableHandler>.Instance);

    // #6412 — the sibling that reacts to NotificationUndeliverable rather than a final NotificationFailed.
    private DataExportPackageUndeliverableViaNoAddressHandler UndeliverableViaNoAddress(INotificationRepository notifications) => new(
        notifications,
        new GetDataExportPackageByIdQueryHandler(new DataExportPackageRepository(Platform())),
        new FailDataExportPackageHandler(new DataExportPackageRepository(Platform())),
        NullLogger<DataExportPackageUndeliverableViaNoAddressHandler>.Instance);

    // The instant a transport verdict is stamped with: no rule reads it, so it is fixed rather than read off the wall clock.
    private static readonly DateTimeOffset VerdictAt = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    // #12191 — the person takes the file in the app, signed in: the delivery the account without an address relies on.
    private async Task TakeInAppAsync(PlatformActorId actor, DataExportPackageId package) =>
        await new TakeOwnDataExportHandler(new DataExportPackageRepository(Platform()))
            .HandleAsync(new TakeOwnDataExportCommand(actor, package, TimeProvider.System.GetUtcNow()), CancellationToken.None);

    private CompletePrivacyRequestOnPackageDeliveryHandler Completion() => new(
        new ResolvePrivacyRequestHandler(
            new PrivacyRequestRepository(Platform()),
            new OperatorAuditTrail(new OperatorAuditRepository(Platform()))),
        NullLogger<CompletePrivacyRequestOnPackageDeliveryHandler>.Instance);

    // ---- the scenario ----------------------------------------------------------------------------

    // The person's own history, spread across two studios, so a tenant-scoped read anywhere in the chain
    // would produce a plausible and incomplete dossier rather than a failure.
    private async Task<PlatformActorId> AskForAnExportAsync()
    {
        var actor = PlatformActorId.New();

        await using (var log = Log())
        {
            foreach (var (tenant, section) in new[]
                     {
                         (new TenantId(Guid.NewGuid()), "crm.client"),
                         (new TenantId(Guid.NewGuid()), "booking.booking"),
                     })
            {
                var record = PersonalDataRecord.Described(
                    PersonalDataSubject.Client(tenant, Guid.NewGuid()),
                    section,
                    JsonSerializer.Serialize(new Dictionary<string, string> { ["email"] = "ніна@example.com" }),
                    DateTimeOffset.UtcNow);
                record.ResolveActor(actor);
                log.PersonalDataRecords.Add(record);
            }

            await log.SaveChangesAsync();
        }

        await using var db = Platform();
        db.Set<PrivacyRequest>().Add(PrivacyRequest.Request(actor, PrivacyRequestType.DataExport, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        return actor;
    }

    private async Task<PrivacyRequest> RequestOfAsync(PlatformActorId actor)
    {
        await using var db = Platform();
        return await db.Set<PrivacyRequest>().AsNoTracking().SingleAsync(r => r.ActorId == actor);
    }

    private async Task<DataExportPackage?> PackageOfAsync(PlatformActorId actor)
    {
        await using var db = Platform();
        return await db.Set<DataExportPackage>().AsNoTracking().SingleOrDefaultAsync(p => p.ActorId == actor);
    }

    // The transport accepted the message. This is the ONE fact the ruling on #4539 says discharges the
    // obligation — not the enqueue two lines above it.
    // The token is minted once and never read back out of the package, so the test recovers it the only
    // way anything downstream can: from the message that was sent.
    private static string TokenOf(NotificationRequest notification) =>
        notification.Parameters![NotificationParameterKeys.TargetRoute].Split("token=")[1];

    private async Task TransportAcceptsAsync(INotificationRepository notifications)
    {
        var email = _notifications.Single(n => n.Channel == NotificationChannel.Email);
        email.MarkSent("attempt-1", "provider-message-1", DateTimeOffset.UtcNow);

        await PublishAsync(email.DomainEvents.OfType<NotificationSent>().Single());
        await DrainAsync(Delivered(notifications));
    }

    [Fact]
    public async Task ARequestBecomesADeliveredExport_WithNoOperatorTouchingIt()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();

        Assert.Equal(1, await DrainAsync(Assembly(notifications)));

        // The archive was stored, the link was minted, and the person was written to on both channels. The in-app card is
        // accepted the moment it is written, so the package is already delivered (#12191, #4539: sent, not opened).
        var package = Assert.IsType<DataExportPackage>(await PackageOfAsync(actor));
        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
        Assert.Single(_archives);

        // #12191 — an e-mail with the link, and an in-app card that opens «Приватність» and carries NO token: the card is
        // followed through the Blazor router, and its row is kept as long as the person keeps it.
        Assert.Equal(2, _notifications.Count);
        var sent = _notifications.Single(n => n.Channel == NotificationChannel.Email);
        Assert.Equal(PrivacyNotificationTemplateKeys.ExportReady, sent.TemplateKey);
        var card = _notifications.Single(n => n.Channel == NotificationChannel.InApp);
        Assert.Equal(PrivacyNotificationTemplateKeys.ExportReady, card.TemplateKey);
        Assert.Equal("/settings?active=privacy", Assert.Single(card.Parameters!).Value);

        // The link is in the BODY's parameters, not only in the letter's HTML button: a plain-text client,
        // or a host with no origin configured, would otherwise receive a letter promising a link and
        // carrying none — and the send would still complete the obligation.
        Assert.Equal(
            $"https://flowos.example/privacy/export/{package.Id.Value}?token={Uri.EscapeDataString(TokenOf(sent))}",
            sent.Parameters!["DownloadUrl"]);

        // The completion is the delivered event's consumer, so the request closes once that drains.
        Assert.Equal(PrivacyRequestStatus.Requested, (await RequestOfAsync(actor)).Status);
        Assert.Equal(1, await DrainAsync(Completion()));

        // The e-mail accepted afterwards is the same delivery again: nothing new to complete.
        await TransportAcceptsAsync(notifications);
        Assert.Equal(DataExportPackageStatus.Delivered, (await PackageOfAsync(actor))!.Status);
        Assert.Equal(0, await DrainAsync(Completion()));

        var request = await RequestOfAsync(actor);
        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
        Assert.Equal("system:data-export", request.ResolvedBy);

        // The artefact points at the handover WITHOUT the credential: this value is rendered in the
        // platform privacy queue, where a tokenised link would be a working key for every operator.
        Assert.Equal($"/privacy/export/{package.Id.Value}", request.ArtifactReference);
        Assert.DoesNotContain("token", request.ArtifactReference!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ARedeliveredRequest_AssemblesNothingASecondTime()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();

        await DrainAsync(Assembly(notifications));

        var package = (await PackageOfAsync(actor))!;

        // Re-publish the very event the drain just handled, exactly as an at-least-once outbox does.
        await PublishAsync(new DataExportRequested(actor, package.PrivacyRequestId, DateTimeOffset.UtcNow));

        await DrainAsync(Assembly(notifications));

        // One archive, one package, one message: a second dossier in the bucket is stored personal data
        // nothing afterwards knows to collect.
        Assert.Single(_archives);
        Assert.Single(_notifications, n => n.Channel == NotificationChannel.Email); // #12191: plus one in-app card
        Assert.Equal(package.Id, (await PackageOfAsync(actor))!.Id);
    }

    [Fact]
    public async Task AStoreThatRefuses_FailsThePackageAndLeavesTheRequestToAHuman()
    {
        var notifications = Notifications();
        _storeRefuses = true;
        var actor = await AskForAnExportAsync();

        await DrainAsync(Assembly(notifications));

        var package = (await PackageOfAsync(actor))!;
        Assert.Equal(DataExportPackageStatus.Failed, package.Status);
        Assert.Equal("privacy.export_assembly_failed", package.FailureReason);

        // The fallback the owner ruling protects: untouched, so it is still in the operator queue.
        Assert.Equal(PrivacyRequestStatus.Requested, (await RequestOfAsync(actor)).Status);
        Assert.Empty(_notifications);
    }

    // The letter's link is built against a configured origin, and BOTH deploy composes declare
    // `Account__BaseUrl: ${Account__BaseUrl:-}` — so a host whose .env omits it has the variable set to
    // the empty string. A letter promising a link and carrying none is never sent; since #12191 the person
    // is told in the app instead, and takes the file there, which needs no origin.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task WithNoConfiguredOrigin_OnlyTheInAppCardGoes_AndDeliversTheExport(string? baseUrl)
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();

        await DrainAsync(Assembly(notifications, baseUrl));

        Assert.Equal(NotificationChannel.InApp, Assert.Single(_notifications).Channel);
        Assert.Equal(DataExportPackageStatus.Delivered, (await PackageOfAsync(actor))!.Status);
        Assert.Equal(1, await DrainAsync(Completion()));
        Assert.Equal(PrivacyRequestStatus.Completed, (await RequestOfAsync(actor)).Status);
    }

    [Fact]
    public async Task ANotificationTheTransportRejectsForGood_FailsThePackage_AndTheRequestStaysOpen()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();
        await DrainAsync(Assembly(notifications, cardDeliveryRecorded: false));

        var email = _notifications.Single(n => n.Channel == NotificationChannel.Email);
        // #6412 — a genuine transport rejection (the mailbox exists, the server refused it), not the
        // no-address case: that shape now raises NotificationUndeliverable instead, covered below.
        email.MarkFailed("attempt-1", "notification.email_mailbox_rejected", DateTimeOffset.UtcNow, willRetry: false);

        await PublishAsync(email.DomainEvents.OfType<NotificationFailed>().Last());

        await DrainAsync(Undeliverable(notifications));

        var package = (await PackageOfAsync(actor))!;
        Assert.Equal(DataExportPackageStatus.Failed, package.Status);
        Assert.Equal("privacy.export_notification_undeliverable", package.FailureReason);
        Assert.Equal(PrivacyRequestStatus.Requested, (await RequestOfAsync(actor)).Status);
    }

    // #12191 — once the card has delivered the export, the e-mail is only an extra: its rejection changes nothing.
    [Fact]
    public async Task AnEmailTheTransportRejectsAfterTheCard_LeavesTheExportDelivered()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();
        await DrainAsync(Assembly(notifications));
        Assert.Equal(1, await DrainAsync(Completion()));

        var email = _notifications.Single(n => n.Channel == NotificationChannel.Email);
        email.MarkFailed("attempt-1", "notification.email_mailbox_rejected", VerdictAt, willRetry: false);
        await PublishAsync(email.DomainEvents.OfType<NotificationFailed>().Last());
        await DrainAsync(Undeliverable(notifications));

        Assert.Equal(DataExportPackageStatus.Delivered, (await PackageOfAsync(actor))!.Status);
        Assert.Equal(PrivacyRequestStatus.Completed, (await RequestOfAsync(actor)).Status);
    }

    // #12191 — the no-address shape (a phone- or Telegram-keyed account, or one whose address was never confirmed): the
    // letter is Undeliverable, but the in-app card already handed the export over, so the request completes all the same.
    [Fact]
    public async Task ANotificationWithNoAddressAtAll_StillCompletesTheRequest_ThroughTheInAppCard()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();
        await DrainAsync(Assembly(notifications));
        Assert.Equal(1, await DrainAsync(Completion()));

        var email = _notifications.Single(n => n.Channel == NotificationChannel.Email);
        email.MarkUndeliverable("attempt-1", "recipient_has_no_email", VerdictAt);
        await PublishAsync(email.DomainEvents.OfType<NotificationUndeliverable>().Last());
        await DrainAsync(UndeliverableViaNoAddress(notifications));

        Assert.Equal(DataExportPackageStatus.Delivered, (await PackageOfAsync(actor))!.Status);
        Assert.Equal(PrivacyRequestStatus.Completed, (await RequestOfAsync(actor)).Status);
    }

    // #6412 — where the card's delivery could not be recorded, the no-address letter still fails the package exactly as a
    // transport rejection does, so the request goes to an operator rather than waiting for the stall sweep.
    [Fact]
    public async Task ANotificationWithNoAddress_WhenTheCardsDeliveryWasNotRecorded_FailsThePackage()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();
        await DrainAsync(Assembly(notifications, cardDeliveryRecorded: false));

        var email = _notifications.Single(n => n.Channel == NotificationChannel.Email);
        email.MarkUndeliverable("attempt-1", "recipient_has_no_email", VerdictAt);
        await PublishAsync(email.DomainEvents.OfType<NotificationUndeliverable>().Last());
        await DrainAsync(UndeliverableViaNoAddress(notifications));

        var package = (await PackageOfAsync(actor))!;
        Assert.Equal(DataExportPackageStatus.Failed, package.Status);
        Assert.Equal("privacy.export_notification_undeliverable", package.FailureReason);
        Assert.Equal(PrivacyRequestStatus.Requested, (await RequestOfAsync(actor)).Status);

        // The person can still take the file in the app while its window lasts, and that late delivery completes the request.
        await TakeInAppAsync(actor, package.Id);
        Assert.Equal(DataExportPackageStatus.Delivered, (await PackageOfAsync(actor))!.Status);
        Assert.Equal(1, await DrainAsync(Completion()));
        Assert.Equal(PrivacyRequestStatus.Completed, (await RequestOfAsync(actor)).Status);
    }

    // The control for the test above, and the one that matters more: MarkFailed raises its event on EVERY
    // attempt, so a tracker that acted on all of them would hand a request to a human the machine was
    // about to finish.
    [Fact]
    public async Task ARetryableDeliveryFailure_DoesNotFailThePackage()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();
        await DrainAsync(Assembly(notifications, cardDeliveryRecorded: false));

        var email = _notifications.Single(n => n.Channel == NotificationChannel.Email);
        email.MarkFailed("attempt-1", "smtp_timeout", DateTimeOffset.UtcNow, willRetry: true);

        await PublishAsync(email.DomainEvents.OfType<NotificationFailed>().Last());

        await DrainAsync(Undeliverable(notifications));

        Assert.Equal(DataExportPackageStatus.Built, (await PackageOfAsync(actor))!.Status);
    }

    // The second control: these two handlers see EVERY notification the platform delivers, and a tracker
    // that did not read the template key back would act on somebody's booking confirmation.
    [Fact]
    public async Task ADeliveredNotificationForSomethingElse_TouchesNoPackage()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();
        await DrainAsync(Assembly(notifications, cardDeliveryRecorded: false));

        var stranger = NotificationRequest.Create(
            TenantId.Platform, NotificationChannel.Email, "booking.confirmed",
            RecipientRef.ForActor(Guid.NewGuid()).ToString(),
            (await PackageOfAsync(actor))!.Id.Value.ToString(),
            channelConfigured: true,
            duplicateRequest: false);
        _notifications.Add(stranger);
        stranger.MarkSent("attempt-1", "provider-message-9", DateTimeOffset.UtcNow);

        await PublishAsync(stranger.DomainEvents.OfType<NotificationSent>().Single());

        await DrainAsync(Delivered(notifications));

        Assert.Equal(DataExportPackageStatus.Built, (await PackageOfAsync(actor))!.Status);
    }

    // #4678 — the request this scenario builds (AskForAnExportAsync) is exactly the orphan shape: a
    // PrivacyRequest with no outbox delivery and no package. Where the tests above drive assembly via
    // the outbox drain, this drives it via OrphanedDataExportRequestSweepWorker instead — proving the
    // sweep reaches the SAME outcome for a request the automation never covered, reusing the identical
    // AssembleForRequestAsync path the outbox handler above uses.
    [Fact]
    public async Task ASweptOrphanedRequest_GetsAssembledAndDelivered_JustLikeAnOutboxDelivery()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();

        var worker = new OrphanedDataExportRequestSweepWorker(
            SweepHeartbeatContext(), SweepScopeFactory(notifications), NullLogger<OrphanedDataExportRequestSweepWorker>.Instance);

        await worker.RunCycleAsync(default);

        var package = Assert.IsType<DataExportPackage>(await PackageOfAsync(actor));
        Assert.Equal(DataExportPackageStatus.Delivered, package.Status); // #12191: the in-app card delivered it
        Assert.Single(_archives);
        Assert.Single(_notifications, n => n.Channel == NotificationChannel.Email); // #12191: plus one in-app card
    }

    [Fact]
    public async Task TheSweep_NeverTouchesARequestThatAlreadyHasAPackage()
    {
        var notifications = Notifications();
        var actor = await AskForAnExportAsync();
        await DrainAsync(Assembly(notifications));
        var builtBySweep = (await PackageOfAsync(actor))!.Id;

        var worker = new OrphanedDataExportRequestSweepWorker(
            SweepHeartbeatContext(), SweepScopeFactory(notifications), NullLogger<OrphanedDataExportRequestSweepWorker>.Instance);

        await worker.RunCycleAsync(default);

        // One archive, one notification, the same package id: the sweep found nothing to do, because the
        // query it reads from excludes a request that already has a package of any status (#4678).
        Assert.Single(_archives);
        Assert.Single(_notifications, n => n.Channel == NotificationChannel.Email); // #12191: plus one in-app card
        Assert.Equal(builtBySweep, (await PackageOfAsync(actor))!.Id);
    }

    private IServiceScopeFactory SweepScopeFactory(INotificationRepository notifications, string? baseUrl = "https://flowos.example")
    {
        var services = new ServiceCollection();
        services.AddScoped<IPrivacyRequestRepository>(_ => new PrivacyRequestRepository(Platform()));
        services.AddScoped<GetOrphanedDataExportRequestsQueryHandler>();
        services.AddScoped(_ => Assembly(notifications, baseUrl));
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    // The test drives RunCycleAsync directly, never the timer loop, so the heartbeat only has to satisfy
    // PeriodicWorker's constructor — the same shape UnansweredPrivacyRequestSweepTests uses for its sibling.
    private static WorkerHeartbeatContext SweepHeartbeatContext()
    {
        var registration = new WorkerHeartbeatRegistration(
            typeof(OrphanedDataExportRequestSweepWorker),
            "privacy-orphaned-export-request-sweep",
            OrphanedDataExportRequestSweepWorker.SweepInterval,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
                OrphanedDataExportRequestSweepWorker.SweepInterval,
                WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));

        var registry = new WorkerHeartbeatRegistry(
            TimeProvider.System,
            new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

        return new WorkerHeartbeatContext(registry, [registration]);
    }

    private sealed class RecordingStore : IPrivacyExportStore
    {
        private readonly Dictionary<string, byte[]> _stored;
        private readonly Func<bool> _refuses;

        public RecordingStore(Dictionary<string, byte[]> stored, Func<bool> refuses)
        {
            _stored = stored;
            _refuses = refuses;
        }

        public Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
        {
            if (_refuses())
                throw new InvalidOperationException("the bucket is not there");

            _stored[reference] = content;
            return Task.CompletedTask;
        }

        public Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default) =>
            Task.FromResult(_stored.GetValueOrDefault(reference));

        public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
        {
            _stored.Remove(reference);
            return Task.CompletedTask;
        }
    }

    // #4698 — the same shape as NoTrustLedger above and duplicated for the same reason: each suite keeps
    // its own doubles, so neither can silently change what the other is testing against.
    private sealed class NoAccount : IAccountProfileSource
    {
        public Task<AccountProfileExport?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<AccountProfileExport?>(null);
    }

    private sealed class NoTrustLedger : ITrustLedgerRepository
    {
        public Task<TrustLedger?> FindAsync(TrustLedgerId id, CancellationToken cancellationToken) =>
            Task.FromResult<TrustLedger?>(null);

        public Task<TrustLedger?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<TrustLedger?>(null);

        public Task AddAsync(TrustLedger ledger, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

}
