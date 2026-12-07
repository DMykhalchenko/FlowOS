// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// #12320 / D52-X63b — a host's «Запропонувати зал»: the host's data, naming the teacher, a weekly series from a first date to an end date.
public sealed class HallSeekOfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Host = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid Hall = Guid.NewGuid();

    private static HallSeekOffer Offer(
        HallSeekDays days = HallSeekDays.Tuesday | HallSeekDays.Thursday,
        DateOnly? first = null,
        DateOnly? until = null,
        long quote = 60_000,
        Guid? hall = null) =>
        HallSeekOffer.Offer(
            Host, HallSeekRequestId.New(), Teacher, hall ?? Hall, days, new TimeOnly(19, 0), HallSeekDuration.OneAndHalfHours,
            first ?? new DateOnly(2026, 12, 15), until ?? new DateOnly(2026, 12, 31), quote, Now);

    private static void Refused(string code, Action act) =>
        Assert.Equal(code, Assert.Throws<InvalidOperationException>(act).Message);

    [Fact]
    public void Offer_IsTheHostsAndNamesTheTeacher()
    {
        var offer = Offer();

        Assert.Equal(Host, offer.TenantId);
        Assert.Equal(Teacher, offer.TeacherActorId);
        Assert.Equal(HallSeekOfferStatus.Offered, offer.Status);
        Assert.Equal(Now, offer.OfferedAtUtc);
        Assert.Equal(60_000, offer.QuotedKopecks);
    }

    [Fact]
    public void Occurrences_AreTheOfferedDaysBetweenTheFirstAndTheLastDate_BothIncluded()
    {
        var offer = Offer();

        Assert.Equal(
            [new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 22), new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 29), new DateOnly(2026, 12, 31)],
            offer.Occurrences());
    }

    [Fact]
    public void ASingleDate_IsOneOccasion()
    {
        var offer = Offer(HallSeekDays.Tuesday, first: new DateOnly(2026, 12, 15), until: new DateOnly(2026, 12, 15));

        Assert.Equal([new DateOnly(2026, 12, 15)], offer.Occurrences());
    }

    [Fact]
    public void ARangeWithNoOfferedDay_IsRefused() =>
        Refused("hall_seek_offer.occurrences_invalid",
            () => Offer(HallSeekDays.Sunday, first: new DateOnly(2026, 12, 15), until: new DateOnly(2026, 12, 18)));

    [Fact]
    public void ASeriesLongerThanTheCap_IsRefused() =>
        Refused("hall_seek_offer.occurrences_invalid",
            () => Offer(
                HallSeekDays.Monday | HallSeekDays.Tuesday | HallSeekDays.Wednesday | HallSeekDays.Thursday | HallSeekDays.Friday,
                until: new DateOnly(2027, 6, 30)));

    [Fact]
    public void AnEndDateBeforeTheFirst_IsRefused() =>
        Refused("hall_seek_offer.until_before_first", () => Offer(first: new DateOnly(2026, 12, 20), until: new DateOnly(2026, 12, 19)));

    [Fact]
    public void NoDay_IsRefused() =>
        Refused("hall_seek_offer.days_required", () => Offer(HallSeekDays.None));

    [Fact]
    public void NoHall_IsRefused() =>
        Refused("hall_seek_offer.hall_required", () => Offer(hall: Guid.Empty));

    [Fact]
    public void ANegativeQuote_IsRefused() =>
        Refused("hall_seek_offer.price_invalid", () => Offer(quote: -1));

    // The teacher's answer is final: only an offer still Offered can be booked, declined or closed.
    [Theory]
    [InlineData(HallSeekOfferStatus.Booked)]
    [InlineData(HallSeekOfferStatus.Declined)]
    [InlineData(HallSeekOfferStatus.Closed)]
    public void AnAnsweredOffer_TakesNoSecondAnswer(HallSeekOfferStatus first)
    {
        var offer = Offer();
        Answer(offer, first);

        Assert.Equal(first, offer.Status);
        Refused("hall_seek_offer.not_offered", () => offer.Book(Now));
        Refused("hall_seek_offer.not_offered", () => offer.Decline(Now));
        Refused("hall_seek_offer.not_offered", () => offer.Close(Now));
        Assert.Equal(first, offer.Status);
    }

    [Fact]
    public void MakingAnOffer_RaisesOneEvent_NamingTheTeacher()
    {
        var offer = Offer();

        var made = Assert.IsType<HallSeekOfferMade>(Assert.Single(offer.DomainEvents));
        Assert.Equal(offer.Id, made.OfferId);
        Assert.Equal(offer.RequestId, made.RequestId);
        Assert.Equal(Teacher, made.TeacherActorId);
        Assert.Equal(Now, made.OccurredAtUtc);
    }

    [Theory]
    [InlineData(HallSeekOfferStatus.Booked)]
    [InlineData(HallSeekOfferStatus.Declined)]
    [InlineData(HallSeekOfferStatus.Closed)]
    public void AnAnswer_RaisesItsOwnEvent_OnceAfterTheMadeEvent(HallSeekOfferStatus status)
    {
        var offer = Offer();
        var later = Now.AddHours(2);

        switch (status)
        {
            case HallSeekOfferStatus.Booked: offer.Book(later); break;
            case HallSeekOfferStatus.Declined: offer.Decline(later); break;
            default: offer.Close(later); break;
        }

        Assert.Equal(2, offer.DomainEvents.Count);
        var answered = offer.DomainEvents.Last();
        Assert.Equal(status, answered switch
        {
            HallSeekOfferBooked => HallSeekOfferStatus.Booked,
            HallSeekOfferDeclined => HallSeekOfferStatus.Declined,
            HallSeekOfferClosed => HallSeekOfferStatus.Closed,
            _ => HallSeekOfferStatus.Offered,
        });
    }

    private static void Answer(HallSeekOffer offer, HallSeekOfferStatus status)
    {
        switch (status)
        {
            case HallSeekOfferStatus.Booked:
                offer.Book(Now);
                break;
            case HallSeekOfferStatus.Declined:
                offer.Decline(Now);
                break;
            default:
                offer.Close(Now);
                break;
        }
    }
}
