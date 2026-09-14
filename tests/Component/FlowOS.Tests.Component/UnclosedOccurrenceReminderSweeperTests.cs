using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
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
        occurrence.Seal(new AlwaysAssemblesProof());

        var sent = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    private static PlatformActorId AnActor() => PlatformActorId.New();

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
                        .Select(o => new OpenOccurrenceRef(o.Id.Value, o.TenantId.Value))
                        .ToList();
                });
            occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => Task.FromResult(Store.FirstOrDefault(
                    o => o.Id == ci.Arg<ActOccurrenceId>() && o.TenantId == ci.Arg<TenantId>())));

            // A real unique-key store (tenant, recipient, correlation, channel, template) — the actual
            // mechanism the sweep's idempotency rests on, not a stand-in for it.
            var added = new HashSet<(Guid TenantId, string RecipientRef, string CorrelationKey, NotificationChannel Channel, string TemplateKey)>();
            var notifications = Substitute.For<INotificationRepository>();
            notifications.ExistsForCorrelationAsync(
                Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(ci => added.Contains((
                    ci.ArgAt<TenantId>(0).Value, ci.ArgAt<string>(1), ci.ArgAt<string>(2), ci.ArgAt<NotificationChannel>(3), ci.ArgAt<string>(4))));
            notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var r = ci.Arg<NotificationRequest>();
                    var key = (r.TenantId.Value, r.RecipientRef, r.CorrelationKey, r.Channel, r.TemplateKey);
                    if (!added.Add(key))
                        return Task.FromResult(false);
                    Attempted.Add((r.TemplateKey, r.RecipientRef, r.CorrelationKey));
                    return Task.FromResult(true);
                });

            var request = new RequestNotificationHandler(
                notifications,
                Substitute.For<INotificationPreferenceRepository>(),
                Substitute.For<IPlatformNotificationPreferenceRepository>(),
                Substitute.For<IQuietHoursRepository>(),
                Substitute.For<IDigestPreferenceRepository>(),
                Substitute.For<ITenantNotificationDefaultsRepository>());

            Sweeper = new UnclosedOccurrenceReminderSweeper(
                occurrences,
                new BookingHostRecipientResolver(slots, instructors, hostResolver),
                request,
                NullLogger<UnclosedOccurrenceReminderSweeper>.Instance);
        }
    }
}
