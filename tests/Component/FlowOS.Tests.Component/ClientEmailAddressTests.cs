using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;

namespace FlowOS.Tests.Component;

// #11922 — the one rule the participant handlers share: Email is requested only for a client who has an address.
public sealed class ClientEmailAddressTests
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.InApp, NotificationChannel.Email, NotificationChannel.Telegram];

    [Fact]
    public void AClientWithAnAddress_KeepsEveryChannel()
    {
        var client = Client.CreateLinked(TenantId.New(), PlatformActorId.New(), "ira@example.test", "Ірина");

        Assert.Equal(Channels, ClientEmailAddress.Requestable(client, Channels));
    }

    [Fact]
    public void AClientWithPhoneOnly_LosesEmailAndKeepsTheRest()
    {
        var client = Client.CreateLinked(TenantId.New(), PlatformActorId.New(), null, "Ірина", phone: "+380671234567");

        Assert.Equal([NotificationChannel.InApp, NotificationChannel.Telegram], ClientEmailAddress.Requestable(client, Channels));
    }

    [Fact]
    public void NoClientAtAll_IsNotAskedForEmail()
    {
        Assert.DoesNotContain(NotificationChannel.Email, ClientEmailAddress.Requestable(null, Channels));
    }
}
