// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #12885 — the migration applies and a report, its review and the hold come back from a real PostgreSQL.
[Trait("Category", "RequiresContainer")]
public sealed class AppMisconductPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AReportAndItsReview_SurviveTheRoundTrip()
    {
        var postgres = new SharedPostgresContainer();
        await postgres.InitializeAsync();
        var database = "flowos_misconduct_" + Guid.NewGuid().ToString("N");
        await postgres.EnsureDatabaseAsync(database);
        var connectionString = postgres.GetConnectionString(database);
        // The outbox table is Platform's migration; the module's context only maps it.
        await using (var platform = new PlatformDbContext(new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(connectionString).Options))
            await platform.Database.MigrateAsync();
        var options = new DbContextOptionsBuilder<DeveloperPlatformDbContext>().UseNpgsql(connectionString).Options;

        var developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Dev", Now);
        var app = AppRegistration.Register(developer, "App", Now);
        var reviewer = new PlatformActorId(Guid.NewGuid());
        var report = AppMisconductReport.FileByReviewer(app, reviewer, AppMisconductCategory.Security, "Leak", Now);
        var outcome = AppMisconductReviewOutcome.Decide(app, [report], [], [], [report.Id], reviewer, AppMisconductDecision.Revoked, "Confirmed", Now);
        await using (var db = new DeveloperPlatformDbContext(options))
        {
            await db.Database.MigrateAsync();
            db.AddRange(developer, app, report, outcome);
            await db.SaveChangesAsync();
        }

        await using var read = new DeveloperPlatformDbContext(options);
        var stored = await read.AppMisconductReviewOutcomes.SingleAsync();
        Assert.Equal([report.Id], stored.ReportIds);
        Assert.Equal(AppMisconductReportStatus.Revoked,
            AppMisconductReviewOutcome.StatusOf(await read.AppMisconductReports.SingleAsync(), [stored]));
        Assert.Equal(Now, (await read.AppRegistrations.SingleAsync()).HeldAt);
        await postgres.DisposeAsync();
    }
}
