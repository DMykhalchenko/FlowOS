using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.Events;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Domain;

public sealed class MessengerIdentityBindingTests
{
    private static readonly TenantId TenantA = TenantId.New();
    private static readonly TenantId TenantB = TenantId.New();
    private static readonly MetaPageId PageA = new("page-a");
    private const string Psid = "psid-123456789";

    private static MessengerIdentityBinding CreateActive(
        TenantId? tenantId = null, MetaPageId? pageId = null, MessengerSurface surface = MessengerSurface.Facebook,
        PlatformActorId? actorId = null, string? psid = null) =>
        MessengerIdentityBinding.CreateActive(
            tenantId ?? TenantA, pageId ?? PageA, psid ?? Psid, surface,
            actorId ?? new PlatformActorId(Guid.NewGuid()), displayName: null, localeCode: null);

    [Fact]
    public void CreateActive_IsActiveFromCreation_NoPendingState()
    {
        // OAuth-initiated only (owner decision, 2026-08-06): the actor is always known at
        // creation, unlike Telegram's CreatePending → Activate two-step.
        var actorId = new PlatformActorId(Guid.NewGuid());
        var binding = CreateActive(actorId: actorId);

        Assert.Equal(MessengerBindingStatus.Active, binding.Status);
        Assert.Equal(actorId, binding.ActorId);
        Assert.NotEqual(default, binding.ActivatedAtUtc);
        var evt = Assert.Single(binding.DomainEvents);
        Assert.IsType<MessengerIdentityBindingActivated>(evt);
    }

    [Fact]
    public void CreateActive_NamesTheActor_NotAClient()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var binding = CreateActive(actorId: teacher);

        var evt = Assert.IsType<MessengerIdentityBindingActivated>(Assert.Single(binding.DomainEvents));
        Assert.Equal(teacher, evt.ActorId);
    }

    [Fact]
    public void Revoke_Active_TransitionsToRevokedAndRaisesEvent()
    {
        var binding = CreateActive();
        binding.ClearDomainEvents();

        binding.Revoke("user_request");

        Assert.Equal(MessengerBindingStatus.Revoked, binding.Status);
        Assert.Equal("user_request", binding.RevocationReason);
        var evt = Assert.Single(binding.DomainEvents);
        Assert.IsType<MessengerIdentityBindingRevoked>(evt);
    }

    [Fact]
    public void Revoke_AlreadyRevoked_IsIdempotent()
    {
        var binding = CreateActive();
        binding.Revoke("first");
        binding.ClearDomainEvents();

        binding.Revoke("second");

        Assert.Empty(binding.DomainEvents);
    }

    [Fact]
    public void CrossTenantIsolation_SamePsidDifferentTenants_AreIndependent()
    {
        var bindingA = CreateActive(tenantId: TenantA);
        var bindingB = CreateActive(tenantId: TenantB);

        Assert.NotEqual(bindingA.Id, bindingB.Id);
        Assert.NotEqual(bindingA.TenantId, bindingB.TenantId);
        Assert.Equal(bindingA.PageScopedUserId, bindingB.PageScopedUserId);
    }

    [Fact]
    public void UpdateLastMessageSeen_SetsTimestamp()
    {
        var binding = CreateActive();
        Assert.Null(binding.LastMessageAtUtc);

        binding.UpdateLastMessageSeen();

        Assert.NotNull(binding.LastMessageAtUtc);
    }

    // Disconnect must not be a cliff — same reasoning as Telegram's Reconnect (#2570):
    // a privacy control (revoking a binding) you cannot undo is not a control.
    [Fact]
    public void Reconnect_AfterRevoke_MakesTheBindingReceiveAgain()
    {
        var binding = CreateActive();
        binding.Revoke("revoked_by_person");

        binding.Reconnect(Psid, displayName: "New Name", localeCode: "uk");

        Assert.Equal(MessengerBindingStatus.Active, binding.Status);
        Assert.Null(binding.RevokedAtUtc);
        Assert.Null(binding.RevocationReason);
        Assert.Equal("New Name", binding.DisplayName);
    }

    [Fact]
    public void Reconnect_WhenAlreadyActive_IsRefused()
    {
        var binding = CreateActive();

        var ex = Assert.Throws<InvalidOperationException>(() => binding.Reconnect(Psid, null, null));

        Assert.Equal("messenger.binding.already_active", ex.Message);
    }

    // Allow-list, not deny-list (#2591 precedent) — any status this switch doesn't recognise,
    // including a future one, is refused by the default arm rather than silently admitted.
    [Fact]
    public void Reconnect_FromAnUnrecognizedStatus_IsRefusedByDefault_NotSilentlyAdmitted()
    {
        var binding = CreateActive();
        binding.Revoke("placeholder");
        typeof(MessengerIdentityBinding)
            .GetProperty(nameof(MessengerIdentityBinding.Status))!
            .SetValue(binding, (MessengerBindingStatus)99);

        var ex = Assert.Throws<InvalidOperationException>(() => binding.Reconnect(Psid, null, null));

        Assert.Equal("messenger.binding.reconnect_not_allowed", ex.Message);
    }
}
