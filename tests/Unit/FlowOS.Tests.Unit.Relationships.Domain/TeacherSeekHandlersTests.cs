// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// «Шукаю», kind 2 (D52-X63c, #12156): the rules that span rows — one active request per (space, discipline), one response per
// (request, teacher), the sweep, and that a request of another space is not found.
public sealed class TeacherSeekHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly SeekWhen Evenings = new(SeekDays.Tuesday, PartsOfDay.Evening, null);

    private readonly FakeTeacherSeekRepository _repo = new();
    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _host = PlatformActorId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private DateTimeOffset _now = Now;

    private ISpaceAuthority Authority => new FakeSpaceAuthority(_host);

    private TimeProvider Clock => new FixedClock(() => _now);

    private PublishTeacherSeekRequestCommand Publish(string discipline = "Vinyasa", TenantId? space = null) =>
        new(space ?? _space, _host, discipline, Evenings, SessionFormat.Group, TeacherSeekArrangement.InSchedule, 5);

    private PublishTeacherSeekRequestHandler Publisher() => new(Authority, _repo, new FakeDisciplineTaxonomyReader(), Clock);

    private async Task<TeacherSeekRequestId> PublishedAsync(string discipline = "Vinyasa") =>
        await Publisher().HandleAsync(Publish(discipline), default);

    private static async Task<string> RefusalAsync(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task Publish_StoresTheCatalogueSpellingOfTheDiscipline()
    {
        var id = await Publisher().HandleAsync(Publish("vinyasa"), default);

        Assert.Equal("Vinyasa", Assert.Single(_repo.Requests, r => r.Id == id).Discipline);
    }

    [Fact]
    public async Task Publish_RefusesADisciplineThatIsNotInTheCatalogue()
    {
        Assert.Equal(DomainErrorCodes.Relationships.InterestDisciplineUnknown,
            await RefusalAsync(() => Publisher().HandleAsync(Publish("Basketball"), default)));
    }

    [Fact]
    public async Task Publish_RefusesASecondActiveRequestForTheSameDiscipline()
    {
        await PublishedAsync();

        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekAlreadyOpen, await RefusalAsync(() => PublishedAsync()));
        Assert.Single(_repo.Requests);
    }

    [Fact]
    public async Task Publish_AllowsAnotherDiscipline_AndAnotherSpacesSameDiscipline()
    {
        await PublishedAsync("Vinyasa");

        await PublishedAsync("Yin");
        await Publisher().HandleAsync(Publish("Vinyasa", space: TenantId.New()), default);

        Assert.Equal(3, _repo.Requests.Count);
    }

    [Fact]
    public async Task Publish_AllowsTheDisciplineAgain_AfterTheFirstWasWithdrawn()
    {
        var first = await PublishedAsync();
        await new WithdrawTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(new WithdrawTeacherSeekRequestCommand(_host, _space, first), default);

        var second = await PublishedAsync();

        Assert.NotEqual(first, second);
    }

    // An Open request past its expiry the sweep has not reached is as good as gone: it is closed and the new one stands.
    [Fact]
    public async Task Publish_ClosesAnOpenRequestPastItsExpiry_AndTakesItsPlace()
    {
        var old = await PublishedAsync();
        _now = Now.AddDays(31);

        var fresh = await PublishedAsync();

        Assert.Equal(TeacherSeekRequestStatus.Expired, _repo.Requests.Single(r => r.Id == old).Status);
        Assert.Equal(TeacherSeekRequestStatus.Open, _repo.Requests.Single(r => r.Id == fresh).Status);
    }

    [Fact]
    public async Task Publish_ByANonAdministrator_IsForbidden()
    {
        var refusal = await RefusalAsync(() =>
            new PublishTeacherSeekRequestHandler(new FakeSpaceAuthority(), _repo, new FakeDisciplineTaxonomyReader(), Clock).HandleAsync(Publish(), default));

        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekForbidden, refusal);
        Assert.Empty(_repo.Requests);
    }

    [Fact]
    public async Task Renew_MovesTheExpiryTo30DaysFromNow_AndANonAdministratorCannot()
    {
        var id = await PublishedAsync();
        _now = Now.AddDays(10);

        await new RenewTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(new RenewTeacherSeekRequestCommand(_host, _space, id), default);

        Assert.Equal(Now.AddDays(40), _repo.Requests.Single().ExpiresAtUtc);
        var refusal = await RefusalAsync(() =>
            new RenewTeacherSeekRequestHandler(new FakeSpaceAuthority(), _repo, Clock).HandleAsync(new RenewTeacherSeekRequestCommand(_teacher, _space, id), default));
        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekForbidden, refusal);
    }

    [Fact]
    public async Task Change_ReplacesTheTerms_ButNotTheDisciplineOrTheExpiry()
    {
        var id = await PublishedAsync();
        _now = Now.AddDays(5);

        await new ChangeTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(
            new ChangeTeacherSeekRequestCommand(_host, _space, id, Evenings, SessionFormat.Online, TeacherSeekArrangement.HallRent, null), default);

        var request = _repo.Requests.Single();
        Assert.Equal(TeacherSeekArrangement.HallRent, request.Arrangement);
        Assert.Equal("Vinyasa", request.Discipline);
        Assert.Equal(Now.AddDays(30), request.ExpiresAtUtc);
    }

    [Fact]
    public async Task Change_OfAWithdrawnRequest_IsRefused()
    {
        var id = await PublishedAsync();
        await new WithdrawTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(new WithdrawTeacherSeekRequestCommand(_host, _space, id), default);

        var refusal = await RefusalAsync(() => new ChangeTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(
            new ChangeTeacherSeekRequestCommand(_host, _space, id, Evenings, SessionFormat.Group, TeacherSeekArrangement.Discuss, null), default));

        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekNotOpen, refusal);
    }

    [Fact]
    public async Task OpenRequestsOfASpace_ListsOnlyItsOpenOnes_AndOnlyToAnAdministrator()
    {
        await PublishedAsync();
        await PublishedAsync("Pilates");
        await Publisher().HandleAsync(Publish("Pilates", TenantId.New()), default);

        var list = await new GetOpenTeacherSeekRequestsForSpaceHandler(Authority, _repo, Clock)
            .HandleAsync(new GetOpenTeacherSeekRequestsForSpaceQuery(_host, _space), default);

        Assert.Equal(2, list.Count);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new GetOpenTeacherSeekRequestsForSpaceHandler(new FakeSpaceAuthority(), _repo, Clock)
            .HandleAsync(new GetOpenTeacherSeekRequestsForSpaceQuery(_teacher, _space), default));
    }

    [Fact]
    public async Task Responders_AreListedOldestFirst_WithoutTheDismissed_AndOnlyToAnAdministrator()
    {
        var id = await PublishedAsync();
        var second = PlatformActorId.New();
        var dismissed = PlatformActorId.New();
        var respond = new RespondToTeacherSeekRequestHandler(_repo, Clock);
        await respond.HandleAsync(new RespondToTeacherSeekRequestCommand(id, _teacher), default);
        _now = _now.AddMinutes(5);
        await respond.HandleAsync(new RespondToTeacherSeekRequestCommand(id, second), default);
        await new DismissTeacherSeekRequestHandler(_repo, Clock).HandleAsync(new DismissTeacherSeekRequestCommand(id, dismissed), default);

        var list = await new GetTeacherSeekRespondersHandler(Authority, _repo)
            .HandleAsync(new GetTeacherSeekRespondersQuery(_host, _space, id), default);

        Assert.Equal([_teacher, second], list);
        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekForbidden, await RefusalAsync(() =>
            new GetTeacherSeekRespondersHandler(new FakeSpaceAuthority(), _repo)
                .HandleAsync(new GetTeacherSeekRespondersQuery(_teacher, _space, id), default)));
        Assert.Empty(await new GetTeacherSeekRespondersHandler(Authority, _repo)
            .HandleAsync(new GetTeacherSeekRespondersQuery(_host, TenantId.New(), id), default));
    }

    [Theory]
    [InlineData("Vinyasa", SessionFormat.Group, "kyiv", new[] { "vinyasa" }, new[] { "kyiv" }, true)]
    [InlineData("Vinyasa", SessionFormat.Group, "kyiv", new[] { "Hatha" }, new[] { "kyiv" }, false)]
    [InlineData("Vinyasa", SessionFormat.Group, "kyiv", new[] { "Vinyasa" }, new[] { "lviv" }, false)]
    [InlineData("Vinyasa", SessionFormat.Group, "kyiv", new[] { "Vinyasa" }, new string[0], false)]
    [InlineData("Vinyasa", SessionFormat.Group, null, new[] { "Vinyasa" }, new[] { "kyiv" }, false)]
    [InlineData("Vinyasa", SessionFormat.Online, null, new[] { "Vinyasa" }, new string[0], true)]
    [InlineData("Vinyasa", SessionFormat.Online, null, new[] { "Hatha" }, new string[0], false)]
    public void TeacherSeekMatching_NeedsTheDiscipline_AndTheCityUnlessOnline(
        string discipline, SessionFormat format, string? city, string[] teacherDisciplines, string[] teacherCities, bool expected) =>
        Assert.Equal(expected, TeacherSeekMatching.Matches(discipline, format, city, teacherDisciplines, teacherCities));

    [Fact]
    public async Task OpenAt_ListsEverySpacesAnswerableRequests_AndNoWithdrawnOrExpiredOne()
    {
        await PublishedAsync();
        await Publisher().HandleAsync(Publish("Pilates", TenantId.New()), default);
        var withdrawn = await PublishedAsync("Pilates");
        await new WithdrawTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(new WithdrawTeacherSeekRequestCommand(_host, _space, withdrawn), default);

        Assert.Equal(2, (await _repo.GetOpenAtAsync(_now, default)).Count);
        Assert.Empty(await _repo.GetOpenAtAsync(_now.AddDays(31), default));
    }

    [Fact]
    public async Task Withdraw_OfAnotherSpacesRequest_IsNotFound()
    {
        var id = await PublishedAsync();

        var refusal = await RefusalAsync(() =>
            new WithdrawTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(new WithdrawTeacherSeekRequestCommand(_host, TenantId.New(), id), default));

        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekNotFound, refusal);
        Assert.Equal(TeacherSeekRequestStatus.Open, _repo.Requests.Single().Status);
    }

    [Fact]
    public async Task Respond_RecordsOneResponse_AndASecondOneIsRefused()
    {
        var id = await PublishedAsync();
        var handler = new RespondToTeacherSeekRequestHandler(_repo, Clock);

        await handler.HandleAsync(new RespondToTeacherSeekRequestCommand(id, _teacher), default);

        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekAlreadyAnswered,
            await RefusalAsync(() => handler.HandleAsync(new RespondToTeacherSeekRequestCommand(id, _teacher), default)));
        Assert.Single(_repo.Responses);
    }

    [Fact]
    public async Task Respond_AfterDismiss_TurnsTheSameRowIntoAResponse()
    {
        var id = await PublishedAsync();
        await new DismissTeacherSeekRequestHandler(_repo, Clock).HandleAsync(new DismissTeacherSeekRequestCommand(id, _teacher), default);

        await new RespondToTeacherSeekRequestHandler(_repo, Clock).HandleAsync(new RespondToTeacherSeekRequestCommand(id, _teacher), default);

        Assert.Equal(TeacherSeekResponseKind.Responded, Assert.Single(_repo.Responses).Kind);
    }

    [Fact]
    public async Task Respond_OfAClosedRequest_IsRefused()
    {
        var id = await PublishedAsync();
        await new WithdrawTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(new WithdrawTeacherSeekRequestCommand(_host, _space, id), default);

        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekNotOpen, await RefusalAsync(() =>
            new RespondToTeacherSeekRequestHandler(_repo, Clock).HandleAsync(new RespondToTeacherSeekRequestCommand(id, _teacher), default)));
        Assert.Empty(_repo.Responses);
    }

    [Fact]
    public async Task Respond_OfAnUnknownRequest_IsNotFound()
    {
        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekNotFound, await RefusalAsync(() =>
            new RespondToTeacherSeekRequestHandler(_repo, Clock)
                .HandleAsync(new RespondToTeacherSeekRequestCommand(TeacherSeekRequestId.New(), _teacher), default)));
    }

    [Fact]
    public async Task Dismiss_Twice_IsOneRow_AndAfterAResponseIsRefused()
    {
        var id = await PublishedAsync();
        var dismiss = new DismissTeacherSeekRequestHandler(_repo, Clock);

        await dismiss.HandleAsync(new DismissTeacherSeekRequestCommand(id, _teacher), default);
        await dismiss.HandleAsync(new DismissTeacherSeekRequestCommand(id, _teacher), default);
        Assert.Single(_repo.Responses);

        var other = PlatformActorId.New();
        await new RespondToTeacherSeekRequestHandler(_repo, Clock).HandleAsync(new RespondToTeacherSeekRequestCommand(id, other), default);
        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekAlreadyAnswered, await RefusalAsync(() =>
            dismiss.HandleAsync(new DismissTeacherSeekRequestCommand(id, other), default)));
    }

    private ExpireTeacherSeekRequestsHandler Sweeper() => new(_repo, NullLogger<ExpireTeacherSeekRequestsHandler>.Instance);

    [Fact]
    public async Task Sweep_ExpiresOnlyTheRequestsThatAreDue()
    {
        var due = await PublishedAsync("Vinyasa");
        _now = Now.AddDays(10);
        var later = await PublishedAsync("Yin");

        var expired = await Sweeper().HandleAsync(new ExpireTeacherSeekRequestsCommand(Now.AddDays(30)), default);

        Assert.Equal(1, expired);
        Assert.Equal(TeacherSeekRequestStatus.Expired, _repo.Requests.Single(r => r.Id == due).Status);
        Assert.Equal(TeacherSeekRequestStatus.Open, _repo.Requests.Single(r => r.Id == later).Status);
    }

    [Fact]
    public async Task Sweep_SkipsARowAnotherWriterGotToFirst_AndStillClosesTheRest()
    {
        var raced = await PublishedAsync("Vinyasa");
        var other = await PublishedAsync("Yin");
        _repo.LoseRaceOn(raced);

        var expired = await Sweeper().HandleAsync(new ExpireTeacherSeekRequestsCommand(Now.AddDays(31)), default);

        Assert.Equal(1, expired);
        Assert.NotEqual(raced, other);
    }

    private sealed class FlagGate(bool on) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => on;
    }

    private SpaceResponseWriteBasis Basis(bool flag = true) => new(_repo, new FlagGate(flag), Clock);

    private async Task<TeacherSeekRequestId> RespondedAsync()
    {
        var id = await PublishedAsync();
        await new RespondToTeacherSeekRequestHandler(_repo, Clock).HandleAsync(new RespondToTeacherSeekRequestCommand(id, _teacher), default);
        return id;
    }

    // D52-X63d (1) — a teacher who answered writes to that space while the request is open and 30 days after it ends (day 30 yes, day 31 no).
    [Fact]
    public async Task ResponseBasis_HoldsWhileTheRequestIsOpen_AndThirtyDaysAfterItExpires_NotOnTheThirtyFirst()
    {
        await RespondedAsync();
        var expiry = Now + TeacherSeekRequest.ExpiresAfter;

        _now = Now.AddDays(1);
        Assert.True(await Basis().RespondedToSpaceAsync(_space, _teacher, default));
        _now = expiry + TeacherSeekRequest.WriteBasisAfterEnd;
        Assert.True(await Basis().RespondedToSpaceAsync(_space, _teacher, default));
        _now = expiry + TeacherSeekRequest.WriteBasisAfterEnd + TimeSpan.FromDays(1);
        Assert.False(await Basis().RespondedToSpaceAsync(_space, _teacher, default));
    }

    [Fact]
    public async Task ResponseBasis_CountsFromTheWithdrawal_NotFromTheLaterExpiry()
    {
        var id = await RespondedAsync();
        _now = Now.AddDays(5);
        await new WithdrawTeacherSeekRequestHandler(Authority, _repo, Clock).HandleAsync(new WithdrawTeacherSeekRequestCommand(_host, _space, id), default);

        _now = Now.AddDays(35);
        Assert.True(await Basis().RespondedToSpaceAsync(_space, _teacher, default));
        _now = Now.AddDays(36);
        Assert.False(await Basis().RespondedToSpaceAsync(_space, _teacher, default));
    }

    [Fact]
    public async Task ResponseBasis_IsForThatSpaceAndThatTeacherOnly_AndNeedsARespondedAnswer()
    {
        await RespondedAsync();
        var dismissed = PlatformActorId.New();
        var other = await Publisher().HandleAsync(Publish("Yin"), default);
        await new DismissTeacherSeekRequestHandler(_repo, Clock).HandleAsync(new DismissTeacherSeekRequestCommand(other, dismissed), default);

        Assert.False(await Basis().RespondedToSpaceAsync(TenantId.New(), _teacher, default));
        Assert.False(await Basis().RespondedToSpaceAsync(_space, PlatformActorId.New(), default));
        Assert.False(await Basis().RespondedToSpaceAsync(_space, dismissed, default));
    }

    [Fact]
    public async Task ResponseBasis_IsOffWithTheFlagOff()
    {
        await RespondedAsync();

        Assert.False(await Basis(flag: false).RespondedToSpaceAsync(_space, _teacher, default));
    }

    private sealed class FixedClock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }
}
