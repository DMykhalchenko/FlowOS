using FlowOS.BuildingBlocks.Domain.Platform;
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
        Assert.Null(binding.ActorId);
        var evt = Assert.Single(binding.DomainEvents);
        Assert.IsType<TelegramIdentityBindingCreated>(evt);
    }

    [Fact]
    public void Activate_Pending_TransitionsToActiveAndRaisesEvent()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.ClearEvents();

        var actorId = new PlatformActorId(Guid.NewGuid());
        binding.Activate(actorId);

        Assert.Equal(TelegramBindingStatus.Active, binding.Status);
        Assert.Equal(actorId, binding.ActorId);
        var evt = Assert.Single(binding.DomainEvents);
        Assert.IsType<TelegramIdentityBindingActivated>(evt);
    }

    // #2671 — A BINDING NAMES A PERSON, NOT A CUSTOMER.
    //
    // It carried a CRM `ClientId`, and that one field was the entire bug: a client is what a studio holds
    // for the people who BUY from it, so a teacher or a host had nothing to be bound BY, could not connect
    // Telegram at all, and could be reached by nothing that resolved a binding. The activated event must
    // carry the person too — it is what the outbox will one day publish, and a client id in it would
    // re-encode the same assumption one layer further out.
    [Fact]
    public void Activate_NamesTheActor_NotAClient()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.ClearEvents();

        // Nobody's client — a teacher at this studio. Under the old model there was no id to pass here.
        var teacher = new PlatformActorId(Guid.NewGuid());
        binding.Activate(teacher);

        Assert.Equal(teacher, binding.ActorId);

        var evt = Assert.IsType<TelegramIdentityBindingActivated>(Assert.Single(binding.DomainEvents));
        Assert.Equal(teacher, evt.ActorId);
    }

    [Fact]
    public void Activate_Active_ThrowsAlreadyActive()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.Activate(new PlatformActorId(Guid.NewGuid()));

        Assert.Throws<InvalidOperationException>(() => binding.Activate(new PlatformActorId(Guid.NewGuid())));
    }

    [Fact]
    public void Revoke_Active_TransitionsToRevokedAndRaisesEvent()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.Activate(new PlatformActorId(Guid.NewGuid()));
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
    // #2570 — DISCONNECT MUST NOT BE A CLIFF.
    //
    // `Activate` refuses a revoked binding, and the only revocation that exists today is the person
    // disconnecting themselves from their own settings. Without `Reconnect` that control would be a trap:
    // disconnect once and the row stays Revoked forever, so they could never receive anything again. A
    // privacy control you cannot undo is not a control.
    [Fact]
    public void Reconnect_AfterTheyDisconnectedThemselves_MakesTheBindingReceiveAgain()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.Activate(new PlatformActorId(Guid.NewGuid()));
        binding.Revoke("revoked_by_person");

        // The old way in, and why the new one had to exist.
        Assert.Throws<InvalidOperationException>(() => binding.Activate(new PlatformActorId(Guid.NewGuid())));

        var actorId = new PlatformActorId(Guid.NewGuid());
        binding.Reconnect(actorId);

        Assert.Equal(TelegramBindingStatus.Active, binding.Status);
        Assert.Equal(actorId, binding.ActorId);
        Assert.Null(binding.RevokedAtUtc);
        Assert.Null(binding.RevocationReason);
    }

    [Fact]
    public void Reconnect_WhenAlreadyActive_IsRefused()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.Activate(new PlatformActorId(Guid.NewGuid()));

        var ex = Assert.Throws<InvalidOperationException>(() => binding.Reconnect(new PlatformActorId(Guid.NewGuid())));

        Assert.Equal("telegram.binding.already_active", ex.Message);
    }

    // #2591 — GUARD: Reconnect is an ALLOW-LIST, not a deny-list.
    //
    // No `Banned` status exists yet — there is no studio-side revoke surface at all. But the trap the
    // code comments already warn about is that Reconnect must NOT silently admit whatever status shows
    // up next just because it isn't `Active`. This pins that a status this switch doesn't recognise is
    // refused by default, using an out-of-range enum value to stand in for "any future status" — the
    // same guarantee a real `Banned` will get automatically, with zero changes to Reconnect itself.
    [Fact]
    public void Reconnect_FromAnUnrecognizedStatus_IsRefusedByDefault_NotSilentlyAdmitted()
    {
        var binding = TelegramIdentityBinding.CreatePending(TenantA, UserId, telegramChatId: null, displayName: null, languageCode: null);
        binding.Activate(new PlatformActorId(Guid.NewGuid()));
        binding.Revoke("placeholder");
        typeof(TelegramIdentityBinding)
            .GetProperty(nameof(TelegramIdentityBinding.Status))!
            .SetValue(binding, (TelegramBindingStatus)99);

        var ex = Assert.Throws<InvalidOperationException>(() => binding.Reconnect(new PlatformActorId(Guid.NewGuid())));

        Assert.Equal("telegram.binding.reconnect_not_allowed", ex.Message);
    }
}
