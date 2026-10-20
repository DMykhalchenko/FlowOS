// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// DEC-249 D21-K1 (#7422), DoD#3 — tenant isolation of the hosting-request repository against a REAL database: the
// studio's reads are tenant-scoped (a studio sees only its own requests), and the teacher's own list is the ONE
// intentional cross-tenant read (a teacher asks several studios and sees them all). The shared container holds
// rows from sibling tests, so every assertion is scoped to this test's own fresh ids by containment.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SlotHostingRequestRepositoryTenantIsolationTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly TenantId _studioA = new(Guid.NewGuid());
    private readonly TenantId _studioB = new(Guid.NewGuid());
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    public SlotHostingRequestRepositoryTenantIsolationTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Context() =>
        new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private static SlotHostingRequest Request(TenantId studio, PlatformActorId teacher, DateTimeOffset start) =>
        SlotHostingRequest.Request(
            studio, teacher, "Visiting Flow", new TimeRange(start, start.AddHours(1)), 10, "Hatha",
            null, null, null, ScheduleEventType.Class, ClassFormat.InPerson, null, false, null, DateTimeOffset.UtcNow);

    private async Task<SlotHostingRequest> SeedAsync(TenantId studio, PlatformActorId teacher, DateTimeOffset start)
    {
        var request = Request(studio, teacher, start);
        await using var ctx = Context();
        var repo = new SlotHostingRequestRepository(ctx);
        await repo.AddAsync(request, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);
        return request;
    }

    private static DateTimeOffset Future(int days = 2) => DateTimeOffset.UtcNow.AddDays(days);

    [Fact]
    public async Task FindAsync_ReturnsTheRequestForItsOwnStudio_AndNullForAnother()
    {
        var request = await SeedAsync(_studioA, _teacher, Future());

        await using var ctx = Context();
        var repo = new SlotHostingRequestRepository(ctx);
        Assert.NotNull(await repo.FindAsync(_studioA, request.Id, CancellationToken.None));
        Assert.Null(await repo.FindAsync(_studioB, request.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ListForStudio_ReturnsOnlyThatStudiosRequests()
    {
        var mine = await SeedAsync(_studioA, _teacher, Future(2));
        var theirs = await SeedAsync(_studioB, _teacher, Future(3));

        await using var ctx = Context();
        var forA = await new SlotHostingRequestRepository(ctx).ListForStudioAsync(_studioA, CancellationToken.None);

        Assert.All(forA, r => Assert.Equal(_studioA, r.TenantId));
        Assert.Contains(forA, r => r.Id == mine.Id);
        Assert.DoesNotContain(forA, r => r.Id == theirs.Id);
    }

    [Fact]
    public async Task ListForRequester_CrossesTenants_SoTheTeacherSeesEveryStudioTheyAsked()
    {
        var inA = await SeedAsync(_studioA, _teacher, Future(2));
        var inB = await SeedAsync(_studioB, _teacher, Future(3));
        var someoneElse = await SeedAsync(_studioA, PlatformActorId.New(), Future(4));

        await using var ctx = Context();
        var mine = await new SlotHostingRequestRepository(ctx).ListForRequesterAsync(_teacher, CancellationToken.None);

        Assert.All(mine, r => Assert.Equal(_teacher, r.RequesterActorId));
        Assert.Contains(mine, r => r.Id == inA.Id);
        Assert.Contains(mine, r => r.Id == inB.Id);
        Assert.DoesNotContain(mine, r => r.Id == someoneElse.Id);
    }

    [Fact]
    public async Task FindActivePending_MatchesOnlyThePendingRequestForThatStudioTeacherAndStart()
    {
        var start = Future(2);
        var request = await SeedAsync(_studioA, _teacher, start);

        await using var ctx = Context();
        var repo = new SlotHostingRequestRepository(ctx);
        Assert.Equal(request.Id, (await repo.FindActivePendingAsync(_studioA, _teacher, start, CancellationToken.None))!.Id);
        Assert.Null(await repo.FindActivePendingAsync(_studioB, _teacher, start, CancellationToken.None));
        Assert.Null(await repo.FindActivePendingAsync(_studioA, _teacher, start.AddHours(1), CancellationToken.None));
    }

    [Fact]
    public async Task GetDuePending_IncludesAPastDeadline_AndExcludesAFutureOne()
    {
        // Request() refuses a past start, so seed a near-future start and sweep from just after it.
        var soon = DateTimeOffset.UtcNow.AddMinutes(2);
        var past = await SeedAsync(_studioA, _teacher, soon);
        var future = await SeedAsync(_studioB, _teacher, Future(3));

        await using var ctx = Context();
        var due = await new SlotHostingRequestRepository(ctx).GetDuePendingAsync(soon.AddMinutes(1), 500, CancellationToken.None);

        Assert.Contains(due, r => r.Id == past.Id);
        Assert.DoesNotContain(due, r => r.Id == future.Id);
    }
}
