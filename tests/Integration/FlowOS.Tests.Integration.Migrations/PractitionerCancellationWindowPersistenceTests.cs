// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #6311 — the teacher's booking-cancellation window. PractitionerCancellationWindowTests covers the
// aggregate's own boundary; this covers what only a real database can: a NEWLY MIGRATED column defaults a
// row to 4h, and a non-default value — including zero — round-trips through the mapping (the same
// .ValueGeneratedNever() trap TenantCancellationWindowPersistenceTests caught on the studio side).
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class PractitionerCancellationWindowPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_practitioner_cancellation_window_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private async Task<PractitionerProfileId> PersistAsync(Action<PractitionerProfile>? configure = null)
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var profile = PractitionerProfile.Create(PlatformActorId.New(), "Window Teacher");
        configure?.Invoke(profile);

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            ctx.PractitionerProfiles.Add(profile);
            await ctx.SaveChangesAsync();
        }

        return profile.Id;
    }

    private async Task<int> ReadWindowAsync(PractitionerProfileId id)
    {
        await using var read = new PractitionerDbContext(Options());
        var reloaded = await read.PractitionerProfiles.AsNoTracking().FirstAsync(p => p.Id == id);
        return reloaded.CancellationWindowHours;
    }

    [Fact]
    public async Task NewProfile_PersistsWithTheDefaultWindow()
        => Assert.Equal(PractitionerProfile.DefaultCancellationWindowHours, await ReadWindowAsync(await PersistAsync()));

    [Fact]
    public async Task NonDefaultWindow_RoundTrips()
        => Assert.Equal(12, await ReadWindowAsync(await PersistAsync(p => p.SetCancellationWindowHours(12))));

    [Fact]
    public async Task ZeroWindow_RoundTrips()
        => Assert.Equal(0, await ReadWindowAsync(await PersistAsync(p => p.SetCancellationWindowHours(0))));
}
