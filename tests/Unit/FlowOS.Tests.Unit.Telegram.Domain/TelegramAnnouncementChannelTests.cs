using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Domain;

public sealed class TelegramAnnouncementChannelTests
{
    private static readonly TenantId TenantA = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 26, 10, 0, 0, TimeSpan.Zero);
    private const long ChatId = 987654321L;

    [Fact]
    public void Register_ProducesChannelRegisteredEvent()
    {
        var host = new PlatformActorId(Guid.NewGuid());

        var channel = TelegramAnnouncementChannel.Register(TenantA, ChatId, "Studio Clients", host, Now);

        Assert.Equal(TelegramAnnouncementChannelStatus.Active, channel.Status);
        Assert.Equal(ChatId, channel.TelegramChatId);
        Assert.Equal(host, channel.RegisteredByActorId);
        var evt = Assert.IsType<TelegramAnnouncementChannelRegistered>(Assert.Single(channel.DomainEvents));
        Assert.Equal(ChatId, evt.TelegramChatId);
        Assert.Equal(host, evt.RegisteredByActorId);
    }

    [Fact]
    public void Revoke_Active_TransitionsToRevokedAndRaisesEvent()
    {
        var registrant = new PlatformActorId(Guid.NewGuid());
        var channel = TelegramAnnouncementChannel.Register(TenantA, ChatId, "Studio Clients", registrant, Now);
        channel.ClearDomainEvents();

        var revokedAt = Now.AddDays(1);
        channel.Revoke(registrant, "no_longer_needed", revokedAt);

        Assert.Equal(TelegramAnnouncementChannelStatus.Revoked, channel.Status);
        Assert.Equal("no_longer_needed", channel.RevocationReason);
        Assert.Equal(revokedAt, channel.RevokedAtUtc);
        var evt = Assert.IsType<TelegramAnnouncementChannelRevoked>(Assert.Single(channel.DomainEvents));
        Assert.Equal("no_longer_needed", evt.Reason);
    }

    // Owner-confirmed default: revocation is a HOST-of-tenant action, not limited to whoever registered it.
    [Fact]
    public void Revoke_ByAHostWhoDidNotRegisterIt_Succeeds()
    {
        var registrant = new PlatformActorId(Guid.NewGuid());
        var otherHost = new PlatformActorId(Guid.NewGuid());
        var channel = TelegramAnnouncementChannel.Register(TenantA, ChatId, "Studio Clients", registrant, Now);

        channel.Revoke(otherHost, "studio_decision", Now.AddDays(1));

        Assert.Equal(TelegramAnnouncementChannelStatus.Revoked, channel.Status);
        Assert.Equal(otherHost, channel.RevokedByActorId);
    }

    // Matches every sibling Revoke() in this module (TelegramIdentityBinding.Revoke) — a double-click or
    // a retried request must succeed harmlessly, not surface a domain error for doing the same thing twice.
    [Fact]
    public void Revoke_AlreadyRevoked_IsIdempotent()
    {
        var host = new PlatformActorId(Guid.NewGuid());
        var channel = TelegramAnnouncementChannel.Register(TenantA, ChatId, "Studio Clients", host, Now);
        channel.Revoke(host, "first", Now.AddDays(1));
        channel.ClearDomainEvents();

        channel.Revoke(host, "second", Now.AddDays(2));

        Assert.Equal("first", channel.RevocationReason);
        Assert.Empty(channel.DomainEvents);
    }

    // Multiple Active channels per tenant are allowed by design — no revoke-on-register-new behavior
    // exists in this aggregate, so two independently-registered chats simply coexist.
    [Fact]
    public void MultipleActiveChannelsPerTenant_Coexist()
    {
        var host = new PlatformActorId(Guid.NewGuid());
        var channelA = TelegramAnnouncementChannel.Register(TenantA, ChatId, "Branch A", host, Now);
        var channelB = TelegramAnnouncementChannel.Register(TenantA, ChatId + 1, "Branch B", host, Now);

        Assert.NotEqual(channelA.Id, channelB.Id);
        Assert.Equal(TelegramAnnouncementChannelStatus.Active, channelA.Status);
        Assert.Equal(TelegramAnnouncementChannelStatus.Active, channelB.Status);
    }
}
