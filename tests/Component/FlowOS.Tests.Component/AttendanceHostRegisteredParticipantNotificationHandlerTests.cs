using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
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
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6126 — the notification half of epic #6122: a host-added walk-in (linked or DEC-057 surrogate) who
// carries a phone number is told to the studio side, reusing BookingHostRecipientResolver's chain. Two
// things are under test beyond wiring: which SUBJECT SHAPE resolves the CRM client (linked actor vs.
// tenant-local surrogate), and that a later self-corroboration of the SAME walk-in — which re-raises the
// identical ParticipantMarkedPresent shape via ConfirmOwnPresence/CorroborateWalkInAfterSeal — does not
// notify a second time.
public sealed class AttendanceHostRegisteredParticipantNotificationHandlerTests
{
    private static readonly TimeRange AFutureRange = new(
        DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1));

    private sealed record Built(
        AttendanceHostRegisteredParticipantNotificationHandler Handler,
        List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, IReadOnlyDictionary<string, string> Parameters)> Attempted);

    private static Built Build(
        ActOccurrence? occurrence,
        ScheduleSlot? slot,
        StudioInstructor? instructor,
        PlatformActorId? hostFallback,
        Client? client,
        bool telegramBound = true)
    {
        var attempted = new List<(NotificationChannel, string, string, IReadOnlyDictionary<string, string>)>();

        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(occurrence));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(slot));

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(client));
        clients.FindByLinkedActorAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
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
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var resolvedActor = instructor?.LinkedActorId ?? hostFallback;

        var handler = new AttendanceHostRegisteredParticipantNotificationHandler(
            occurrences,
            clients,
            slots,
            new BookingHostRecipientResolver(slots, instructors, hostResolver),
            HostReachability.For(resolvedActor, telegramBound),
            request,
            new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
            NullLogger<AttendanceHostRegisteredParticipantNotificationHandler>.Instance);

        return new Built(handler, attempted);
    }

    private static ScheduleSlot ASlot(TenantId tenantId, StudioInstructorId? instructorId = null, string title = "Ranok Vinyasa") =>
        ScheduleSlot.Create(tenantId, title, AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructorId);

    private static ActOccurrence AWalkInOccurrence(
        TenantId tenantId, SlotId slotId, TrustSubjectRef walkInSubject, out TrustSubjectRef hostSubject)
    {
        hostSubject = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var occurrence = ActOccurrence.Open(tenantId, slotId, hostSubject, DateTimeOffset.UtcNow.AddHours(1));
        occurrence.RecordStudentPresent(walkInSubject, hostSubject, CommitKind.WalkIn);
        return occurrence;
    }

    private static OutboxMessage AWalkInMessage(TenantId tenantId, ActOccurrenceId occurrenceId, TrustSubjectRef subject) =>
        OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Attendance.Domain.Events.ParticipantMarkedPresent",
            JsonSerializer.Serialize(new
            {
                OccurrenceId = new { Value = occurrenceId.Value },
                Role = ActRole.Student,
                Subject = new { Kind = subject.Kind, Opaque = subject.Opaque },
                CommitKind = CommitKind.WalkIn,
                OccurredAtUtc = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task HandleAsync_LinkedWalkInWithPhone_NotifiesTheResolvedHost_OnBothChannels()
    {
        var tenantId = TenantId.New();
        var walkInActorId = new PlatformActorId(Guid.NewGuid());
        var walkInSubject = TrustSubjectRef.From(walkInActorId);

        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        instructor.LinkActor(instructorActorId);
        var slot = ASlot(tenantId, instructor.Id);
        var occurrence = AWalkInOccurrence(tenantId, new SlotId(slot.Id.Value), walkInSubject, out _);
        var client = Client.Create(tenantId, "Олена", "Коваль", email: null, phone: "+380671112233", gdprConsentGiven: true);

        var built = Build(occurrence, slot, instructor, hostFallback: null, client);

        await built.Handler.HandleAsync(
            AWalkInMessage(tenantId, occurrence.Id, walkInSubject), CancellationToken.None);

        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{instructorActorId.Value}", a.RecipientRef));
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Telegram);
        Assert.All(built.Attempted, a => Assert.Equal(AttendanceHostRegisteredParticipantNotificationHandler.TemplateKey, a.TemplateKey));
        Assert.All(built.Attempted, a => Assert.Equal("Олена Коваль", a.Parameters["Name"]));
        Assert.All(built.Attempted, a => Assert.Equal("Ranok Vinyasa", a.Parameters["ClassName"]));
    }

    // DEC-057 — an unlinked walk-in's subject wraps a ClientId, not a PlatformActorId, so the CRM client
    // must resolve through IClientRepository.FindAsync, never FindByLinkedActorAsync.
    [Fact]
    public async Task HandleAsync_UnlinkedSurrogateWalkInWithPhone_ResolvesClientByClientId_AndNotifies()
    {
        var tenantId = TenantId.New();
        var clientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId.New();
        var walkInSubject = TrustSubjectRef.From(
            tenantId,
            new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(clientId.Value));

        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ASlot(tenantId);
        var occurrence = AWalkInOccurrence(tenantId, new SlotId(slot.Id.Value), walkInSubject, out _);
        var client = Client.Create(tenantId, "Ірина", "Новак", email: null, phone: "+380671112244", gdprConsentGiven: true);

        var built = Build(occurrence, slot, instructor: null, hostFallback: hostActorId, client);

        await built.Handler.HandleAsync(
            AWalkInMessage(tenantId, occurrence.Id, walkInSubject), CancellationToken.None);

        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{hostActorId.Value}", a.RecipientRef));
    }

    [Fact]
    public async Task HandleAsync_ParticipantHasNoPhone_RequestsNothing()
    {
        var tenantId = TenantId.New();
        var walkInSubject = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ASlot(tenantId);
        var occurrence = AWalkInOccurrence(tenantId, new SlotId(slot.Id.Value), walkInSubject, out _);
        var client = Client.Create(tenantId, "Тарас", "Бондар", email: "taras@example.test", phone: null, gdprConsentGiven: true);

        var built = Build(occurrence, slot, instructor: null, hostFallback: hostActorId, client);

        await built.Handler.HandleAsync(
            AWalkInMessage(tenantId, occurrence.Id, walkInSubject), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public async Task HandleAsync_NoClientResolves_RequestsNothing_DoesNotThrow()
    {
        var tenantId = TenantId.New();
        var walkInSubject = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ASlot(tenantId);
        var occurrence = AWalkInOccurrence(tenantId, new SlotId(slot.Id.Value), walkInSubject, out _);

        var built = Build(occurrence, slot, instructor: null, hostFallback: hostActorId, client: null);

        await built.Handler.HandleAsync(
            AWalkInMessage(tenantId, occurrence.Id, walkInSubject), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // #3645 already told the host at booking time — a Booked commit kind must not double-notify here.
    [Fact]
    public async Task HandleAsync_BookedCommitKind_IsNotAWalkIn_RequestsNothing()
    {
        var tenantId = TenantId.New();
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ASlot(tenantId);
        var bookedSubject = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));

        var hostSubject = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var occurrence = ActOccurrence.Open(tenantId, new SlotId(slot.Id.Value), hostSubject, DateTimeOffset.UtcNow.AddHours(1));
        occurrence.RecordStudentPresent(bookedSubject, hostSubject, CommitKind.Booked);

        var client = Client.Create(tenantId, "Марія", "Гнатюк", email: null, phone: "+380671112255", gdprConsentGiven: true);
        var built = Build(occurrence, slot, instructor: null, hostFallback: hostActorId, client);

        var message = OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Attendance.Domain.Events.ParticipantMarkedPresent",
            JsonSerializer.Serialize(new
            {
                OccurrenceId = new { Value = occurrence.Id.Value },
                Role = ActRole.Student,
                Subject = new { Kind = bookedSubject.Kind, Opaque = bookedSubject.Opaque },
                CommitKind = CommitKind.Booked,
                OccurredAtUtc = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

        await built.Handler.HandleAsync(message, CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // The same ParticipantMarkedPresent shape is re-raised when the walk-in later self-attests
    // (ConfirmOwnPresence pre-seal, CorroborateWalkInAfterSeal post-seal) — the studio was already told
    // once, at the add, and must not be told again for the participant's own corroboration.
    [Fact]
    public async Task HandleAsync_WalkInAlreadySelfAttested_RequestsNothing()
    {
        var tenantId = TenantId.New();
        var walkInSubject = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var hostActorId = new PlatformActorId(Guid.NewGuid());
        var slot = ASlot(tenantId);
        var occurrence = AWalkInOccurrence(tenantId, new SlotId(slot.Id.Value), walkInSubject, out _);
        occurrence.ConfirmOwnPresence(walkInSubject, DateTimeOffset.UtcNow);

        var client = Client.Create(tenantId, "Петро", "Іванов", email: null, phone: "+380671112266", gdprConsentGiven: true);
        var built = Build(occurrence, slot, instructor: null, hostFallback: hostActorId, client);

        await built.Handler.HandleAsync(
            AWalkInMessage(tenantId, occurrence.Id, walkInSubject), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public async Task HandleAsync_OccurrenceNoLongerFound_RequestsNothing_DoesNotThrow()
    {
        var tenantId = TenantId.New();
        var walkInSubject = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));

        var built = Build(occurrence: null, slot: null, instructor: null, hostFallback: null, client: null);

        await built.Handler.HandleAsync(
            AWalkInMessage(tenantId, ActOccurrenceId.New(), walkInSubject), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public async Task HandleAsync_UnreadablePayload_ThrowsRatherThanSwallow()
    {
        var built = Build(occurrence: null, slot: null, instructor: null, hostFallback: null, client: null);
        // Genuinely malformed JSON — "{}" would deserialize into a valid (all-default) payload whose
        // CommitKind/Role default to Booked/Host, which the filter above skips before ever dereferencing
        // the required fields, so it would not reach this test's intent.
        var message = OutboxMessage.For(
            TenantId.New(), "FlowOS.Modules.Attendance.Domain.Events.ParticipantMarkedPresent", "not valid json", DateTimeOffset.UtcNow);

        await Assert.ThrowsAnyAsync<Exception>(
            () => built.Handler.HandleAsync(message, CancellationToken.None));

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public void TemplateKey_IsRegisteredInTheTaxonomy_NotJustResolvableByDefault()
    {
        Assert.True(NotificationTaxonomy.IsRegistered(AttendanceHostRegisteredParticipantNotificationHandler.TemplateKey));
        Assert.False(NotificationTaxonomy.IsRegistered("attendance.definitely_not_a_real_key"));
    }
}
