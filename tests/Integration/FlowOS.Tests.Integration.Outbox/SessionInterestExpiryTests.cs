using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #6234 — the expiry sweep against real PostgreSQL, where the two things the unit fake cannot show live: the
// raw-SQL read that has to hand EF back the `xmin` system column, and the row-version token that makes two
// writers racing to close the same request raise SessionInterestExpired exactly once.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SessionInterestExpiryTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public SessionInterestExpiryTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private ExpireSessionInterestRequestsHandler ExpiryOn(RelationshipsDbContext db) =>
        new(new EfSessionInterestRequestRepository(db), NullLogger<ExpireSessionInterestRequestsHandler>.Instance);

    // Created "in the past" through the aggregate's own factory, sent so that it reaches ExpiresAfter at
    // dueFromNow (negative = already due); its window is a day after it was sent, when it was still ahead.
    private async Task<SessionInterestRequest> OpenAsync(PlatformActorId student, PlatformActorId practitioner, TimeSpan dueFromNow)
    {
        var sentAt = DateTimeOffset.UtcNow + dueFromNow - SessionInterestRequest.ExpiresAfter;
        var request = SessionInterestRequest.Request(
            student, practitioner, new RequestedWindow(sentAt.AddDays(1)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null, sentAt);
        await using var db = Relationships();
        db.SessionInterestRequests.Add(request);
        await db.SaveChangesAsync();
        return request;
    }

    private async Task<int> ExpiredEventsAsync(SessionInterestRequestId id)
    {
        await using var log = Log();
        var type = typeof(SessionInterestExpired).FullName!;
        var idText = id.Value.ToString();
        return await log.Messages.CountAsync(m => m.EventType == type && m.Payload.Contains(idText));
    }

    private async Task<RequestStatus> StatusAsync(SessionInterestRequestId id)
    {
        await using var db = Relationships();
        return (await db.SessionInterestRequests.AsNoTracking().SingleAsync(r => r.Id == id)).Status;
    }

    [Fact]
    public async Task ExpiresOnlyOpenRequestsSentThirtyDaysAgo_AndWritesTheEventOnce()
    {
        var practitioner = PlatformActorId.New();
        var student = PlatformActorId.New();
        var past = await OpenAsync(student, practitioner, TimeSpan.FromHours(-2));
        var future = await OpenAsync(student, practitioner, TimeSpan.FromDays(2));

        await using (var db = Relationships())
            await ExpiryOn(db).HandleAsync(new ExpireSessionInterestRequestsCommand(DateTimeOffset.UtcNow), default);

        Assert.Equal(RequestStatus.Expired, await StatusAsync(past.Id));
        Assert.Equal(1, await ExpiredEventsAsync(past.Id));
        Assert.Equal(RequestStatus.Open, await StatusAsync(future.Id));
        Assert.Equal(0, await ExpiredEventsAsync(future.Id));
    }

    [Fact]
    public async Task ARepeatSweep_IsANoOp()
    {
        var past = await OpenAsync(PlatformActorId.New(), PlatformActorId.New(), TimeSpan.FromHours(-2));

        await using (var db = Relationships())
            await ExpiryOn(db).HandleAsync(new ExpireSessionInterestRequestsCommand(DateTimeOffset.UtcNow), default);
        await using (var db = Relationships())
            await ExpiryOn(db).HandleAsync(new ExpireSessionInterestRequestsCommand(DateTimeOffset.UtcNow), default);

        Assert.Equal(1, await ExpiredEventsAsync(past.Id));
    }

    [Fact]
    public async Task AnAlreadyResolvedRequest_IsNeverExpired()
    {
        var practitioner = PlatformActorId.New();
        var student = PlatformActorId.New();
        var acknowledged = await OpenAsync(student, practitioner, TimeSpan.FromHours(-2));
        var declined = await OpenAsync(student, practitioner, TimeSpan.FromHours(-3));
        var withdrawn = await OpenAsync(student, practitioner, TimeSpan.FromHours(-4));
        await using (var db = Relationships())
        {
            var repo = new EfSessionInterestRequestRepository(db);
            (await repo.FindAsync(acknowledged.Id, default))!.Acknowledge(DateTimeOffset.UtcNow);
            (await repo.FindAsync(declined.Id, default))!.Decline(DateTimeOffset.UtcNow);
            (await repo.FindAsync(withdrawn.Id, default))!.Withdraw(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        await using (var db = Relationships())
            await ExpiryOn(db).HandleAsync(new ExpireSessionInterestRequestsCommand(DateTimeOffset.UtcNow), default);

        Assert.Equal(RequestStatus.Acknowledged, await StatusAsync(acknowledged.Id));
        Assert.Equal(RequestStatus.Declined, await StatusAsync(declined.Id));
        Assert.Equal(RequestStatus.Withdrawn, await StatusAsync(withdrawn.Id));
        Assert.Equal(0, await ExpiredEventsAsync(acknowledged.Id) + await ExpiredEventsAsync(declined.Id) + await ExpiredEventsAsync(withdrawn.Id));
    }

    // Two sweeps (two instances, or a sweep and an answer) load the SAME Open row and both commit. The second
    // must lose at the row-version token — and its event with it — instead of writing a second expiry.
    [Fact]
    public async Task TwoWritersRacingToCloseTheSameRequest_RaiseTheEventOnce()
    {
        var past = await OpenAsync(PlatformActorId.New(), PlatformActorId.New(), TimeSpan.FromHours(-2));

        await using var first = Relationships();
        await using var second = Relationships();
        var firstRepo = new EfSessionInterestRequestRepository(first);
        var secondRepo = new EfSessionInterestRequestRepository(second);
        var now = DateTimeOffset.UtcNow;
        var loadedByFirst = (await firstRepo.FindAsync(past.Id, default))!;
        var loadedBySecond = (await secondRepo.FindAsync(past.Id, default))!;
        loadedByFirst.Expire(now);
        loadedBySecond.Expire(now);

        var firstWon = await firstRepo.TrySaveConcurrentlyAsync(loadedByFirst, default);
        var secondWon = await secondRepo.TrySaveConcurrentlyAsync(loadedBySecond, default);

        Assert.True(firstWon);
        Assert.False(secondWon);
        Assert.Equal(1, await ExpiredEventsAsync(past.Id));
    }

    // A practitioner answering while the sweep holds the row must not be overwritten with Expired.
    [Fact]
    public async Task ASweepThatLosesToAnAnswer_LeavesTheAnswer()
    {
        var practitioner = PlatformActorId.New();
        var past = await OpenAsync(PlatformActorId.New(), practitioner, TimeSpan.FromHours(-2));

        await using var sweepDb = Relationships();
        var swept = (await new EfSessionInterestRequestRepository(sweepDb).FindAsync(past.Id, default))!;

        await using (var answerDb = Relationships())
            await new AcknowledgeSessionInterestHandler(new EfSessionInterestRequestRepository(answerDb))
                .HandleAsync(new AcknowledgeSessionInterestCommand(practitioner, past.Id), default);

        swept.Expire(DateTimeOffset.UtcNow);
        Assert.False(await new EfSessionInterestRequestRepository(sweepDb).TrySaveConcurrentlyAsync(swept, default));

        Assert.Equal(RequestStatus.Acknowledged, await StatusAsync(past.Id));
        Assert.Equal(0, await ExpiredEventsAsync(past.Id));
    }

    // INV-REL-010 — the reason the sweep exists: an unanswered request must stop counting against the cap.
    [Fact]
    public async Task AnExpiredRequest_NoLongerCountsAgainstTheSpamCap()
    {
        var practitioner = PlatformActorId.New();
        var student = PlatformActorId.New();
        await OpenAsync(student, practitioner, TimeSpan.FromHours(-2));
        await OpenAsync(student, practitioner, TimeSpan.FromDays(2));
        await using (var db = Relationships())
            Assert.Equal(2, await new EfSessionInterestRequestRepository(db).CountOpenAsync(student, practitioner, default));

        await using (var db = Relationships())
            await ExpiryOn(db).HandleAsync(new ExpireSessionInterestRequestsCommand(DateTimeOffset.UtcNow), default);

        await using var read = Relationships();
        Assert.Equal(1, await new EfSessionInterestRequestRepository(read).CountOpenAsync(student, practitioner, default));
    }
}
