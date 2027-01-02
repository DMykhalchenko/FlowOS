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
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Adapters;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-459 — the two outbox handlers that give a drawn visit back, fed the events the aggregate itself raised, serialised as the outbox stores them.
public sealed class ReturnDrawnVisitOutboxHandlerTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 3, 10, 19, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = ClassEnd.AddHours(2);
    private static readonly DateOnly Day = new(2026, 3, 10);

    private readonly TenantId _tenant = TenantId.New();
    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly ITeacherMembershipRepository _teacherMemberships = Substitute.For<ITeacherMembershipRepository>();

    private sealed class Assembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }

    // A closed class whose one student was added afterwards and drew a visit; returns the class, the membership and who.
    private (ActOccurrence Occurrence, Membership Membership, TrustSubjectRef Student, TrustSubjectRef Teacher) AClassWithADrawnVisit()
    {
        var teacher = TrustSubjectRef.From(PlatformActorId.New());
        var student = TrustSubjectRef.From(PlatformActorId.New());
        var occurrence = ActOccurrence.Open(_tenant, SlotId.New(), TrustSubjectRef.From(PlatformActorId.New()), ClassEnd, conductor: teacher);
        occurrence.RecordTeacherPresent(teacher, teacher);
        occurrence.Seal(teacher, new Assembled());
        occurrence.AddWalkInAfterSeal(student, teacher, false, new Assembled(), Later, membershipId: Guid.NewGuid());
        occurrence.ClearDomainEvents();

        var membership = Membership.Create(_tenant, MembershipClientId.New(), "Базовий", 4,
            new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 31, 0, 0, 0, TimeSpan.Zero));
        var attendance = occurrence.Parts.Single(p => p.Subject == student).Id.Value;
        membership.TryConsumeVisit(attendance, Guid.Empty, Day, Later);

        _occurrences.FindAsync(occurrence.Id, _tenant, Arg.Any<CancellationToken>()).Returns(occurrence);
        _memberships.FindByDrawnAttendanceAsync(_tenant, attendance, Arg.Any<CancellationToken>())
            .Returns(_ => membership.ConsumedVisits.Any(v => v.AttendanceId == attendance) ? membership : null);
        return (occurrence, membership, student, teacher);
    }

    private static OutboxMessage MessageOf<TEvent>(ActOccurrence occurrence)
    {
        var raised = occurrence.DomainEvents.OfType<TEvent>().Single()!;
        return OutboxMessage.For(null, raised.GetType().FullName!, JsonSerializer.Serialize(raised, raised.GetType()), Later);
    }

    private GiveBackVisitHandler Return() => new(_memberships, _teacherMemberships, TimeProvider.System);

    private Task CorrectedAsync(OutboxMessage message) =>
        new ReturnDrawnVisitOnPresenceCorrectedHandler(new GetActOccurrenceQueryHandler(_occurrences), Return()).HandleAsync(message, CancellationToken.None);

    [Fact]
    public async Task TakingTheMarkOff_GivesTheVisitBack_AndASecondDeliveryChangesNothing()
    {
        var (occurrence, membership, student, teacher) = AClassWithADrawnVisit();
        occurrence.HostResolvePresenceAfterSeal(student, PartFulfilment.NotFulfilled, teacher, false, new Assembled(), Later);
        var message = MessageOf<OccurrencePresenceCorrected>(occurrence);

        await CorrectedAsync(message);
        await CorrectedAsync(message);

        Assert.Equal(4, membership.RemainingVisits);
        await _memberships.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The message can arrive after the person was marked again: that second mark drew nothing, so the visit stays drawn.
    [Fact]
    public async Task APersonMarkedAgainBeforeTheMessageArrives_KeepsTheVisit()
    {
        var (occurrence, membership, student, teacher) = AClassWithADrawnVisit();
        occurrence.HostResolvePresenceAfterSeal(student, PartFulfilment.NotFulfilled, teacher, false, new Assembled(), Later);
        var message = MessageOf<OccurrencePresenceCorrected>(occurrence);
        occurrence.HostResolvePresenceAfterSeal(student, PartFulfilment.Present, teacher, false, new Assembled(), Later);

        await CorrectedAsync(message);

        Assert.Equal(3, membership.RemainingVisits);
        await _memberships.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemovingAWalkIn_GivesTheVisitBack()
    {
        var (occurrence, membership, student, teacher) = AClassWithADrawnVisit();
        occurrence.RemoveWalkInPartAfterSeal(student, teacher, false, Later);

        await new ReturnDrawnVisitOnParticipantRemovedAfterSealHandler(Return())
            .HandleAsync(MessageOf<ParticipantRemovedAfterSeal>(occurrence), CancellationToken.None);

        Assert.Equal(4, membership.RemainingVisits);
    }

    // A message stored before the part was carried: nothing is looked up.
    [Fact]
    public async Task AMessageNamingNoAttendance_ReturnsNothing()
    {
        var (occurrence, membership, student, teacher) = AClassWithADrawnVisit();
        occurrence.HostResolvePresenceAfterSeal(student, PartFulfilment.NotFulfilled, teacher, false, new Assembled(), Later);
        var raised = occurrence.DomainEvents.OfType<OccurrencePresenceCorrected>().Single() with { AttendanceId = Guid.Empty };

        await CorrectedAsync(OutboxMessage.For(null, typeof(OccurrencePresenceCorrected).FullName!, JsonSerializer.Serialize(raised), Later));

        Assert.Equal(3, membership.RemainingVisits);
        await _memberships.DidNotReceiveWithAnyArgs().FindByDrawnAttendanceAsync(default, default, default);
    }
}
