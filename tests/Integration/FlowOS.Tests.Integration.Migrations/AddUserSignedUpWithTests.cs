// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-432 / D52-X63k (#12166) — the way an account was created with is stored by its NAME on a real PostgreSQL, and read back as the same way;
// an account with none stays null (its primary way is then read from what it holds).
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class AddUserSignedUpWithTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_user_signed_up_with_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PlatformDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

    [Theory]
    [InlineData(SignInWay.Google)]
    [InlineData(SignInWay.Facebook)]
    [InlineData(null)]
    public async Task TheWay_RoundTrips_AsItsName(SignInWay? way)
    {
        var user = FlowOSUser.CreateEmailKeyedUser($"{Guid.NewGuid():N}@example.com", signedUpWith: way);
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Users.Add(user);
            await ctx.SaveChangesAsync();
        }

        await using var read = new PlatformDbContext(Options());
        Assert.Equal(way, (await read.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id)).SignedUpWith);
        var stored = await read.Database
            .SqlQuery<string?>($"select signed_up_with as \"Value\" from public.\"AspNetUsers\" where \"Id\" = {user.Id}")
            .SingleAsync();
        Assert.Equal(way?.ToString(), stored);
    }
}
