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
    public void CreateActive_IsActiveFromCreation()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var binding = CreateActive(actorId: actorId);

        Assert.Equal(MessengerBindingStatus.Active, binding.Status);
        Assert.Equal(actorId, binding.ActorId);
        Assert.NotEqual(default, binding.ActivatedAtUtc);
        var evt = Assert.Single(binding.DomainEvents);
        Assert.IsType<MessengerIdentityBindingActivated>(evt);
    }

    // #3858 — the inbound-webhook counterpart: a PSID/IGSID FlowOS has never seen, no actor known yet.
    [Fact]
    public void CreatePending_HasNoActor_AndRaisesCreatedEvent()
    {
        var binding = MessengerIdentityBinding.CreatePending(
            TenantA, PageA, Psid, MessengerSurface.Facebook, displayName: "Anon", localeCode: "uk");

        Assert.Equal(MessengerBindingStatus.Pending, binding.Status);
        Assert.Null(binding.ActorId);
        Assert.Null(binding.ActivatedAtUtc);
        var evt = Assert.IsType<MessengerIdentityBindingCreated>(Assert.Single(binding.DomainEvents));
        Assert.Equal(binding.Id, evt.BindingId);
    }

    [Fact]
    public void Activate_Pending_TransitionsToActiveAndRaisesEvent()
    {
        var binding = MessengerIdentityBinding.CreatePending(
            TenantA, PageA, Psid, MessengerSurface.Facebook, displayName: null, localeCode: null);
        binding.ClearDomainEvents();
        var actorId = new PlatformActorId(Guid.NewGuid());

        binding.Activate(actorId);

        Assert.Equal(MessengerBindingStatus.Active, binding.Status);
        Assert.Equal(actorId, binding.ActorId);
        Assert.NotNull(binding.ActivatedAtUtc);
        var evt = Assert.IsType<MessengerIdentityBindingActivated>(Assert.Single(binding.DomainEvents));
        Assert.Equal(actorId, evt.ActorId);
    }

    [Fact]
    public void Activate_AlreadyActive_IsRefused()
    {
        var binding = CreateActive();

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.Activate(new PlatformActorId(Guid.NewGuid())));

        Assert.Equal("messenger.binding.already_active", ex.Message);
    }

    [Fact]
    public void Activate_Revoked_IsRefused()
    {
        var binding = CreateActive();
        binding.Revoke("user_request");

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.Activate(new PlatformActorId(Guid.NewGuid())));

        Assert.Equal("messenger.binding.revoked", ex.Message);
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

    // #3863 — no inbound message ever recorded is outside the window by definition, not an error state.
    [Fact]
    public void IsWithinMessagingWindow_NoLastMessage_IsFalse()
    {
        var binding = CreateActive();

        Assert.False(binding.IsWithinMessagingWindow(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void IsWithinMessagingWindow_LastMessageJustNow_IsTrue()
    {
        var binding = CreateActive();
        binding.UpdateLastMessageSeen();

        Assert.True(binding.IsWithinMessagingWindow(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void IsWithinMessagingWindow_LastMessageOver24HoursAgo_IsFalse()
    {
        var binding = CreateActive();
        binding.UpdateLastMessageSeen();

        Assert.False(binding.IsWithinMessagingWindow(DateTimeOffset.UtcNow.AddHours(24).AddMinutes(1)));
    }

    [Fact]
    public void IsWithinMessagingWindow_LastMessageJustUnder24HoursAgo_IsTrue()
    {
        var binding = CreateActive();
        binding.UpdateLastMessageSeen();

        Assert.True(binding.IsWithinMessagingWindow(DateTimeOffset.UtcNow.AddHours(24).AddMinutes(-1)));
    }

    // Disconnect must not be a cliff — same reasoning as Telegram's Reconnect (#2570):
    // a privacy control (revoking a binding) you cannot undo is not a control.
    [Fact]
    public void Reconnect_AfterRevoke_MakesTheBindingReceiveAgain()
    {
        var binding = CreateActive();
        binding.Revoke("revoked_by_person");
        var actorId = new PlatformActorId(Guid.NewGuid());

        binding.Reconnect(actorId);

        Assert.Equal(MessengerBindingStatus.Active, binding.Status);
        Assert.Equal(actorId, binding.ActorId);
        Assert.Null(binding.RevokedAtUtc);
        Assert.Null(binding.RevocationReason);
    }

    // #3858 — a Pending binding (organic inbound, not yet correlated) can also reconnect: a fresh
    // link code correlates it to a person without ever having been Active before.
    [Fact]
    public void Reconnect_Pending_MakesTheBindingActive()
    {
        var binding = MessengerIdentityBinding.CreatePending(
            TenantA, PageA, Psid, MessengerSurface.Facebook, displayName: null, localeCode: null);
        var actorId = new PlatformActorId(Guid.NewGuid());

        binding.Reconnect(actorId);

        Assert.Equal(MessengerBindingStatus.Active, binding.Status);
        Assert.Equal(actorId, binding.ActorId);
    }

    [Fact]
    public void Reconnect_WhenAlreadyActive_IsRefused()
    {
        var binding = CreateActive();

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.Reconnect(new PlatformActorId(Guid.NewGuid())));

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

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.Reconnect(new PlatformActorId(Guid.NewGuid())));

        Assert.Equal("messenger.binding.reconnect_not_allowed", ex.Message);
    }
}
