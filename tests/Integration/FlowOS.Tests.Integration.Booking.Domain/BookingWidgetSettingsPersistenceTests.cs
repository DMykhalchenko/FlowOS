// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #7249 — the widget settings against a REAL database. The declared sites live in a private list
// mapped to a `text[]` column and are changed IN PLACE (Add/Remove on the same list instance), which a
// fake repository cannot test at all: whether EF notices an in-place change to a collection is a
// question about its value comparer, and getting it wrong saves nothing while reporting success.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class BookingWidgetSettingsPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_widget_settings_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task InPlaceChangesToTheSiteList_ArePersistedAcrossContexts()
    {
        var tenant = TenantId.New();
        await using (var ctx = new BookingDbContext(Options()))
        {
            var settings = BookingWidgetSettings.Create(tenant, Now);
            settings.AddOrigin(WidgetOrigin.Parse("https://studio.example"), Now);
            settings.SetColour(WidgetColour.Parse("#c08a7a"), Now);
            settings.SetFirstStep(WidgetFirstStep.Teacher, Now);
            ctx.BookingWidgetSettings.Add(settings);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new BookingDbContext(Options()))
        {
            var settings = await new BookingWidgetSettingsRepository(ctx).FindByTenantAsync(tenant, CancellationToken.None);
            Assert.NotNull(settings);
            settings.AddOrigin(WidgetOrigin.Parse("https://www.studio.example"), Now);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new BookingDbContext(Options()))
        {
            var settings = await new BookingWidgetSettingsRepository(ctx).FindByTenantAsync(tenant, CancellationToken.None);
            Assert.NotNull(settings);
            Assert.Equal(
                ["https://studio.example", "https://www.studio.example"], settings.Origins.Select(o => o.Value));
            Assert.Equal("#c08a7a", settings.ColourHex);
            Assert.Equal(WidgetFirstStep.Teacher, settings.FirstStep);

            settings.RemoveOrigin(WidgetOrigin.Parse("https://studio.example"), Now);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new BookingDbContext(Options()))
        {
            var settings = await new BookingWidgetSettingsRepository(ctx).FindByTenantAsync(tenant, CancellationToken.None);
            Assert.Equal(["https://www.studio.example"], settings!.Origins.Select(o => o.Value));
        }
    }

    // Two admins making a studio's FIRST change: each context asks for the row before either has saved.
    // With find-then-insert the second SaveChanges died on the primary key and its change was lost.
    [Fact]
    public async Task TwoFirstWrites_LandOnTheOneRow_AndBothChangesSurvive()
    {
        var tenant = TenantId.New();
        await using var first = new BookingDbContext(Options());
        await using var second = new BookingDbContext(Options());
        var a = await new BookingWidgetSettingsRepository(first).GetOrCreateAsync(tenant, Now, CancellationToken.None);
        var b = await new BookingWidgetSettingsRepository(second).GetOrCreateAsync(tenant, Now, CancellationToken.None);

        a.SetFirstStep(WidgetFirstStep.Teacher, Now);
        await first.SaveChangesAsync();
        b.SetColour(WidgetColour.Parse("#c08a7a"), Now);
        await second.SaveChangesAsync();

        await using var read = new BookingDbContext(Options());
        var stored = Assert.Single(await read.BookingWidgetSettings.Where(s => s.TenantId == tenant).ToListAsync());
        Assert.Equal(WidgetFirstStep.Teacher, stored.FirstStep);
        Assert.Equal("#c08a7a", stored.ColourHex);
    }

    [Fact]
    public async Task ARowCreatedByTheDatabase_HasTheAggregatesOwnDefaults()
    {
        var tenant = TenantId.New();
        await using var ctx = new BookingDbContext(Options());

        var created = await new BookingWidgetSettingsRepository(ctx).GetOrCreateAsync(tenant, Now, CancellationToken.None);

        var inMemory = BookingWidgetSettings.Create(tenant, Now);
        Assert.Equal(inMemory.ColourHex, created.ColourHex);
        Assert.Equal(inMemory.FirstStep, created.FirstStep);
        Assert.Equal(inMemory.Origins, created.Origins);
        Assert.Equal(Now, created.UpdatedAt);
    }

    [Fact]
    public async Task ASecondStudio_SeesNoneOfTheFirstStudiosSites()
    {
        var first = TenantId.New();
        await using (var ctx = new BookingDbContext(Options()))
        {
            var settings = BookingWidgetSettings.Create(first, Now);
            settings.AddOrigin(WidgetOrigin.Parse("https://studio.example"), Now);
            ctx.BookingWidgetSettings.Add(settings);
            await ctx.SaveChangesAsync();
        }

        await using var read = new BookingDbContext(Options());
        Assert.Null(await new BookingWidgetSettingsRepository(read).FindByTenantAsync(TenantId.New(), CancellationToken.None));
    }
}
