// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// #12320 / D52-X63b — a teacher's «Шукаю зал» request: a person's, open for 30 days, one active per teacher (the index holds that half).
public sealed class HallSeekRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private static readonly HallSeekWhen Evenings = new(HallSeekDays.Tuesday | HallSeekDays.Thursday, HallSeekPartsOfDay.Evening, null);

    private static HallSeekRequest Publish(
        HallSeekWhen? when = null,
        HallSeekPlace? place = null,
        HallSeekDuration duration = HallSeekDuration.OneAndHalfHours,
        HallSeekArrangement arrangement = HallSeekArrangement.Regular,
        long? maxPrice = 60000,
        int people = 8,
        IReadOnlyList<string>? needs = null,
        string? discipline = "yoga") =>
        HallSeekRequest.Publish(
            Teacher, when ?? Evenings, place ?? new HallSeekPlace("kyiv", "podil"), duration, arrangement, maxPrice, people,
            needs ?? ["mats", "shower"], discipline, Now);

    private static void Refused(string code, Action act) =>
        Assert.Equal(code, Assert.Throws<InvalidOperationException>(act).Message);

    [Fact]
    public void Publish_OpensForThirtyDays_FromTheDayItIsSent()
    {
        var request = Publish();

        Assert.Equal(HallSeekStatus.Open, request.Status);
        Assert.Equal(Now, request.PublishedAtUtc);
        Assert.Equal(Now.AddDays(30), request.ExpiresAtUtc);
        Assert.Equal(TimeSpan.FromDays(30), HallSeekRequest.ExpiresAfter);
        Assert.Null(request.ResolvedAtUtc);
    }

    [Fact]
    public void Publish_IsOwnedByTheTeacher_AsAPlatformActor()
    {
        var request = Publish();

        Assert.Equal(Teacher, request.TeacherActorId);
        Assert.Equal(Teacher, request.ActorId);
    }

    [Fact]
    public void Publish_KeepsTheFieldsAsGiven()
    {
        var request = Publish();

        Assert.Equal(Evenings, request.When);
        Assert.Equal(new HallSeekPlace("kyiv", "podil"), request.Place);
        Assert.Equal(HallSeekDuration.OneAndHalfHours, request.Duration);
        Assert.Equal(HallSeekArrangement.Regular, request.Arrangement);
        Assert.Equal(60000, request.MaxHourPriceKopecks);
        Assert.Equal(8, request.People);
        Assert.Equal(["mats", "shower"], request.Needs);
        Assert.Equal("yoga", request.Discipline);
    }

    [Fact]
    public void Publish_RaisesPublished_WithTheCityAndTheExpiry()
    {
        var request = Publish();

        var raised = Assert.IsType<HallSeekRequestPublished>(Assert.Single(request.DomainEvents));
        Assert.Equal(request.Id, raised.RequestId);
        Assert.Equal(Teacher, raised.TeacherActorId);
        Assert.Equal("kyiv", raised.CitySlug);
        Assert.Equal(request.ExpiresAtUtc, raised.ExpiresAtUtc);
    }

    [Fact]
    public void Publish_TakesTimeOfDay_InPlaceOfAPart()
    {
        var request = Publish(when: new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)));

        Assert.Equal(new TimeOnly(19, 0), request.WhenTime);
        Assert.Equal(HallSeekPartsOfDay.None, request.WhenParts);
    }

    [Fact]
    public void Publish_AllowsNoPriceCeilingNoDisciplineNoNeedsAndNoDistrict()
    {
        var request = Publish(place: new HallSeekPlace("lviv", null), maxPrice: null, needs: [], discipline: null);

        Assert.Null(request.MaxHourPriceKopecks);
        Assert.Null(request.Discipline);
        Assert.Empty(request.Needs);
        Assert.Null(request.DistrictSlug);
    }

    [Fact]
    public void Publish_TrimsAndDeduplicatesNeeds_AndDropsBlankOnes()
    {
        var request = Publish(needs: [" mats ", "mats", "", "  ", "shower"]);

        Assert.Equal(["mats", "shower"], request.Needs);
    }

    [Fact]
    public void Publish_TreatsABlankDisciplineAndABlankDistrictAsNone()
    {
        var request = Publish(place: new HallSeekPlace("kyiv", "  "), discipline: "  ");

        Assert.Null(request.Discipline);
        Assert.Null(request.DistrictSlug);
    }

    [Theory]
    [InlineData(HallSeekDays.None)]
    [InlineData((HallSeekDays)128)]
    public void Publish_RefusesNoDayOrAnUnknownDay(HallSeekDays days) =>
        Refused("hall_seek.when_required", () => Publish(when: new HallSeekWhen(days, HallSeekPartsOfDay.Day, null)));

    [Fact]
    public void Publish_RefusesAWhenWithBothAPartAndATime() =>
        Refused("hall_seek.when_ambiguous", () =>
            Publish(when: new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.Day, new TimeOnly(10, 0))));

    [Fact]
    public void Publish_RefusesAWhenWithNeitherAPartNorATime() =>
        Refused("hall_seek.when_ambiguous", () =>
            Publish(when: new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.None, null)));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Publish_RefusesNoCity(string city) =>
        Refused("hall_seek.city_required", () => Publish(place: new HallSeekPlace(city, null)));

    [Fact]
    public void Publish_RefusesADurationThatIsNotOneOfTheChips() =>
        Refused("hall_seek.duration_invalid", () => Publish(duration: (HallSeekDuration)45));

    [Fact]
    public void Publish_RefusesAnUnknownArrangement() =>
        Refused("hall_seek.arrangement_unknown", () => Publish(arrangement: (HallSeekArrangement)9));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Publish_RefusesAPriceCeilingThatIsNotPositive(long price) =>
        Refused("hall_seek.price_invalid", () => Publish(maxPrice: price));

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(HallSeekRequest.MaxPeople + 1)]
    public void Publish_RefusesPeopleOutsideOneToTwoHundred(int people) =>
        Refused("hall_seek.people_invalid", () => Publish(people: people));

    [Fact]
    public void Publish_AcceptsTheEdgesOfPeople()
    {
        Assert.Equal(1, Publish(people: 1).People);
        Assert.Equal(HallSeekRequest.MaxPeople, Publish(people: HallSeekRequest.MaxPeople).People);
    }

    [Fact]
    public void Publish_RefusesMoreNeedsThanTheCap() =>
        Refused("hall_seek.needs_invalid", () =>
            Publish(needs: Enumerable.Range(0, HallSeekRequest.MaxNeeds + 1).Select(i => $"need-{i}").ToList()));

    [Fact]
    public void Publish_RefusesANeedThatIsTooLong() =>
        Refused("hall_seek.needs_invalid", () => Publish(needs: [new string('x', HallSeekRequest.MaxNeedLength + 1)]));

    [Fact]
    public void Publish_RefusesADisciplineThatIsTooLong() =>
        Refused("hall_seek.discipline_invalid", () => Publish(discipline: new string('x', HallSeekRequest.MaxDisciplineLength + 1)));

    [Fact]
    public void Renew_CountsAnotherThirtyDaysFromNow_WhileOpen()
    {
        var request = Publish();
        var later = Now.AddDays(20);

        request.Renew(later);

        Assert.Equal(later.AddDays(30), request.ExpiresAtUtc);
        Assert.Equal(HallSeekStatus.Open, request.Status);
    }

    [Fact]
    public void Renew_IsRefusedOnceTheRequestIsPastItsExpiry_EvenBeforeTheSweepReachesIt() =>
        Refused("hall_seek.not_open", () => Publish().Renew(Now.AddDays(30)));

    [Fact]
    public void Renew_IsRefusedOnAWithdrawnRequest()
    {
        var request = Publish();
        request.Withdraw(Now.AddDays(1));

        Refused("hall_seek.not_open", () => request.Renew(Now.AddDays(2)));
    }

    [Fact]
    public void IsOpenAt_IsTrueUpToTheExpiryAndFalseFromIt()
    {
        var request = Publish();

        Assert.True(request.IsOpenAt(request.ExpiresAtUtc.AddTicks(-1)));
        Assert.False(request.IsOpenAt(request.ExpiresAtUtc));
    }

    [Fact]
    public void IsDue_IsTrueFromTheExpiry_OnlyForAnOpenRequest()
    {
        var request = Publish();

        Assert.False(request.IsDue(request.ExpiresAtUtc.AddTicks(-1)));
        Assert.True(request.IsDue(request.ExpiresAtUtc));

        request.Withdraw(Now.AddDays(1));
        Assert.False(request.IsDue(request.ExpiresAtUtc.AddDays(1)));
    }

    [Fact]
    public void Withdraw_ClosesTheRequest_AndRaisesWithdrawn()
    {
        var request = Publish();
        request.ClearDomainEvents();
        var when = Now.AddDays(3);

        request.Withdraw(when);

        Assert.Equal(HallSeekStatus.Withdrawn, request.Status);
        Assert.Equal(when, request.ResolvedAtUtc);
        var raised = Assert.IsType<HallSeekRequestWithdrawn>(Assert.Single(request.DomainEvents));
        Assert.Equal(request.Id, raised.RequestId);
        Assert.Equal(Teacher, raised.TeacherActorId);
    }

    [Fact]
    public void Withdraw_IsRefusedTwice()
    {
        var request = Publish();
        request.Withdraw(Now.AddDays(1));

        Refused("hall_seek.not_open", () => request.Withdraw(Now.AddDays(2)));
    }

    [Fact]
    public void Expire_ClosesTheRequestAtItsExpiry_AndRaisesExpired()
    {
        var request = Publish();
        request.ClearDomainEvents();

        request.Expire(request.ExpiresAtUtc);

        Assert.Equal(HallSeekStatus.Expired, request.Status);
        Assert.Equal(request.ExpiresAtUtc, request.ResolvedAtUtc);
        Assert.IsType<HallSeekRequestExpired>(Assert.Single(request.DomainEvents));
    }

    [Fact]
    public void Expire_RefusesToRunEarly_SoASweepCannotCloseARequestAHostCanStillAnswer() =>
        Refused("hall_seek.not_yet_expirable", () =>
        {
            var request = Publish();
            request.Expire(request.ExpiresAtUtc.AddTicks(-1));
        });

    [Fact]
    public void Expire_IsRefusedOnAWithdrawnRequest()
    {
        var request = Publish();
        request.Withdraw(Now.AddDays(1));

        Refused("hall_seek.not_open", () => request.Expire(request.ExpiresAtUtc));
    }

    [Fact]
    public void TheRequest_CarriesNoTenant_BecauseItsOwnerIsAPerson()
    {
        Assert.False(typeof(ITenantOwned).IsAssignableFrom(typeof(HallSeekRequest)));
        Assert.DoesNotContain(
            typeof(HallSeekRequest).GetProperties(),
            p => p.PropertyType == typeof(TenantId));
    }

    // The teacher booked an offer: the request is answered and the teacher's one open request is free again.
    [Fact]
    public void Book_AnswersAnOpenRequest()
    {
        var request = Publish();

        request.Book(Now.AddDays(1));

        Assert.Equal(HallSeekStatus.Booked, request.Status);
        Assert.Equal(Now.AddDays(1), request.ResolvedAtUtc);
        Assert.False(request.IsOpenAt(Now.AddDays(1)));
        Assert.Contains(request.DomainEvents, e => e is HallSeekRequestBooked booked && booked.RequestId == request.Id && booked.OccurredAtUtc == Now.AddDays(1));
    }

    [Fact]
    public void Book_IsRefusedOnARequestThatIsNotOpen_OrIsPastItsExpiry()
    {
        var withdrawn = Publish();
        withdrawn.Withdraw(Now.AddDays(1));
        Refused("hall_seek.not_open", () => withdrawn.Book(Now.AddDays(2)));
        Refused("hall_seek.not_open", () => Publish().Book(Now.AddDays(31)));
    }

    [Fact]
    public void CloseWindowPassed_ExpiresTheRequest_OnlyOnceTheWindowIsOver()
    {
        var request = Publish();
        var windowEnd = Now.AddDays(3);

        Refused("hall_seek.not_yet_expirable", () => request.CloseWindowPassed(windowEnd, windowEnd.AddTicks(-1)));
        request.ClearDomainEvents();
        request.CloseWindowPassed(windowEnd, windowEnd);

        Assert.Equal(HallSeekStatus.Expired, request.Status);
        Assert.Equal(windowEnd, request.ResolvedAtUtc);
        Assert.Contains(request.DomainEvents, e => e is HallSeekRequestExpired);
        Refused("hall_seek.not_open", () => request.CloseWindowPassed(windowEnd, windowEnd));
    }

    [Fact]
    public void Reopen_GivesABookedRequestBack_ForWhatIsLeftOfItsOwnDays()
    {
        var request = Publish();
        request.Book(Now.AddDays(1));

        request.Reopen(Now.AddDays(2));

        Assert.Equal(HallSeekStatus.Open, request.Status);
        Assert.Null(request.ResolvedAtUtc);
        Assert.Equal(Now.AddDays(30), request.ExpiresAtUtc);
    }

    [Fact]
    public void Reopen_RefusesARequestThatIsNotBooked_OrThatRanOut()
    {
        var open = Publish();
        Refused("hall_seek.not_booked", () => open.Reopen(Now.AddDays(1)));

        var withdrawn = Publish();
        withdrawn.Withdraw(Now.AddDays(1));
        Refused("hall_seek.not_booked", () => withdrawn.Reopen(Now.AddDays(2)));

        var booked = Publish();
        booked.Book(Now.AddDays(1));
        Refused("hall_seek.not_open", () => booked.Reopen(booked.ExpiresAtUtc));
        Assert.Equal(HallSeekStatus.Booked, booked.Status);
    }
}
