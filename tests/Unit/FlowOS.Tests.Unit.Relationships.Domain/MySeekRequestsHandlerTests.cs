using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// «Мої запити» (#12147, MySeekRequests / MySeekRequestSheet): «Подовжити на 30 днів» is the sender's alone, and the list reads the
// student's own «Шукаю» requests only.
public sealed class MySeekRequestsHandlerTests
{
    private static readonly DateTimeOffset Sent = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly SeekWhen Evening = new(SeekDays.Monday, PartsOfDay.Evening, null);

    private readonly FakeSessionInterestRequestRepository _requests = new();
    private readonly PlatformActorId _student = PlatformActorId.New();

    private SessionInterestRequest Seek(PlatformActorId? student = null, DateTimeOffset? at = null)
    {
        var request = SessionInterestRequest.Seek(student ?? _student, practitioner: null, Evening, SessionFormat.Group, null, null, at ?? Sent);
        _requests.Seed(request);
        return request;
    }

    [Fact]
    public async Task Renew_ByTheStudentWhoSentIt_GivesItThirtyDaysFromNow_AndSaves()
    {
        var request = Seek();
        var now = Sent.AddDays(20);

        await new RenewSessionInterestHandler(_requests, new FixedClock(now)).HandleAsync(new RenewSessionInterestCommand(_student, request.Id), default);

        Assert.Equal(now + SessionInterestRequest.ExpiresAfter, request.ExpiresAtUtc);
        Assert.Equal(1, _requests.SaveChangesCallCount);
    }

    [Fact]
    public async Task Renew_BySomeoneElse_IsRefusedAsNotFound_AndChangesNothing()
    {
        var request = Seek();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new RenewSessionInterestHandler(_requests, new FixedClock(Sent.AddDays(20)))
            .HandleAsync(new RenewSessionInterestCommand(PlatformActorId.New(), request.Id), default));

        Assert.Equal(DomainErrorCodes.Relationships.InterestRequestNotFound, ex.Message);
        Assert.Equal(Sent + SessionInterestRequest.ExpiresAfter, request.ExpiresAtUtc);
        Assert.Equal(0, _requests.SaveChangesCallCount);
    }

    [Fact]
    public async Task Renew_OfARequestPastItsThirtyDays_IsRefused()
    {
        var request = Seek();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new RenewSessionInterestHandler(_requests, new FixedClock(Sent.AddDays(31)))
            .HandleAsync(new RenewSessionInterestCommand(_student, request.Id), default));

        Assert.Equal("relationships.interest_request_not_renewable", ex.Message);
    }

    [Fact]
    public async Task TheList_HoldsTheStudentsOwnSeekRequests_NewestFirst_WithoutCancelledOrDatedOnes()
    {
        var older = Seek();
        var newer = Seek(at: Sent.AddDays(1));
        var cancelled = Seek(at: Sent.AddDays(2));
        cancelled.Withdraw(Sent.AddDays(3));
        Seek(student: PlatformActorId.New());
        _requests.Seed(SessionInterestRequest.Request(
            _student, PlatformActorId.New(), new RequestedWindow(Sent.AddDays(5)), Evening, SessionFormat.Group, null, null, Sent));

        var listed = await new GetStudentSeekRequestsHandler(_requests).HandleAsync(new GetStudentSeekRequestsQuery(_student), default);

        Assert.Equal([newer.Id, older.Id], listed.Select(r => r.Id));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
