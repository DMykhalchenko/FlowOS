using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #12495 — a Messenger binding the person has not written from in 24 h is refused by Meta (prod: 32 of 32 sends to one host in 12 days), and only the person writing again changes that,
// so the channel is not requested for it; inside the window it is, and the other channels are unaffected.
public sealed class HostChannelReachabilityWindowTests
{
    private static readonly NotificationChannel[] Both = [NotificationChannel.Messenger, NotificationChannel.Email];

    [Fact]
    public async Task AMessengerBindingInsideTheWindow_IsRequested()
    {
        var actor = PlatformActorId.New();
        var reach = HostReachability.For(actor, telegramBound: false, messengerBound: true, messengerInsideWindow: true);

        var channels = await reach.FilterAsync(Both, TenantId.New(), actor, CancellationToken.None);

        Assert.Equal(Both, channels);
    }

    [Fact]
    public async Task AMessengerBindingOutsideTheWindow_IsNotRequested_ButEmailStays()
    {
        var actor = PlatformActorId.New();
        var reach = HostReachability.For(actor, telegramBound: false, messengerBound: true, messengerInsideWindow: false);

        var channels = await reach.FilterAsync(Both, TenantId.New(), actor, CancellationToken.None);

        Assert.Equal([NotificationChannel.Email], channels);
    }
}
