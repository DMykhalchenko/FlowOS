using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #12147 layer 2b — «Шукаю» (D52-X63, X63e): an open request to «Усім викладачам», the duplicate merge, the limit of live
// requests, the catalogue check of «Де», and why nobody answers an open request.
public sealed class SeekSessionHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly SeekWhen MonEvening = new(SeekDays.Monday, PartsOfDay.Evening, null);
    private static readonly SeekPlace Podil = new("kyiv", "podil");

    private readonly FakeSessionInterestRequestRepository _requests = new();
    private readonly FakeEdgeRepository _edges = new();
    private readonly FakePractitionerProbe _practitioners = new();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly PlatformActorId _practitioner = PlatformActorId.New();
    private DateTimeOffset _now = Now;

    public SeekSessionHandlerTests() => _practitioners.Practitioners.Add(_practitioner);

    private SeekSessionHandler Handler() =>
        new(_requests, _edges, _practitioners, new FakeDisciplineTaxonomyReader(), new KyivOnly(), new MovableClock(() => _now));

    private Task<SessionInterestRequestId> SeekAsync(
        SeekWhen when, PlatformActorId? practitioner = null, SeekPlace? place = null, string? discipline = "Yin",
        SessionFormat format = SessionFormat.Group, TenantId? studio = null) =>
        Handler().HandleAsync(new SeekSessionCommand(_student, practitioner, when, format, null, studio, discipline, place ?? Podil), default);

    [Fact]
    public async Task Seek_WithNoAddressee_StoresAnOpenRequestWithNoDate()
    {
        var id = await SeekAsync(MonEvening);

        var request = Assert.Single(_requests.Requests);
        Assert.Equal(id, request.Id);
        Assert.Null(request.PractitionerId);
        Assert.False(request.IsAddressed);
        Assert.Null(request.Window);
        Assert.Equal(MonEvening, request.When);
        Assert.Equal(Podil, request.Place);
        Assert.Equal("Yin", request.Discipline);
        var evt = Assert.Single(request.DomainEvents.OfType<SessionInterestRequested>());
        Assert.Null(evt.PractitionerId);
        Assert.Null(evt.Window);
    }

    [Fact]
    public async Task Seek_ToOneTeacher_KeepsTheAddressee()
    {
        await SeekAsync(MonEvening, _practitioner);

        Assert.Equal(_practitioner, Assert.Single(_requests.Requests).PractitionerId);
    }

    [Fact]
    public async Task Seek_ToSomeoneWhoIsNoTeacher_IsRefusedAsUnavailable()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SeekAsync(MonEvening, PlatformActorId.New()));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestUnavailable, ex.Message);
        Assert.Empty(_requests.Requests);
    }

    [Theory]
    [InlineData("lviv", null, DomainErrorCodes.Relationships.SeekCityUnknown)]
    [InlineData("kyiv", "sykhiv", DomainErrorCodes.Relationships.SeekDistrictNotInCity)]
    public async Task Seek_WithAPlaceOutsideTheCatalogue_IsRefused(string city, string? district, string code)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SeekAsync(MonEvening, place: new SeekPlace(city, district)));

        Assert.Equal(code, ex.Message);
        Assert.Empty(_requests.Requests);
    }

    [Fact]
    public async Task Seek_InACityWithNoDistrict_IsAccepted()
    {
        await SeekAsync(MonEvening, place: new SeekPlace("kyiv", null));

        Assert.Equal(new SeekPlace("kyiv", null), Assert.Single(_requests.Requests).Place);
    }

    // D52-X63e (2): same addressee, discipline, format and place, overlapping day and part → one request, days joined, 30 more days.
    [Fact]
    public async Task Seek_ADuplicate_JoinsTheDaysIntoTheOpenRequest_AndExtendsIt()
    {
        var first = await SeekAsync(MonEvening);
        _now = Now.AddDays(10);

        var second = await SeekAsync(new SeekWhen(SeekDays.Monday | SeekDays.Wednesday, PartsOfDay.Evening, null));

        Assert.Equal(first, second);
        var request = Assert.Single(_requests.Requests);
        Assert.Equal(SeekDays.Monday | SeekDays.Wednesday, request.WhenDays);
        Assert.Equal(_now + SessionInterestRequest.ExpiresAfter, request.ExpiresAtUtc);
        var renewed = Assert.Single(request.DomainEvents.OfType<SessionInterestRenewed>());
        Assert.Equal(SeekDays.Monday | SeekDays.Wednesday, renewed.Days);
    }

    // D52-X63n: the words belong to an addressed request; one to everyone keeps none, and a repeat's new words replace the old.
    [Fact]
    public async Task Seek_ANoteStaysOnlyOnAnAddressedRequest_AndARepeatReplacesIt()
    {
        Task SendAsync(PlatformActorId? to, string? note) =>
            Handler().HandleAsync(new SeekSessionCommand(_student, to, MonEvening, SessionFormat.Group, note, null, "Yin", Podil), default);

        await SendAsync(null, "я Олена з третього під'їзду");
        await SendAsync(_practitioner, "болить коліно");
        await SendAsync(_practitioner, null);
        Assert.Null(_requests.Requests.Single(r => r.PractitionerId is null).Note);
        var addressed = _requests.Requests.Single(r => r.PractitionerId == _practitioner);
        Assert.Equal("болить коліно", addressed.Note);

        await SendAsync(_practitioner, " вже не болить ");
        Assert.Equal("вже не болить", addressed.Note);
    }

    // A time stands for the part of the day it falls in (PartOfDayBands): 19:00 is evening, so it repeats «вечір».
    [Fact]
    public async Task Seek_ATimeInTheSamePartOfTheDay_IsADuplicate()
    {
        await SeekAsync(MonEvening);

        await SeekAsync(new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)));

        Assert.Single(_requests.Requests);
    }

    [Theory]
    [InlineData("day")]          // the same day, another part
    [InlineData("tuesday")]      // the same part, another day
    [InlineData("teacher")]      // to one teacher, not «усім»
    [InlineData("discipline")]
    [InlineData("format")]
    [InlineData("place")]
    public async Task Seek_DifferingInOneOfTheKeys_IsANewRequest(string differs)
    {
        await SeekAsync(MonEvening);

        await (differs switch
        {
            "day" => SeekAsync(new SeekWhen(SeekDays.Monday, PartsOfDay.Morning, null)),
            "tuesday" => SeekAsync(new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null)),
            "teacher" => SeekAsync(MonEvening, _practitioner),
            "discipline" => SeekAsync(MonEvening, discipline: "Pilates"),
            "format" => SeekAsync(MonEvening, format: SessionFormat.Individual),
            _ => SeekAsync(MonEvening, place: new SeekPlace("kyiv", null)),
        });

        Assert.Equal(2, _requests.Requests.Count);
    }

    [Fact]
    public async Task Seek_TheSixthLiveRequest_IsRefused()
    {
        foreach (var discipline in new[] { "Yin", "Pilates", "Vinyasa", null })
            await SeekAsync(MonEvening, discipline: discipline);
        await SeekAsync(MonEvening, format: SessionFormat.Individual);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SeekAsync(new SeekWhen(SeekDays.Friday, PartsOfDay.Morning, null)));

        Assert.Equal(DomainErrorCodes.Relationships.SeekRequestLimit, ex.Message);
        Assert.Equal(SessionInterestRequest.MaxLivePerStudent, _requests.Requests.Count);
    }

    // Tesseract on #12160: a dated request from the sheet is answered by its date, so a «Шукаю» request is never merged into it.
    [Fact]
    public async Task Seek_NeverMergesIntoADatedRequestFromTheSheet()
    {
        var sheet = SessionInterestRequest.Request(
            _student, _practitioner, new RequestedWindow(Now.AddDays(3)), MonEvening, SessionFormat.Group, null, null, Now, "Yin", Podil);
        _requests.Seed(sheet);

        await SeekAsync(new SeekWhen(SeekDays.Monday | SeekDays.Friday, PartsOfDay.Evening, null), _practitioner);

        Assert.Equal(2, _requests.Requests.Count);
        Assert.Equal(SeekDays.Monday, sheet.WhenDays);
    }

    // #12891 — the same wishes to a space after «Усім» were merged into the open one, so the space was never told while the page said «Запит надіслано».
    [Fact]
    public async Task Seek_ToASpace_IsNotMergedIntoTheSameRequestToEveryone()
    {
        var space = new TenantId(Guid.NewGuid());
        await SeekAsync(MonEvening);

        var id = await SeekAsync(MonEvening, studio: space);

        Assert.Equal(2, _requests.Requests.Count);
        var told = _requests.Requests.Single(r => r.Id == id).DomainEvents.OfType<SessionInterestRequested>().Single();
        Assert.Equal(space.Value, told.StudioHintId);
    }

    [Fact]
    public async Task Seek_ToTwoSpaces_AreTwoRequests_AndTheSameSpaceTwiceIsOne()
    {
        var first = new TenantId(Guid.NewGuid());
        var second = new TenantId(Guid.NewGuid());
        await SeekAsync(MonEvening, studio: first);
        await SeekAsync(MonEvening, studio: second);
        await SeekAsync(MonEvening, studio: first);

        Assert.Equal(2, _requests.Requests.Count);
    }

    // #12891 — the limit counts what «Мої запити» lists: five dated requests from teachers' sheets are in another list and do not use up the «Шукаю» five.
    [Fact]
    public async Task Seek_DatedRequestsFromTheSheet_DoNotCountTowardTheLimit()
    {
        for (var i = 0; i < SessionInterestRequest.MaxLivePerStudent; i++)
            _requests.Seed(SessionInterestRequest.Request(
                _student, PlatformActorId.New(), new RequestedWindow(Now.AddDays(3 + i)), MonEvening, SessionFormat.Group, null, null, Now, "Yin", Podil));

        await SeekAsync(MonEvening);

        Assert.Equal(SessionInterestRequest.MaxLivePerStudent + 1, _requests.Requests.Count);
    }

    // INV-REL-010: at most three open requests to one teacher, whatever the total.
    [Fact]
    public async Task Seek_TheFourthToOneTeacher_IsRefused()
    {
        foreach (var discipline in new[] { "Yin", "Pilates", "Vinyasa" })
            await SeekAsync(MonEvening, _practitioner, discipline: discipline);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SeekAsync(MonEvening, _practitioner, discipline: null));

        Assert.Equal(DomainErrorCodes.Relationships.TooManyOpenRequests, ex.Message);
        await SeekAsync(MonEvening, discipline: null);
        Assert.Equal(4, _requests.Requests.Count);
    }

    // At the limit, a duplicate is still merged: it adds no request.
    [Fact]
    public async Task Seek_ADuplicateAtTheLimit_IsMergedNotRefused()
    {
        foreach (var discipline in new[] { "Yin", "Pilates", "Vinyasa", null })
            await SeekAsync(MonEvening, discipline: discipline);
        await SeekAsync(MonEvening, format: SessionFormat.Individual);

        await SeekAsync(MonEvening, discipline: "Yin");

        Assert.Equal(SessionInterestRequest.MaxLivePerStudent, _requests.Requests.Count);
    }

    // A request past its expiry but not yet swept is neither a duplicate nor a live one.
    [Fact]
    public async Task Seek_ARequestAlreadyDue_IsNotCountedOrMergedInto()
    {
        foreach (var discipline in new[] { "Yin", "Pilates", "Vinyasa", null })
            await SeekAsync(MonEvening, discipline: discipline);
        await SeekAsync(MonEvening, format: SessionFormat.Individual);
        _now = Now + SessionInterestRequest.ExpiresAfter;

        await SeekAsync(MonEvening, discipline: "Yin");

        Assert.Equal(SessionInterestRequest.MaxLivePerStudent + 1, _requests.Requests.Count);
    }

    [Fact]
    public void AnOpenRequest_CannotBeAcknowledgedOrDeclined()
    {
        var open = SessionInterestRequest.Seek(_student, null, MonEvening, SessionFormat.Group, null, null, Now);

        Assert.Equal("relationships.interest_request_not_addressed",
            Assert.Throws<InvalidOperationException>(() => open.Acknowledge(Now)).Message);
        Assert.Equal("relationships.interest_request_not_addressed",
            Assert.Throws<InvalidOperationException>(() => open.Decline(Now)).Message);
        Assert.Equal(RequestStatus.Open, open.Status);
    }

    [Fact]
    public void AnOpenRequest_CanBeWithdrawnAndExpires()
    {
        var withdrawn = SessionInterestRequest.Seek(_student, null, MonEvening, SessionFormat.Group, null, null, Now);
        var expiring = SessionInterestRequest.Seek(_student, null, MonEvening, SessionFormat.Group, null, null, Now);

        withdrawn.Withdraw(Now.AddDays(1));
        expiring.Expire(Now + SessionInterestRequest.ExpiresAfter);

        Assert.Null(Assert.Single(withdrawn.DomainEvents.OfType<SessionInterestWithdrawn>()).PractitionerId);
        Assert.Null(Assert.Single(expiring.DomainEvents.OfType<SessionInterestExpired>()).PractitionerId);
    }

    // Tesseract on #12158: past ExpiresAtUtc, «Подовжити» is refused even before the sweep closes the request.
    [Fact]
    public void Renew_OfARequestAlreadyDue_IsRefused()
    {
        var request = SessionInterestRequest.Seek(_student, null, MonEvening, SessionFormat.Group, null, null, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => request.Renew(Now + SessionInterestRequest.ExpiresAfter));

        Assert.Equal("relationships.interest_request_not_renewable", ex.Message);
    }

    // The inbox and the student's list read addressed requests with a date only (layer 4 adds «Мої запити»).
    [Fact]
    public async Task TheStudentsList_DoesNotShowAnOpenRequest()
    {
        await SeekAsync(MonEvening);

        Assert.Empty(await _requests.GetForStudentAsync(_student, default));
    }

    private sealed class KyivOnly : ICityReference
    {
        private static readonly City Kyiv = new("kyiv", "Київ", "у Києві", []) { Districts = [new District("podil", "Поділ", "на Подолі")] };

        public IReadOnlyList<City> All { get; } = [Kyiv];

        public bool TryGetBySlug(string slug, out City city)
        {
            city = Kyiv;
            return slug == Kyiv.Slug;
        }

        public bool TryResolveLocality(string? locality, out City city)
        {
            city = Kyiv;
            return false;
        }
    }

    private sealed class FakePractitionerProbe : IPractitionerExistenceProbe
    {
        public HashSet<PlatformActorId> Practitioners { get; } = [];

        public Task<bool> IsPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Practitioners.Contains(actorId));
    }

    private sealed class MovableClock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }
}
