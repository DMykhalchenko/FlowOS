// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Places;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #7664 / D48 against a REAL database: that the amenity set survives a round trip through jsonb in a
/// fresh context, that a second save really replaces it (the value comparer sees the change), and that
/// a row written before the migration reads back as "declared nothing".
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class PlaceAmenitiesPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"place_amenities_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    // #7344 — «Поруч» in its own jsonb column: it survives a round trip, a second save replaces it, and a row that existed before the
    // migration (the column's default) reads as «declared nothing».
    [Fact]
    public async Task Nearby_SurvivesARoundTrip_ASecondSaveReplacesIt_AndAnOldRowReadsEmpty()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var before = new TenantId(Guid.NewGuid());
        await using (var write = Db())
        {
            var place = PlaceCharacteristics.Create(tenant);
            place.SetNearby([PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 400)], "owner", DateTimeOffset.UtcNow);
            write.PlaceCharacteristics.Add(place);
            write.PlaceCharacteristics.Add(PlaceCharacteristics.Create(before));
            await write.SaveChangesAsync();
        }

        await using (var read = Db())
        {
            var place = await read.PlaceCharacteristics.SingleAsync(p => p.TenantId == tenant);
            Assert.Equal(400, place.Nearby.Single(n => n.Kind == PlaceNearbyKind.Metro).Metres);

            place.SetNearby([PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 150)], "owner", DateTimeOffset.UtcNow);
            await read.SaveChangesAsync();
        }

        await using var again = Db();
        var replaced = await again.PlaceCharacteristics.SingleAsync(p => p.TenantId == tenant);
        Assert.Equal(150, Assert.Single(replaced.Nearby).Metres);
        Assert.Empty((await again.PlaceCharacteristics.SingleAsync(p => p.TenantId == before)).Nearby);
    }

    // #10379 / DEC-409 — the outage queue in its own column: each studio reads back ITS queue and no other, a second save replaces it, a clear is stored as null, and a row that
    // existed before the migration reads as «not declared».
    [Fact]
    public async Task PowerOutageQueue_IsPerStudio_SurvivesARoundTrip_ClearsToNull_AndAnOldRowReadsNone()
    {
        var declaredAt = new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
        var studio = new TenantId(Guid.NewGuid());
        var other = new TenantId(Guid.NewGuid());
        var before = new TenantId(Guid.NewGuid());
        await using (var write = Db())
        {
            var place = PlaceCharacteristics.Create(studio);
            place.SetPowerOutageQueue("GPV3.1", "owner", declaredAt);
            var otherPlace = PlaceCharacteristics.Create(other);
            otherPlace.SetPowerOutageQueue("GPV5.2", "owner", declaredAt);
            write.PlaceCharacteristics.AddRange(place, otherPlace, PlaceCharacteristics.Create(before));
            await write.SaveChangesAsync();
        }

        await using (var read = Db())
        {
            Assert.Equal("GPV3.1", (await read.PlaceCharacteristics.SingleAsync(p => p.TenantId == studio)).PowerOutageQueue);
            Assert.Equal("GPV5.2", (await read.PlaceCharacteristics.SingleAsync(p => p.TenantId == other)).PowerOutageQueue);
            Assert.Null((await read.PlaceCharacteristics.SingleAsync(p => p.TenantId == before)).PowerOutageQueue);

            (await read.PlaceCharacteristics.SingleAsync(p => p.TenantId == studio)).SetPowerOutageQueue("GPV4.1", "owner", declaredAt);
            await read.SaveChangesAsync();
        }

        await using (var replaced = Db())
        {
            Assert.Equal("GPV4.1", (await replaced.PlaceCharacteristics.SingleAsync(p => p.TenantId == studio)).PowerOutageQueue);
            (await replaced.PlaceCharacteristics.SingleAsync(p => p.TenantId == studio)).SetPowerOutageQueue(null, "owner", declaredAt);
            await replaced.SaveChangesAsync();
        }

        await using var again = Db();
        Assert.Null((await again.PlaceCharacteristics.SingleAsync(p => p.TenantId == studio)).PowerOutageQueue);
        Assert.Equal("GPV5.2", (await again.PlaceCharacteristics.SingleAsync(p => p.TenantId == other)).PowerOutageQueue);
    }

    [Fact]
    public async Task Amenities_SurviveARoundTrip_AndASecondSaveReplacesThem()
    {
        var tenant = new TenantId(Guid.NewGuid());
        await using (var write = Db())
        {
            var place = PlaceCharacteristics.Create(tenant);
            place.SetAmenities(
                [PlaceAmenity.WithHours("power.generator", 6), PlaceAmenity.Shelter("safety.shelter", "підвал", 4, ShelterAlarmOutcome.PauseAndShelter, "пауза", 60)],
                [OwnAmenity.Create("Чайна кімната", "comfort")],
                "owner", DateTimeOffset.UtcNow);
            write.PlaceCharacteristics.Add(place);
            await write.SaveChangesAsync();
        }

        await using (var read = Db())
        {
            var place = await read.PlaceCharacteristics.SingleAsync(p => p.TenantId == tenant);
            Assert.Equal(["power.generator", "safety.shelter"], place.Amenities.Select(a => a.Key));
            Assert.Equal(4, place.Amenities[1].ShelterMinutes);
            Assert.Equal("Чайна кімната", Assert.Single(place.OwnAmenities).Text);

            place.SetAmenities([PlaceAmenity.Plain("comfort.shower")], [], "owner", DateTimeOffset.UtcNow);
            await read.SaveChangesAsync();
        }

        await using var again = Db();
        var replaced = await again.PlaceCharacteristics.SingleAsync(p => p.TenantId == tenant);
        Assert.Equal("comfort.shower", Assert.Single(replaced.Amenities).Key);
        Assert.Empty(replaced.OwnAmenities);
    }

    [Fact]
    public async Task ARowWrittenBeforeTheColumnsExisted_ReadsAsDeclaredNothing()
    {
        var tenant = Guid.NewGuid();
        await using (var raw = Db())
        {
            // The columns have a default of '[]' in the migration; a row inserted without naming them is
            // exactly what an existing tenant's row looks like after the migration runs.
            await raw.Database.ExecuteSqlAsync(
                $"""INSERT INTO platform.place_characteristics (tenant_id, disciplines_welcomed) VALUES ({tenant}, '[]'::jsonb)""");
        }

        await using var read = Db();
        var place = await read.PlaceCharacteristics.SingleAsync(p => p.TenantId == new TenantId(tenant));

        Assert.Empty(place.Amenities);
        Assert.Empty(place.OwnAmenities);
    }

    // D48-A7 against real rows: «і» means every key, own amenities are never searched, and a place that declared
    // nothing never matches.
    [Fact]
    public async Task SearchTenantsByAmenities_RequiresEveryKey_AndNeverMatchesAnOwnAmenity()
    {
        var both = new TenantId(Guid.NewGuid());
        var onlyGenerator = new TenantId(Guid.NewGuid());
        var ownOnly = new TenantId(Guid.NewGuid());
        var nothing = new TenantId(Guid.NewGuid());
        await using (var write = Db())
        {
            var now = DateTimeOffset.UtcNow;
            var a = PlaceCharacteristics.Create(both);
            a.SetAmenities([PlaceAmenity.WithHours("power.generator", 6), PlaceAmenity.Plain("comfort.shower")], [], "o", now);
            var b = PlaceCharacteristics.Create(onlyGenerator);
            b.SetAmenities([PlaceAmenity.WithHours("power.generator", 3)], [], "o", now);
            var c = PlaceCharacteristics.Create(ownOnly);
            c.SetAmenities([], [OwnAmenity.Create("power.generator", null)], "o", now);
            var d = PlaceCharacteristics.Create(nothing);
            write.PlaceCharacteristics.AddRange(a, b, c, d);
            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var repository = new PlaceCharacteristicsRepository(read);

        var generator = await repository.SearchTenantsByAmenitiesAsync(["power.generator"], CancellationToken.None);
        var generatorAndShower = await repository.SearchTenantsByAmenitiesAsync(["POWER.generator", "comfort.shower"], CancellationToken.None);
        var noKeys = await repository.SearchTenantsByAmenitiesAsync([], CancellationToken.None);

        Assert.Contains(both, generator);
        Assert.Contains(onlyGenerator, generator);
        Assert.DoesNotContain(ownOnly, generator);
        Assert.DoesNotContain(nothing, generator);
        Assert.Contains(both, generatorAndShower);
        Assert.DoesNotContain(onlyGenerator, generatorAndShower);
        Assert.Empty(noKeys);
    }
}
