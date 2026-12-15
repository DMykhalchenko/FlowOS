using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3871 — the studio side of BookingCancelled. Two things are under test and only one of them is wiring:
// that the recipient resolves through the same chain as the booking sibling, and that the REASON CODE
// selects the right template — because a host told "someone cancelled" when in truth an unpaid hold lapsed
// has been given a false fact, which is the failure this split exists to prevent.
public sealed class BookingHostCancellationNotificationHandlerTests
{
    private static readonly TimeRange AFutureRange = new(
        DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1));

    private sealed record Built(
        BookingHostCancellationNotificationHandler Handler,
        List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, IReadOnlyDictionary<string, string> Parameters)> Attempted);

    private static Built Build(
        ScheduleSlot? slot,
        StudioInstructor? instructor,
        PlatformActorId? hostFallback,
        Func<NotificationChannel, bool>? tryAddSucceeds = null,
        bool telegramBound = true,
        Client? client = null)
    {
        tryAddSucceeds ??= _ => true;
        var attempted = new List<(NotificationChannel, string, string, IReadOnlyDictionary<string, string>)>();

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(slot));

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(client));

        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.FindAsync(Arg.Any<StudioInstructorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(instructor));

        var hostResolver = Substitute.For<ITenantHostResolver>();
        hostResolver.ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(hostFallback));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                attempted.Add((request.Channel, request.RecipientRef, request.TemplateKey, request.Parameters));
                return Task.FromResult(tryAddSucceeds(request.Channel));
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var handler = new BookingHostCancellationNotificationHandler(
            new BookingHostRecipientResolver(slots, instructors, hostResolver),
            HostReachability.For(ResolvedActor(instructor, hostFallback), telegramBound),
            request,
            clients,
            slots,
            new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
            NullLogger<BookingHostCancellationNotificationHandler>.Instance);

        return new Built(handler, attempted);
    }

    // The recipient the handler will actually resolve — the same chain BookingHostRecipientResolver walks
    // (linked instructor first, else the tenant's Host account), so the reachability substitute is keyed on
    // the person the notification is really addressed to rather than on whoever the test happened to pass.
    private static PlatformActorId? ResolvedActor(StudioInstructor? instructor, PlatformActorId? hostFallback)
        => instructor?.LinkedActorId ?? hostFallback;

    private static OutboxMessage ACancellationMessage(
        TenantId tenantId, Guid bookingId, Guid slotId, string reasonCode) =>
        OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = tenantId.Value },
                BookingId = new { Value = bookingId },
                ClientId = new { Value = Guid.NewGuid() },
                SlotId = new { Value = slotId },
                OccurredAtUtc = DateTimeOffset.UtcNow,
                ReasonCode = reasonCode,
            }),
            DateTimeOffset.UtcNow);

    private static ScheduleSlot ASlot(TenantId tenantId, StudioInstructorId? instructorId = null) =>
        ScheduleSlot.Create(
            tenantId, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructorId);

    [Fact]
    public async Task HandleAsync_LinkedInstructor_AddressesTheInstructorsActor_OnBothChannels()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        instructor.LinkActor(actorId);
        var slot = ASlot(tenantId, instructor.Id);

        var built = Build(slot, instructor, hostFallback: null);

        await built.Handler.HandleAsync(
            ACancellationMessage(tenantId, Guid.NewGuid(), slot.Id.Value, "client_request"), CancellationToken.None);

        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Telegram);
    }

    // #7328 — a walk-in admission that failed after its booking: the host who tried it was told on the spot. The control
    // beside it, the same recipient with an ordinary reason, proves the silence is the reason and not a broken setup.
    [Theory]
    [InlineData("walk_in_admission_failed", 0)]
    [InlineData("merge_duplicate", 0)]
    [InlineData("account_merge_duplicate", 0)]
    [InlineData("cancelled_by_space", 0)]
    [InlineData("client_request", 2)]
    public async Task HandleAsync_WalkInAdmissionFailed_TellsTheHostNothing_AnOrdinaryCancellationStillDoes(string reasonCode, int expectedRequests)
    {
        var tenantId = TenantId.New();
        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        instructor.LinkActor(new PlatformActorId(Guid.NewGuid()));
        var slot = ASlot(tenantId, instructor.Id);
        var built = Build(slot, instructor, hostFallback: null);

        await built.Handler.HandleAsync(
            ACancellationMessage(tenantId, Guid.NewGuid(), slot.Id.Value, reasonCode), CancellationToken.None);

        Assert.Equal(expectedRequests, built.Attempted.Count);
    }

    // #3890 — the client's name and the class title flow through as request-time Parameters, the same
    // dict for every channel of the one raise.
    [Fact]
    public async Task HandleAsync_KnownClientAndSlot_ParametersCarryNameAndClassName()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        instructor.LinkActor(actorId);
        var slot = ScheduleSlot.Create(
            tenantId, "Ranok Vinyasa", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructor.Id);
        var client = Client.Create(tenantId, "Олена", "Коваль", "olena@example.test", null, gdprConsentGiven: true);

        var built = Build(slot, instructor, hostFallback: null, client: client);

        await built.Handler.HandleAsync(
            ACancellationMessage(tenantId, Guid.NewGuid(), slot.Id.Value, "client_request"), CancellationToken.None);

        Assert.NotEmpty(built.Attempted);
        Assert.All(built.Attempted, a => Assert.Equal("Олена Коваль", a.Parameters["Name"]));
        Assert.All(built.Attempted, a => Assert.Equal("Ranok Vinyasa", a.Parameters["ClassName"]));
    }

    // #4139 — the destination travels with the notification here too, and through the SAME resolver as the
    // booking sibling, so the cancellation of a booking cannot send its recipient somewhere else than the
    // booking did. Both reason codes, because the branch decides the route and the reason code decides
    // only the template key — a route that varied with the key would be the bug this replaces.
    [Theory]
    [InlineData("client_request")]
    [InlineData("payment_expired")]
    public async Task HandleAsync_StoresTheDestinationForTheBranchThatResolvedTheRecipient(string reasonCode)
    {
        var linkedTenant = TenantId.New();
        var instructor = StudioInstructor.Create(linkedTenant, "Instructor Name");
        instructor.LinkActor(new PlatformActorId(Guid.NewGuid()));
        var linkedSlot = ASlot(linkedTenant, instructor.Id);

        var linked = Build(linkedSlot, instructor, hostFallback: null);
        await linked.Handler.HandleAsync(
            ACancellationMessage(linkedTenant, Guid.NewGuid(), linkedSlot.Id.Value, reasonCode), CancellationToken.None);

        var hostTenant = TenantId.New();
        var hostSlot = ASlot(hostTenant);
        var host = Build(hostSlot, instructor: null, hostFallback: new PlatformActorId(Guid.NewGuid()));
        var hostBooking = Guid.NewGuid();
        await host.Handler.HandleAsync(
            ACancellationMessage(hostTenant, hostBooking, hostSlot.Id.Value, reasonCode), CancellationToken.None);

        Assert.NotEmpty(linked.Attempted);
        Assert.NotEmpty(host.Attempted);
        Assert.All(linked.Attempted, a => Assert.Equal(
            $"/me/event/{linkedSlot.Id.Value}", a.Parameters[NotificationParameterKeys.TargetRoute]));
        Assert.All(host.Attempted, a => Assert.Equal(
            $"/me/feed?group={FeedGroupPolicy.StudioId}&event={hostSlot.Id.Value}", a.Parameters[NotificationParameterKeys.TargetRoute]));
    }

    [Fact]
    public async Task HandleAsync_NoLinkedInstructor_FallsBackToHostResolver()
    {
        var tenantId = TenantId.New();
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ASlot(tenantId);

        var built = Build(slot, instructor: null, hostFallback: hostActorId);

        await built.Handler.HandleAsync(
            ACancellationMessage(tenantId, Guid.NewGuid(), slot.Id.Value, "client_request"), CancellationToken.None);

        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{hostActorId.Value}", a.RecipientRef));
    }

    [Fact]
    public async Task HandleAsync_NobodyResolvable_RequestsNothing_DoesNotThrow()
    {
        var tenantId = TenantId.New();
        var slot = ASlot(tenantId);

        var built = Build(slot, instructor: null, hostFallback: null);

        await built.Handler.HandleAsync(
            ACancellationMessage(tenantId, Guid.NewGuid(), slot.Id.Value, "client_request"), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // Used to be the opposite of the booking sibling's: OutboxDrainer ran every subscriber of one message
    // inside a SINGLE try with no per-handler isolation, so a throw here would have cost a client their
    // seat release (#2559) or a studio its refund obligation (DEC-069/#3415) — the OTHER subscribers on
    // BookingCancelled — and this handler swallowed instead. OutboxDrainer now isolates each subscriber's
    // failure (#5262): a throw here is recorded on the row and retried like any other handler failure,
    // without gating the co-subscribers. So this handler now behaves like its BookingCreated sibling
    // (BookingHostNotifiedNotificationHandlerTests) — it throws rather than swallows.
    [Fact]
    public async Task HandleAsync_UnreadablePayload_ThrowsRatherThanSwallow()
    {
        var built = Build(slot: null, instructor: null, hostFallback: null);
        var message = OutboxMessage.For(
            TenantId.New(), "FlowOS.Modules.Booking.Domain.Events.BookingCancelled", "{}", DateTimeOffset.UtcNow);

        // "{}" deserializes to a payload with all-null required properties — a genuine bug (bad event
        // shape), not a domain rejection, so it must bubble. Same premise and same assertion shape as
        // BookingConfirmedNotificationHandlerTests' sibling test: which exception type surfaces depends on
        // where the null dereference happens (TenantId.Value here), not on a deliberate contract.
        await Assert.ThrowsAnyAsync<Exception>(
            () => built.Handler.HandleAsync(message, CancellationToken.None));

        Assert.Empty(built.Attempted);
    }

    // The other half: an unexpected failure DEEP in the recipient chain (a transient repository fault, not
    // a domain rejection) must also propagate rather than being swallowed, for the same reason as above.
    [Fact]
    public async Task HandleAsync_RecipientLookupThrows_PropagatesToTheDrainer()
    {
        var tenantId = TenantId.New();

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns<Task<ScheduleSlot?>>(_ => throw new TimeoutException("transient database fault"));

        var notifications = Substitute.For<INotificationRepository>();
        var handler = new BookingHostCancellationNotificationHandler(
            new BookingHostRecipientResolver(
                slots,
                Substitute.For<IStudioInstructorRepository>(),
                Substitute.For<ITenantHostResolver>()),
            HostReachability.For(actorId: null, telegramBound: false),
            new RequestNotificationHandler(
                notifications,
                ExplicitEmailOptIn.Preferences(),
                ExplicitEmailOptIn.PlatformPreferences(),
                Substitute.For<IQuietHoursRepository>(),
                Substitute.For<IDigestPreferenceRepository>(),
                Substitute.For<ITenantNotificationDefaultsRepository>(),
                TimeProvider.System),
            Substitute.For<IClientRepository>(),
            slots,
            new HostPushRequester(null!, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
            NullLogger<BookingHostCancellationNotificationHandler>.Instance);

        await Assert.ThrowsAsync<TimeoutException>(() => handler.HandleAsync(
            ACancellationMessage(tenantId, Guid.NewGuid(), Guid.NewGuid(), "client_request"),
            CancellationToken.None));

        await notifications.DidNotReceive().TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>());
    }

    // The reason-code split, end to end through the handler rather than only through TemplateKeyFor: the
    // mapping being right is worth nothing if the handler reads a different field.
    [Theory]
    [InlineData("client_request", BookingHostCancellationNotificationHandler.CancelledTemplateKey)]
    [InlineData("reschedule", BookingHostCancellationNotificationHandler.CancelledTemplateKey)]
    [InlineData("studio_closed_class", BookingHostCancellationNotificationHandler.CancelledTemplateKey)]
    [InlineData("payment_expired", BookingHostCancellationNotificationHandler.SeatReleasedTemplateKey)]
    [InlineData("payment_failed", BookingHostCancellationNotificationHandler.SeatReleasedTemplateKey)]
    // #5566 — the third automatic release. Its default is the OTHER key, so a lapse code left out of
    // LapseReasonCodes does not fail loudly: it tells the host that someone decided to leave their class.
    [InlineData("payment_never_started", BookingHostCancellationNotificationHandler.SeatReleasedTemplateKey)]
    public async Task HandleAsync_ReasonCode_SelectsTheTemplateThatTellsTheTruth(
        string reasonCode, string expectedTemplateKey)
    {
        var tenantId = TenantId.New();
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ASlot(tenantId);

        var built = Build(slot, instructor: null, hostFallback: hostActorId);

        await built.Handler.HandleAsync(
            ACancellationMessage(tenantId, Guid.NewGuid(), slot.Id.Value, reasonCode), CancellationToken.None);

        Assert.NotEmpty(built.Attempted);
        Assert.All(built.Attempted, a => Assert.Equal(expectedTemplateKey, a.TemplateKey));
    }

    // An unrecognised reason code must degrade to "a person cancelled", never to a false expiry claim.
    // Stated as its own test rather than folded into the theory above, because it is a DEFAULT and the
    // theory would otherwise read as an exhaustive list of the codes that exist.
    [Fact]
    public void TemplateKeyFor_UnknownReasonCode_DegradesToCancelled_NotToAFalseExpiry()
    {
        Assert.Equal(
            BookingHostCancellationNotificationHandler.CancelledTemplateKey,
            BookingHostCancellationNotificationHandler.TemplateKeyFor("some_future_reason_nobody_has_written_yet"));
    }

    // Outbox delivery is at-least-once, so a replay is normal traffic, not an error: the duplicate is
    // refused by the database and swallowed. The half that matters is the SECOND channel — a refusal on
    // Email must not abandon Telegram, or a redelivery would leave the host with one channel silently
    // dropped. The sibling handler has the same shape and no test for it.
    [Fact]
    public async Task HandleAsync_DuplicateOnOneChannel_StillAttemptsTheOther_AndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ASlot(tenantId);

        var built = Build(
            slot, instructor: null, hostFallback: hostActorId,
            tryAddSucceeds: channel => channel != NotificationChannel.Email);

        await built.Handler.HandleAsync(
            ACancellationMessage(tenantId, Guid.NewGuid(), slot.Id.Value, "client_request"), CancellationToken.None);

        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Telegram);
    }

    // Both keys must be classified, or they silently fall to the taxonomy's Operational/Normal DEFAULT and
    // the classification above is a claim nothing enforces. The control is in the assertion itself: an
    // unregistered key resolves too, so asserting Classify(...) alone would pass for a key that does not
    // exist — IsRegistered is what distinguishes the two.
    [Fact]
    public void BothTemplateKeys_AreRegisteredInTheTaxonomy_NotJustResolvableByDefault()
    {
        Assert.True(NotificationTaxonomy.IsRegistered(BookingHostCancellationNotificationHandler.CancelledTemplateKey));
        Assert.True(NotificationTaxonomy.IsRegistered(BookingHostCancellationNotificationHandler.SeatReleasedTemplateKey));
        Assert.False(NotificationTaxonomy.IsRegistered("booking.host_definitely_not_a_real_key"));
    }

    // #6311 / DEC-119 — a venue-less booking's cancellation serializes TenantId as JSON null. There is no
    // studio host to tell (the canceller is the class's own teacher), so nothing is attempted and nothing
    // throws. The event is the REAL one a venue-less booking raises.
    [Fact]
    public async Task HandleAsync_VenuelessCancellation_NotifiesNobody_AndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var slot = ASlot(tenantId);
        var built = Build(slot, instructor: null, hostFallback: PlatformActorId.New());
        var venueless = OutboxMessage.For(
            null,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new FlowOS.Modules.Booking.Domain.Events.BookingCancelled(
                null, FlowOS.Modules.Booking.Domain.ValueObjects.BookingId.New(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New()), new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slot.Id.Value), DateTimeOffset.UtcNow, "slot_owner_cancelled")),
            DateTimeOffset.UtcNow);

        await built.Handler.HandleAsync(venueless, CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // #7480 — a practitioner's class in a studio's hall: the cancellation carries the HALL's tenant and the student's actor, with no
    // studio Client. Reading it as a studio booking would dereference a ClientId that is not there; the studio is told nothing
    // about a person who is not its client. The event is the REAL one a rented-hall booking raises.
    [Fact]
    public async Task HandleAsync_RentedHallCancellation_NotifiesNobody_AndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var slot = ASlot(tenantId);
        var built = Build(slot, instructor: null, hostFallback: PlatformActorId.New());
        var rented = OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new FlowOS.Modules.Booking.Domain.Events.BookingCancelled(
                tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.BookingId.New(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New()), new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slot.Id.Value), new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero), "client_request")),
            new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));

        await built.Handler.HandleAsync(rented, CancellationToken.None);

        Assert.Empty(built.Attempted);
    }
}
