// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// «Шукаю», kind 3 (D52-X63b, #12320) against real PostgreSQL: the migration creates the table, a request survives a round-trip whole
// (the needs array too), the partial unique index holds «one open request per teacher» with the handler's own code, the xmin token two
// sweeps race on, and the sweep touches only what is due.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class HallSeekRequestPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Sent = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_seek_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static HallSeekRequest NewRequest(PlatformActorId teacher, DateTimeOffset? at = null) =>
        HallSeekRequest.Publish(
            teacher,
            new HallSeekWhen(HallSeekDays.Tuesday | HallSeekDays.Thursday, HallSeekPartsOfDay.None, new TimeOnly(19, 30)),
            new HallSeekPlace("kyiv", "podil"),
            HallSeekDuration.TwoHours,
            HallSeekArrangement.Regular,
            45000,
            12,
            ["mats", "shower"],
            "yoga",
            at ?? Sent);

    private async Task SaveAsync(HallSeekRequest request)
    {
        await using var db = new LeasingDbContext(Options());
        var repo = new HallSeekRequestRepository(db);
        await repo.AddAsync(request, default);
        await repo.SaveChangesAsync(default);
    }

    [Fact]
    public async Task ARequest_RoundTripsWhole_WithItsNeedsAndItsTimeOfDay()
    {
        var teacher = PlatformActorId.New();
        var request = NewRequest(teacher);
        await SaveAsync(request);

        await using var db = new LeasingDbContext(Options());
        var stored = await new HallSeekRequestRepository(db).FindAsync(teacher, request.Id, default);

        Assert.NotNull(stored);
        Assert.Equal(request.When, stored.When);
        Assert.Equal(new HallSeekPlace("kyiv", "podil"), stored.Place);
        Assert.Equal(HallSeekDuration.TwoHours, stored.Duration);
        Assert.Equal(HallSeekArrangement.Regular, stored.Arrangement);
        Assert.Equal(45000, stored.MaxHourPriceKopecks);
        Assert.Equal(12, stored.People);
        Assert.Equal(["mats", "shower"], stored.Needs);
        Assert.Equal("yoga", stored.Discipline);
        Assert.Equal(HallSeekStatus.Open, stored.Status);
        Assert.Equal(Sent.AddDays(30), stored.ExpiresAtUtc);
    }

    [Fact]
    public async Task ARequestWithNoNeedsNoPriceAndNoDiscipline_RoundTripsAsEmptyAndNull()
    {
        var teacher = PlatformActorId.New();
        var request = HallSeekRequest.Publish(
            teacher, new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.Day, null), new HallSeekPlace("lviv", null),
            HallSeekDuration.OneHour, HallSeekArrangement.OneOff, null, 1, [], null, Sent);
        await SaveAsync(request);

        await using var db = new LeasingDbContext(Options());
        var stored = await new HallSeekRequestRepository(db).FindAsync(teacher, request.Id, default);

        Assert.NotNull(stored);
        Assert.Empty(stored.Needs);
        Assert.Null(stored.MaxHourPriceKopecks);
        Assert.Null(stored.Discipline);
        Assert.Null(stored.DistrictSlug);
        Assert.Null(stored.WhenTime);
    }

    [Fact]
    public async Task ASecondOpenRequestOfTheSameTeacher_IsRefusedByTheIndexWithTheHandlersOwnCode()
    {
        var teacher = PlatformActorId.New();
        await SaveAsync(NewRequest(teacher));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(NewRequest(teacher)));

        Assert.Equal(DomainErrorCodes.HallSeek.AlreadyOpen, ex.Message);
    }

    [Fact]
    public async Task ANewRequestIsAllowed_OnceTheOldOneIsWithdrawn_AndAnotherTeacherIsNeverBlocked()
    {
        var teacher = PlatformActorId.New();
        var first = NewRequest(teacher);
        await SaveAsync(first);
        await SaveAsync(NewRequest(PlatformActorId.New()));

        await using (var db = new LeasingDbContext(Options()))
        {
            var repo = new HallSeekRequestRepository(db);
            var loaded = await repo.FindOpenAsync(teacher, default);
            Assert.NotNull(loaded);
            loaded.Withdraw(Sent.AddDays(1));
            await repo.SaveChangesAsync(default);
        }

        await SaveAsync(NewRequest(teacher, Sent.AddDays(2)));

        await using var read = new LeasingDbContext(Options());
        Assert.Equal(2, await read.HallSeekRequests.CountAsync(r => r.TeacherActorId == teacher));
        Assert.Equal(1, await read.HallSeekRequests.CountAsync(r => r.TeacherActorId == teacher && r.Status == HallSeekStatus.Open));
    }

    [Fact]
    public async Task ARequestOfAnotherTeacher_IsNotFound()
    {
        var owner = PlatformActorId.New();
        var request = NewRequest(owner);
        await SaveAsync(request);

        await using var db = new LeasingDbContext(Options());
        var repo = new HallSeekRequestRepository(db);

        Assert.Null(await repo.FindAsync(PlatformActorId.New(), request.Id, default));
        Assert.Null(await repo.FindOpenAsync(PlatformActorId.New(), default));
    }

    [Fact]
    public async Task TwoSweepsRacingOnOneRow_OneWins_AndTheOtherLeavesItAlone()
    {
        var teacher = PlatformActorId.New();
        var request = NewRequest(teacher);
        await SaveAsync(request);
        var due = request.ExpiresAtUtc;

        await using var first = new LeasingDbContext(Options());
        await using var second = new LeasingDbContext(Options());
        var firstRepo = new HallSeekRequestRepository(first);
        var secondRepo = new HallSeekRequestRepository(second);
        var a = Assert.Single(await firstRepo.GetOpenDueAsync(due, 10, default));
        var b = Assert.Single(await secondRepo.GetOpenDueAsync(due, 10, default));
        a.Expire(due);
        b.Expire(due);

        Assert.True(await firstRepo.TrySaveConcurrentlyAsync(a, default));
        Assert.False(await secondRepo.TrySaveConcurrentlyAsync(b, default));

        await using var read = new LeasingDbContext(Options());
        Assert.Equal(HallSeekStatus.Expired, (await read.HallSeekRequests.SingleAsync(r => r.Id == request.Id)).Status);
    }

    [Fact]
    public async Task TheSweep_ExpiresOnlyTheRequestsThatAreDue_AndKeepsTheOthersOpen()
    {
        var dueTeacher = PlatformActorId.New();
        var freshTeacher = PlatformActorId.New();
        var due = NewRequest(dueTeacher, Sent.AddDays(-40));
        var fresh = NewRequest(freshTeacher, Sent);
        await SaveAsync(due);
        await SaveAsync(fresh);

        await using (var db = new LeasingDbContext(Options()))
        {
            var sweeper = new ExpireHallSeekRequestsHandler(new HallSeekRequestRepository(db), NullLogger<ExpireHallSeekRequestsHandler>.Instance);
            Assert.Equal(1, await sweeper.HandleAsync(new ExpireHallSeekRequestsCommand(Sent), default));
        }

        await using var read = new LeasingDbContext(Options());
        Assert.Equal(HallSeekStatus.Expired, (await read.HallSeekRequests.SingleAsync(r => r.Id == due.Id)).Status);
        Assert.Equal(HallSeekStatus.Open, (await read.HallSeekRequests.SingleAsync(r => r.Id == fresh.Id)).Status);
    }

    // D52-X63x (4), #12476: the window sweep reads the notice's window end through the join, closes only a request whose freed window has ended, and a hall that simply opened has no window.
    [Fact]
    public async Task TheSweep_ClosesARequestWhoseFreedWindowHasPassed_AndNoOtherOpenOne()
    {
        var passed = NewRequest(PlatformActorId.New(), Sent);
        var ahead = NewRequest(PlatformActorId.New(), Sent);
        var opened = NewRequest(PlatformActorId.New(), Sent);
        var untold = NewRequest(PlatformActorId.New(), Sent);
        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.HallSeekRequests.AddRange(passed, ahead, opened, untold);
            ctx.HallSeekNotices.AddRange(
                HallSeekNotice.Tell(passed, Guid.NewGuid(), HallSeekNoticeTrigger.WindowFreed, Sent.AddHours(1), Sent.AddDays(2)),
                HallSeekNotice.Tell(ahead, Guid.NewGuid(), HallSeekNoticeTrigger.WindowFreed, Sent.AddHours(1), Sent.AddDays(9)),
                HallSeekNotice.Tell(opened, Guid.NewGuid(), HallSeekNoticeTrigger.HallOpened, Sent.AddHours(1)));
            await ctx.SaveChangesAsync();
        }

        await using (var db = new LeasingDbContext(Options()))
        {
            var sweeper = new ExpireHallSeekRequestsHandler(new HallSeekRequestRepository(db), NullLogger<ExpireHallSeekRequestsHandler>.Instance);
            Assert.Equal(1, await sweeper.HandleAsync(new ExpireHallSeekRequestsCommand(Sent.AddDays(3)), default));
        }

        await using var read = new LeasingDbContext(Options());
        Assert.Equal(HallSeekStatus.Expired, (await read.HallSeekRequests.SingleAsync(r => r.Id == passed.Id)).Status);
        foreach (var other in new[] { ahead, opened, untold })
            Assert.Equal(HallSeekStatus.Open, (await read.HallSeekRequests.SingleAsync(r => r.Id == other.Id)).Status);
    }

    // The refusal reads the teacher's LATEST request tracked: a Booked one comes back Open through the repository and survives a re-read.
    [Fact]
    public async Task ARefusedRental_ReopensTheBookedRequest_AndItIsOpenWhenReadAgain()
    {
        var teacher = PlatformActorId.New();
        var hall = Guid.NewGuid();
        var request = NewRequest(teacher, Sent);
        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.HallSeekRequests.Add(request);
            ctx.HallSeekNotices.Add(HallSeekNotice.Tell(request, hall, HallSeekNoticeTrigger.HallOpened, Sent.AddHours(1)));
            await ctx.SaveChangesAsync();
        }

        await using (var db = new LeasingDbContext(Options()))
        {
            await new CloseHallSeekRequestOnRentalHandler(new HallSeekRequestRepository(db), new HallSeekNoticeRepository(db))
                .HandleAsync(new CloseHallSeekRequestOnRentalCommand(teacher, hall, Sent.AddDays(1)), default);
        }

        await using (var db = new LeasingDbContext(Options()))
        {
            var reopen = new ReopenHallSeekRequestOnRefusalHandler(new HallSeekRequestRepository(db), new HallSeekNoticeRepository(db), new HallSeekOfferRepository(db));
            Assert.True(await reopen.HandleAsync(new ReopenHallSeekRequestOnRefusalCommand(teacher, hall, Sent.AddDays(2)), default));
        }

        await using var read = new LeasingDbContext(Options());
        var reread = await read.HallSeekRequests.SingleAsync(r => r.Id == request.Id);
        Assert.Equal(HallSeekStatus.Open, reread.Status);
        Assert.Null(reread.ResolvedAtUtc);
    }

    // Layer 3: a host reads the open requests of ITS city, newest first, and never one past its expiry or in another city.
    [Fact]
    public async Task ListOpenInCities_AnswersOnlyOpenUnexpiredRequestsOfThoseCities_NewestFirst()
    {
        var older = NewRequest(PlatformActorId.New(), Sent);
        var newer = NewRequest(PlatformActorId.New(), Sent.AddHours(1));
        var lviv = HallSeekRequest.Publish(
            PlatformActorId.New(), new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)), new HallSeekPlace("lviv", null),
            HallSeekDuration.OneHour, HallSeekArrangement.OneOff, null, 4, [], null, Sent);
        var withdrawn = NewRequest(PlatformActorId.New(), Sent);
        withdrawn.Withdraw(Sent.AddMinutes(5));
        var expired = NewRequest(PlatformActorId.New(), Sent.AddDays(-31));

        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.HallSeekRequests.AddRange(older, newer, lviv, withdrawn, expired);
            await ctx.SaveChangesAsync();
        }

        await using var read = new LeasingDbContext(Options());
        var kyiv = await new HallSeekRequestRepository(read).ListOpenInCitiesAsync(["kyiv"], Sent.AddHours(2), 10, CancellationToken.None);
        var none = await new HallSeekRequestRepository(read).ListOpenInCitiesAsync([], Sent.AddHours(2), 10, CancellationToken.None);

        Assert.Equal([newer.Id, older.Id], kyiv.Select(r => r.Id));
        Assert.Empty(none);
    }
}
