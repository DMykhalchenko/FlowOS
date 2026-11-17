using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3915 — the sweep's selection, run against the REAL repository rather than a fake that mirrors it.
/// </summary>
/// <remarks>
/// The fakes elsewhere restate this predicate, so they agree with whatever they were written to agree
/// with. The one line worth guarding is <c>AdministratorsAlertedAtUtc == null ||</c>: a never-alerted
/// request is the majority of what the sweep exists to find — an alert into an empty room, and every
/// request predating #3883's consumers — and a filter written as a bare <c>&lt;</c> comparison drops
/// exactly those, silently, leaving a sweep that only ever re-reminds about requests somebody was
/// already told about. Each test carries the row that must NOT come back, so a repository returning
/// everything cannot pass.
/// </remarks>
public sealed class PrivacyRequestRepositoryUnalertedTests
{
    private static PlatformDbContext ADatabase() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task ANeverAlertedRequest_IsReturned_AndAJustAlertedOneIsNot()
    {
        await using var db = ADatabase();
        var never = ARequest(db, daysAgo: 40);
        var justAlerted = ARequest(db, daysAgo: 40);
        justAlerted.MarkAdministratorsAlerted(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();

        var found = await new PrivacyRequestRepository(db)
            .GetUnalertedAsync(DateTimeOffset.UtcNow - TimeSpan.FromDays(7), 50, CancellationToken.None);

        Assert.Equal([never.Id], found.Select(r => r.Id));
        Assert.DoesNotContain(found, r => r.Id == justAlerted.Id);
    }

    [Fact]
    public async Task ARequestAlertedBeforeTheCutoff_IsReturnedAgain()
    {
        await using var db = ADatabase();
        var stale = ARequest(db, daysAgo: 40);
        stale.MarkAdministratorsAlerted(DateTimeOffset.UtcNow - TimeSpan.FromDays(30));
        await db.SaveChangesAsync();

        var found = await new PrivacyRequestRepository(db)
            .GetUnalertedAsync(DateTimeOffset.UtcNow - TimeSpan.FromDays(7), 50, CancellationToken.None);

        Assert.Equal([stale.Id], found.Select(r => r.Id));
    }

    [Fact]
    public async Task AResolvedRequest_IsNeverReturned_HoweverLongAgoItWasAlerted()
    {
        // The obligation is discharged. Reminding anyone about it would be paging them about work that no
        // longer exists — and this row is never alerted, so it passes every other half of the filter.
        await using var db = ADatabase();
        var resolved = ARequest(db, daysAgo: 40);
        resolved.CompleteForTest("operator@flowos.app", note: null, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();

        var found = await new PrivacyRequestRepository(db)
            .GetUnalertedAsync(DateTimeOffset.UtcNow - TimeSpan.FromDays(7), 50, CancellationToken.None);

        Assert.Empty(found);
    }

    [Fact]
    public async Task TheOldestRequestComesFirst_AndTheLimitIsHonoured()
    {
        // A deadline queue works the oldest request next, and the limit is what keeps one sweep from
        // becoming a mail flood. Both are asserted together because the limit is only safe if the order
        // is: truncating an unordered read would leave the closest-to-breaching request unmentioned.
        await using var db = ADatabase();
        var oldest = ARequest(db, daysAgo: 60);
        ARequest(db, daysAgo: 40);
        ARequest(db, daysAgo: 20);
        await db.SaveChangesAsync();

        var found = await new PrivacyRequestRepository(db)
            .GetUnalertedAsync(DateTimeOffset.UtcNow - TimeSpan.FromDays(7), 2, CancellationToken.None);

        Assert.Equal(2, found.Count);
        Assert.Equal(oldest.Id, found[0].Id);
    }

    private static PrivacyRequest ARequest(PlatformDbContext db, int daysAgo)
    {
        var request = PrivacyRequest.Request(
            new PlatformActorId(Guid.NewGuid()),
            PrivacyRequestType.AccountDeletion,
            DateTimeOffset.UtcNow - TimeSpan.FromDays(daysAgo));
        db.PrivacyRequests.Add(request);
        return request;
    }

    // DEC-326 (#7594): a request the person withdrew leaves the operator's queue — and the one still waiting stays in it.
    [Fact]
    public async Task TheOperatorQueue_DropsACancelledRequest_AndKeepsTheOpenOne()
    {
        await using var db = ADatabase();
        var open = ARequest(db, daysAgo: 5);
        var cancelled = ARequest(db, daysAgo: 6);
        cancelled.Cancel(TimeProvider.System.GetUtcNow());
        await db.SaveChangesAsync();

        var queue = await new PrivacyRequestRepository(db)
            .GetQueueAsync(TimeProvider.System.GetUtcNow() - TimeSpan.FromDays(30), 50, CancellationToken.None);

        Assert.Equal([open.Id.Value], queue.Select(r => r.Id));
    }
}
