using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Domain;

public sealed class TelegramIdentityBindingTests
{
    private static readonly TenantId TenantA = TenantId.New();
    private static readonly TenantId TenantB = TenantId.New();
    private const long UserId = 123456789L;

    [Fact]
    public void CreatePending_ProducesBindingCreatedEvent()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);

        Assert.Equal(TelegramBindingStatus.Pending, binding.Status);
        Assert.Null(binding.ClientId);
        var evt = Assert.Single(binding.DomainEvents);
        Assert.IsType<TelegramIdentityBindingCreated>(evt);
    }

    [Fact]
    public void Activate_Pending_TransitionsToActiveAndRaisesEvent()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.ClearEvents();

        var clientId = Guid.NewGuid();
        binding.Activate(clientId);

        Assert.Equal(TelegramBindingStatus.Active, binding.Status);
        Assert.Equal(clientId, binding.ClientId);
        var evt = Assert.Single(binding.DomainEvents);
        Assert.IsType<TelegramIdentityBindingActivated>(evt);
    }

    [Fact]
    public void Activate_Active_ThrowsAlreadyActive()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.Activate(Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => binding.Activate(Guid.NewGuid()));
    }

    [Fact]
    public void Revoke_Active_TransitionsToRevokedAndRaisesEvent()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.Activate(Guid.NewGuid());
        binding.ClearEvents();

        binding.Revoke("user_request");

        Assert.Equal(TelegramBindingStatus.Revoked, binding.Status);
        Assert.Equal("user_request", binding.RevocationReason);
        var evt = Assert.Single(binding.DomainEvents);
        Assert.IsType<TelegramIdentityBindingRevoked>(evt);
    }

    [Fact]
    public void Revoke_AlreadyRevoked_IsIdempotent()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.Revoke("first");
        binding.ClearEvents();

        binding.Revoke("second");

        Assert.Empty(binding.DomainEvents);
    }

    [Fact]
    public void CrossTenantIsolation_SameUserIdDifferentTenants_AreIndependent()
    {
        var bindingA = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        var bindingB = TelegramIdentityBinding.CreatePending(TenantB, UserId, telegramChatId: null, displayName: null, languageCode: null);

        Assert.NotEqual(bindingA.Id, bindingB.Id);
        Assert.NotEqual(bindingA.TenantId, bindingB.TenantId);
        Assert.Equal(bindingA.TelegramUserId, bindingB.TelegramUserId);
    }

    [Fact]
    public void UpdateLastSeen_SetsTimestamp()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        Assert.Null(binding.LastSeenAtUtc);

        binding.UpdateLastSeen();

        Assert.NotNull(binding.LastSeenAtUtc);
    }
}
