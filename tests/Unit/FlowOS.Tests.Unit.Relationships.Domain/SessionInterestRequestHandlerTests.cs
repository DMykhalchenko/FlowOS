using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #6232 — the application-layer rules around SessionInterestRequest: the checks that span several requests
// (INV-REL-008/010) or another aggregate (the follow block), and who may act on a request.
public sealed class SessionInterestRequestHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeSessionInterestRequestRepository _requests = new();
    private readonly FakeEdgeRepository _edges = new();
    private readonly FakePractitionerProbe _practitioners = new();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly PlatformActorId _practitioner = PlatformActorId.New();

    public SessionInterestRequestHandlerTests() => _practitioners.Practitioners.Add(_practitioner);

    private RequestSessionInterestHandler RequestHandler() => new(_requests, _edges, _practitioners, new FakeDisciplineTaxonomyReader(), new FixedClock(Now));

    private Task<SessionInterestRequestId> RequestAsync(DateTimeOffset startsAt, PlatformActorId? student = null)
        => RequestHandler().HandleAsync(
            new RequestSessionInterestCommand(student ?? _student, _practitioner, startsAt, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, "Ранок?", StudioHint: null), default);

    [Fact]
    public async Task Request_CreatesAnOpenRequest_AndSaves()
    {
        var id = await RequestAsync(Now.AddDays(2));

        var request = Assert.Single(_requests.Requests);
        Assert.Equal(id, request.Id);
        Assert.Equal(RequestStatus.Open, request.Status);
        Assert.Equal(Now, request.RequestedAtUtc);
        Assert.Equal(1, _requests.SaveChangesCallCount);
    }

    [Fact]
    public async Task Request_StoresTheFormatTheCommandCarries()
    {
        await RequestHandler().HandleAsync(
            new RequestSessionInterestCommand(_student, _practitioner, Now.AddDays(2), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionFormat.Group, Note: null, StudioHint: null), default);

        Assert.Equal(SessionFormat.Group, Assert.Single(_requests.Requests).Format);
    }

    // D52-X29 (#11658) — «Що» is optional; given, it is stored under the catalogue's own spelling of the key.
    [Fact]
    public async Task Request_StoresTheDisciplineUnderTheCataloguesSpellingOfItsKey()
    {
        await RequestHandler().HandleAsync(
            new RequestSessionInterestCommand(_student, _practitioner, Now.AddDays(2), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionFormat.Group, Note: null, StudioHint: null, Discipline: " yin "), default);

        Assert.Equal("Yin", Assert.Single(_requests.Requests).Discipline);
    }

    [Fact]
    public async Task Request_WithoutADiscipline_StoresNone()
    {
        await RequestAsync(Now.AddDays(2));

        Assert.Null(Assert.Single(_requests.Requests).Discipline);
    }

    [Fact]
    public async Task Request_WithADisciplineTheCatalogueDoesNotHave_IsRefused_AndNothingIsSaved()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestHandler().HandleAsync(
            new RequestSessionInterestCommand(_student, _practitioner, Now.AddDays(2), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionFormat.Group, Note: null, StudioHint: null, Discipline: "Underwater basket weaving"), default));

        Assert.Equal(DomainErrorCodes.Relationships.InterestDisciplineUnknown, ex.Message);
        Assert.Empty(_requests.Requests);
        Assert.Equal(0, _requests.SaveChangesCallCount);
    }

    [Fact]
    public async Task Request_ToAnActorWithoutAPractitionerProfile_IsRefusedAsUnavailable()
    {
        _practitioners.Practitioners.Clear();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Now.AddDays(2)));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestUnavailable, ex.Message);
        Assert.Empty(_requests.Requests);
    }

    // Owner decision (#6232): the block must not be revealed, so it answers exactly as "not a practitioner" does.
    [Fact]
    public async Task Request_FromAStudentThePractitionerBlocked_IsRefusedWithTheSameCodeAsANonPractitioner()
    {
        await _edges.AddFollowBlockAsync(FollowBlock.Open(_practitioner, _student), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Now.AddDays(2)));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestUnavailable, ex.Message);
        Assert.Empty(_requests.Requests);
    }

    // The block is directional: a block the STUDENT placed on the practitioner does not stop the student asking.
    [Fact]
    public async Task Request_IsNotRefused_ByABlockInTheOtherDirection()
    {
        await _edges.AddFollowBlockAsync(FollowBlock.Open(_student, _practitioner), default);

        await RequestAsync(Now.AddDays(2));

        Assert.Single(_requests.Requests);
    }

    [Fact]
    public async Task Request_ForAWindowAlreadyOpen_IsRefusedAsDuplicate()
    {
        await RequestAsync(Now.AddDays(2));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Now.AddDays(2)));

        Assert.Equal(DomainErrorCodes.Relationships.DuplicateInterestRequest, ex.Message);
        Assert.Single(_requests.Requests);
    }

    // The same instant in another zone is the same window — the dedup must not depend on the caller's offset.
    [Fact]
    public async Task Request_ForTheSameInstantInAnotherOffset_IsRefusedAsDuplicate()
    {
        var utc = Now.AddDays(2);
        await RequestAsync(utc);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(utc.ToOffset(TimeSpan.FromHours(3))));

        Assert.Equal(DomainErrorCodes.Relationships.DuplicateInterestRequest, ex.Message);
    }

    [Fact]
    public async Task Request_StoresTheWindowInUtc_TruncatedToMicroseconds()
    {
        var local = new DateTimeOffset(2026, 9, 28, 10, 0, 0, TimeSpan.FromHours(3)).AddTicks(1234567);

        await RequestAsync(local);

        var stored = Assert.Single(_requests.Requests).Window!.Value.StartsAt;
        Assert.Equal(TimeSpan.Zero, stored.Offset);
        Assert.Equal(0, stored.Ticks % 10);
        Assert.Equal(local.UtcTicks - 7, stored.UtcTicks);
    }

    [Fact]
    public async Task Request_AtTheSpamCap_IsRefused()
    {
        for (var i = 1; i <= RequestSessionInterestHandler.MaxOpenRequestsPerPractitioner; i++)
            await RequestAsync(Now.AddDays(i));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(Now.AddDays(10)));

        Assert.Equal(DomainErrorCodes.Relationships.TooManyOpenRequests, ex.Message);
        Assert.Equal(RequestSessionInterestHandler.MaxOpenRequestsPerPractitioner, _requests.Requests.Count);
    }

    // The cap counts OPEN requests only — a resolved one frees its place.
    [Fact]
    public async Task Request_BelowTheCapAgainAfterAWithdrawal_IsAllowed()
    {
        var first = await RequestAsync(Now.AddDays(1));
        for (var i = 2; i <= RequestSessionInterestHandler.MaxOpenRequestsPerPractitioner; i++)
            await RequestAsync(Now.AddDays(i));
        await new WithdrawSessionInterestHandler(_requests, new FixedClock(Now))
            .HandleAsync(new WithdrawSessionInterestCommand(_student, first), default);

        await RequestAsync(Now.AddDays(10));

        Assert.Equal(RequestSessionInterestHandler.MaxOpenRequestsPerPractitioner, _requests.Requests.Count(r => r.Status == RequestStatus.Open));
    }

    // The cap is per (student, practitioner): another student's requests do not count against this one.
    [Fact]
    public async Task Request_TheCapIsPerStudent()
    {
        var other = PlatformActorId.New();
        for (var i = 1; i <= RequestSessionInterestHandler.MaxOpenRequestsPerPractitioner; i++)
            await RequestAsync(Now.AddDays(i), other);

        await RequestAsync(Now.AddDays(1));

        Assert.Equal(1, _requests.Requests.Count(r => r.StudentId == _student));
    }

    [Fact]
    public async Task Acknowledge_ByTheAddressedPractitioner_ResolvesTheRequest()
    {
        var id = await RequestAsync(Now.AddDays(2));

        await new AcknowledgeSessionInterestHandler(_requests, new FixedClock(Now.AddHours(1)))
            .HandleAsync(new AcknowledgeSessionInterestCommand(_practitioner, id), default);

        var request = Assert.Single(_requests.Requests);
        Assert.Equal(RequestStatus.Acknowledged, request.Status);
        Assert.Equal(Now.AddHours(1), request.ResolvedAtUtc);
    }

    [Fact]
    public async Task Decline_ByTheAddressedPractitioner_ResolvesTheRequest()
    {
        var id = await RequestAsync(Now.AddDays(2));

        await new DeclineSessionInterestHandler(_requests, new FixedClock(Now))
            .HandleAsync(new DeclineSessionInterestCommand(_practitioner, id), default);

        Assert.Equal(RequestStatus.Declined, Assert.Single(_requests.Requests).Status);
    }

    // #12806 — a request that names a space and no teacher is answered by that space's owner or administrator, and by nobody else.
    [Theory]
    [InlineData("stranger")]
    [InlineData("addressed-to-teacher")]
    public async Task DeclineBySpace_OutsideItsOwnOpenRequest_IsRefusedAsNotFound(string shape)
    {
        var space = new TenantId(Guid.NewGuid());
        var admin = PlatformActorId.New();
        var request = SessionInterestRequest.Seek(
            _student, shape == "addressed-to-teacher" ? _practitioner : null, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null),
            SessionInterestRequest.DefaultFormat, null, space, Now);
        await _requests.AddAsync(request, default);
        var spaces = new FakeSpaceAuthority(admin, space);
        var actor = shape == "stranger" ? PlatformActorId.New() : admin;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DeclineSpaceSessionInterestHandler(_requests, spaces, new FixedClock(Now))
                .HandleAsync(new DeclineSpaceSessionInterestCommand(actor, request.Id), default));

        Assert.Equal("relationships.interest_request_not_found", ex.Message);
        Assert.Equal(RequestStatus.Open, request.Status);
    }

    [Fact]
    public async Task Withdraw_ByTheRequestingStudent_ResolvesTheRequest()
    {
        var id = await RequestAsync(Now.AddDays(2));

        await new WithdrawSessionInterestHandler(_requests, new FixedClock(Now))
            .HandleAsync(new WithdrawSessionInterestCommand(_student, id), default);

        Assert.Equal(RequestStatus.Withdrawn, Assert.Single(_requests.Requests).Status);
    }

    // Anyone but the addressed practitioner — a stranger, or the student themself — gets the same refusal as a
    // missing id, so a guessed id reveals nothing. The request is left untouched.
    public static TheoryData<string> PractitionerOnlyActions => ["acknowledge", "decline"];

    [Theory]
    [MemberData(nameof(PractitionerOnlyActions))]
    public async Task PractitionerOnlyAction_ByAStranger_IsRefusedAsNotFound(string action)
    {
        var id = await RequestAsync(Now.AddDays(2));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RunPractitionerAction(action, PlatformActorId.New(), id));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotFound, ex.Message);
        Assert.Equal(RequestStatus.Open, Assert.Single(_requests.Requests).Status);
    }

    [Theory]
    [MemberData(nameof(PractitionerOnlyActions))]
    public async Task PractitionerOnlyAction_ByTheRequestingStudent_IsRefusedAsNotFound(string action)
    {
        var id = await RequestAsync(Now.AddDays(2));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RunPractitionerAction(action, _student, id));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotFound, ex.Message);
        Assert.Equal(RequestStatus.Open, Assert.Single(_requests.Requests).Status);
    }

    [Fact]
    public async Task Withdraw_ByThePractitioner_IsRefusedAsNotFound()
    {
        var id = await RequestAsync(Now.AddDays(2));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new WithdrawSessionInterestHandler(_requests, new FixedClock(Now))
            .HandleAsync(new WithdrawSessionInterestCommand(_practitioner, id), default));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotFound, ex.Message);
        Assert.Equal(RequestStatus.Open, Assert.Single(_requests.Requests).Status);
    }

    private LinkSessionInterestToSessionHandler LinkHandler() => new(_requests, new FixedClock(Now.AddHours(2)));

    [Fact]
    public async Task Link_ByTheAddressedPractitioner_RecordsTheSessionAndSaves()
    {
        var id = await RequestAsync(Now.AddDays(2));
        await new AcknowledgeSessionInterestHandler(_requests, new FixedClock(Now.AddHours(1)))
            .HandleAsync(new AcknowledgeSessionInterestCommand(_practitioner, id), default);
        var session = Guid.NewGuid();
        var savesBefore = _requests.SaveChangesCallCount;

        await LinkHandler().HandleAsync(new LinkSessionInterestToSessionCommand(_practitioner, id, session), default);

        Assert.Equal(session, Assert.Single(_requests.Requests).LinkedSessionId);
        Assert.Equal(savesBefore + 1, _requests.SaveChangesCallCount);
    }

    [Fact]
    public async Task Link_ByAnyoneButTheAddressedPractitioner_IsRefusedAsNotFound()
    {
        var id = await RequestAsync(Now.AddDays(2));
        await new AcknowledgeSessionInterestHandler(_requests, new FixedClock(Now.AddHours(1)))
            .HandleAsync(new AcknowledgeSessionInterestCommand(_practitioner, id), default);

        foreach (var caller in new[] { _student, PlatformActorId.New() })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => LinkHandler().HandleAsync(new LinkSessionInterestToSessionCommand(caller, id, Guid.NewGuid()), default));
            Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotFound, ex.Message);
        }

        Assert.Null(Assert.Single(_requests.Requests).LinkedSessionId);
    }

    [Fact]
    public async Task Link_AnUnknownRequest_IsRefusedAsNotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => LinkHandler().HandleAsync(
            new LinkSessionInterestToSessionCommand(_practitioner, SessionInterestRequestId.New(), Guid.NewGuid()), default));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotFound, ex.Message);
    }

    [Fact]
    public async Task Link_AnOpenRequest_IsRefusedAndSavesNothing()
    {
        var id = await RequestAsync(Now.AddDays(2));
        var savesBefore = _requests.SaveChangesCallCount;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => LinkHandler().HandleAsync(
            new LinkSessionInterestToSessionCommand(_practitioner, id, Guid.NewGuid()), default));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotAcknowledged, ex.Message);
        Assert.Equal(savesBefore, _requests.SaveChangesCallCount);
    }

    [Fact]
    public async Task Acknowledge_AnUnknownRequest_IsRefusedAsNotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RunPractitionerAction(
            "acknowledge", _practitioner, SessionInterestRequestId.New()));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotFound, ex.Message);
    }

    [Fact]
    public async Task PractitionerQuery_ReturnsOnlyTheirOpenRequests_SoonestFirst()
    {
        var later = await RequestAsync(Now.AddDays(3));
        var sooner = await RequestAsync(Now.AddDays(1));
        var answered = await RequestAsync(Now.AddDays(2));
        await RunPractitionerAction("decline", _practitioner, answered);
        _requests.Seed(SessionInterestRequest.Request(_student, PlatformActorId.New(), new RequestedWindow(Now.AddDays(1)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null, Now));

        var rows = await new GetPractitionerOpenInterestRequestsHandler(_requests)
            .HandleAsync(new GetPractitionerOpenInterestRequestsQuery(_practitioner), default);

        Assert.Equal([sooner.Value, later.Value], rows.Select(r => r.Id));
    }

    [Fact]
    public async Task StudentQuery_ReturnsOnlyTheirOwnRequests_OfEveryStatus()
    {
        var mine = await RequestAsync(Now.AddDays(1));
        await RunPractitionerAction("decline", _practitioner, mine);
        await RequestAsync(Now.AddDays(1), PlatformActorId.New());

        var rows = await new GetStudentInterestRequestsHandler(_requests)
            .HandleAsync(new GetStudentInterestRequestsQuery(_student), default);

        var row = Assert.Single(rows);
        Assert.Equal(mine.Value, row.Id);
        Assert.Equal(RequestStatus.Declined, row.Status);
    }

    private Task RunPractitionerAction(string action, PlatformActorId actor, SessionInterestRequestId id) => action switch
    {
        "acknowledge" => new AcknowledgeSessionInterestHandler(_requests, new FixedClock(Now))
            .HandleAsync(new AcknowledgeSessionInterestCommand(actor, id), default),
        "decline" => new DeclineSessionInterestHandler(_requests, new FixedClock(Now))
            .HandleAsync(new DeclineSessionInterestCommand(actor, id), default),
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };

    private sealed class FakePractitionerProbe : IPractitionerExistenceProbe
    {
        public HashSet<PlatformActorId> Practitioners { get; } = [];

        public Task<bool> IsPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Practitioners.Contains(actorId));
    }

    private sealed class FakeSpaceAuthority(PlatformActorId admin, TenantId space) : ISpaceAuthority
    {
        public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId asked, CancellationToken cancellationToken)
            => Task.FromResult(actor == admin && asked == space);

        public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId asked, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlatformActorId>>(asked == space ? [admin] : []);

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TenantId>>(actor == admin ? [space] : []);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
