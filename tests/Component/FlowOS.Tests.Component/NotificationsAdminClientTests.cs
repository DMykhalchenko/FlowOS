using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5248 — NotificationsAdminClient.IsReachableAsync, the request-side gate that must refuse a Telegram
// (or Messenger) request for a recipient nothing can actually deliver to, BEFORE a row is written that can
// only fail three retries deep, invisibly, on the tenant-wide «Сповіщення» feed rather than in front of
// the operator who just sent it. Exercised directly, without a DI container, the same reason
// TelegramNotificationDispatchWorker.ProcessOneAsync is (see that suite).
public sealed class NotificationsAdminClientTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static IClientRepository ClientRepositoryReturning(Client? client)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(client));
        return clients;
    }

    // The exact reported scenario: a walk-in/staff-entered client with no platform account at all.
    private static Client AWalkInClient() =>
        Client.Create(Tenant, "Олена", "Коваль", "olena@example.test", null, gdprConsentGiven: true);

    [Theory]
    [InlineData(NotificationChannel.Telegram)]
    [InlineData(NotificationChannel.Messenger)]
    public async Task IsReachableAsync_ClientWithNoLinkedActor_NotReachable(NotificationChannel channel)
    {
        var client = AWalkInClient();
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            channel,
            ClientRepositoryReturning(client),
            HostReachability.For(actorId: null, telegramBound: true, messengerBound: true),
            CancellationToken.None);

        Assert.False(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ClientLinkedButNoTelegramBinding_NotReachable()
    {
        var client = Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), "olena@example.test");
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            NotificationChannel.Telegram,
            ClientRepositoryReturning(client),
            HostReachability.For(client.LinkedActorId, telegramBound: false),
            CancellationToken.None);

        Assert.False(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ClientLinkedWithActiveTelegramBinding_Reachable()
    {
        var client = Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), "olena@example.test");
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            NotificationChannel.Telegram,
            ClientRepositoryReturning(client),
            HostReachability.For(client.LinkedActorId, telegramBound: true),
            CancellationToken.None);

        Assert.True(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ErasedClient_NotReachable()
    {
        var client = Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), "olena@example.test");
        client.Erase(DateTimeOffset.UtcNow);

        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            NotificationChannel.Telegram,
            ClientRepositoryReturning(client),
            HostReachability.For(client.LinkedActorId, telegramBound: true),
            CancellationToken.None);

        Assert.False(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ActorRefWithNoBinding_NotReachable()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"actor:{actorId.Value}",
            NotificationChannel.Telegram,
            Substitute.For<IClientRepository>(),
            HostReachability.For(actorId, telegramBound: false),
            CancellationToken.None);

        Assert.False(reachable);
    }

    [Fact]
    public async Task IsReachableAsync_ActorRefWithBinding_Reachable()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"actor:{actorId.Value}",
            NotificationChannel.Telegram,
            Substitute.For<IClientRepository>(),
            HostReachability.For(actorId, telegramBound: true),
            CancellationToken.None);

        Assert.True(reachable);
    }

    // Email needs no binding and InApp is read in the product rather than delivered out of it — neither is
    // a channel HostChannelReachability gates, so this precheck must not refuse either, even for the exact
    // "no linked actor" case that IS refused on Telegram/Messenger above.
    [Theory]
    [InlineData(NotificationChannel.Email)]
    [InlineData(NotificationChannel.InApp)]
    public async Task IsReachableAsync_UngatedChannel_ReachableEvenWithNoLinkedActor(NotificationChannel channel)
    {
        var client = AWalkInClient();
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            $"client:{client.Id.Value}",
            channel,
            ClientRepositoryReturning(client),
            HostReachability.For(actorId: null, telegramBound: false, messengerBound: false),
            CancellationToken.None);

        Assert.True(reachable);
    }

    // An unparsable ref is not this gate's job — RequestNotificationHandler's own guard throws the more
    // specific notification.invalid_recipient_ref, so this precheck must not pre-empt it with the wrong code.
    [Fact]
    public async Task IsReachableAsync_UnparsableRecipientRef_TreatedAsReachable_LeavesTheGuardToTheHandler()
    {
        var reachable = await NotificationsAdminClient.IsReachableAsync(
            Tenant,
            "not-a-typed-ref",
            NotificationChannel.Telegram,
            Substitute.For<IClientRepository>(),
            HostReachability.For(actorId: null, telegramBound: false),
            CancellationToken.None);

        Assert.True(reachable);
    }
}
