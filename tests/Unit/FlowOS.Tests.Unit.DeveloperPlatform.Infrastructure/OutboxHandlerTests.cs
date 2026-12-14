// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Infrastructure;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Webhooks;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Infrastructure;

public class OutboxHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private static OutboxMessage Message(string payload) =>
        OutboxMessage.For(new TenantId(Guid.NewGuid()), "BookingCreated", payload, Now);

    [Fact]
    public async Task ASuspension_AsTheOutboxWritesIt_RevokesTheInstallations()
    {
        var developer = DeveloperAccount.Register(Actor, "Dev", Now);
        var app = AppRegistration.Register(developer, "App", Now);
        app.PublishSelfService(developer, [AppScope.BookingRead], Now);
        var installation = TenantAppInstallation.Install(
            new TenantId(Guid.NewGuid()), app, developer, true, 1, [AppScope.BookingRead], Actor, Now);
        developer.SuspendSelf(Now.AddHours(1));
        var suspended = developer.DomainEvents.OfType<DeveloperAccountSuspended>().Single();
        var installations = Substitute.For<ITenantAppInstallationRepository>();
        installations.GetLiveOfDeveloperAsync(developer.Id, Arg.Any<CancellationToken>()).Returns([installation]);

        await new ForceRevokeOnDeveloperSuspendedHandler(installations)
            .HandleAsync(Message(JsonSerializer.Serialize(suspended)), CancellationToken.None);

        Assert.Equal(AppRevocationKind.Forced, installation.RevocationKind);
        await installations.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASecurityReport_AsTheOutboxWritesIt_RevokesEveryInstallationOfTheApp()
    {
        var developer = DeveloperAccount.Register(Actor, "Dev", Now);
        var app = AppRegistration.Register(developer, "App", Now);
        app.PublishSelfService(developer, [AppScope.BookingRead], Now);
        TenantAppInstallation Install() => TenantAppInstallation.Install(
            new TenantId(Guid.NewGuid()), app, developer, true, 1, [AppScope.BookingRead], Actor, Now);
        TenantAppInstallation[] live = [Install(), Install()];
        var report = AppMisconductReport.FileByReviewer(
            app, new PlatformActorId(Guid.NewGuid()), AppMisconductCategory.Security, "Leak", Now.AddHours(1));
        var reported = report.DomainEvents.OfType<AppMisconductSecurityReported>().Single();
        var installations = Substitute.For<ITenantAppInstallationRepository>();
        installations.GetLiveOfAppAsync(app.Id, Arg.Any<CancellationToken>()).Returns(live);

        await new ForceRevokeOnSecurityReportHandler(installations)
            .HandleAsync(Message(JsonSerializer.Serialize(reported)), CancellationToken.None);

        Assert.All(live, i => Assert.Equal(AppRevocationKind.Forced, i.RevocationKind));
        await installations.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AWebhookBody_CarriesListedIdentifiersOnly()
    {
        var booking = Guid.NewGuid();

        var body = WebhookBody.From("BookingCreated", Message(
            $$"""{"BookingId":{"Value":"{{booking}}"},"ClientId":{"Value":"{{Guid.NewGuid()}}"},"PriceKopecks":100}"""));

        using var parsed = JsonDocument.Parse(body!);
        var data = parsed.RootElement.GetProperty("data");
        Assert.Equal(booking.ToString(), data.GetProperty("bookingId").GetString());
        Assert.Single(data.EnumerateObject());
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1]")]
    public void AnUnreadablePayload_QueuesNothing(string payload) =>
        Assert.Null(WebhookBody.From("BookingCreated", Message(payload)));
}
