using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #6234 — the expiry sweep's own rules, with a controllable clock: what it closes, what it leaves, and that a
// row another writer got to first is skipped rather than aborting the batch.
public sealed class ExpireSessionInterestRequestsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeSessionInterestRequestRepository _requests = new();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly PlatformActorId _practitioner = PlatformActorId.New();

    private ExpireSessionInterestRequestsHandler Handler() => new(_requests, NullLogger<ExpireSessionInterestRequestsHandler>.Instance);

    // dueFromNow: when the request reaches SessionInterestRequest.ExpiresAfter, relative to Now (negative = already due).
    // Its window is a day after it was sent, so a due request's window is long past too.
    private SessionInterestRequest Seed(TimeSpan dueFromNow)
    {
        var sentAt = Now + dueFromNow - SessionInterestRequest.ExpiresAfter;
        var request = SessionInterestRequest.Request(
            _student, _practitioner, new RequestedWindow(sentAt.AddDays(1)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null, sentAt);
        _requests.Seed(request);
        return request;
    }

    [Fact]
    public async Task ExpiresAnOpenRequest_SentThirtyDaysAgo_AndRaisesTheEventOnce()
    {
        var past = Seed(TimeSpan.FromHours(-1));

        var expired = await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now), default);

        Assert.Equal(1, expired);
        Assert.Equal(RequestStatus.Expired, past.Status);
        Assert.Equal(Now, past.ResolvedAtUtc);
        Assert.Single(past.DomainEvents.OfType<SessionInterestExpired>());
    }

    [Fact]
    public async Task LeavesAnOpenRequest_NotYetThirtyDaysOld()
    {
        var future = Seed(TimeSpan.FromHours(1));

        var expired = await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now), default);

        Assert.Equal(0, expired);
        Assert.Equal(RequestStatus.Open, future.Status);
        Assert.DoesNotContain(future.DomainEvents, e => e is SessionInterestExpired);
    }

    // D52-X63a: the window is a wish, not a deadline — a request whose «вівторок, вечір» has passed is still
    // open for the teacher to answer until it is thirty days old.
    [Fact]
    public async Task LeavesAnOpenRequest_WhoseWindowHasPassed_ButIsNotThirtyDaysOld()
    {
        var sentAt = Now.AddDays(-3);
        var request = SessionInterestRequest.Request(
            _student, _practitioner, new RequestedWindow(sentAt.AddDays(1)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null, sentAt);
        _requests.Seed(request);

        var expired = await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now), default);

        Assert.Equal(0, expired);
        Assert.Equal(RequestStatus.Open, request.Status);
    }

    [Fact]
    public async Task LeavesAcknowledgedDeclinedAndWithdrawnRequestsAlone()
    {
        var acknowledged = Seed(TimeSpan.FromHours(-1));
        var declined = Seed(TimeSpan.FromHours(-2));
        var withdrawn = Seed(TimeSpan.FromHours(-3));
        acknowledged.Acknowledge(Now);
        declined.Decline(Now);
        withdrawn.Withdraw(Now);

        var expired = await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now), default);

        Assert.Equal(0, expired);
        Assert.Equal(
            [RequestStatus.Acknowledged, RequestStatus.Declined, RequestStatus.Withdrawn],
            [acknowledged.Status, declined.Status, withdrawn.Status]);
    }

    [Fact]
    public async Task ASecondSweep_FindsNothingToDo()
    {
        Seed(TimeSpan.FromHours(-1));
        await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now), default);

        var second = await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now.AddMinutes(15)), default);

        Assert.Equal(0, second);
    }

    // The row lost the race to another writer: it is skipped, not counted, and the rest of the batch still closes.
    [Fact]
    public async Task ARowAnotherWriterGotToFirst_IsSkipped_AndTheBatchContinues()
    {
        var raced = Seed(TimeSpan.FromHours(-1));
        var other = Seed(TimeSpan.FromHours(-2));
        _requests.LoseTheRaceFor.Add(raced.Id);

        var expired = await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now), default);

        Assert.Equal(1, expired);
        Assert.Equal(RequestStatus.Expired, other.Status);
    }

    [Fact]
    public async Task AnExpiredRequest_NoLongerCountsAgainstTheSpamCap()
    {
        Seed(TimeSpan.FromHours(-1));
        Seed(TimeSpan.FromDays(2));
        Assert.Equal(2, await _requests.CountOpenAsync(_student, _practitioner, default));

        await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now), default);

        Assert.Equal(1, await _requests.CountOpenAsync(_student, _practitioner, default));
    }

    [Fact]
    public async Task IsBoundedByTheBatchSize()
    {
        Seed(TimeSpan.FromHours(-1));
        Seed(TimeSpan.FromHours(-2));
        Seed(TimeSpan.FromHours(-3));

        var expired = await Handler().HandleAsync(new ExpireSessionInterestRequestsCommand(Now, BatchSize: 2), default);

        Assert.Equal(2, expired);
        Assert.Equal(1, await _requests.CountOpenAsync(_student, _practitioner, default));
    }
}
