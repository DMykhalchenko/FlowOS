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

    // DEC-364 item 4 — a reminder is a tenant notification resolved through the studio's roster, so a studio-less overdue class is skipped, not thrown
    // on; the tenanted overdue class beside it is still reminded, so the zero for the studio-less one is the skip and not an empty sweep.
    [Fact]
    public async Task AStudioLessOverdueOccurrence_IsSkipped_WithoutStoppingTheSweepForTheRest()
    {
        var tenantId = TenantId.New();
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Instructor");
        instructor.LinkActor(instructorActorId);
        var slot = ScheduleSlot.Create(tenantId, "Class", AFutureRange, 10, "yoga", HallId.New(), instructor.Id);

        var h = new Harness(slot, instructor, hostFallback: null);
        h.Store.Add(ActOccurrence.OpenOnSchedule(null, new AttSlotId(Guid.NewGuid()), TrustSubjectRef.From(AnActor()), Now.AddHours(-3)));
        var tenanted = OpenOnScheduleAt(tenantId, slot.Id.Value, AnActor(), Now.AddHours(-3));
        h.Store.Add(tenanted);

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, sent);
        Assert.Equal(tenanted.Id.Value.ToString(), Assert.Single(h.Attempted).CorrelationKey);
    }

    private static ActOccurrence OpenOnScheduleAt(TenantId tenantId, Guid slotId, PlatformActorId host, DateTimeOffset expectedEndAt)
        => ActOccurrence.OpenOnSchedule(tenantId, new AttSlotId(slotId), TrustSubjectRef.From(host), expectedEndAt);

    private sealed class AlwaysAssemblesProof : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }

    private sealed class Harness
    {
        public List<ActOccurrence> Store { get; } = [];
        public List<(string TemplateKey, string RecipientRef, string CorrelationKey)> Attempted { get; } = [];
        public UnclosedOccurrenceReminderSweeper Sweeper { get; }
        public Action<string, string> MarkDelivered { get; private set; } = (_, _) => { };

        public Harness(ScheduleSlot? slot, StudioInstructor? instructor, PlatformActorId? hostFallback)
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
            occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => Task.FromResult(Store.FirstOrDefault(
                    o => o.Id == ci.Arg<ActOccurrenceId>() && o.TenantId == ci.Arg<TenantId>())));

            // A real (status-aware) store — the actual mechanism the sweep's idempotency rests on, not a
            // stand-in for it. Mirrors NotificationRepository.ExistsForCorrelationAsync exactly: a one-shot
            // reminder template's row is a duplicate at ANY status (#5719); every other template only while
            // still Requested — a terminal Sent/Failed row must not block a resend.
            var store = new List<NotificationRequest>();
            var notifications = Substitute.For<INotificationRepository>();
            notifications.ExistsForCorrelationAsync(
                Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var templateKey = ci.ArgAt<string>(4);
                    var anyStatus = OneShotReminderTemplates.Contains(templateKey);
                    return store.Any(n =>
                        n.TenantId == ci.ArgAt<TenantId>(0) && n.RecipientRef == ci.ArgAt<string>(1)
                        && n.CorrelationKey == ci.ArgAt<string>(2) && n.Channel == ci.ArgAt<NotificationChannel>(3)
                        && n.TemplateKey == templateKey
                        && (anyStatus || n.Status == NotificationDeliveryStatus.Requested));
                });
            notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var r = ci.Arg<NotificationRequest>();
                    var isDuplicate = store.Any(n =>
                        n.TenantId == r.TenantId && n.RecipientRef == r.RecipientRef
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
                Substitute.For<INotificationPreferenceRepository>(),
                Substitute.For<IPlatformNotificationPreferenceRepository>(),
                Substitute.For<IQuietHoursRepository>(),
                Substitute.For<IDigestPreferenceRepository>(),
                Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

            Sweeper = new UnclosedOccurrenceReminderSweeper(
                occurrences,
                new BookingHostRecipientResolver(slots, instructors, hostResolver),
                request,
                NullLogger<UnclosedOccurrenceReminderSweeper>.Instance);
        }
    }
}
