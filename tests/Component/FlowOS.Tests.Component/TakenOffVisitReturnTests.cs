// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #14053 — the outbox side of «came» taken off a closed class, fed the payload as the interceptor writes it (a serialised event).
public sealed class TakenOffVisitReturnTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();

    private readonly IMembershipRepository _studio = Substitute.For<IMembershipRepository>();
    private readonly ITeacherMembershipRepository _teacher = Substitute.For<ITeacherMembershipRepository>();
    private readonly TakenOffVisitReturn _visits;
    private readonly Guid _partId = Guid.NewGuid();
    private readonly Membership _membership = Membership.Create(Studio, MembershipClientId.New(), "Базовий", 4, Now.AddDays(-1), Now.AddDays(30));

    public TakenOffVisitReturnTests()
    {
        _membership.TryConsumeVisit(_partId, Guid.NewGuid(), DateOnly.FromDateTime(Now.UtcDateTime), Now);
        _studio.FindByConsumedAttendanceAsync(_partId, Studio, Arg.Any<CancellationToken>()).Returns(_membership);
        _visits = new TakenOffVisitReturn(Substitute.For<IActOccurrenceRepository>(), new ReturnVisitHandler(_studio, _teacher, TimeProvider.System));
    }

    private static OutboxMessage Message<T>(T domainEvent) =>
        OutboxMessage.For(Studio, typeof(T).FullName!, JsonSerializer.Serialize(domainEvent), Now);

    private OutboxMessage Corrected(PartFulfilment now) => Message(new OccurrencePresenceCorrected(
        ActOccurrenceId.New(), Studio, ActRole.Student, TrustSubjectRef.From(PlatformActorId.New()), TrustSubjectRef.From(PlatformActorId.New()),
        PartFulfilment.Present, now, Now, _partId));

    [Fact]
    public async Task CameTakenOff_GivesTheDrawnVisitBack()
    {
        await new ReturnVisitOnPresenceCorrectedHandler(_visits).HandleAsync(Corrected(PartFulfilment.NotFulfilled), default);

        Assert.Equal(4, _membership.RemainingVisits);
        await _studio.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CameMarked_ReturnsNothing()
    {
        await new ReturnVisitOnPresenceCorrectedHandler(_visits).HandleAsync(Corrected(PartFulfilment.Present), default);

        Assert.Equal(3, _membership.RemainingVisits);
    }

    [Fact]
    public async Task AWalkInRemoved_GivesTheDrawnVisitBack()
    {
        var removed = Message(new ParticipantRemovedAfterSeal(
            ActOccurrenceId.New(), Studio, TrustSubjectRef.From(PlatformActorId.New()), TrustSubjectRef.From(PlatformActorId.New()), Now, _partId));

        await new ReturnVisitOnParticipantRemovedHandler(_visits).HandleAsync(removed, default);

        Assert.Equal(4, _membership.RemainingVisits);
    }
}
