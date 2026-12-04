using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #12147 layer 2a — the one «Шукаю» shape (D52-X63a): «Коли», «Де», «Рівень», the stored expiry and «Подовжити».
public sealed class SeekShapeTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly RequestedWindow Tomorrow = new(Now.AddDays(1));
    private static readonly SeekWhen TueThuEvening = new(SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, null);

    private static SessionInterestRequest Request(SeekWhen when, SeekPlace? place = null, SeekLevel? level = null) =>
        SessionInterestRequest.Request(
            PlatformActorId.New(), PlatformActorId.New(), Tomorrow, when, SessionInterestRequest.DefaultFormat,
            note: null, studioHint: null, Now, place: place, level: level);

    [Fact]
    public void Request_KeepsWhenPlaceAndLevel_AndExpiresThirtyDaysAfterItWasSent()
    {
        var place = new SeekPlace("kyiv", "podil");

        var request = Request(TueThuEvening, place, SeekLevel.Beginner);

        Assert.Equal(TueThuEvening, request.When);
        Assert.Equal(place, request.Place);
        Assert.Equal(SeekLevel.Beginner, request.Level);
        Assert.Equal(Now + SessionInterestRequest.ExpiresAfter, request.ExpiresAtUtc);
        var evt = Assert.Single(request.DomainEvents.OfType<SessionInterestRequested>());
        Assert.Equal(TueThuEvening, evt.When);
        Assert.Equal(place, evt.Place);
        Assert.Equal(SeekLevel.Beginner, evt.Level);
        Assert.Equal(request.ExpiresAtUtc, evt.ExpiresAtUtc);
    }

    [Fact]
    public void Request_WithNoPlaceOrLevel_HasNeither()
    {
        var request = Request(TueThuEvening);

        Assert.Null(request.Place);
        Assert.Null(request.Level);
    }

    [Fact]
    public void Request_WithNoDay_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Request(new SeekWhen(SeekDays.None, PartsOfDay.Evening, null)));

        Assert.Equal("relationships.seek_when_required", ex.Message);
    }

    [Fact]
    public void Request_WithAnUnknownDayBit_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Request(new SeekWhen((SeekDays)128, PartsOfDay.Evening, null)));

        Assert.Equal("relationships.seek_when_required", ex.Message);
    }

    [Theory]
    [InlineData(PartsOfDay.Evening, true)]
    [InlineData(PartsOfDay.None, false)]
    public void Request_WithBothOrNeitherOfPartAndTime_Throws(PartsOfDay parts, bool withTime)
    {
        var when = new SeekWhen(SeekDays.Monday, parts, withTime ? new TimeOnly(19, 0) : null);

        var ex = Assert.Throws<InvalidOperationException>(() => Request(when));

        Assert.Equal("relationships.seek_when_ambiguous", ex.Message);
    }

    [Theory]
    [InlineData(" ", null, "relationships.seek_city_unknown")]
    [InlineData("kyiv", "", "relationships.seek_district_not_in_city")]
    [InlineData("kyiv", "  ", "relationships.seek_district_not_in_city")]
    public void Request_WithABlankCityOrDistrict_Throws(string city, string? district, string code)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Request(TueThuEvening, new SeekPlace(city, district)));

        Assert.Equal(code, ex.Message);
    }

    [Fact]
    public void Renew_MovesTheExpiryToThirtyDaysFromNow_AndRaisesRenewed()
    {
        var request = Request(TueThuEvening);
        var at = Now.AddDays(25);

        request.Renew(at);

        Assert.Equal(at + SessionInterestRequest.ExpiresAfter, request.ExpiresAtUtc);
        Assert.False(request.IsDue(Now + SessionInterestRequest.ExpiresAfter));
        Assert.True(request.IsDue(at + SessionInterestRequest.ExpiresAfter));
        var evt = Assert.Single(request.DomainEvents.OfType<SessionInterestRenewed>());
        Assert.Equal(request.ExpiresAtUtc, evt.ExpiresAtUtc);
    }

    [Fact]
    public void Renew_ThenExpireAtTheOldExpiry_ThrowsAndStaysOpen()
    {
        var request = Request(TueThuEvening);
        request.Renew(Now.AddDays(25));

        var ex = Assert.Throws<InvalidOperationException>(() => request.Expire(Now + SessionInterestRequest.ExpiresAfter));

        Assert.Equal("relationships.interest_request_not_yet_expirable", ex.Message);
        Assert.Equal(RequestStatus.Open, request.Status);
    }

    [Fact]
    public void Renew_AClosedRequest_Throws()
    {
        var request = Request(TueThuEvening);
        request.Expire(Now + SessionInterestRequest.ExpiresAfter);

        var ex = Assert.Throws<InvalidOperationException>(() => request.Renew(Now.AddDays(31)));

        Assert.Equal("relationships.interest_request_not_renewable", ex.Message);
        Assert.Empty(request.DomainEvents.OfType<SessionInterestRenewed>());
    }

    [Fact]
    public void At_ReadsTheDayAndMinuteInTheGivenZone()
    {
        var kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

        // 22:30 UTC on Tuesday 1 December is 00:30 on Wednesday in Kyiv (UTC+2 in winter).
        var when = SeekWhen.At(new DateTimeOffset(2026, 12, 1, 22, 30, 45, TimeSpan.Zero), kyiv);

        Assert.Equal(new SeekWhen(SeekDays.Wednesday, PartsOfDay.None, new TimeOnly(0, 30)), when);
    }

    [Theory]
    [InlineData(0, 0, PartsOfDay.Morning)]
    [InlineData(11, 59, PartsOfDay.Morning)]
    [InlineData(12, 0, PartsOfDay.Day)]
    [InlineData(16, 59, PartsOfDay.Day)]
    [InlineData(17, 0, PartsOfDay.Evening)]
    [InlineData(23, 59, PartsOfDay.Evening)]
    public void PartOfDay_ABoundaryBelongsToTheLaterPart(int hour, int minute, PartsOfDay expected) =>
        Assert.Equal(expected, PartOfDayBands.Of(new TimeOnly(hour, minute)));
}
