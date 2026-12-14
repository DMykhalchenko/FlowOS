// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;
using Xunit;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Domain;

public class WebhookDeliveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private static (DeveloperAccount, AppRegistration, TenantAppInstallation) Installed()
    {
        var developer = DeveloperAccount.Register(Actor, "Dev", Now);
        var app = AppRegistration.Register(developer, "App", Now);
        app.PublishSelfService(developer, [AppScope.BookingRead], Now);
        var installation = TenantAppInstallation.Install(
            new TenantId(Guid.NewGuid()), app, developer, true, 1, [AppScope.BookingRead], Actor, Now);
        return (developer, app, installation);
    }

    private static WebhookDelivery Delivery() =>
        WebhookDelivery.Enqueue(Installed().Item3, AppScope.BookingRead, Guid.NewGuid(), "BookingCreated", "{}", Now);

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Theory]
    [InlineData("http://example.com/hook")]
    [InlineData("https://127.0.0.1/hook")]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://db.internal/hook")]
    public void TheWebhookAddress_MustBePublicHttps(string url)
    {
        var (developer, app, _) = Installed();

        Assert.Equal("developer_platform.webhook_url_invalid", Refusal(() => app.SetWebhookUrl(developer, url, Now)));
    }

    [Fact]
    public void TheWebhookAddress_IsKeptAndCleared()
    {
        var (developer, app, _) = Installed();

        app.SetWebhookUrl(developer, "https://example.com/hook", Now);
        Assert.Equal("https://example.com/hook", app.WebhookUrl);
        app.SetWebhookUrl(developer, " ", Now);

        Assert.Null(app.WebhookUrl);
    }

    [Fact]
    public void Enqueue_NeedsTheConsentedScope() =>
        Assert.Equal("developer_platform.consent_invalid", Refusal(() =>
            WebhookDelivery.Enqueue(Installed().Item3, AppScope.ShopRead, Guid.NewGuid(), "OrderPlaced", "{}", Now)));

    [Fact]
    public void Retries_AreBounded_AndEndInFailed()
    {
        var delivery = Delivery();

        for (var i = 1; i < WebhookDelivery.MaxAttempts; i++)
        {
            delivery.RecordFailure("http_500", Now);
            Assert.Equal(WebhookDeliveryStatus.Pending, delivery.Status);
            Assert.True(delivery.NextAttemptAt > Now);
        }

        delivery.RecordFailure("http_500", Now);

        Assert.Equal(WebhookDeliveryStatus.Failed, delivery.Status);
        Assert.Equal("developer_platform.delivery_finished", Refusal(() => delivery.RecordSuccess(Now)));
    }
}
