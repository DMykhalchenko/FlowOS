using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #3142 — the clock-driven open sweep. These drive the sweeper directly (the BackgroundService is a thin
// timer around it), with a real OpenOccurrenceOnScheduleHandler over a backing store so an opened
// occurrence is visible to the next existence check.
public sealed class ClassLifecycleSweeperTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task Disabled_OpensNothing()
    {
        var slot = SlotStartedAt(Now.AddMinutes(-10));
        var h = new Harness(enabled: false, candidates: [slot], host: AnActor());

        var opened = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, opened);
        Assert.Empty(h.Store);
    }

    [Fact]
    public async Task StartedClass_WithNoOccurrence_IsOpened_WithHostPending()
    {
        var slot = SlotStartedAt(Now.AddMinutes(-10));
        var h = new Harness(enabled: true, candidates: [slot], host: AnActor());

        var opened = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, opened);
        var occ = Assert.Single(h.Store);
        Assert.Equal(slot.TenantId, occ.TenantId);
        Assert.Equal(slot.ScheduledRange.EndUtc, occ.ExpectedEndAt);
        // The keystone anti-abuse rule end-to-end: the clock-opened class anchors a PENDING host.
        Assert.Equal(PartFulfilment.Pending, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    // DEC-147 (#6362) — the sweep runs once the class has begun, so the teacher it reads IS the teacher at the
    // start, and it becomes the class's conductor. The unlinked-instructor case below is the control: same
    // sweep, a teacher with no platform account, and nobody is named — the host conducts.
    [Fact]
    public async Task StartedClass_WithALinkedTeacher_NamesThatTeacherAsConductor()
    {
        var teacher = AnActor();
        var slot = SlotStartedAt(Now.AddMinutes(-10));
        var instructor = StudioInstructor.Create(slot.TenantId!.Value, "Олена Марчук");
        instructor.LinkActor(teacher);
        slot.AssignInstructor(instructor.Id);
        var h = new Harness(enabled: true, candidates: [slot], host: AnActor(), instructors: [instructor]);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(TrustSubjectRef.From(teacher), Assert.Single(h.Store).Conductor);
    }

    // DEC-254 D21-N3 / #7426 — a class led by an UNLINKED instructor (a leader who is only a name, no
    // platform account) names nobody as conductor, and its presence is marked by the HOST: the opened
    // occurrence still anchors a Pending Host part, exactly as a slot with no instructor does (the keystone
    // above). This locks the "led by an instructor → presence marked by the host" half of #7426's DoD.
    [Fact]
    public async Task StartedClass_LedByAnUnlinkedInstructor_NamesNoConductor_AndAnchorsTheHost()
    {
        var slot = SlotStartedAt(Now.AddMinutes(-10));
        var instructor = StudioInstructor.Create(slot.TenantId!.Value, "Олена Марчук");
        slot.AssignInstructor(instructor.Id);
        var h = new Harness(enabled: true, candidates: [slot], host: AnActor(), instructors: [instructor]);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        var occ = Assert.Single(h.Store);
        Assert.Null(occ.Conductor);
        Assert.Equal(PartFulfilment.Pending, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    [Fact]
    public async Task ClassAlreadyOpened_IsNotReopened()
    {
        var slot = SlotStartedAt(Now.AddMinutes(-10));
        var h = new Harness(enabled: true, candidates: [slot], host: AnActor());
        // A prior manual open (Host Present) already exists for this slot.
        h.Store.Add(ActOccurrence.Open(slot.TenantId!.Value, new AttSlotId(slot.Id.Value), TrustSubjectRef.From(AnActor()), slot.ScheduledRange.EndUtc));

        var opened = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, opened);
        var occ = Assert.Single(h.Store);
        // Untouched: the manual Present host was not overwritten by the sweep.
        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    [Fact]
    public async Task TenantWithNoHost_IsSkipped_NotAnchoredOnNobody()
    {
        var slot = SlotStartedAt(Now.AddMinutes(-10));
        var h = new Harness(enabled: true, candidates: [slot], host: null);

        var opened = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, opened);
        Assert.Empty(h.Store);
    }

    // The lookback bound is enforced by the WINDOW the sweeper asks for — it must query [now-lookback, now],
    // so enabling the switch never back-opens a class that started before the window (DoD).
    [Fact]
    public async Task Queries_OnlyTheLookbackWindow_EndingAtNow()
    {
        var h = new Harness(enabled: true, candidates: [], host: AnActor());

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        await h.Slots.Received(1).GetAllBookingOpenByDateRangeAsync(
            Now - TimeSpan.FromHours(24), Now, Arg.Any<CancellationToken>());
    }

    // DEC-364 — an independent teacher's class has no venue tenant. The clock opens it with no studio: the host part is the teacher
    // themself, Pending, and they conduct it. The host resolver is never asked (there is no studio to resolve a host in).
    [Fact]
    public async Task AStudioLessClass_IsOpened_WithTheTeacherAsPendingHostAndConductor_AndNoTenant()
    {
        var teacher = AnActor();
        var slot = StudioLessSlotStartedAt(Now.AddMinutes(-10), teacher);
        var h = new Harness(enabled: true, candidates: [slot], host: null, studioLessOn: true);

        var opened = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, opened);
        var occ = Assert.Single(h.Store);
        Assert.Null(occ.TenantIdOrNull);
        Assert.Equal(slot.ScheduledRange.EndUtc, occ.ExpectedEndAt);
        var host = Assert.Single(occ.Parts, p => p.Role == ActRole.Host);
        Assert.Equal(PartFulfilment.Pending, host.Fulfilment);
        Assert.Equal(TrustSubjectRef.From(teacher), host.Subject);
        Assert.Equal(TrustSubjectRef.From(teacher), occ.Conductor);
    }

    // The sweep runs again over the same slot (at-least-once): the studio-less class must not be opened twice.
    [Fact]
    public async Task AStudioLessClass_IsNotOpenedTwice_BySecondSweep()
    {
        var slot = StudioLessSlotStartedAt(Now.AddMinutes(-10), AnActor());
        var h = new Harness(enabled: true, candidates: [slot], host: null, studioLessOn: true);

        await h.Sweeper.SweepAsync(Now, CancellationToken.None);
        var second = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, second);
        Assert.Single(h.Store);
    }

    // The off state is what production meets until the owner flips Release.Attendance.StudioLessOccurrence: a venue-less class is skipped exactly as
    // before (#4952), and the studio class beside it — the control — is still opened, so the zero is the flag and not an empty sweep.
    [Fact]
    public async Task AStudioLessClass_IsSkipped_WhileTheFlagIsOff()
    {
        var studioSlot = SlotStartedAt(Now.AddMinutes(-10));
        var h = new Harness(enabled: true, candidates: [StudioLessSlotStartedAt(Now.AddMinutes(-10), AnActor()), studioSlot], host: AnActor());

        var opened = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(1, opened);
        Assert.Equal(studioSlot.TenantId, Assert.Single(h.Store).TenantId);
    }

    // The control for both: a studio-owned class beside it is still opened under its own tenant, so the studio-less branch did not swallow it.
    [Fact]
    public async Task AStudioLessClass_DoesNotStopTheStudioClassBesideIt()
    {
        var studioSlot = SlotStartedAt(Now.AddMinutes(-10));
        var h = new Harness(enabled: true, candidates: [StudioLessSlotStartedAt(Now.AddMinutes(-10), AnActor()), studioSlot], host: AnActor(), studioLessOn: true);

        var opened = await h.Sweeper.SweepAsync(Now, CancellationToken.None);

        Assert.Equal(2, opened);
        Assert.Equal(studioSlot.TenantId, Assert.Single(h.Store, o => o.TenantIdOrNull is not null).TenantId);
    }

    private static PlatformActorId AnActor() => PlatformActorId.New();

    private static ScheduleSlot SlotStartedAt(DateTimeOffset start)
        => ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Morning Vinyasa", new TimeRange(start, start.AddHours(1)), 10, "Vinyasa", HallId.New());

    private static ScheduleSlot StudioLessSlotStartedAt(DateTimeOffset start, PlatformActorId teacher)
        => ScheduleSlot.CreateHistoricalFixture(
            null, "Online class", new TimeRange(start, start.AddHours(1)), 10, "Vinyasa", null,
            ownedBy: SlotOwner.Practitioner(teacher), format: ClassFormat.Online, meetingLink: "https://meet.example/class");

    private sealed class Harness
    {
        public List<ActOccurrence> Store { get; } = [];
        public ClassLifecycleSweeper Sweeper { get; }
        public IScheduleSlotRepository Slots { get; }

        public Harness(bool enabled, IReadOnlyList<ScheduleSlot> candidates, PlatformActorId? host, IReadOnlyList<StudioInstructor>? instructors = null, bool studioLessOn = false)
        {
            var instructorRepository = Substitute.For<IStudioInstructorRepository>();
            instructorRepository.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns(ci => (IReadOnlyList<StudioInstructor>)(instructors ?? [])
                    .Where(i => ci.Arg<IReadOnlyList<StudioInstructorId>>().Contains(i.Id)).ToList());

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(candidates);
            Slots = slots;

            var occurrences = Substitute.For<IActOccurrenceRepository>();
            occurrences.FindBySlotAsync(Arg.Any<AttSlotId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
                .Returns(ci => Store.FirstOrDefault(o => o.SlotId == ci.Arg<AttSlotId>() && o.TenantIdOrNull == ci.Arg<TenantId?>()));
            occurrences.TryAddAsync(Arg.Any<ActOccurrence>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    Store.Add(ci.Arg<ActOccurrence>());
                    return Task.FromResult(true);
                });
            occurrences.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

            var hostResolver = Substitute.For<ITenantHostResolver>();
            hostResolver.ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(host);

            var options = Options.Create(new ClassLifecycleOptions
            {
                AutoOpenEnabled = enabled,
                LookbackWindow = TimeSpan.FromHours(24),
            });

            Sweeper = new ClassLifecycleSweeper(
                slots, instructorRepository, occurrences, hostResolver, new OpenOccurrenceOnScheduleHandler(occurrences),
                studioLessOn ? new OnlyReleaseFlagGate(ReleaseFlags.AttendanceStudioLessOccurrence) : new OffReleaseFlagGate(), options, NullLogger<ClassLifecycleSweeper>.Instance);
        }
    }
}
