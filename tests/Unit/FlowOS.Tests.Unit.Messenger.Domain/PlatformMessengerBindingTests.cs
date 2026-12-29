// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.Events;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Domain;

// #7121 / DEC-167 — the person-level binding on the platform Page.
public sealed class PlatformMessengerBindingTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly MetaPageId Page = new("platform-page");

    private static PlatformMessengerBinding Issue(MessengerSurface surface = MessengerSurface.Facebook) =>
        PlatformMessengerBinding.Issue(PlatformActorId.New(), surface, Page, PlatformMessengerBinding.NewCode(), Now);

    private static PlatformMessengerBinding Active()
    {
        var binding = Issue();
        binding.Activate(Page, "psid-1", "Anna", "uk", Now);
        return binding;
    }

    [Fact]
    public void Issue_StartsPending_WithNoPsid_AndRaisesIssued()
    {
        var binding = Issue(MessengerSurface.Instagram);

        Assert.Equal(PlatformMessengerBindingStatus.Pending, binding.Status);
        Assert.Null(binding.PageScopedUserId);
        Assert.Equal(MessengerSurface.Instagram, binding.Surface);
        Assert.Equal(Now.Add(PlatformMessengerBinding.Lifetime), binding.ExpiresAtUtc);
        Assert.IsType<PlatformMessengerBindingIssued>(Assert.Single(binding.DomainEvents));
    }

    [Fact]
    public void NewCode_FitsTheColumn_AndIsDifferentEachTime()
    {
        var first = PlatformMessengerBinding.NewCode();

        Assert.InRange(first.Length, 1, PlatformMessengerBinding.CodeMaxLength);
        Assert.NotEqual(first, PlatformMessengerBinding.NewCode());
    }

    [Fact]
    public void Issue_RefusesACodeWiderThanTheColumn()
    {
        var tooLong = new string('a', PlatformMessengerBinding.CodeMaxLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            PlatformMessengerBinding.Issue(PlatformActorId.New(), MessengerSurface.Facebook, Page, tooLong, Now));

        Assert.StartsWith("messenger.platform_binding.code_too_long", ex.Message);
    }

    [Fact]
    public void Issue_RefusesABlankCode()
    {
        Assert.Throws<ArgumentException>(() =>
            PlatformMessengerBinding.Issue(PlatformActorId.New(), MessengerSurface.Facebook, Page, " ", Now));
    }

    [Fact]
    public void IsAwaitingMessage_IsTrueUntilTheCodeExpires()
    {
        var binding = Issue();

        Assert.True(binding.IsAwaitingMessage(Now));
        Assert.True(binding.IsAwaitingMessage(binding.ExpiresAtUtc));
        Assert.False(binding.IsAwaitingMessage(binding.ExpiresAtUtc.AddSeconds(1)));
    }

    [Fact]
    public void Activate_RecordsThePsid_AndOpensTheMessagingWindow()
    {
        var binding = Issue();

        binding.Activate(Page, "psid-1", "Anna", "uk", Now);

        Assert.True(binding.IsActive);
        Assert.Equal("psid-1", binding.PageScopedUserId);
        Assert.Equal("Anna", binding.DisplayName);
        Assert.True(binding.IsWithinMessagingWindow(Now.AddHours(23)));
        Assert.False(binding.IsWithinMessagingWindow(Now.AddHours(25)));
        Assert.False(binding.IsAwaitingMessage(Now));
        Assert.Contains(binding.DomainEvents, e => e is PlatformMessengerBindingActivated);
    }

    [Fact]
    public void Activate_Twice_IsRefused()
    {
        var binding = Active();

        var ex = Assert.Throws<InvalidOperationException>(() => binding.Activate(Page, "psid-2", null, null, Now));

        Assert.Equal("messenger.platform_binding.already_active", ex.Message);
        Assert.Equal("psid-1", binding.PageScopedUserId);
    }

    [Fact]
    public void Activate_AfterTheCodeExpired_IsRefused()
    {
        var binding = Issue();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            binding.Activate(Page, "psid-1", null, null, binding.ExpiresAtUtc.AddSeconds(1)));

        Assert.Equal("messenger.platform_binding.code_expired", ex.Message);
        Assert.Equal(PlatformMessengerBindingStatus.Pending, binding.Status);
    }

    // A revoked person who messages the Page again is not silently reconnected — only a new code is.
    [Fact]
    public void Activate_AfterRevoke_IsRefused()
    {
        var binding = Issue();
        binding.Revoke("superseded", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => binding.Activate(Page, "psid-1", null, null, Now));

        Assert.Equal("messenger.platform_binding.revoked", ex.Message);
    }

    [Fact]
    public void Revoke_IsIdempotent_AndRaisesOneEvent()
    {
        var binding = Active();
        binding.ClearDomainEvents();

        binding.Revoke("user", Now);
        binding.Revoke("again", Now.AddMinutes(1));

        Assert.Equal(PlatformMessengerBindingStatus.Revoked, binding.Status);
        Assert.Equal("user", binding.RevocationReason);
        Assert.Equal(Now, binding.RevokedAtUtc);
        Assert.Null(binding.PageScopedUserId);
        Assert.Null(binding.DisplayName);
        Assert.Null(binding.LocaleCode);
        Assert.IsType<PlatformMessengerBindingRevoked>(Assert.Single(binding.DomainEvents));
    }

    [Fact]
    public void Revoke_RequiresAReason()
    {
        Assert.Throws<ArgumentException>(() => Active().Revoke(" ", Now));
    }

    [Fact]
    public void MarkFailed_MovesAnActiveBindingToFailed_WithTheCode()
    {
        var binding = Active();
        binding.ClearDomainEvents();

        binding.MarkFailed("recipient_blocked", Now);

        Assert.Equal(PlatformMessengerBindingStatus.Failed, binding.Status);
        Assert.False(binding.IsActive);
        Assert.Equal("recipient_blocked", binding.FailureCode);
        Assert.IsType<PlatformMessengerBindingFailed>(Assert.Single(binding.DomainEvents));
    }

    [Fact]
    public void MarkFailed_OnAPendingBinding_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Issue().MarkFailed("x", Now));

        Assert.Equal("messenger.platform_binding.not_active", ex.Message);
    }

    [Fact]
    public void A_FailedBinding_CanBeRevoked_ButNotActivatedAgain_AndSaysItFailed()
    {
        var binding = Active();
        binding.MarkFailed("recipient_blocked", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => binding.Activate(Page, "psid-9", null, null, Now));
        binding.Revoke("superseded", Now);

        Assert.Equal("messenger.platform_binding.failed", ex.Message);
        Assert.Equal(PlatformMessengerBindingStatus.Revoked, binding.Status);
    }

    // The person unblocked the Page and wrote again: the PSID demonstrably works, and the failure was
    // never their choice the way a revocation is.
    [Fact]
    public void RecordInboundMessage_RecoversAFailedBinding()
    {
        var binding = Active();
        binding.MarkFailed("recipient_blocked", Now);

        binding.RecordInboundMessage(Now.AddDays(2));

        Assert.True(binding.IsActive);
        Assert.Null(binding.FailureCode);
        Assert.True(binding.IsWithinMessagingWindow(Now.AddDays(2).AddHours(1)));
    }

    [Fact]
    public void RecordInboundMessage_ReopensTheWindow_ButNeverRecoversARevokedBinding()
    {
        var binding = Active();
        binding.RecordInboundMessage(Now.AddDays(3));

        Assert.True(binding.IsWithinMessagingWindow(Now.AddDays(3).AddHours(1)));

        binding.Revoke("user", Now);
        var ex = Assert.Throws<InvalidOperationException>(() => binding.RecordInboundMessage(Now.AddDays(4)));
        Assert.Equal("messenger.platform_binding.not_active", ex.Message);
        Assert.Equal(PlatformMessengerBindingStatus.Revoked, binding.Status);
    }

    [Fact]
    public void IsWithinMessagingWindow_IsFalseUnlessActive_EvenWithARecentMessage()
    {
        var failed = Active();
        failed.MarkFailed("recipient_blocked", Now);
        var revoked = Active();
        revoked.Revoke("user", Now);

        Assert.False(failed.IsWithinMessagingWindow(Now.AddMinutes(1)));
        Assert.False(revoked.IsWithinMessagingWindow(Now.AddMinutes(1)));
    }

    // A PSID is valid only on the Page that received the message.
    [Fact]
    public void Activate_OnADifferentPage_IsRefused()
    {
        var binding = Issue();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            binding.Activate(new MetaPageId("some-studio-page"), "psid-1", null, null, Now));

        Assert.Equal("messenger.platform_binding.page_mismatch", ex.Message);
        Assert.Equal(PlatformMessengerBindingStatus.Pending, binding.Status);
    }

    [Fact]
    public void FacebookAndInstagram_AreIndependentBindings()
    {
        var actor = PlatformActorId.New();
        var facebook = PlatformMessengerBinding.Issue(actor, MessengerSurface.Facebook, Page, PlatformMessengerBinding.NewCode(), Now);
        var instagram = PlatformMessengerBinding.Issue(actor, MessengerSurface.Instagram, Page, PlatformMessengerBinding.NewCode(), Now);

        facebook.Activate(Page, "psid-fb", null, null, Now);
        facebook.Revoke("user", Now);

        Assert.Equal(PlatformMessengerBindingStatus.Pending, instagram.Status);
        Assert.NotEqual(facebook.Code, instagram.Code);
    }
}
