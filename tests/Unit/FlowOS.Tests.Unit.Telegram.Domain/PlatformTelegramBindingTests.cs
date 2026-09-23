// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Domain;

// #4823 — the platform bot's binding (ADR-0005's deferred clause). The rules that matter are the ones
// possession of a deep link implies: it may be spent exactly once, and it goes stale.
public sealed class PlatformTelegramBindingTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 8, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Issue_KnowsItsActor_AndIsNotYetActive()
    {
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);

        Assert.Equal(Actor, binding.ActorId);
        Assert.False(binding.IsActive);
        Assert.Null(binding.TelegramUserId);
    }

    [Fact]
    public void Activate_RecordsTheTelegramAccountAndChat()
    {
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);

        binding.Activate(telegramUserId: 552210001L, telegramChatId: 552210001L, Now.AddMinutes(1));

        Assert.True(binding.IsActive);
        Assert.Equal(552210001L, binding.TelegramUserId);
        // The chat id is not decoration: without it the bot cannot answer «номер підтверджено», and
        // #4788 established that silence on a share made in order to verify reads as a broken feature.
        Assert.Equal(552210001L, binding.TelegramChatId);
    }

    [Fact]
    public void Activate_Twice_IsRefusedByTheAggregate()
    {
        // Telegram redelivers webhooks, and a person can tap a link twice — neither may bind a second
        // Telegram account onto a code that has already been spent.
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);
        binding.Activate(552210001L, 552210001L, Now.AddMinutes(1));

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.Activate(999999999L, 999999999L, Now.AddMinutes(2)));

        Assert.Equal("telegram.platform_binding.already_active", ex.Message);
        Assert.Equal(552210001L, binding.TelegramUserId);
    }

    [Fact]
    public void Activate_AfterExpiry_IsRefused()
    {
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.Activate(552210001L, 552210001L, Now.Add(TelegramLinkCode.Lifetime).AddSeconds(1)));

        Assert.Equal("telegram.platform_binding.expired", ex.Message);
        Assert.False(binding.IsActive);
    }

    // The control for the expiry test above: a link followed at the last moment still works, so the
    // refusal is about the boundary rather than about refusing everyone.
    [Fact]
    public void Activate_AtTheExpiryInstant_StillWorks()
    {
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);

        binding.Activate(552210001L, 552210001L, Now.Add(TelegramLinkCode.Lifetime));

        Assert.True(binding.IsActive);
    }

    // Found in review of #4823, and the sharpest thing in the whole feature: without revocation EVERY
    // Telegram account a person ever bound keeps indefinite power over their account. A contact share
    // resolves by Telegram ACCOUNT, and confirming REPLACES the stored number — so an account they
    // stopped using, or one someone else retains, could silently change their verified phone months on.
    [Fact]
    public void Revoke_MakesABindingInactive_WithoutErasingWhatItRecorded()
    {
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);
        binding.Activate(552210001L, 552210001L, Now);

        binding.Revoke(Now.AddDays(1));

        Assert.False(binding.IsActive);
        // The history stays readable — this is a supersession, not a deletion.
        Assert.Equal(552210001L, binding.TelegramUserId);
        Assert.NotNull(binding.ActivatedAtUtc);
    }

    [Fact]
    public void Revoke_IsIdempotent_AndKeepsTheFirstMoment()
    {
        // The caller revokes a SET of a person's older bindings and must not have to reason about which
        // members of it were already revoked.
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);
        binding.Activate(552210001L, 552210001L, Now);

        binding.Revoke(Now.AddDays(1));
        binding.Revoke(Now.AddDays(2));

        Assert.Equal(Now.AddDays(1), binding.RevokedAtUtc);
    }

    [Fact]
    public void Activate_AfterRevocation_IsRefused()
    {
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);
        binding.Revoke(Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.Activate(552210001L, 552210001L, Now));

        Assert.Equal("telegram.platform_binding.revoked", ex.Message);
    }

    [Fact]
    public void Issue_WithoutACode_IsRefused()
        => Assert.Throws<ArgumentException>(() => PlatformTelegramBinding.Issue(Actor, "  ", Now));

    // #5975, action B — distinct from Revoke: this one carries an operator and a reason, and raises the
    // event the Web-layer audit bridge turns into an operator audit entry (ADR-0022 §1), because the
    // Telegram module may not reference the Platform module directly.
    [Fact]
    public void RevokeByOperator_RevokesAndRaisesTheAuditEvent()
    {
        var operatorId = new PlatformActorId(Guid.NewGuid());
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);
        binding.Activate(552210001L, 552210001L, Now);

        binding.RevokeByOperator(operatorId, "duplicate binding, DEC-136 repair", Now.AddDays(1));

        Assert.False(binding.IsActive);
        var raised = Assert.Single(binding.DomainEvents);
        var e = Assert.IsType<PlatformTelegramBindingRevoked>(raised);
        Assert.Equal(Actor, e.ActorId);
        Assert.Equal(552210001L, e.TelegramUserId);
        Assert.Equal("duplicate binding, DEC-136 repair", e.Reason);
        Assert.Equal(operatorId, e.OperatorId);
        Assert.Equal(Now.AddDays(1), e.OccurredAtUtc);
    }

    [Fact]
    public void RevokeByOperator_OnAnAlreadyRevokedBinding_IsRefused()
    {
        // Unlike Revoke (idempotent, for the system's own supersede-on-reactivation), an operator's request
        // to revoke a binding that is already gone is a stale hint to re-read, not a no-op to succeed at.
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);
        binding.Activate(552210001L, 552210001L, Now);
        binding.Revoke(Now.AddDays(1));

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.RevokeByOperator(new PlatformActorId(Guid.NewGuid()), "reason enough", Now.AddDays(2)));

        Assert.Equal("identity_repair.binding_not_active", ex.Message);
    }

    [Fact]
    public void RevokeByOperator_OnANeverActivatedBinding_IsRefused()
    {
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => binding.RevokeByOperator(new PlatformActorId(Guid.NewGuid()), "reason enough", Now));

        Assert.Equal("identity_repair.binding_not_active", ex.Message);
    }

    [Fact]
    public void RevokeByOperator_WithoutAReason_IsRefused()
    {
        var binding = PlatformTelegramBinding.Issue(Actor, "abc123", Now);
        binding.Activate(552210001L, 552210001L, Now);

        Assert.Throws<ArgumentException>(
            () => binding.RevokeByOperator(new PlatformActorId(Guid.NewGuid()), "  ", Now));
    }
}
