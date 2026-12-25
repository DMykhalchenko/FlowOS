// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// «Запропонувати зал» (D52-X63b, #12320) against real PostgreSQL: the migration creates the table, an offer survives a round-trip whole, the
// partial unique index holds «one live offer per (request, hall)» with the handler's own code, and a host reads only its own.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class HallSeekOfferPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Sent = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_offer_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static HallSeekOffer NewOffer(TenantId host, HallSeekRequestId request, Guid hall) =>
        HallSeekOffer.Offer(
            host, request, PlatformActorId.New(), hall, HallSeekDays.Tuesday | HallSeekDays.Thursday, new TimeOnly(19, 0), HallSeekDuration.OneAndHalfHours,
            new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 31), 75_000, Sent);

    private async Task SaveAsync(HallSeekOffer offer)
    {
        await using var db = new LeasingDbContext(Options());
        var repo = new HallSeekOfferRepository(db);
        await repo.AddAsync(offer, default);
        await repo.SaveChangesAsync(default);
    }

    [Fact]
    public async Task AnOffer_SurvivesARoundTripWhole()
    {
        var host = TenantId.New();
        var request = HallSeekRequestId.New();
        var hall = Guid.NewGuid();
        var offer = NewOffer(host, request, hall);
        await SaveAsync(offer);

        await using var db = new LeasingDbContext(Options());
        var read = await new HallSeekOfferRepository(db).FindLiveAsync(host, request, hall, default);

        Assert.NotNull(read);
        Assert.Equal(offer.Id, read.Id);
        Assert.Equal(offer.TeacherActorId, read.TeacherActorId);
        Assert.Equal(HallSeekDays.Tuesday | HallSeekDays.Thursday, read.Days);
        Assert.Equal(new TimeOnly(19, 0), read.StartTime);
        Assert.Equal(HallSeekDuration.OneAndHalfHours, read.Duration);
        Assert.Equal(new DateOnly(2026, 12, 15), read.FirstDate);
        Assert.Equal(new DateOnly(2026, 12, 31), read.UntilDate);
        Assert.Equal(75_000, read.QuotedKopecks);
        Assert.Equal(HallSeekOfferStatus.Offered, read.Status);
    }

    [Fact]
    public async Task ASecondLiveOfferOfTheSameHallToTheSameRequest_IsRefusedWithTheHandlersCode()
    {
        var host = TenantId.New();
        var request = HallSeekRequestId.New();
        var hall = Guid.NewGuid();
        await SaveAsync(NewOffer(host, request, hall));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(NewOffer(host, request, hall)));

        Assert.Equal("hall_seek_offer.already_offered", error.Message);
    }

    [Fact]
    public async Task AnotherHall_OrAnotherRequest_IsNotTheSameOffer()
    {
        var host = TenantId.New();
        var request = HallSeekRequestId.New();
        await SaveAsync(NewOffer(host, request, Guid.NewGuid()));

        await SaveAsync(NewOffer(host, request, Guid.NewGuid()));
        await SaveAsync(NewOffer(host, HallSeekRequestId.New(), Guid.NewGuid()));
    }

    [Fact]
    public async Task AHost_ReadsOnlyItsOwnLiveOffers()
    {
        var mine = TenantId.New();
        var other = TenantId.New();
        var request = HallSeekRequestId.New();
        await SaveAsync(NewOffer(mine, request, Guid.NewGuid()));
        await SaveAsync(NewOffer(other, request, Guid.NewGuid()));

        await using var db = new LeasingDbContext(Options());
        var rows = await new HallSeekOfferRepository(db).ListLiveAsync(mine, [request], default);

        Assert.Equal(mine, Assert.Single(rows).TenantId);
    }

    // «Запит закрито — викладач обрав інший зал»: only a Booked request, only a host that did not get the booking, only while the request's 30 days last.
    [Fact]
    public async Task ClosedElsewhere_ListsOnlyTheHostThatLost_WhileTheRequestLasts()
    {
        var winner = TenantId.New();
        var loser = TenantId.New();
        var booked = NewRequest();
        var withdrawn = NewRequest();
        var won = NewOffer(winner, booked.Id, Guid.NewGuid());
        var alsoMine = NewOffer(winner, booked.Id, Guid.NewGuid());
        var lost = NewOffer(loser, booked.Id, Guid.NewGuid());
        var ofWithdrawn = NewOffer(loser, withdrawn.Id, Guid.NewGuid());
        won.Book(Sent);
        alsoMine.Close(Sent);
        lost.Close(Sent);
        ofWithdrawn.Close(Sent);
        booked.Book(Sent);
        withdrawn.Withdraw(Sent);
        await using (var db = new LeasingDbContext(Options()))
        {
            db.AddRange(booked, withdrawn, won, alsoMine, lost, ofWithdrawn);
            await db.SaveChangesAsync();
        }

        await using var read = new LeasingDbContext(Options());
        var repo = new HallSeekOfferRepository(read);

        Assert.Equal(lost.Id, Assert.Single(await repo.ListClosedElsewhereAsync(loser, Sent.AddDays(1), default)).Id);
        Assert.Empty(await repo.ListClosedElsewhereAsync(winner, Sent.AddDays(1), default));
        Assert.Empty(await repo.ListClosedElsewhereAsync(loser, booked.ExpiresAtUtc, default));
    }

    private static HallSeekRequest NewRequest() =>
        HallSeekRequest.Publish(
            PlatformActorId.New(), new HallSeekWhen(HallSeekDays.Friday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneHour, HallSeekArrangement.Regular, null, 8, [], null, Sent);
}
