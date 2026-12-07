// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #12320 layer 2 — a teacher's own request: publish, withdraw, renew and the read. The real aggregate, a double for the store.
public sealed class HallSeekRequestHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly IHallSeekRepository _repo = Substitute.For<IHallSeekRepository>();
    private readonly TimeProvider _clock = new FixedClock(Now);
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    private static readonly ICityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [],
          "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" } ] } ] }
        """);

    private static readonly ICatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v1",
          "disciplines": [ { "name": "yoga", "element": "Wood" } ],
          "groups": [ { "key": "comfort", "kind": "Amenity", "nameUk": "Комфорт", "nameEn": "Comfort" } ],
          "entries": [ { "key": "comfort.shower", "kind": "Amenity", "group": "comfort", "nameUk": "Душ", "nameEn": "Shower" } ] }
        """);

    private PublishHallSeekRequestHandler PublishHandler() => new(_repo, _clock, Cities, Catalogue);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private HallSeekRequest Open(DateTimeOffset at) =>
        HallSeekRequest.Publish(_teacher, new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneHour, HallSeekArrangement.OneOff, null, 4, [], null, at);

    private PublishHallSeekRequestCommand Publish() =>
        new(_teacher, new HallSeekWhen(HallSeekDays.Monday | HallSeekDays.Wednesday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)),
            new HallSeekPlace("kyiv", "podil"), HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, 40_000, 12, ["comfort.shower"], "yoga");

    [Fact]
    public async Task Publish_AddsTheRequestForTheTeacher_AndCommits()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);

        var id = await PublishHandler().HandleAsync(Publish(), CancellationToken.None);

        await _repo.Received(1).AddAsync(Arg.Is<HallSeekRequest>(r => r.Id == id && r.TeacherActorId == _teacher && r.CitySlug == "kyiv" && r.ExpiresAtUtc == Now + HallSeekRequest.ExpiresAfter), Arg.Any<CancellationToken>());
        await _repo.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_RefusesASecondOpenRequest_AndWritesNothing()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(Open(Now.AddDays(-1)));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => PublishHandler().HandleAsync(Publish(), CancellationToken.None));

        Assert.Equal("hall_seek.already_open", error.Message);
        await _repo.DidNotReceive().AddAsync(Arg.Any<HallSeekRequest>(), Arg.Any<CancellationToken>());
        await _repo.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_OverARequestPastItsExpiryTheSweepHasNotReached_ExpiresItAndPublishes()
    {
        var stale = Open(Now.AddDays(-31));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(stale);
        _repo.TrySaveConcurrentlyAsync(stale, Arg.Any<CancellationToken>()).Returns(true);

        var id = await PublishHandler().HandleAsync(Publish(), CancellationToken.None);

        Assert.Equal(HallSeekStatus.Expired, stale.Status);
        await _repo.Received(1).TrySaveConcurrentlyAsync(stale, Arg.Any<CancellationToken>());
        await _repo.Received(1).AddAsync(Arg.Is<HallSeekRequest>(r => r.Id == id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_WhenTheDueRequestWasClosedByAnotherWriterFirst_StillPublishes()
    {
        var stale = Open(Now.AddDays(-31));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(stale);
        _repo.TrySaveConcurrentlyAsync(stale, Arg.Any<CancellationToken>()).Returns(false);

        await PublishHandler().HandleAsync(Publish(), CancellationToken.None);

        await _repo.Received(1).AddAsync(Arg.Any<HallSeekRequest>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("nowhere", null, "comfort.shower", "relationships.seek_city_unknown")]
    [InlineData("kyiv", "nowhere", "comfort.shower", "relationships.seek_district_not_in_city")]
    [InlineData("kyiv", "podil", "shower", "hall_seek.needs_invalid")]
    public async Task Publish_RefusesAValueTheCataloguesDoNotKnow_AndWritesNothing(string city, string? district, string need, string code)
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);
        var command = Publish() with { Place = new HallSeekPlace(city, district), Needs = [need] };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => PublishHandler().HandleAsync(command, CancellationToken.None));

        Assert.Equal(code, error.Message);
        await _repo.DidNotReceive().AddAsync(Arg.Any<HallSeekRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_RefusesADisciplineTheCatalogueDoesNotKnow()
    {
        var command = Publish() with { Discipline = "not-a-discipline" };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => PublishHandler().HandleAsync(command, CancellationToken.None));

        Assert.Equal("hall_seek.discipline_invalid", error.Message);
    }

    [Fact]
    public async Task ListInCities_AnswersTheRepositorysRows_WithTheTeacherAndTheRequest()
    {
        var request = Open(Now);
        _repo.ListOpenInCitiesAsync(Arg.Any<IReadOnlyCollection<string>>(), Now, ListOpenHallSeekRequestsInCitiesHandler.MaxRows, Arg.Any<CancellationToken>())
            .Returns([request]);

        var rows = await new ListOpenHallSeekRequestsInCitiesHandler(_repo, _clock)
            .HandleAsync(new ListOpenHallSeekRequestsInCitiesQuery(["kyiv"]), CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal(request.Id.Value, row.Id);
        Assert.Equal(_teacher, row.TeacherActorId);
        Assert.Equal("kyiv", row.Place.CitySlug);
    }

    [Fact]
    public async Task Withdraw_ClosesTheOpenRequest()
    {
        var request = Open(Now.AddDays(-1));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(request);
        _repo.TrySaveConcurrentlyAsync(request, Arg.Any<CancellationToken>()).Returns(true);

        await new WithdrawHallSeekRequestHandler(_repo, _clock).HandleAsync(new WithdrawHallSeekRequestCommand(_teacher), CancellationToken.None);

        Assert.Equal(HallSeekStatus.Withdrawn, request.Status);
    }

    [Fact]
    public async Task Withdraw_WithNoOpenRequest_IsRefused()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new WithdrawHallSeekRequestHandler(_repo, _clock).HandleAsync(new WithdrawHallSeekRequestCommand(_teacher), CancellationToken.None));

        Assert.Equal("hall_seek.not_open", error.Message);
    }

    [Fact]
    public async Task Withdraw_ThatLostItsRace_IsRefused()
    {
        var request = Open(Now.AddDays(-1));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(request);
        _repo.TrySaveConcurrentlyAsync(request, Arg.Any<CancellationToken>()).Returns(false);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new WithdrawHallSeekRequestHandler(_repo, _clock).HandleAsync(new WithdrawHallSeekRequestCommand(_teacher), CancellationToken.None));

        Assert.Equal("hall_seek.not_open", error.Message);
    }

    [Fact]
    public async Task Renew_MovesTheExpiryToThirtyDaysFromNow()
    {
        var request = Open(Now.AddDays(-20));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(request);
        _repo.TrySaveConcurrentlyAsync(request, Arg.Any<CancellationToken>()).Returns(true);

        await new RenewHallSeekRequestHandler(_repo, _clock).HandleAsync(new RenewHallSeekRequestCommand(_teacher), CancellationToken.None);

        Assert.Equal(Now + HallSeekRequest.ExpiresAfter, request.ExpiresAtUtc);
    }

    [Fact]
    public async Task Renew_WithNoOpenRequest_IsRefused()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new RenewHallSeekRequestHandler(_repo, _clock).HandleAsync(new RenewHallSeekRequestCommand(_teacher), CancellationToken.None));

        Assert.Equal("hall_seek.not_open", error.Message);
    }

    [Fact]
    public async Task Get_ReturnsTheLiveRequest()
    {
        var request = Open(Now.AddDays(-1));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(request);

        var dto = await new GetOwnHallSeekRequestHandler(_repo, _clock).HandleAsync(new GetOwnHallSeekRequestQuery(_teacher), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("kyiv", dto.Place.CitySlug);
        Assert.Equal(request.ExpiresAtUtc, dto.ExpiresAtUtc);
    }

    [Fact]
    public async Task Get_DoesNotShowARequestPastItsExpiry_ThatTheSweepHasNotReached()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(Open(Now.AddDays(-31)));

        var dto = await new GetOwnHallSeekRequestHandler(_repo, _clock).HandleAsync(new GetOwnHallSeekRequestQuery(_teacher), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task Latest_ReturnsTheLastRequest_EvenOneThatIsNoLongerLive()
    {
        _repo.FindLatestAsync(_teacher, Arg.Any<CancellationToken>()).Returns(Open(Now.AddDays(-31)));

        var dto = await new GetOwnHallSeekRequestHandler(_repo, _clock).LatestAsync(new GetOwnHallSeekRequestQuery(_teacher), CancellationToken.None);

        Assert.Equal("kyiv", dto?.Place.CitySlug);
    }
}
