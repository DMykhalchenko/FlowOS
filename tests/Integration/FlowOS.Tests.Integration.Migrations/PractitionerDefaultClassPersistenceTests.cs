// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #6957 / DEC-165 — the teacher's default class format and room link: NULL on a freshly migrated row, and a
// set value round-trips through the string mapping.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class PractitionerDefaultClassPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Room = "https://meet.example.com/room-42";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_practitioner_default_class_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<PractitionerProfile> PersistAndReloadAsync(Action<PractitionerProfile>? configure = null)
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var profile = PractitionerProfile.Create(PlatformActorId.New(), "Default Class Teacher");
        configure?.Invoke(profile);

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            ctx.PractitionerProfiles.Add(profile);
            await ctx.SaveChangesAsync();
        }

        await using var read = new PractitionerDbContext(Options());
        return await read.PractitionerProfiles.AsNoTracking().FirstAsync(p => p.Id == profile.Id);
    }

    [Fact]
    public async Task NewProfile_PersistsWithNoDefaults()
    {
        var reloaded = await PersistAndReloadAsync();

        Assert.Null(reloaded.DefaultClassFormat);
        Assert.Null(reloaded.DefaultMeetingLink);
    }

    [Fact]
    public async Task Defaults_RoundTrip()
    {
        var reloaded = await PersistAndReloadAsync(p =>
        {
            p.SetDefaultClassFormat(ClassFormat.Online);
            p.SetDefaultMeetingLink(Room);
        });

        Assert.Equal(ClassFormat.Online, reloaded.DefaultClassFormat);
        Assert.Equal(Room, reloaded.DefaultMeetingLink);
    }
}
