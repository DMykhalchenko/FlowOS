// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Application.StudioApps;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Infrastructure;

public class StudioAppsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeProvider Clock = new FixedClock(Now);
    private static readonly PlatformActorId Manager = new(Guid.NewGuid());
    private static readonly PlatformActorId Stranger = new(Guid.NewGuid());
    private static readonly TenantId Mine = new(Guid.NewGuid());
    private static readonly TenantId Other = new(Guid.NewGuid());

    private readonly DeveloperAccount _developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Студія Код", Now);
    private readonly AppRegistration _app;
    private readonly TenantAppInstallation _mine;
    private readonly TenantAppInstallation _theirs;
    private readonly ITenantAppInstallationRepository _installations = Substitute.For<ITenantAppInstallationRepository>();
    private readonly IAppRegistrationRepository _apps = Substitute.For<IAppRegistrationRepository>();
    private readonly IDeveloperAccountRepository _developers = Substitute.For<IDeveloperAccountRepository>();
    private readonly IWebhookDeliveryRepository _deliveries = Substitute.For<IWebhookDeliveryRepository>();
    private readonly IAppMisconductRepository _reports = Substitute.For<IAppMisconductRepository>();
    private readonly ISpaceAuthority _spaces = Substitute.For<ISpaceAuthority>();

    public StudioAppsHandlerTests()
    {
        _app = AppRegistration.Register(_developer, "Розклад на сайті", Now);
        _app.PublishSelfService(_developer, [AppScope.BookingRead, AppScope.SchedulingRead], Now);
        _mine = Install(Mine);
        _theirs = Install(Other);
        _installations.FindAsync(_mine.Id, Arg.Any<CancellationToken>()).Returns(_mine);
        _installations.FindAsync(_theirs.Id, Arg.Any<CancellationToken>()).Returns(_theirs);
        _installations.GetLiveOfTenantAsync(Mine, Arg.Any<CancellationToken>()).Returns([_mine]);
        _installations.GetLiveOfTenantAsync(Other, Arg.Any<CancellationToken>()).Returns([_theirs]);
        _apps.FindAsync(_app.Id, Arg.Any<CancellationToken>()).Returns(_app);
        _developers.FindAsync(_developer.Id, Arg.Any<CancellationToken>()).Returns(_developer);
        _spaces.IsOwnerOrAdminAsync(Manager, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(true);
        _spaces.IsOwnerOrAdminAsync(Stranger, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(false);
        _deliveries.CountFailedAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<AppInstallationId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<AppInstallationId, int>());
        _deliveries.GetFailedAsync(Arg.Any<TenantId>(), Arg.Any<AppInstallationId>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([]);
    }

    private TenantAppInstallation Install(TenantId space) =>
        TenantAppInstallation.Install(space, _app, _developer, true, 1, [AppScope.BookingRead, AppScope.SchedulingRead], Manager, Now);

    private ListStudioAppsHandler List() => new(_installations, _apps, _developers, _deliveries, _spaces);

    private ReadStudioAppHandler Read() => new(_installations, _apps, _developers, _deliveries, _reports, _spaces);

    private RevokeStudioAppHandler Revoke() => new(_installations, _spaces, Clock);

    private ReportStudioAppHandler Report() => new(_installations, _apps, _reports, _spaces, Clock);

    private static async Task<string> RefusalAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task TheList_HoldsOnlyTheAppsOfThisSpace_WithTheirFailedDeliveries()
    {
        _deliveries.CountFailedAsync(Mine, Arg.Any<IReadOnlyCollection<AppInstallationId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<AppInstallationId, int> { [_mine.Id] = 2 });

        var rows = await List().HandleAsync(Manager, Mine, CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal(_mine.Id, row.InstallationId);
        Assert.Equal("Розклад на сайті", row.AppName);
        Assert.Equal("Студія Код", row.DeveloperName);
        Assert.Equal(2, row.FailedDeliveries);
        await _installations.DidNotReceive().GetLiveOfTenantAsync(Other, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheList_IsRefusedToAPersonWhoDoesNotManageTheSpace()
    {
        Assert.Equal("developer_platform.space_manager_required",
            await RefusalAsync(() => List().HandleAsync(Stranger, Mine, CancellationToken.None)));
        await _installations.DidNotReceive().GetLiveOfTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheApp_ShowsWhatWasAllowed_TheFailedDeliveries_AndWhetherTheSpaceReported()
    {
        var delivery = WebhookDelivery.Enqueue(_mine, AppScope.BookingRead, Guid.NewGuid(), "BookingCreated", "{}", Now);
        for (var i = 0; i < WebhookDelivery.MaxAttempts; i++)
            delivery.RecordFailure("http_500", Now.AddMinutes(i));
        _deliveries.GetFailedAsync(Mine, _mine.Id, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([delivery]);
        var filed = AppMisconductReport.FileByStudio(_app, _mine, Manager, "Показує імена учнів", Now.AddHours(1));
        _reports.FindStudioReportAsync(Mine.Value, _app.Id, Arg.Any<CancellationToken>()).Returns(filed);

        var detail = await Read().HandleAsync(Manager, Mine, _mine.Id, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal([AppScope.BookingRead, AppScope.SchedulingRead], detail.Scopes.OrderBy(s => s.ToString(), StringComparer.Ordinal));
        var failed = Assert.Single(detail.FailedDeliveries);
        Assert.Equal("BookingCreated", failed.EventName);
        Assert.Equal(Now.AddHours(1), detail.ReportedAt);
    }

    [Fact]
    public async Task TheApp_OfAnotherSpace_IsNotFound_AndItsDeliveriesAreNotRead()
    {
        Assert.Null(await Read().HandleAsync(Manager, Mine, _theirs.Id, CancellationToken.None));
        await _deliveries.DidNotReceive().GetFailedAsync(
            Arg.Any<TenantId>(), Arg.Any<AppInstallationId>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheApp_AfterItWasRevoked_IsNotFound()
    {
        _mine.Uninstall(Manager, Now);

        Assert.Null(await Read().HandleAsync(Manager, Mine, _mine.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Revoking_EndsTheInstallation_SoTheNextApiCallOfItsTokenFindsNoCaller()
    {
        await Revoke().HandleAsync(Manager, Mine, _mine.Id, CancellationToken.None);

        Assert.False(_mine.IsLive);
        Assert.Equal(AppRevocationKind.Uninstalled, _mine.RevocationKind);
        await _installations.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Revoking_IsRefusedToAPersonWhoDoesNotManageTheSpace()
    {
        Assert.Equal("developer_platform.space_manager_required",
            await RefusalAsync(() => Revoke().HandleAsync(Stranger, Mine, _mine.Id, CancellationToken.None)));
        Assert.True(_mine.IsLive);
    }

    [Fact]
    public async Task Revoking_AnInstallationOfAnotherSpace_ChangesNothing()
    {
        Assert.Equal("developer_platform.studio_app_not_found",
            await RefusalAsync(() => Revoke().HandleAsync(Manager, Mine, _theirs.Id, CancellationToken.None)));
        Assert.True(_theirs.IsLive);
        await _installations.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reporting_FilesAComplaintOfThisSpace()
    {
        AppMisconductReport? filed = null;
        _reports.When(r => r.Add(Arg.Any<AppMisconductReport>())).Do(c => filed = c.Arg<AppMisconductReport>());

        await Report().HandleAsync(Manager, Mine, _mine.Id, "Показує імена учнів", CancellationToken.None);

        Assert.NotNull(filed);
        Assert.Equal(AppMisconductCategory.Complaint, filed.Category);
        Assert.Equal(Mine.Value, filed.FiledByStudioId);
        Assert.Equal(_app.Id, filed.AppId);
        await _reports.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reporting_TwiceFilesOnce()
    {
        var first = AppMisconductReport.FileByStudio(_app, _mine, Manager, "Перша", Now);
        _reports.FindStudioReportAsync(Mine.Value, _app.Id, Arg.Any<CancellationToken>()).Returns(first);

        await Report().HandleAsync(Manager, Mine, _mine.Id, "Друга", CancellationToken.None);

        _reports.DidNotReceive().Add(Arg.Any<AppMisconductReport>());
        await _reports.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reporting_NeedsADescription()
    {
        Assert.Equal("developer_platform.report_description_invalid",
            await RefusalAsync(() => Report().HandleAsync(Manager, Mine, _mine.Id, "  ", CancellationToken.None)));
        _reports.DidNotReceive().Add(Arg.Any<AppMisconductReport>());
    }

    [Fact]
    public async Task Reporting_IsRefusedToAPersonWhoDoesNotManageTheSpace_AndForAnotherSpacesApp()
    {
        Assert.Equal("developer_platform.space_manager_required",
            await RefusalAsync(() => Report().HandleAsync(Stranger, Mine, _mine.Id, "Скарга", CancellationToken.None)));
        Assert.Equal("developer_platform.studio_app_not_found",
            await RefusalAsync(() => Report().HandleAsync(Manager, Mine, _theirs.Id, "Скарга", CancellationToken.None)));
        _reports.DidNotReceive().Add(Arg.Any<AppMisconductReport>());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
