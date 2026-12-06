using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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

// «Шукаю», kind 2 (D52-X63c, #12156) against real PostgreSQL: the two partial/unique indexes that hold «one active request per
// (space, discipline)» and «one response per (request, teacher)», the xmin token two sweeps race on, and the tenant scope of a read.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class TeacherSeekPersistenceTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly SeekWhen Evenings = new(SeekDays.Tuesday, PartsOfDay.Evening, null);

    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public TeacherSeekPersistenceTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static TeacherSeekRequest NewRequest(TenantId space, string discipline = "Vinyasa") =>
        TeacherSeekRequest.Publish(space, PlatformActorId.New(), discipline, Evenings, SessionFormat.Group, TeacherSeekArrangement.Discuss, 4, Now);

    private async Task SaveAsync(TeacherSeekRequest request)
    {
        await using var db = Relationships();
        await new EfTeacherSeekRepository(db).AddAsync(request, default);
        await new EfTeacherSeekRepository(db).SaveChangesAsync(default);
    }

    // D52-X63d (1) — the join behind the write basis: only the requests of THIS space the teacher answered «Відгукнутися» to.
    [Fact]
    public async Task TheRespondedRequests_AreThoseOfThatSpaceThatTheTeacherRespondedTo_NotADismissedOrAnotherOne()
    {
        var space = TenantId.New();
        var teacher = PlatformActorId.New();
        var responded = NewRequest(space, "Vinyasa");
        var dismissed = NewRequest(space, "Yin");
        var elsewhere = NewRequest(TenantId.New(), "Vinyasa");
        await SaveAsync(responded);
        await SaveAsync(dismissed);
        await SaveAsync(elsewhere);
        await using (var db = Relationships())
        {
            var repo = new EfTeacherSeekRepository(db);
            await repo.AddAsync(TeacherSeekResponse.Respond(responded, teacher, Now), default);
            await repo.AddAsync(TeacherSeekResponse.Dismiss(dismissed, teacher, Now), default);
            await repo.AddAsync(TeacherSeekResponse.Respond(elsewhere, teacher, Now), default);
            await repo.SaveChangesAsync(default);
        }

        await using var read = Relationships();
        var found = await new EfTeacherSeekRepository(read).GetRespondedRequestsAsync(space, teacher, default);

        Assert.Equal(responded.Id, Assert.Single(found).Id);
        Assert.Empty(await new EfTeacherSeekRepository(read).GetRespondedRequestsAsync(space, PlatformActorId.New(), default));
    }

    [Fact]
    public async Task ASecondOpenRequestForTheSameDiscipline_IsRefusedByTheIndexWithTheHandlersOwnCode()
    {
        var space = TenantId.New();
        await SaveAsync(NewRequest(space));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(NewRequest(space)));

        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekAlreadyOpen, ex.Message);
    }

    [Fact]
    public async Task TheSameDiscipline_IsFreeAgainOnceWithdrawn_AndFreeForAnotherSpace()
    {
        var space = TenantId.New();
        var first = NewRequest(space);
        await SaveAsync(first);
        await SaveAsync(NewRequest(TenantId.New()));

        await using (var db = Relationships())
        {
            var repo = new EfTeacherSeekRepository(db);
            var tracked = await repo.FindRequestAsync(space, first.Id, default);
            tracked!.Withdraw(Now);
            await repo.SaveChangesAsync(default);
        }

        await SaveAsync(NewRequest(space));
    }

    [Fact]
    public async Task ARequestOfAnotherSpace_IsNotFoundByTheSpaceScopedRead_ButIsByTheAnswerRead()
    {
        var request = NewRequest(TenantId.New());
        await SaveAsync(request);

        await using var db = Relationships();
        var repo = new EfTeacherSeekRepository(db);

        Assert.Null(await repo.FindRequestAsync(TenantId.New(), request.Id, default));
        Assert.NotNull(await repo.FindRequestForAnswerAsync(request.Id, default));
    }

    [Fact]
    public async Task ASecondResponseOfTheSameTeacher_IsRefusedByTheIndexWithTheHandlersOwnCode()
    {
        var request = NewRequest(TenantId.New());
        await SaveAsync(request);
        var teacher = PlatformActorId.New();

        await using (var db = Relationships())
        {
            var repo = new EfTeacherSeekRepository(db);
            await repo.AddAsync(TeacherSeekResponse.Respond(request, teacher, Now), default);
            await repo.SaveChangesAsync(default);
        }

        await using var again = Relationships();
        var second = new EfTeacherSeekRepository(again);
        await second.AddAsync(TeacherSeekResponse.Dismiss(request, teacher, Now), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => second.SaveChangesAsync(default));
        Assert.Equal(DomainErrorCodes.Relationships.TeacherSeekAlreadyAnswered, ex.Message);
    }

    // Two sweeps that loaded the same Open row: the second writer's xmin no longer matches, so the event is raised once.
    [Fact]
    public async Task TwoSweepsRacingOnOneRequest_RaiseTheExpiredEventOnce()
    {
        var request = NewRequest(TenantId.New());
        await SaveAsync(request);
        var later = new ExpireTeacherSeekRequestsCommand(Now.AddDays(31));

        await using var a = Relationships();
        await using var b = Relationships();
        var first = await new EfTeacherSeekRepository(a).GetOpenDueAsync(later.Now, 1000, default);
        var second = await new EfTeacherSeekRepository(b).GetOpenDueAsync(later.Now, 1000, default);
        var mine = first.Single(r => r.Id == request.Id);
        var theirs = second.Single(r => r.Id == request.Id);
        mine.Expire(later.Now);
        theirs.Expire(later.Now);

        Assert.True(await new EfTeacherSeekRepository(a).TrySaveConcurrentlyAsync(mine, default));
        Assert.False(await new EfTeacherSeekRepository(b).TrySaveConcurrentlyAsync(theirs, default));

        await using var log = Log();
        var type = typeof(TeacherSeekRequestExpired).FullName!;
        var idText = request.Id.Value.ToString();
        Assert.Equal(1, await log.Messages.CountAsync(m => m.EventType == type && m.Payload.Contains(idText)));
    }

    [Fact]
    public async Task TheSweepHandler_ExpiresOnlyWhatIsDue()
    {
        var due = NewRequest(TenantId.New());
        await SaveAsync(due);

        await using var db = Relationships();
        var expired = await new ExpireTeacherSeekRequestsHandler(new EfTeacherSeekRepository(db), NullLogger<ExpireTeacherSeekRequestsHandler>.Instance)
            .HandleAsync(new ExpireTeacherSeekRequestsCommand(Now.AddDays(30)), default);

        Assert.True(expired >= 1);
        await using var read = Relationships();
        Assert.Equal(TeacherSeekRequestStatus.Expired, (await read.TeacherSeekRequests.AsNoTracking().SingleAsync(r => r.Id == due.Id)).Status);
    }
}
