// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Integration.Web;

// #5256 — the host is now a CLASS fixture (booting it costs ~4s, and this project was paying that once
// per [Fact], which was 46% of the whole CI run). What the fixture shares is the HOST; what a test must
// not share is the DATA, and those two used to be the same object here purely because a fresh host
// happened to bring a fresh in-memory store with it.
//
// xUnit still constructs the test CLASS once per [Fact], so the class constructor is where per-test
// isolation belongs: reset the store there and every test starts from empty exactly as it did when it
// owned the host. EnsureDeleted on the in-memory provider drops the named store outright — microseconds,
// against the seconds a second host costs.
internal static class TestHostReset
{
    // Returns the factory so a test class can reset in its FIELD INITIALISER — the one place that runs
    // per [Fact] without turning a primary constructor back into a body.
    public static T ResetPlatformStore<T>(this T factory) where T : WebApplicationFactory<Program>
        => factory.ResetStore<T, PlatformDbContext>();

    public static T ResetStore<T, TContext>(this T factory)
        where T : WebApplicationFactory<Program>
        where TContext : DbContext
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TContext>().Database;

        // Guarded, not assumed: a factory that leaves Platform on the (unreachable) Npgsql connection
        // string would turn this reset into a connection attempt and fail for a reason that has nothing
        // to do with the test.
        if (database.IsInMemory())
            database.EnsureDeleted();

        return factory;
    }
}
