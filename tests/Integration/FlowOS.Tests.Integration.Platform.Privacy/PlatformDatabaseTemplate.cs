// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// flowos-ops#2537 — every class in this project wants a database with PlatformDbContext migrated (78 migrations,
// ~3 s). It is migrated once per test process into a template and each class gets a clone
// (SharedPostgresContainer.EnsureDatabaseFromTemplateAsync). The history table is the one the tests' own
// Options() name, so a later MigrateAsync on a clone finds every migration applied.
internal static class PlatformDatabaseTemplate
{
    public const string Key = "platform";

    public static async Task MigrateAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options;
        await using var ctx = new PlatformDbContext(options);
        await ctx.Database.MigrateAsync();
    }
}
