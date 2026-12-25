// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #12147: the public «Попит» reader translates against PostgreSQL (the nullable converted PractitionerId, the stored
// expiry, the discipline filter) and returns only open, unaddressed, still-alive requests that name a discipline and a day.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class PublicDemandReaderPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Sent = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly SeekWhen Tuesday = new(SeekDays.Tuesday, PartsOfDay.Evening, null);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_public_demand_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<RelationshipsDbContext> Options() =>
        new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private static SessionInterestRequest Open(PlatformActorId student, string? discipline, SeekPlace? place = null) =>
        SessionInterestRequest.Seek(student, practitioner: null, Tuesday, SessionFormat.Online, note: null, studioHint: null, Sent, discipline, place);

    [Fact]
    public async Task OnlyOpenUnaddressedLiveRequestsWithADisciplineAreCounted()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var counted = PlatformActorId.New();
        var addressed = PlatformActorId.New();
        var withdrawn = PlatformActorId.New();
        var noDiscipline = PlatformActorId.New();

        var withdrawnRequest = Open(withdrawn, "Yin");
        withdrawnRequest.Withdraw(Sent.AddDays(1));

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.SessionInterestRequests.AddRange(
                Open(counted, "Yin"),
                SessionInterestRequest.Seek(
                    addressed, PlatformActorId.New(), Tuesday, SessionFormat.Online, note: null, studioHint: null, Sent, "Yin"),
                withdrawnRequest,
                Open(noDiscipline, discipline: null));
            await ctx.SaveChangesAsync();
        }

        await using var read = new RelationshipsDbContext(Options());
        var reader = new EfPublicDemandReader(read);

        var rows = await reader.GetOpenAsync(Sent.AddDays(5), CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal(counted.Value, row.Student);
        Assert.Equal("Yin", row.Discipline);

        var afterExpiry = await reader.GetOpenAsync(Sent.AddDays(31), CancellationToken.None);
        Assert.Empty(afterExpiry);
    }

    [Fact]
    public async Task TheLatestCityOfAStudent_IsTheirOwnMostRecentOne()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var student = PlatformActorId.New();
        var other = PlatformActorId.New();

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.SessionInterestRequests.AddRange(
                SessionInterestRequest.Seek(
                    student, null, Tuesday, SessionFormat.Group, null, null, Sent, "Yin", new SeekPlace("lviv", null)),
                SessionInterestRequest.Seek(
                    student, null, Tuesday, SessionFormat.Group, null, null, Sent.AddDays(2), "Yin", new SeekPlace("kyiv", "podil")),
                SessionInterestRequest.Seek(
                    other, null, Tuesday, SessionFormat.Group, null, null, Sent.AddDays(3), "Yin", new SeekPlace("odesa", null)));
            await ctx.SaveChangesAsync();
        }

        await using var read = new RelationshipsDbContext(Options());
        var reader = new EfPublicDemandReader(read);

        Assert.Equal("kyiv", await reader.GetLatestCityOfAsync(student.Value, CancellationToken.None));
        Assert.Null(await reader.GetLatestCityOfAsync(Guid.NewGuid(), CancellationToken.None));
    }
}
