// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #7311 slice 2b — the hall each of a SET of rental requests asks for, in one read across tenants and without loading the aggregate, against the
// real server: requests to two landlords answer together and an id that names no request is absent. The unit suite of the client uses a double
// of this interface; this runs the actual Contains over the converted struct id.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class HallRentalRequestHallLookupTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(10), TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_request_hall_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static HallRentalRequest RequestFor(Guid hall, PlatformActorId? requester = null) =>
        HallRentalRequest.Request(TenantId.New(), requester ?? PlatformActorId.New(), hall, Start.AddHours(10), Start.AddHours(12), 24, DateTimeOffset.UtcNow);

    [Fact]
    public async Task RequestsToTwoLandlords_AnswerTogether_AndAnUnknownIdIsAbsent()
    {
        var hallA = Guid.NewGuid();
        var hallB = Guid.NewGuid();
        var first = RequestFor(hallA);
        var second = RequestFor(hallB);
        var unknown = new HallRentalRequestId(Guid.NewGuid());

        await using (var write = new LeasingDbContext(Options()))
        {
            write.HallRentalRequests.AddRange(first, second);
            await write.SaveChangesAsync();
        }

        await using var read = new LeasingDbContext(Options());
        var halls = await new HallRentalRequestHallLookup(read).GetHallIdsAsync([first.Id, second.Id, unknown], CancellationToken.None);

        Assert.Equal(2, halls.Count);
        Assert.Equal(hallA, halls[first.Id]);
        Assert.Equal(hallB, halls[second.Id]);
        Assert.False(halls.ContainsKey(unknown));
    }

    [Fact]
    public async Task NoIds_IsAnEmptyAnswer()
    {
        await using var read = new LeasingDbContext(Options());

        Assert.Empty(await new HallRentalRequestHallLookup(read).GetHallIdsAsync([], CancellationToken.None));
    }

    // #11654 — who asks, for each of a SET, in one read across tenants, against the real server (the Contains over the converted struct id); an unknown id is absent.
    [Fact]
    public async Task TheRequesters_OfRequestsToTwoLandlords_AnswerTogether_AndAnUnknownIdIsAbsent()
    {
        var teacherA = PlatformActorId.New();
        var teacherB = PlatformActorId.New();
        var first = RequestFor(Guid.NewGuid(), teacherA);
        var second = RequestFor(Guid.NewGuid(), teacherB);
        var unknown = new HallRentalRequestId(Guid.NewGuid());

        await using (var write = new LeasingDbContext(Options()))
        {
            write.HallRentalRequests.AddRange(first, second);
            await write.SaveChangesAsync();
        }

        await using var read = new LeasingDbContext(Options());
        var requesters = await new HallRentalRequestHallLookup(read).GetRequesterIdsAsync([first.Id, second.Id, unknown], CancellationToken.None);

        Assert.Equal(2, requesters.Count);
        Assert.Equal(teacherA, requesters[first.Id]);
        Assert.Equal(teacherB, requesters[second.Id]);
        Assert.False(requesters.ContainsKey(unknown));
    }
}
