// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Gamification;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7398 — the composition that turns a sealed class into Gamification subjects of the class's owner, fed the outbox payload exactly as it is
// stored. Who counts: present Students only; a studio's walk-in surrogate IS its CRM client; a platform actor is mapped to the studio's client
// or skipped; a teacher's class (with no studio, or in a rented studio hall) counts platform actors for the teacher.
public sealed class AttendedVisitsReconcilerTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 12, 18, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Host = PlatformActorId.New();
    private static readonly PlatformActorId TeacherId = PlatformActorId.New();
    private static readonly PlatformActorId LinkedStudent = PlatformActorId.New();
    private static readonly PlatformActorId UnknownStudent = PlatformActorId.New();
    private static readonly PlatformActorId AbsentStudent = PlatformActorId.New();

    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IAttendedVisitRepository _visits = Substitute.For<IAttendedVisitRepository>();
    private readonly List<AttendedVisit> _recorded = [];

    public AttendedVisitsReconcilerTests()
    {
        _visits.GetByOccurrenceAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => (IReadOnlyList<AttendedVisit>)_recorded.ToList());
        _visits.AddAsync(Arg.Do<AttendedVisit>(_recorded.Add), Arg.Any<CancellationToken>());
        _visits.GetAttendedAtAsync(default, default, default).ReturnsForAnyArgs([]);
    }

    private AttendedVisitsOnOccurrenceSealedHandler Handler()
    {
        var achievements = Substitute.For<IAchievementRepository>();
        var reconcile = new ReconcileAttendedVisitsHandler(
            _visits,
            new DefaultRewardRuleSource(),
            new RuleRewardGiver(new AwardPointsHandler(Substitute.For<IPointTransactionRepository>()), new GrantRuleBadgeHandler(Substitute.For<IRewardGrantRepository>()), new GrantRuleFreeClassHandler(Substitute.For<IRewardGrantRepository>()), new GrantRuleDiscountHandler(Substitute.For<IRewardGrantRepository>())),
            new UnlockAchievementHandler(achievements),
            TimeProvider.System,
            UtcWeeks());
        return new AttendedVisitsOnOccurrenceSealedHandler(
            new AttendedVisitsReconciler(new GetSealedStudentPresenceQueryHandler(_occurrences), _slots, _clients, reconcile, NullLogger<AttendedVisitsReconciler>.Instance));
    }

    private ActOccurrence Sealed(TenantId? tenant, ScheduleSlot slot, Action<ActOccurrence> roster)
    {
        var host = TrustSubjectRef.From(tenant is null ? TeacherId : Host);
        var occurrence = ActOccurrence.Open(tenant, new AttendanceSlotId(slot.Id.Value), host, Start.AddHours(1), "Hatha");
        // With no studio the teacher IS the host part (ClassLifecycleSweeper); in a studio the teacher holds a part of their own.
        if (tenant is not null)
            occurrence.RecordTeacherPresent(TrustSubjectRef.From(TeacherId), host);
        roster(occurrence);
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.SealOnTimeout(new AlwaysAssembled());
        _occurrences.FindTenantOfAsync(occurrence.Id, Arg.Any<CancellationToken>()).Returns(tenant);
        _occurrences.FindAsync(occurrence.Id, tenant, Arg.Any<CancellationToken>()).Returns(occurrence);
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        return occurrence;
    }

    private static OutboxMessage Message(ActOccurrence occurrence) =>
        OutboxMessage.For(null, typeof(OccurrenceSealed).FullName!,
            JsonSerializer.Serialize(occurrence.DomainEvents.OfType<OccurrenceSealed>().Single()), Start.AddHours(2));

    private static ScheduleSlot Slot(TenantId? tenant, SlotOwner? owner = null) =>
        ScheduleSlot.CreateHistoricalFixture(tenant, "Хатха", new TimeRange(Start, Start.AddHours(1)), 12, "Hatha", hallId: null, ownedBy: owner);

    [Fact]
    public async Task AStudiosClass_CountsTheLinkedClientAndTheWalkIn_SkipsAnActorWithNoClient_AndNeverTheTeacherOrTheAbsent()
    {
        var anna = Client.Create(Studio, "Анна", "Коваль", gdprConsentGiven: true);
        var walkIn = Guid.NewGuid();
        _clients.FindByLinkedActorAsync(Studio, LinkedStudent, Arg.Any<CancellationToken>()).Returns(anna);
        var occurrence = Sealed(Studio, Slot(Studio), o =>
        {
            var by = TrustSubjectRef.From(Host);
            o.RecordStudentPresent(TrustSubjectRef.From(LinkedStudent), by, CommitKind.Booked);
            o.RecordStudentPresent(TrustSubjectRef.From(UnknownStudent), by, CommitKind.Booked);
            o.RecordStudentPresent(TrustSubjectRef.From(Studio, new AttendanceClientId(walkIn)), by, CommitKind.WalkIn);
            o.ExpectPart(ActRole.Student, TrustSubjectRef.From(AbsentStudent));
        });

        await Handler().HandleAsync(Message(occurrence), CancellationToken.None);

        Assert.Equal(
            new[] { GamificationSubject.OfClient(anna.Id.Value), GamificationSubject.OfClient(walkIn) }.OrderBy(s => s.Id),
            _recorded.Select(v => v.Subject).OrderBy(s => s.Id));
        Assert.All(_recorded, v =>
        {
            Assert.Equal(RewardOwner.Studio(Studio), v.Owner);
            Assert.Equal(occurrence.Id.Value, v.OccurrenceId);
            Assert.Equal(Start, v.AttendedAt);
        });
    }

    [Fact]
    public async Task ATeachersClassWithNoStudio_CountsThePersonForTheTeacher_WithoutLookingInAnyCrm()
    {
        var occurrence = Sealed(null, Slot(null, SlotOwner.Practitioner(TeacherId)), o =>
            o.RecordStudentPresent(TrustSubjectRef.From(LinkedStudent), TrustSubjectRef.From(TeacherId), CommitKind.Booked));

        await Handler().HandleAsync(Message(occurrence), CancellationToken.None);

        var visit = Assert.Single(_recorded);
        Assert.Equal(GamificationSubject.OfActor(LinkedStudent), visit.Subject);
        Assert.Equal(RewardOwner.Practitioner(TeacherId), visit.Owner);
        Assert.Null(visit.TenantId);
        await _clients.DidNotReceiveWithAnyArgs().FindByLinkedActorAsync(default, default, default);
    }

    // DEC-094 hoteling — the class is held in a studio's hall and its occurrence carries the studio's tenant, but it is the teacher's class:
    // it counts for the teacher's rules, and a studio surrogate (no account) has nobody to give a teacher's reward to.
    [Fact]
    public async Task ATeachersClassInARentedStudioHall_CountsForTheTeacher_AndSkipsTheStudiosSurrogate()
    {
        var occurrence = Sealed(Studio, Slot(Studio, SlotOwner.Practitioner(TeacherId)), o =>
        {
            var by = TrustSubjectRef.From(Host);
            o.RecordStudentPresent(TrustSubjectRef.From(LinkedStudent), by, CommitKind.Booked);
            o.RecordStudentPresent(TrustSubjectRef.From(Studio, new AttendanceClientId(Guid.NewGuid())), by, CommitKind.WalkIn);
        });

        await Handler().HandleAsync(Message(occurrence), CancellationToken.None);

        var visit = Assert.Single(_recorded);
        Assert.Equal(GamificationSubject.OfActor(LinkedStudent), visit.Subject);
        Assert.Equal(RewardOwner.Practitioner(TeacherId), visit.Owner);
    }

    [Fact]
    public async Task AClassThatIsNotSealed_RecordsNothing()
    {
        var slot = Slot(Studio);
        var open = ActOccurrence.Open(Studio, new AttendanceSlotId(slot.Id.Value), TrustSubjectRef.From(Host), Start.AddHours(1), "Hatha");
        open.RecordStudentPresent(TrustSubjectRef.From(LinkedStudent), TrustSubjectRef.From(Host), CommitKind.Booked);
        _occurrences.FindTenantOfAsync(open.Id, Arg.Any<CancellationToken>()).Returns(Studio);
        _occurrences.FindAsync(open.Id, Studio, Arg.Any<CancellationToken>()).Returns(open);
        var marked = open.DomainEvents.OfType<ParticipantMarkedPresent>().Single();

        await new AttendedVisitsOnParticipantMarkedPresentHandler(
                new AttendedVisitsReconciler(new GetSealedStudentPresenceQueryHandler(_occurrences), _slots, _clients, null!, NullLogger<AttendedVisitsReconciler>.Instance))
            .HandleAsync(OutboxMessage.For(null, typeof(ParticipantMarkedPresent).FullName!, JsonSerializer.Serialize(marked), Start), CancellationToken.None);

        Assert.Empty(_recorded);
        await _slots.DidNotReceiveWithAnyArgs().FindByIdAsync(default, default);
    }

    // RES-007 — the read hands out Students who were Present and nothing else: a teacher present at the same class is not in it.
    [Fact]
    public async Task ThePresenceRead_HoldsOnlyPresentStudents_NeverTheTeacher()
    {
        var occurrence = Sealed(Studio, Slot(Studio), o =>
        {
            o.RecordStudentPresent(TrustSubjectRef.From(LinkedStudent), TrustSubjectRef.From(Host), CommitKind.Booked);
            o.ExpectPart(ActRole.Student, TrustSubjectRef.From(AbsentStudent));
        });

        var presence = await new GetSealedStudentPresenceQueryHandler(_occurrences)
            .HandleAsync(new GetSealedStudentPresenceQuery(occurrence.Id), CancellationToken.None);

        Assert.NotNull(presence);
        Assert.Equal([new PresentStudent(LinkedStudent.Value, true)], presence.Present);
    }

    // #10291 (DEC-404) — the replay of classes sealed before the live consumer: the same mapping, visits only, and a class that already
    // has a visit is not touched.
    [Fact]
    public async Task TheHistoryReplay_RecordsAPastClassAsTheLivePathWould_SkipsARecordedOne_AndGrantsNothing()
    {
        var teacherClass = Sealed(null, Slot(null, SlotOwner.Practitioner(TeacherId)), o =>
            o.RecordStudentPresent(TrustSubjectRef.From(LinkedStudent), TrustSubjectRef.From(TeacherId), CommitKind.Booked));
        var recordedClass = Sealed(null, Slot(null, SlotOwner.Practitioner(TeacherId)), o =>
            o.RecordStudentPresent(TrustSubjectRef.From(UnknownStudent), TrustSubjectRef.From(TeacherId), CommitKind.Booked));
        _occurrences.ListSealedIdsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([teacherClass.Id, recordedClass.Id]);
        _visits.GetRecordedOccurrenceIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { recordedClass.Id.Value });
        var achievements = Substitute.For<IAchievementRepository>();
        var reconciler = new AttendedVisitsReconciler(
            new GetSealedStudentPresenceQueryHandler(_occurrences), _slots, _clients,
            new ReconcileAttendedVisitsHandler(
                _visits, new DefaultRewardRuleSource(),
                new RuleRewardGiver(new AwardPointsHandler(Substitute.For<IPointTransactionRepository>()), new GrantRuleBadgeHandler(Substitute.For<IRewardGrantRepository>()), new GrantRuleFreeClassHandler(Substitute.For<IRewardGrantRepository>()), new GrantRuleDiscountHandler(Substitute.For<IRewardGrantRepository>())),
                new UnlockAchievementHandler(achievements), TimeProvider.System, UtcWeeks()),
            NullLogger<AttendedVisitsReconciler>.Instance);

        var added = await AttendedVisitsHistoryBackfill.RunAsync(
            _occurrences, _visits, reconciler, new RecordAttendedVisitHistoryHandler(_visits, TimeProvider.System), NullLogger.Instance);

        Assert.Equal(1, added);
        var visit = Assert.Single(_recorded);
        Assert.Equal(teacherClass.Id.Value, visit.OccurrenceId);
        Assert.Equal(GamificationSubject.OfActor(LinkedStudent), visit.Subject);
        Assert.Equal(RewardOwner.Practitioner(TeacherId), visit.Owner);
        await _occurrences.Received(1).ListSealedIdsAsync(AttendedVisitsHistoryBackfill.LiveSince, Arg.Any<CancellationToken>());
        Assert.Empty(achievements.ReceivedCalls());
    }

    private static IStreakTimeZone UtcWeeks()
    {
        var zone = Substitute.For<IStreakTimeZone>();
        zone.Zone.Returns(TimeZoneInfo.Utc);
        return zone;
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
