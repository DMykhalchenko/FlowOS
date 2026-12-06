// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// «Шукаю», kind 2 (D52-X63c, #12156): a space looks for a teacher — the request's own rules, one at a time.
public sealed class TeacherSeekRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly SeekWhen Evenings = new(SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, null);

    private static TeacherSeekRequest Publish(int? demand = 7, SeekWhen? when = null, TeacherSeekArrangement arrangement = TeacherSeekArrangement.InSchedule) =>
        TeacherSeekRequest.Publish(
            TenantId.New(), PlatformActorId.New(), "Vinyasa", when ?? Evenings, SessionFormat.Group, arrangement, demand, Now);

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void Publish_IsOpenForThirtyDays_AndRaisesItsEventOnce()
    {
        var request = Publish();

        Assert.Equal(TeacherSeekRequestStatus.Open, request.Status);
        Assert.Equal(Now.AddDays(30), request.ExpiresAtUtc);
        Assert.Equal(TimeSpan.FromDays(30), TeacherSeekRequest.ExpiresAfter);
        var published = Assert.Single(request.DomainEvents.OfType<TeacherSeekRequestPublished>());
        Assert.Equal(request.TenantId, published.TenantId);
        Assert.Equal("Vinyasa", published.Discipline);
    }

    [Fact]
    public void Publish_RefusesADisciplineThatIsBlank()
    {
        Assert.Equal("relationships.interest_discipline_unknown", Refusal(() =>
            TeacherSeekRequest.Publish(TenantId.New(), PlatformActorId.New(), "  ", Evenings, SessionFormat.Group, TeacherSeekArrangement.Discuss, null, Now)));
    }

    [Fact]
    public void Publish_RefusesAWhenWithNoDays()
    {
        Assert.Equal("relationships.seek_when_required", Refusal(() => Publish(when: new SeekWhen(SeekDays.None, PartsOfDay.Evening, null))));
    }

    // A space names days and a part of the day, never a minute (D52-X63c).
    [Fact]
    public void Publish_RefusesATimeOfDay()
    {
        Assert.Equal("relationships.seek_when_ambiguous", Refusal(() =>
            Publish(when: new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)))));
    }

    [Fact]
    public void Publish_RefusesAnArrangementThatIsNotOneOfTheThree()
    {
        Assert.Equal("relationships.teacher_seek_arrangement_unknown", Refusal(() => Publish(arrangement: (TeacherSeekArrangement)0)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(TeacherSeekRequest.MaxDemandCount + 1)]
    public void Publish_RefusesADemandCountOutOfRange(int demand)
    {
        Assert.Equal("relationships.teacher_seek_demand_count_invalid", Refusal(() => Publish(demand)));
    }

    [Fact]
    public void Publish_AcceptsNoDemandCount_AndZero()
    {
        Assert.Null(Publish(demand: null).DemandCount);
        Assert.Equal(0, Publish(demand: 0).DemandCount);
    }

    [Fact]
    public void Withdraw_ClosesAnOpenRequest_AndRaisesItsEvent()
    {
        var request = Publish();

        request.Withdraw(Now.AddDays(1));

        Assert.Equal(TeacherSeekRequestStatus.Withdrawn, request.Status);
        Assert.Equal(Now.AddDays(1), request.ResolvedAtUtc);
        Assert.Single(request.DomainEvents.OfType<TeacherSeekRequestWithdrawn>());
    }

    [Fact]
    public void Withdraw_RefusesARequestThatIsAlreadyClosed()
    {
        var request = Publish();
        request.Withdraw(Now);

        Assert.Equal("relationships.teacher_seek_not_open", Refusal(() => request.Withdraw(Now)));
    }

    // The boundary of «valid 30 days»: the instant it reaches ExpiresAtUtc it can be expired, one tick earlier it cannot.
    [Fact]
    public void Expire_RefusesBeforeThirtyDays_AndClosesAtThem()
    {
        var request = Publish();

        Assert.Equal("relationships.teacher_seek_not_yet_expirable", Refusal(() => request.Expire(request.ExpiresAtUtc.AddTicks(-1))));
        Assert.Equal(TeacherSeekRequestStatus.Open, request.Status);

        request.Expire(request.ExpiresAtUtc);

        Assert.Equal(TeacherSeekRequestStatus.Expired, request.Status);
        Assert.Single(request.DomainEvents.OfType<TeacherSeekRequestExpired>());
    }

    [Fact]
    public void IsOpenAt_IsFalseFromTheExpiryOn_EvenBeforeTheSweepRuns()
    {
        var request = Publish();

        Assert.True(request.IsOpenAt(request.ExpiresAtUtc.AddTicks(-1)));
        Assert.False(request.IsOpenAt(request.ExpiresAtUtc));
        Assert.True(request.IsDue(request.ExpiresAtUtc));
    }
}
