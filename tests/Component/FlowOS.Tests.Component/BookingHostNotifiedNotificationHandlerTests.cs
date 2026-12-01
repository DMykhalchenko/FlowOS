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

// #3645 — the studio side of BookingCreated: nobody was told a booking happened until this handler.
// Covers the domain decision recorded in the handler's own header: recipient resolution is a QUERY at
// handler time (SlotId → instructor → linked actor, falling back to the tenant's Host account), not a
// change to the event's payload.
public sealed class BookingHostNotifiedNotificationHandlerTests
{
    private static readonly TimeRange AFutureRange = new(
        DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1));

    private sealed record Built(
        BookingHostNotifiedNotificationHandler Handler,
        List<(NotificationChannel Channel, string RecipientRef, IReadOnlyDictionary<string, string> Parameters)> Attempted);

    private static Built Build(
        ScheduleSlot? slot,
        StudioInstructor? instructor,
        PlatformActorId? hostFallback,
        Func<NotificationChannel, bool> tryAddSucceeds,
        bool telegramBound = true,
        bool messengerBound = false,
        Client? client = null)
    {
        var attempted = new List<(NotificationChannel, string, IReadOnlyDictionary<string, string>)>();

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
                attempted.Add((request.Channel, request.RecipientRef, request.Parameters));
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

        var handler = new BookingHostNotifiedNotificationHandler(
            new BookingHostRecipientResolver(slots, instructors, hostResolver),
            HostReachability.For(ResolvedActor(instructor, hostFallback), telegramBound, messengerBound),
            request,
            new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
            NullLogger<BookingHostNotifiedNotificationHandler>.Instance);

        return new Built(handler, attempted);
    }

    // The recipient the handler will actually resolve — the same chain BookingHostRecipientResolver walks
    // (linked instructor first, else the tenant's Host account), so the reachability substitute is keyed on
    // the person the notification is really addressed to rather than on whoever the test happened to pass.
    private static PlatformActorId? ResolvedActor(StudioInstructor? instructor, PlatformActorId? hostFallback)
        => instructor?.LinkedActorId ?? hostFallback;

    private static OutboxMessage ABookingCreatedMessage(TenantId tenantId, Guid bookingId, Guid slotId) =>
        OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Booking.Domain.Events.BookingCreated",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = tenantId.Value },
                BookingId = new { Value = bookingId },
                ClientId = new { Value = Guid.NewGuid() },
                SlotId = new { Value = slotId },
                OccurredAtUtc = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task HandleAsync_VenuelessBooking_RequestsNothing_AndDoesNotThrow()
    {
        var built = Build(slot: null, instructor: null, hostFallback: PlatformActorId.New(), tryAddSucceeds: _ => true);

        await built.Handler.HandleAsync(AVenuelessBookingCreatedMessage(), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // #6554 / DEC-119 — the REAL event, serialized, for a venue-less booking: TenantId and ClientId come out
    // as JSON null (an anonymous object with nulls would prove only what the test author assumed).
    private static OutboxMessage AVenuelessBookingCreatedMessage() =>
        OutboxMessage.For(
            tenantId: null,
            "FlowOS.Modules.Booking.Domain.Events.BookingCreated",
            JsonSerializer.Serialize(new FlowOS.Modules.Booking.Domain.Events.BookingCreated(
                TenantIdOrNull: null,
                new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(Guid.NewGuid()),
                FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(PlatformActorId.New()),
                new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(Guid.NewGuid()),
                DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task HandleAsync_LinkedInstructor_AddressesTheInstructorsActor_OnAllChannels()
    {
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        instructor.LinkActor(actorId);
        var slot = ScheduleSlot.Create(
            tenantId, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructor.Id);

        var built = Build(slot, instructor, hostFallback: null, _ => true, messengerBound: true);

        await built.Handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, slot.Id.Value), CancellationToken.None);

        Assert.Equal(3, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Telegram);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Messenger);
    }

    // #10570 / D50-S1 / DEC-354 — the host's per-booking message never carries the student's name or the
    // class title, whatever the client and slot are.
    [Fact]
    public async Task HandleAsync_KnownClientAndSlot_ParametersCarryNeitherNameNorClassName()
    {
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        instructor.LinkActor(actorId);
        var slot = ScheduleSlot.Create(
            tenantId, "Ranok Vinyasa", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructor.Id);
        var client = Client.Create(tenantId, "Олена", "Коваль", "olena@example.test", null, gdprConsentGiven: true);

        var built = Build(slot, instructor, hostFallback: null, _ => true, client: client);

        await built.Handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, slot.Id.Value), CancellationToken.None);

        Assert.NotEmpty(built.Attempted);
        Assert.All(built.Attempted, a =>
        {
            Assert.DoesNotContain("Name", a.Parameters.Keys);
            Assert.DoesNotContain("ClassName", a.Parameters.Keys);
            Assert.DoesNotContain(NotificationParameterKeys.SubjectClientId, a.Parameters.Keys);
            Assert.DoesNotContain(a.Parameters.Values, v => v.Contains("Олена") || v.Contains("Ranok"));
            Assert.True(a.Parameters.ContainsKey(NotificationParameterKeys.TargetRoute));
        });
    }

    // #4139 — the destination travels WITH the notification, decided from the branch that resolved the
    // recipient. The two cases are asserted together, in one test, because the claim is not "each has a
    // route" but "the same template key produces DIFFERENT routes for the two recipients" — two separate
    // tests would both pass on a handler that stored one constant.
    [Fact]
    public async Task HandleAsync_StoresTheDestinationForTheBranchThatResolvedTheRecipient()
    {
        var linkedTenant = TenantId.New();
        var instructor = StudioInstructor.Create(linkedTenant, "Instructor Name");
        instructor.LinkActor(new PlatformActorId(Guid.NewGuid()));
        var linkedSlot = ScheduleSlot.Create(
            linkedTenant, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructor.Id);

        var linked = Build(linkedSlot, instructor, hostFallback: null, _ => true);
        await linked.Handler.HandleAsync(
            ABookingCreatedMessage(linkedTenant, Guid.NewGuid(), linkedSlot.Id.Value), CancellationToken.None);

        var hostTenant = TenantId.New();
        var hostSlot = ScheduleSlot.Create(
            hostTenant, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New());

        var host = Build(hostSlot, instructor: null, hostFallback: new PlatformActorId(Guid.NewGuid()), _ => true);
        var hostBooking = Guid.NewGuid();
        await host.Handler.HandleAsync(
            ABookingCreatedMessage(hostTenant, hostBooking, hostSlot.Id.Value), CancellationToken.None);

        Assert.NotEmpty(linked.Attempted);
        Assert.NotEmpty(host.Attempted);

        // Every channel of one raise carries the same destination — it is a property of the recipient, not
        // of the transport.
        Assert.All(linked.Attempted, a => Assert.Equal(
            $"/me/event/{linkedSlot.Id.Value}", a.Parameters[NotificationParameterKeys.TargetRoute]));
        Assert.All(host.Attempted, a => Assert.Equal(
            $"/me/feed?group={FeedGroupPolicy.StudioId}&event={hostSlot.Id.Value}", a.Parameters[NotificationParameterKeys.TargetRoute]));

        // The collaborating instructor's route must not be the tenant-scoped one: their tenant is not the
        // notification's, so that cell would show them their OWN studio's bookings (#4132/#4135).
        Assert.NotEqual(
            host.Attempted[0].Parameters[NotificationParameterKeys.TargetRoute],
            linked.Attempted[0].Parameters[NotificationParameterKeys.TargetRoute]);
    }

    // #3893 — the gate itself. Before it, a host who had connected neither Telegram nor Messenger got a
    // request row on both, each failing `recipient_not_resolved` three retries deep — measured 4-of-4 on
    // staging. The assertion is on the SET, not the count: a count alone would pass if the one surviving
    // row were the wrong channel.
    [Fact]
    public async Task HandleAsync_HostWithNoBindings_RequestsEmailOnly()
    {
        var tenantId = TenantId.New();
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(
            tenantId, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New());

        var built = Build(slot, instructor: null, hostFallback: hostActorId, _ => true, telegramBound: false);

        await built.Handler.HandleAsync(
            ABookingCreatedMessage(tenantId, Guid.NewGuid(), slot.Id.Value), CancellationToken.None);

        var only = Assert.Single(built.Attempted);
        Assert.Equal(NotificationChannel.Email, only.Channel);
    }

    // The control the test above needs: the gate must be capable of saying YES, or "email only" would also
    // be what a filter that rejects everything produces. Same fixture, bindings present.
    [Fact]
    public async Task HandleAsync_HostWithEveryBinding_RequestsEveryChannel()
    {
        var tenantId = TenantId.New();
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(
            tenantId, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New());

        var built = Build(
            slot, instructor: null, hostFallback: hostActorId, _ => true,
            telegramBound: true, messengerBound: true);

        await built.Handler.HandleAsync(
            ABookingCreatedMessage(tenantId, Guid.NewGuid(), slot.Id.Value), CancellationToken.None);

        Assert.Equal(
            [NotificationChannel.Email, NotificationChannel.Telegram, NotificationChannel.Messenger],
            built.Attempted.Select(a => a.Channel).ToArray());
    }

    [Fact]
    public async Task HandleAsync_InstructorAssignedButNotLinked_FallsBackToHostResolver()
    {
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var hostActorId = new PlatformActorId(Guid.NewGuid());

        // DEC-032: an instructor's actor id is only set once they accept the collaboration.
        var instructor = StudioInstructor.Create(tenantId, "Unlinked Instructor");
        var slot = ScheduleSlot.Create(
            tenantId, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructor.Id);

        var built = Build(slot, instructor, hostFallback: hostActorId, _ => true);

        await built.Handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, slot.Id.Value), CancellationToken.None);

        // Two, not three: this host has no Messenger binding, so #3893 does not request a channel that
        // could only fail. What this test is about is WHICH actor is addressed, asserted below.
        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{hostActorId.Value}", a.RecipientRef));
    }

    [Fact]
    public async Task HandleAsync_NoInstructorAssigned_FallsBackToHostResolver()
    {
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var hostActorId = new PlatformActorId(Guid.NewGuid());

        var slot = ScheduleSlot.Create(
            tenantId, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New());

        var built = Build(slot, instructor: null, hostFallback: hostActorId, _ => true);

        await built.Handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, slot.Id.Value), CancellationToken.None);

        // Two, not three: this host has no Messenger binding, so #3893 does not request a channel that
        // could only fail. What this test is about is WHICH actor is addressed, asserted below.
        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{hostActorId.Value}", a.RecipientRef));
    }

    [Fact]
    public async Task HandleAsync_NobodyResolvable_RequestsNothing_DoesNotThrow()
    {
        // A studio with no linked instructor and no Host-role account at all — nobody to notify. Not a
        // bug in this event's handling; logged and skipped, same shape as a swallowed domain rejection.
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();

        var slot = ScheduleSlot.Create(
            tenantId, "Class", AFutureRange, capacity: 10, discipline: "yoga", HallId.New());

        var built = Build(slot, instructor: null, hostFallback: null, _ => true);

        await built.Handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, slot.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public async Task HandleAsync_UnreadablePayload_ThrowsRatherThanSwallow()
    {
        var built = Build(slot: null, instructor: null, hostFallback: null, _ => true);
        var message = OutboxMessage.For(
            TenantId.New(), "FlowOS.Modules.Booking.Domain.Events.BookingCreated", "{}", DateTimeOffset.UtcNow);

        await Assert.ThrowsAnyAsync<Exception>(
            () => built.Handler.HandleAsync(message, CancellationToken.None));
    }
}
