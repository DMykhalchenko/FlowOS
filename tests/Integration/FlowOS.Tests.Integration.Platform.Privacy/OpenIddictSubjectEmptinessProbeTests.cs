// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #5879 second slice — the per-probe non-zero control the spec's registry-completeness test names. Also
/// the registry's identity signal (<see cref="IEmptinessProbe.IsIdentitySignal"/>): a real database is
/// what proves it against the actual <c>OpenIddictTokens</c> table this reads, schema-qualified per #3797.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class OpenIddictSubjectEmptinessProbeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_openiddict_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorHoldingAToken()
    {
        var actorId = PlatformActorId.New();
        var token = new OpenIddictEntityFrameworkCoreToken
        {
            Id = Guid.NewGuid().ToString(),
            Subject = actorId.Value.ToString(),
            Type = "bearer",
            Status = "valid",
            ConcurrencyToken = Guid.NewGuid().ToString("N"),
            CreationDate = DateTime.UtcNow,
        };

        await using (var db = Db())
        {
            db.Set<OpenIddictEntityFrameworkCoreToken>().Add(token);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new OpenIddictSubjectEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoToken()
    {
        await using var read = Db();
        var answer = await new OpenIddictSubjectEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
