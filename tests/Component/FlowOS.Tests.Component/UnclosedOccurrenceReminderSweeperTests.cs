using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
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
using Xunit;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #5624 — the second of three reminders in epic #5591. Owner ruling (2026-09-14): the teacher who ran the
// class is reminded 2h after it ends; if still unclosed 24h after it ends, both the teacher and the host
// are reminded once more, then OccurrenceTimeoutService takes over. Drives the sweeper directly (the
// PeriodicWorker is a thin timer around it), with a real RequestNotificationHandler over an in-memory
// unique-key store so the correlation-key dedup this sweep relies on for idempotency is exercised for real,
// not asserted about.
public sealed class UnclosedOccurrenceReminderSweeperTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly TimeRange AFutureRange = new(Now.AddDays(1), Now.AddDays(1).AddHours(1));

    [Fact]
    public async Task OverdueByTwoHours_NotBy24_RemindsTheTeacherOnly()
    {
        var tenantId = TenantId.New();
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Instructor");
        instructor.LinkActor(instructorActorId);
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New(), instructor.Id);

        var h = new Harness(slot, instructor, hostFallback: null);
        var occurrence = OpenOnScheduleAt(tenantId, slot.Id.Value, AnActor(), Now.AddHours(-3));
        h.Store.Add(occurrence);

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, sent);
        var only = Assert.Single(h.Attempted);
        Assert.Equal(UnclosedOccurrenceReminderSweeper.TeacherReminderTemplateKey, only.TemplateKey);
        Assert.Equal($"actor:{instructorActorId.Value}", only.RecipientRef);
        Assert.Equal(occurrence.Id.Value.ToString(), only.CorrelationKey);
    }

    [Fact]
    public async Task NotYetTwoHoursOverdue_RemindsNobody()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New());

        var h = new Harness(slot, instructor: null, hostFallback: AnActor());
        h.Store.Add(OpenOnScheduleAt(tenantId, slot.Id.Value, AnActor(), Now.AddHours(-1)));

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    // #14053 — the Host is told 12 hours after the class ends, while there is still time to close it.
    [Theory]
    [InlineData(11, false)]
    [InlineData(13, true)]
    public async Task TheHost_IsToldTwelveHoursAfterTheClass(int hoursSinceTheEnd, bool told)
    {
        var tenantId = TenantId.New();
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Instructor");
        instructor.LinkActor(instructorActorId);
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New(), instructor.Id);
        var hostActor = AnActor();

        var h = new Harness(slot, instructor, hostFallback: null);
        h.Store.Add(OpenOnScheduleAt(tenantId, slot.Id.Value, hostActor, Now.AddHours(-hoursSinceTheEnd)));

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(told, h.Attempted.Any(a =>
            a.TemplateKey == UnclosedOccurrenceReminderSweeper.EscalationTemplateKey && a.RecipientRef == $"actor:{hostActor.Value}"));
    }

    [Fact]
    public async Task OverdueBy24Hours_EscalatesToTeacherAndHost()
    {
        var tenantId = TenantId.New();
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Instructor");
        instructor.LinkActor(instructorActorId);
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New(), instructor.Id);
        var hostActor = AnActor();

        var h = new Harness(slot, instructor, hostFallback: null);
        // Simulate the ordinary flow: the 2h reminder already went out on an earlier sweep.
        var occurrence = OpenOnScheduleAt(tenantId, slot.Id.Value, hostActor, Now.AddHours(-25));
        h.Store.Add(occurrence);
        await h.Sweeper.SweepAsync(Now.AddHours(-23), CancellationToken.None);
        h.Attempted.Clear();

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(2, sent);
        Assert.Contains(h.Attempted, a =>
            a.TemplateKey == UnclosedOccurrenceReminderSweeper.EscalationTemplateKey
            && a.RecipientRef == $"actor:{instructorActorId.Value}");
        Assert.Contains(h.Attempted, a =>
            a.TemplateKey == UnclosedOccurrenceReminderSweeper.EscalationTemplateKey
            && a.RecipientRef == $"actor:{hostActor.Value}");
        // The already-sent 2h reminder must not repeat — this is the dedup, not the sweep, holding the line.
        Assert.DoesNotContain(h.Attempted, a => a.TemplateKey == UnclosedOccurrenceReminderSweeper.TeacherReminderTemplateKey);
    }

    // #14063 (D50-E6) — a practitioner's class in the hall: they are asked to close it, by both reminders, and the hall's Host by neither.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APractitionersClassInTheHall_NeverAsksTheHallsHost(bool namesALinkedInstructor)
    {
        var tenantId = TenantId.New();
        var renter = AnActor();
        var hallsHost = AnActor();
        var instructor = StudioInstructor.Create(tenantId, "Instructor");
        var named = AnActor();
        instructor.LinkActor(named);
        var slot = ScheduleSlot.CreateHistoricalFixture(
            tenantId, "Class", AFutureRange, 10, "yoga", HallId.New(), priceKopecks: 25000,
            instructorId: namesALinkedInstructor ? instructor.Id : null, ownedBy: SlotOwner.Practitioner(renter));

        var h = new Harness(slot, instructor, hostFallback: hallsHost);
        h.Store.Add(OpenOnScheduleAt(tenantId, slot.Id.Value, hallsHost, Now.AddHours(-13)));

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var leader = $"actor:{(namesALinkedInstructor ? named : renter).Value}";
        Assert.Equal(2, h.Attempted.Count);
        Assert.All(h.Attempted, a => Assert.Equal(leader, a.RecipientRef));
    }

    [Fact]
    public async Task RepeatSweepBeforeNextStage_SendsNothingNew()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New());
        var hostActor = AnActor();

        var h = new Harness(slot, instructor: null, hostFallback: hostActor);
        h.Store.Add(OpenOnScheduleAt(tenantId, slot.Id.Value, hostActor, Now.AddHours(-3)));

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);
        h.Attempted.Clear();

        // An hour later, still short of the 24h escalation — the teacher (here, the host resolved as
        // "who ran it") must not be reminded a second time for the same stage.
        var sent = await h.Sweeper.SweepAsync(Now.AddHours(1), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task DeliveredReminder_DoesNotResendOnTheNextSweep()
    {
        // #5719 — measured live on staging: the first sweep's row is DELIVERED (Requested -> Sent) between
        // sweeps, unlike RepeatSweepBeforeNextStage_SendsNothingNew above, which never advances the row's
        // status and so cannot tell a fixed dedup from a broken one.
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New());
        var hostActor = AnActor();

        var h = new Harness(slot, instructor: null, hostFallback: hostActor);
        var occurrence = OpenOnScheduleAt(tenantId, slot.Id.Value, hostActor, Now.AddHours(-3));
        h.Store.Add(occurrence);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);
        h.MarkDelivered(UnclosedOccurrenceReminderSweeper.TeacherReminderTemplateKey, occurrence.Id.Value.ToString());
        h.Attempted.Clear();

        var sent = await h.Sweeper.SweepAsync(Now.AddHours(1), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task OccurrenceClosedSinceTheLastSweep_IsNoLongerReminded()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New());
        var hostActor = AnActor();

        var h = new Harness(slot, instructor: null, hostFallback: hostActor);
        var occurrence = OpenOnScheduleAt(tenantId, slot.Id.Value, hostActor, Now.AddHours(-25));
        h.Store.Add(occurrence);

        // Sealed between sweeps (a host closed it, or OccurrenceTimeoutService won the race) — bounded
        // automatically because FindOpenPastGraceAsync only ever returns Open/Closing occurrences.
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.SealOnTimeout(new AlwaysAssemblesProof());

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    private static PlatformActorId AnActor() => PlatformActorId.New();

    // DEC-366 — the reminder of a class with no studio. The teacher is the host part of the occurrence (the sweeper that opened it anchored the class
    // on the slot's practitioner owner); there is no studio, no roster and no host beside them. Sent in their name (D42-W3), recorded with no tenant.
    private static ActOccurrence StudioLessAt(PlatformActorId teacher, DateTimeOffset expectedEndAt) =>
        ActOccurrence.OpenOnSchedule(null, new AttSlotId(Guid.NewGuid()), TrustSubjectRef.From(teacher), expectedEndAt);

    [Fact]
    public async Task AStudioLessClass_OverdueByTwoHours_RemindsTheTeacherInTheirName_WithNoTenant()
    {
        var teacher = AnActor();
        var h = new Harness(slot: null, instructor: null, hostFallback: null, teacherName: "Олена Марчук");
        var occurrence = StudioLessAt(teacher, Now.AddHours(-3));
        h.Store.Add(occurrence);

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, sent);
        var request = Assert.Single(h.Requests);
        Assert.Null(request.TenantIdOrNull);
        Assert.Equal(UnclosedOccurrenceReminderSweeper.TeacherReminderTemplateKey, request.TemplateKey);
        Assert.Equal($"actor:{teacher.Value}", request.RecipientRef);
        Assert.Equal(occurrence.Id.Value.ToString(), request.CorrelationKey);
        Assert.Equal("1", request.Parameters[NotificationParameterKeys.SenderIsTeacher]);
        Assert.Equal("Олена Марчук", request.Parameters[NotificationParameterKeys.SenderName]);
    }

    // No name found: still sent in the teacher's name (the sender falls back at send time), with no SenderName to lie with.
    [Fact]
    public async Task AStudioLessClass_WithNoNameFound_IsStillSentInTheTeachersName_WithoutAName()
    {
        var h = new Harness(slot: null, instructor: null, hostFallback: null, teacherName: null);
        h.Store.Add(StudioLessAt(AnActor(), Now.AddHours(-3)));

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var request = Assert.Single(h.Requests);
        Assert.Equal("1", request.Parameters[NotificationParameterKeys.SenderIsTeacher]);
        Assert.False(request.Parameters.ContainsKey(NotificationParameterKeys.SenderName));
    }

    // At 24 h the studio class reminds teacher AND host; here they are one person, so the escalation goes to them once, not twice.
    [Fact]
    public async Task AStudioLessClass_OverdueBy24Hours_GetsBothReminders_EachOnceToTheSamePerson()
    {
        var teacher = AnActor();
        var h = new Harness(slot: null, instructor: null, hostFallback: null);
        h.Store.Add(StudioLessAt(teacher, Now.AddHours(-25)));

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(2, h.Requests.Count);
        Assert.All(h.Requests, r => Assert.Equal($"actor:{teacher.Value}", r.RecipientRef));
        Assert.Contains(h.Requests, r => r.TemplateKey == UnclosedOccurrenceReminderSweeper.TeacherReminderTemplateKey);
        Assert.Contains(h.Requests, r => r.TemplateKey == UnclosedOccurrenceReminderSweeper.EscalationTemplateKey);
    }

    [Fact]
    public async Task AStudioLessClass_IsRemindedOnce_HoweverManyTimesTheSweepRuns()
    {
        var h = new Harness(slot: null, instructor: null, hostFallback: null);
        h.Store.Add(StudioLessAt(AnActor(), Now.AddHours(-3)));

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);
        var second = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, second);
        Assert.Single(h.Requests);
    }

    // The mark is already set (the occurrence is sealed): FindOpenPastGrace does not return it, so nothing is sent — and the studio class beside it,
    // still open, is reminded, so the zero is the seal and not a sweep that sends nothing.
    [Fact]
    public async Task AStudioLessClass_AlreadySealed_IsNotReminded_WhileAnOpenStudioClassBesideIt_Is()
    {
        var tenantId = TenantId.New();
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Instructor");
        instructor.LinkActor(instructorActorId);
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New(), instructor.Id);
        var h = new Harness(slot, instructor, hostFallback: null);
        var sealedStudioLess = StudioLessAt(AnActor(), Now.AddHours(-3));
        sealedStudioLess.ResolvePendingPartsAsNotFulfilled();
        sealedStudioLess.SealOnTimeout(new AlwaysAssemblesProof());
        h.Store.Add(sealedStudioLess);
        h.Store.Add(OpenOnScheduleAt(tenantId, slot.Id.Value, AnActor(), Now.AddHours(-3)));

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var request = Assert.Single(h.Requests);
        Assert.Equal($"actor:{instructorActorId.Value}", request.RecipientRef);
        Assert.NotNull(request.TenantIdOrNull);
    }

    private static ActOccurrence OpenOnScheduleAt(TenantId tenantId, Guid slotId, PlatformActorId host, DateTimeOffset expectedEndAt)
        => ActOccurrence.OpenOnSchedule(tenantId, new AttSlotId(slotId), TrustSubjectRef.From(host), expectedEndAt);

    private sealed class AlwaysAssemblesProof : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }

    private sealed class FakeSenderNames(string? name) : IStudioLessSenderNameResolver
    {
        public Task<string?> ResolveAsync(PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(name);
    }

    private sealed class Harness
    {
        public List<ActOccurrence> Store { get; } = [];
        public List<(string TemplateKey, string RecipientRef, string CorrelationKey)> Attempted { get; } = [];
        public UnclosedOccurrenceReminderSweeper Sweeper { get; }
        public List<NotificationRequest> Requests { get; } = [];
        public Action<string, string> MarkDelivered { get; private set; } = (_, _) => { };

        public Harness(ScheduleSlot? slot, StudioInstructor? instructor, PlatformActorId? hostFallback, string? teacherName = null)
        {
            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(slot));

            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.FindAsync(Arg.Any<StudioInstructorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(instructor));

            var hostResolver = Substitute.For<ITenantHostResolver>();
            hostResolver.ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(hostFallback));

            var occurrences = Substitute.For<IActOccurrenceRepository>();
            occurrences.FindOpenPastGraceAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var cutoff = ci.Arg<DateTimeOffset>();
                    return (IReadOnlyList<OpenOccurrenceRef>)Store
                        .Where(o => (o.Status == OccurrenceStatus.Open || o.Status == OccurrenceStatus.Closing)
                            && o.ExpectedEndAt <= cutoff)
                        .Select(o => new OpenOccurrenceRef(o.Id.Value, o.TenantIdOrNull?.Value))
                        .ToList();
                });
            occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
                .Returns(ci => Task.FromResult(Store.FirstOrDefault(
                    o => o.Id == ci.Arg<ActOccurrenceId>() && o.TenantIdOrNull == ci.Arg<TenantId?>())));

            // A real (status-aware) store — the actual mechanism the sweep's idempotency rests on, not a
            // stand-in for it. Mirrors NotificationRepository.ExistsForCorrelationAsync exactly: a one-shot
            // reminder template's row is a duplicate at ANY status (#5719); every other template only while
            // still Requested — a terminal Sent/Failed row must not block a resend.
            var store = Requests;
            var notifications = Substitute.For<INotificationRepository>();
            notifications.ExistsForCorrelationAsync(
                Arg.Any<TenantId?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var templateKey = ci.ArgAt<string>(4);
                    var anyStatus = OneShotReminderTemplates.Contains(templateKey);
                    return store.Any(n =>
                        n.TenantIdOrNull == ci.ArgAt<TenantId?>(0) && n.RecipientRef == ci.ArgAt<string>(1)
                        && n.CorrelationKey == ci.ArgAt<string>(2) && n.Channel == ci.ArgAt<NotificationChannel>(3)
                        && n.TemplateKey == templateKey
                        && (anyStatus || n.Status == NotificationDeliveryStatus.Requested));
                });
            notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var r = ci.Arg<NotificationRequest>();
                    var isDuplicate = store.Any(n =>
                        n.TenantIdOrNull == r.TenantIdOrNull && n.RecipientRef == r.RecipientRef
                        && n.CorrelationKey == r.CorrelationKey && n.Channel == r.Channel
                        && n.TemplateKey == r.TemplateKey && n.Status == NotificationDeliveryStatus.Requested);
                    if (isDuplicate)
                        return Task.FromResult(false);
                    store.Add(r);
                    Attempted.Add((r.TemplateKey, r.RecipientRef, r.CorrelationKey));
                    return Task.FromResult(true);
                });
            MarkDelivered = (templateKey, correlationKey) =>
                store.First(n => n.TemplateKey == templateKey && n.CorrelationKey == correlationKey)
                    .MarkSent("attempt-1", "msg-1", DateTimeOffset.UtcNow);

            var request = new RequestNotificationHandler(
                notifications,
                ExplicitEmailOptIn.Preferences(),
                ExplicitEmailOptIn.PlatformPreferences(),
                Substitute.For<IQuietHoursRepository>(),
                Substitute.For<IDigestPreferenceRepository>(),
                Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

            Sweeper = new UnclosedOccurrenceReminderSweeper(
                occurrences,
                new BookingHostRecipientResolver(slots, instructors, hostResolver),
                request,
                new FakeSenderNames(teacherName),
                NullLogger<UnclosedOccurrenceReminderSweeper>.Instance);
        }
    }
}
