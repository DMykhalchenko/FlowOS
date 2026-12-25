// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Modules.Platform.Infrastructure.Conversion;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #7588 (DEC-323) — the three reads and the writes the steps need, against a REAL database: whether the city grouping
// (lower(city) with the greatest spelling shown) and the status sets translate, and whether a closed lead's anonymised
// contact and the schedule mark actually reach the row.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class ConversionLeadRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_leads_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    private static ConversionLead Request(string contact, string city, DateTimeOffset at)
        => ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Студія", contact, city, null, at);

    private async Task SaveAsync(params ConversionLead[] leads)
    {
        await using var db = Db();
        var repository = new ConversionLeadRepository(db);
        foreach (var lead in leads)
            await repository.AddAsync(lead, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Cities_GroupOnLowerCity_CountOnlyTheWindow_MostFirst()
    {
        await SaveAsync(
            Request("+380 67 000 00 01", "Київ", Now.AddDays(-1)),
            Request("+380 67 000 00 02", "київ", Now.AddDays(-2)),
            Request("+380 67 000 00 03", "Львів", Now.AddDays(-3)),
            Request("+380 67 000 00 04", "Одеса", Now.AddDays(-91)));

        await using var db = Db();
        var cities = await new ConversionLeadRepository(db).CountByCitySinceAsync(Now.AddDays(-90), 20, CancellationToken.None);

        Assert.Equal(2, cities.Count);
        Assert.Equal(2, cities[0].Applications);
        Assert.Equal("Київ".ToLowerInvariant(), cities[0].City.ToLowerInvariant());
        Assert.Equal(new FlowOS.Modules.Platform.Application.Conversion.ConversionLeadCityCount("Львів", 1), cities[1]);
    }

    [Fact]
    public async Task ByStatuses_ReturnsAnsweredAndBookingShownTogether_OldestSubmittedFirst()
    {
        var newer = Request("@maria_yoga", "Київ", Now.AddDays(-1));
        var older = Request("+380 67 111 22 33", "Львів", Now.AddDays(-5));
        var fresh = Request("+380 67 999 88 77", "Одеса", Now.AddDays(-2));
        newer.Answer(Operator, Now);
        older.Answer(Operator, Now);
        older.ShowBooking(Operator, Now);
        await SaveAsync(newer, older, fresh);

        await using var db = Db();
        var leads = await new ConversionLeadRepository(db).GetByStatusesAsync(
            [ConversionLeadStatus.Answered, ConversionLeadStatus.BookingShown], 200, CancellationToken.None);

        Assert.Equal([older.Id, newer.Id], leads.Select(l => l.Id));
    }

    [Fact]
    public async Task AClosedLead_ReachesTheRowWithoutItsContact_AndTheScheduleMarkIsKept()
    {
        var closed = Request("@maria_yoga", "Київ", Now);
        closed.Answer(Operator, Now);
        closed.MarkScheduleMoved(Operator, Now.AddHours(1));
        closed.ShowBooking(Operator, Now.AddHours(2));
        closed.CloseWithSpace(Operator, Now.AddHours(3));
        var open = Request("+380 67 555 44 33", "Львів", Now);
        open.Answer(Operator, Now);
        await SaveAsync(closed, open);

        await using var db = Db();
        var reloaded = await db.ConversionLeads.AsNoTracking().ToListAsync();

        var closedRow = reloaded.Single(l => l.Id == closed.Id);
        Assert.Null(closedRow.Contact);
        Assert.Equal(ConversionLeadStatus.SpaceCreated, closedRow.Status);
        Assert.Equal(Now.AddHours(1), closedRow.ScheduleMovedAtUtc);
        Assert.NotNull(reloaded.Single(l => l.Id == open.Id).Contact);
    }
}
