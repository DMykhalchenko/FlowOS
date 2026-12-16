// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.DeveloperConsole;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Infrastructure;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #13019 — the console's commands, each in its own scope as the screens call them, over a real PostgreSQL.
[Trait("Category", "RequiresContainer")]
public sealed class DeveloperConsoleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ADeveloper_BuildsAnApp_AndAnswersAReport_AndNobodyElseTouchesIt()
    {
        var postgres = new SharedPostgresContainer();
        await postgres.InitializeAsync();
        var database = "flowos_console_" + Guid.NewGuid().ToString("N");
        await postgres.EnsureDatabaseAsync(database);
        var connectionString = postgres.GetConnectionString(database);
        await using (var platform = new PlatformDbContext(new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(connectionString).Options))
            await platform.Database.MigrateAsync();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Platform"] = connectionString })
            .Build();
        await using var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(configuration)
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

        Task<DeveloperConsoleView?> Read(PlatformActorId who) =>
            Run<ReadDeveloperConsoleHandler, DeveloperConsoleView?>(h => h.HandleAsync(who, default));

        var actor = new PlatformActorId(Guid.NewGuid());
        var stranger = new PlatformActorId(Guid.NewGuid());
        Assert.Null(await Read(actor));

        var account = await Run<RegisterDeveloperHandler, object>(async h => await h.HandleAsync(actor, "Dev", default));
        Assert.Equal(account, await Run<RegisterDeveloperHandler, object>(async h => await h.HandleAsync(actor, "Other", default)));

        var appId = await Run<RegisterAppHandler, AppRegistrationId>(h => h.HandleAsync(actor, "App", default));
        await Do<SetAppRedirectUriHandler>(h => h.HandleAsync(actor, appId, "https://app.example.com/callback", default));
        await Do<SetAppWebhookUrlHandler>(h => h.HandleAsync(actor, appId, "https://app.example.com/hook", default));
        var secret = await Run<IssueAppClientSecretHandler, string>(h => h.HandleAsync(actor, appId, default));
        Assert.Equal(1, await Run<AddAppVersionHandler, int>(h => h.HandleAsync(actor, appId, [AppScope.BookingRead], default)));
        Assert.Equal(2, await Run<AddAppVersionHandler, int>(h => h.HandleAsync(actor, appId, [AppScope.ClientReadFull], default)));
        await Do<DeprecateAppVersionHandler>(h => h.HandleAsync(actor, appId, 1, default));

        var app = Assert.Single((await Read(actor))!.Apps);
        Assert.True(app.AcceptsSecret(secret));
        Assert.Equal([AppVersionStatus.Deprecated, AppVersionStatus.PendingReview], app.Versions.OrderBy(v => v.Number).Select(v => v.Status));
        await Do<RetireAppClientSecretHandler>(h => h.HandleAsync(actor, appId, app.Secrets[0].Id, default));

        await Run<RegisterDeveloperHandler, object>(async h => await h.HandleAsync(stranger, "Stranger", default));
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Do<DeprecateAppVersionHandler>(h => h.HandleAsync(stranger, appId, 2, default)));
        Assert.Equal("developer_platform.app_not_owned", refused.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Do<SetAppVisibilityHandler>(h => h.HandleAsync(stranger, appId, AppVisibility.Public, default)));

        AppMisconductReportId reportId;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>();
            var report = AppMisconductReport.FileByReviewer(
                await db.AppRegistrations.SingleAsync(), new PlatformActorId(Guid.NewGuid()), AppMisconductCategory.Complaint, "Too wide", Now);
            db.Add(report);
            await db.SaveChangesAsync();
            reportId = report.Id;
        }

        await Do<SetDeveloperSelfSuspensionHandler>(h => h.HandleAsync(actor, true, default));
        var suspended = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Run<IssueAppClientSecretHandler, string>(h => h.HandleAsync(actor, appId, default)));
        Assert.Equal("developer_platform.account_suspended", suspended.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Do<RespondToAppReportHandler>(h => h.HandleAsync(stranger, reportId, "Not mine", default)));
        await Do<RespondToAppReportHandler>(h => h.HandleAsync(actor, reportId, "Fixed", default));
        await Do<SetDeveloperSelfSuspensionHandler>(h => h.HandleAsync(actor, false, default));

        var view = (await Read(actor))!;
        Assert.False(view.Account.IsSuspended);
        Assert.NotNull(view.Apps[0].Secrets[0].RetiredAt);
        Assert.Equal("Fixed", Assert.Single(view.Responses).Text);
        await postgres.DisposeAsync();
    }
}
