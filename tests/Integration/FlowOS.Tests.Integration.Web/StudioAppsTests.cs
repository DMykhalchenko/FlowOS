// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Access;
using FlowOS.Modules.DeveloperPlatform.Application.StudioApps;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;
using FlowOS.Modules.DeveloperPlatform.Infrastructure;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #13020 — the studio's screen of third-party apps, each call in its own scope as the screen makes it, over a real PostgreSQL.
[Trait("Category", "RequiresContainer")]
public sealed class StudioAppsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AStudio_SeesRevokesAndReportsItsOwnApps_AndNeverAnotherStudios()
    {
        var postgres = new SharedPostgresContainer();
        await postgres.InitializeAsync();
        var database = "flowos_studioapps_" + Guid.NewGuid().ToString("N");
        await postgres.EnsureDatabaseAsync(database);
        var connectionString = postgres.GetConnectionString(database);
        await using (var platform = new PlatformDbContext(new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(connectionString).Options))
            await platform.Database.MigrateAsync();

        var manager = new PlatformActorId(Guid.NewGuid());
        var mine = new TenantId(Guid.NewGuid());
        var other = new TenantId(Guid.NewGuid());
        var spaces = Substitute.For<ISpaceAuthority>();
        spaces.IsOwnerOrAdminAsync(manager, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(true);
        spaces.IsOwnerOrAdminAsync(Arg.Is<PlatformActorId>(a => a != manager), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(false);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Platform"] = connectionString })
            .Build();
        await using var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(configuration)
            .AddSingleton(spaces).AddSingleton(TimeProvider.System)
            .AddDeveloperPlatformInfrastructure(configuration).BuildServiceProvider();
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>().Database.MigrateAsync();

        async Task<T> Run<THandler, T>(Func<THandler, Task<T>> call) where THandler : notnull
        {
            await using var scope = services.CreateAsyncScope();
            return await call(scope.ServiceProvider.GetRequiredService<THandler>());
        }

        Task Do<THandler>(Func<THandler, Task> call) where THandler : notnull =>
            Run<THandler, bool>(async h => { await call(h); return true; });

        AppInstallationId mineId;
        AppInstallationId theirsId;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>();
            var developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Студія Код", Now);
            var app = AppRegistration.Register(developer, "Розклад на сайті", Now);
            app.PublishSelfService(developer, [AppScope.BookingRead], Now);
            var a = TenantAppInstallation.Install(mine, app, developer, true, 1, [AppScope.BookingRead], manager, Now);
            var b = TenantAppInstallation.Install(other, app, developer, true, 1, [AppScope.BookingRead], manager, Now);
            var failed = WebhookDelivery.Enqueue(a, AppScope.BookingRead, Guid.NewGuid(), "BookingCreated", "{}", Now);
            for (var i = 0; i < WebhookDelivery.MaxAttempts; i++)
                failed.RecordFailure("http_500", Now.AddMinutes(i));
            var pending = WebhookDelivery.Enqueue(a, AppScope.BookingRead, Guid.NewGuid(), "BookingCancelled", "{}", Now);
            var theirFailed = WebhookDelivery.Enqueue(b, AppScope.BookingRead, Guid.NewGuid(), "BookingCreated", "{}", Now);
            for (var i = 0; i < WebhookDelivery.MaxAttempts; i++)
                theirFailed.RecordFailure("http_500", Now.AddMinutes(i));
            db.AddRange(developer, app, a, b, failed, pending, theirFailed);
            await db.SaveChangesAsync();
            mineId = a.Id;
            theirsId = b.Id;
        }

        var row = Assert.Single(await Run<ListStudioAppsHandler, IReadOnlyList<StudioAppRow>>(h => h.HandleAsync(manager, mine, default)));
        Assert.Equal(mineId, row.InstallationId);
        Assert.Equal(1, row.FailedDeliveries);

        var detail = await Run<ReadStudioAppHandler, StudioAppDetail?>(h => h.HandleAsync(manager, mine, mineId, default));
        Assert.Equal("BookingCreated", Assert.Single(detail!.FailedDeliveries).EventName);
        Assert.Null(detail.ReportedAt);
        Assert.Null(await Run<ReadStudioAppHandler, StudioAppDetail?>(h => h.HandleAsync(manager, mine, theirsId, default)));

        await Do<ReportStudioAppHandler>(h => h.HandleAsync(manager, mine, mineId, "Показує імена учнів", default));
        await Do<ReportStudioAppHandler>(h => h.HandleAsync(manager, mine, mineId, "Ще раз", default));
        await using (var scope = services.CreateAsyncScope())
        {
            var report = await scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>().AppMisconductReports.SingleAsync();
            Assert.Equal(mine.Value, report.FiledByStudioId);
            Assert.Equal(AppMisconductCategory.Complaint, report.Category);
        }

        Assert.NotNull((await Run<ReadStudioAppHandler, StudioAppDetail?>(h => h.HandleAsync(manager, mine, mineId, default)))!.ReportedAt);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Do<RevokeStudioAppHandler>(h => h.HandleAsync(manager, mine, theirsId, default)));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Do<RevokeStudioAppHandler>(h => h.HandleAsync(new PlatformActorId(Guid.NewGuid()), mine, mineId, default)));

        await Do<RevokeStudioAppHandler>(h => h.HandleAsync(manager, mine, mineId, default));

        Assert.Empty(await Run<ListStudioAppsHandler, IReadOnlyList<StudioAppRow>>(h => h.HandleAsync(manager, mine, default)));
        Assert.Single(await Run<ListStudioAppsHandler, IReadOnlyList<StudioAppRow>>(h => h.HandleAsync(manager, other, default)));
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>();
            Assert.False((await db.TenantAppInstallations.SingleAsync(i => i.Id == mineId)).IsLive);
            Assert.True((await db.TenantAppInstallations.SingleAsync(i => i.Id == theirsId)).IsLive);
        }
    }
}
