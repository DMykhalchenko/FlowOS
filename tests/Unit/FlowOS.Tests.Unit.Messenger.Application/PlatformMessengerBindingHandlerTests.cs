// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// #7121 / DEC-167 — the handlers around PlatformMessengerBinding, against the real aggregate.
public sealed class PlatformMessengerBindingHandlerTests
{
    private static readonly MetaPageId FacebookPage = new("fb-platform");
    private static readonly MetaPageId InstagramAccount = new("ig-platform");

    private sealed class FixedClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 10, 7, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakePlatformBindingRepository _repo = new();
    private readonly FixedClock _clock = new();
    private readonly PlatformMessengerOptions _options = new()
    {
        FacebookPageId = "fb-platform",
        InstagramAccountId = "ig-platform",
        InstagramUsername = "flowos.in.ua",
        PageAccessToken = "secret",
    };

    private IssuePlatformMessengerBindingHandler Issue() => new(_repo, _options, _clock);
    private PlatformMessengerInboundHandler Inbound() => new(_repo, _clock);

    private static PlatformMessengerInboundCommand Message(
        MessengerSurface surface, string psid, string? code = null, bool isMessage = true) =>
        new(surface, surface == MessengerSurface.Facebook ? FacebookPage : InstagramAccount, psid, code, isMessage);

    private async Task<PlatformMessengerBinding> Connect(PlatformActorId actor, MessengerSurface surface, string psid)
    {
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, surface), default);
        var result = await Inbound().HandleAsync(Message(surface, psid, link.Code), default);
        Assert.Equal(PlatformMessengerInboundResult.Activated, result);
        return _repo.Rows.Single(b => b.Code == link.Code);
    }

    // ── options ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Options_AreConfiguredPerSurface_AndOnlyWhenEveryPartIsPresent()
    {
        Assert.True(_options.IsConfigured(MessengerSurface.Facebook));
        Assert.True(_options.IsConfigured(MessengerSurface.Instagram));

        _options.PageAccessToken = null;
        Assert.False(_options.IsConfigured(MessengerSurface.Facebook));

        _options.PageAccessToken = "secret";
        _options.InstagramUsername = " ";
        Assert.False(_options.IsConfigured(MessengerSurface.Instagram));
        Assert.True(_options.IsConfigured(MessengerSurface.Facebook));
    }

    [Fact]
    public void Options_OwnOnlyTheirOwnAccount()
    {
        Assert.True(_options.IsPlatformAccountId(MessengerSurface.Facebook, "fb-platform"));
        Assert.False(_options.IsPlatformAccountId(MessengerSurface.Facebook, "studio-page"));
        Assert.False(_options.IsPlatformAccountId(MessengerSurface.Facebook, "ig-platform"));
        Assert.False(new PlatformMessengerOptions().IsPlatformAccountId(MessengerSurface.Facebook, "fb-platform"));
    }

    // The id alone decides — a missing token must not turn a platform entry into an "unknown studio Page".
    [Fact]
    public void Options_RecogniseThePlatformAccountByIdEvenWhenTheTokenIsMissing()
    {
        _options.PageAccessToken = null;

        Assert.True(_options.IsPlatformAccountId(MessengerSurface.Facebook, "fb-platform"));
        Assert.False(_options.IsConfigured(MessengerSurface.Facebook));
    }

    [Fact]
    public void Options_TolerateStraySpacesAndAnAtSign_InConfiguration()
    {
        _options.FacebookPageId = "  fb-platform ";
        _options.InstagramUsername = " @flowos.in.ua ";

        Assert.True(_options.IsPlatformAccountId(MessengerSurface.Facebook, "fb-platform"));
        Assert.Equal("https://m.me/fb-platform?ref=abc", _options.DeepLink(MessengerSurface.Facebook, "abc"));
        Assert.Equal("https://ig.me/m/flowos.in.ua?ref=abc", _options.DeepLink(MessengerSurface.Instagram, "abc"));
    }

    // ── issue ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Issue_ReturnsTheDeepLinkOfEachSurface()
    {
        var actor = PlatformActorId.New();

        var facebook = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);
        var instagram = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Instagram), default);

        Assert.Equal($"https://m.me/fb-platform?ref={facebook.Code}", facebook.DeepLink);
        Assert.Equal($"https://ig.me/m/flowos.in.ua?ref={instagram.Code}", instagram.DeepLink);
        Assert.Equal(2, _repo.Rows.Count);
    }

    [Fact]
    public async Task Issue_WhenThePlatformPageIsNotConfigured_Refuses_AndMintsNothing()
    {
        _options.FacebookPageId = null;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(PlatformActorId.New(), MessengerSurface.Facebook), default));

        Assert.Equal("messenger.platform_page.not_configured", ex.Message);
        Assert.Empty(_repo.Rows);
    }

    [Fact]
    public async Task Issue_RevokesThePreviousPendingCode_OfThatSurfaceOnly()
    {
        var actor = PlatformActorId.New();
        var first = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);
        var other = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Instagram), default);

        var second = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);

        Assert.NotEqual(first.Code, second.Code);
        Assert.Equal(PlatformMessengerBindingStatus.Revoked, _repo.Rows.Single(b => b.Code == first.Code).Status);
        Assert.Equal(PlatformMessengerBindingStatus.Pending, _repo.Rows.Single(b => b.Code == second.Code).Status);
        Assert.Equal(PlatformMessengerBindingStatus.Pending, _repo.Rows.Single(b => b.Code == other.Code).Status);
    }

    [Fact]
    public async Task Issue_DoesNotDisconnectAnAlreadyActiveBinding()
    {
        var actor = PlatformActorId.New();
        var active = await Connect(actor, MessengerSurface.Facebook, "psid-1");

        await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);

        Assert.True(active.IsActive);
    }

    // ── inbound ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Inbound_WithTheCode_ActivatesThePersonsBinding_WithTheRealPsid()
    {
        var actor = PlatformActorId.New();

        var binding = await Connect(actor, MessengerSurface.Instagram, "igsid-1");

        Assert.True(binding.IsActive);
        Assert.Equal(actor, binding.ActorId);
        Assert.Equal("igsid-1", binding.PageScopedUserId);
    }

    [Fact]
    public async Task Inbound_AnUnknownCode_BindsNobody()
    {
        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", "not-a-code"), default);

        Assert.Equal(PlatformMessengerInboundResult.Ignored, result);
        Assert.Empty(_repo.Rows);
    }

    [Fact]
    public async Task Inbound_AnUnknownPsid_WithNoCode_CreatesNothing()
    {
        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "stranger"), default);

        Assert.Equal(PlatformMessengerInboundResult.Ignored, result);
        Assert.Empty(_repo.Rows);
    }

    [Fact]
    public async Task Inbound_AnExpiredCode_BindsNobody()
    {
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(PlatformActorId.New(), MessengerSurface.Facebook), default);
        _clock.Now = _clock.Now.Add(PlatformMessengerBinding.Lifetime).AddSeconds(1);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", link.Code), default);

        Assert.Equal(PlatformMessengerInboundResult.Rejected, result);
        Assert.Equal(PlatformMessengerBindingStatus.Pending, _repo.Rows.Single().Status);
    }

    [Fact]
    public async Task Inbound_ACodeUsedOnTheOtherSurface_BindsNobody()
    {
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(PlatformActorId.New(), MessengerSurface.Facebook), default);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Instagram, "igsid-1", link.Code), default);

        Assert.Equal(PlatformMessengerInboundResult.Ignored, result);
        Assert.Equal(PlatformMessengerBindingStatus.Pending, _repo.Rows.Single().Status);
    }

    [Fact]
    public async Task Inbound_TheSameDeliveryTwice_ActivatesOnce_AndTheRepeatIsHarmless()
    {
        var actor = PlatformActorId.New();
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);

        var first = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", link.Code), default);
        var again = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", link.Code), default);

        Assert.Equal(PlatformMessengerInboundResult.Activated, first);
        Assert.Equal(PlatformMessengerInboundResult.MessageRecorded, again);
        Assert.True(_repo.Rows.Single().IsActive);
    }

    [Fact]
    public async Task Inbound_AUsedCode_FromAnotherPsid_IsRejected()
    {
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(PlatformActorId.New(), MessengerSurface.Facebook), default);
        await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", link.Code), default);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-2", link.Code), default);

        Assert.Equal(PlatformMessengerInboundResult.Rejected, result);
        Assert.Equal("psid-1", _repo.Rows.Single().PageScopedUserId);
    }

    // One person cannot take another's PSID.
    [Fact]
    public async Task Inbound_APsidAlreadyActiveForSomeoneElse_IsNotStolen()
    {
        var owner = await Connect(PlatformActorId.New(), MessengerSurface.Facebook, "psid-1");
        var thief = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(PlatformActorId.New(), MessengerSurface.Facebook), default);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", thief.Code), default);

        Assert.Equal(PlatformMessengerInboundResult.Rejected, result);
        Assert.True(owner.IsActive);
        Assert.Equal(PlatformMessengerBindingStatus.Pending, _repo.Rows.Single(b => b.Code == thief.Code).Status);
    }

    // The same person re-linking: the older binding is superseded — in a save of its own FIRST, because the
    // partial unique indexes are checked per statement.
    [Fact]
    public async Task Inbound_ANewCode_SupersedesThePersonsOlderBinding_InTwoSaves()
    {
        var actor = PlatformActorId.New();
        var old = await Connect(actor, MessengerSurface.Facebook, "psid-old");
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);
        var savesBefore = _repo.SaveCount;

        await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-new", link.Code), default);

        Assert.Equal(PlatformMessengerBindingStatus.Revoked, old.Status);
        Assert.Equal("psid-new", _repo.Rows.Single(b => b.Code == link.Code).PageScopedUserId);
        Assert.Equal(2, _repo.SaveCount - savesBefore);
    }

    // A dead link must not disconnect anybody: the older binding is touched only once the new code is known good.
    [Fact]
    public async Task Inbound_AnExpiredCode_DoesNotDisconnectTheConnectedPerson()
    {
        var actor = PlatformActorId.New();
        var connected = await Connect(actor, MessengerSurface.Facebook, "psid-1");
        var stale = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);
        _clock.Now = _clock.Now.Add(PlatformMessengerBinding.Lifetime).AddMinutes(1);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", stale.Code), default);

        Assert.Equal(PlatformMessengerInboundResult.Rejected, result);
        Assert.True(connected.IsActive);
    }

    [Fact]
    public async Task Inbound_ACodeMintedForAnotherPage_DoesNotDisconnectTheConnectedPerson()
    {
        var actor = PlatformActorId.New();
        var connected = await Connect(actor, MessengerSurface.Facebook, "psid-1");
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);

        var wrongPage = new PlatformMessengerInboundCommand(
            MessengerSurface.Facebook, new MetaPageId("some-other-page"), "psid-2", link.Code, IsMessage: true);
        var result = await Inbound().HandleAsync(wrongPage, default);

        Assert.Equal(PlatformMessengerInboundResult.Rejected, result);
        Assert.True(connected.IsActive);
    }

    // A ref FlowOS did not issue says nothing about WHO is writing.
    [Fact]
    public async Task Inbound_AMessageWithAnUnknownRef_StillCountsForAnAlreadyBoundPerson()
    {
        var binding = await Connect(PlatformActorId.New(), MessengerSurface.Facebook, "psid-1");
        _clock.Now = _clock.Now.AddHours(30);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", "some-campaign-ref"), default);

        Assert.Equal(PlatformMessengerInboundResult.MessageRecorded, result);
        Assert.True(binding.IsWithinMessagingWindow(_clock.Now.AddMinutes(1)));
    }

    [Fact]
    public async Task Inbound_TheSameLinkTappedAgain_RecoversAFailedBinding()
    {
        var actor = PlatformActorId.New();
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);
        await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", link.Code), default);
        var binding = _repo.Rows.Single();
        binding.MarkFailed("recipient_blocked", _clock.Now);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", link.Code), default);

        Assert.Equal(PlatformMessengerInboundResult.MessageRecorded, result);
        Assert.True(binding.IsActive);
    }

    [Fact]
    public async Task Inbound_ARevokedPerson_WritingAgain_IsNotReconnected()
    {
        var binding = await Connect(PlatformActorId.New(), MessengerSurface.Facebook, "psid-1");
        await new RevokePlatformMessengerBindingHandler(_repo, _clock)
            .HandleAsync(new RevokePlatformMessengerBindingCommand(binding.ActorId, MessengerSurface.Facebook, "user"), default);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1"), default);

        Assert.Equal(PlatformMessengerInboundResult.Ignored, result);
        Assert.Equal(PlatformMessengerBindingStatus.Revoked, binding.Status);
    }

    [Fact]
    public async Task Inbound_AMessageFromAFailedBinding_RecoversIt()
    {
        var binding = await Connect(PlatformActorId.New(), MessengerSurface.Facebook, "psid-1");
        binding.MarkFailed("recipient_blocked", _clock.Now);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1"), default);

        Assert.Equal(PlatformMessengerInboundResult.MessageRecorded, result);
        Assert.True(binding.IsActive);
    }

    [Fact]
    public async Task Inbound_ABareReferral_WithoutAMessage_DoesNotTouchTheWindow()
    {
        var binding = await Connect(PlatformActorId.New(), MessengerSurface.Facebook, "psid-1");
        var window = binding.LastMessageAtUtc;
        _clock.Now = _clock.Now.AddHours(5);

        var result = await Inbound().HandleAsync(Message(MessengerSurface.Facebook, "psid-1", isMessage: false), default);

        Assert.Equal(PlatformMessengerInboundResult.Ignored, result);
        Assert.Equal(window, binding.LastMessageAtUtc);
    }

    // ── revoke ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Revoke_RevokesTheActiveBindingAndAnyPendingCode_OfThatSurfaceOnly()
    {
        var actor = PlatformActorId.New();
        var facebook = await Connect(actor, MessengerSurface.Facebook, "psid-1");
        var instagram = await Connect(actor, MessengerSurface.Instagram, "igsid-1");
        var pending = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);

        await new RevokePlatformMessengerBindingHandler(_repo, _clock)
            .HandleAsync(new RevokePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook, "user"), default);

        Assert.Equal(PlatformMessengerBindingStatus.Revoked, facebook.Status);
        Assert.Equal(PlatformMessengerBindingStatus.Revoked, _repo.Rows.Single(b => b.Code == pending.Code).Status);
        Assert.True(instagram.IsActive);
    }

    // A double click or a retry after a timeout finds nothing live: it succeeds, it does not error.
    [Fact]
    public async Task Revoke_IsIdempotent()
    {
        var binding = await Connect(PlatformActorId.New(), MessengerSurface.Facebook, "psid-1");
        var handler = new RevokePlatformMessengerBindingHandler(_repo, _clock);
        var command = new RevokePlatformMessengerBindingCommand(binding.ActorId, MessengerSurface.Facebook, "user");

        await handler.HandleAsync(command, default);
        await handler.HandleAsync(command, default);

        Assert.Equal(PlatformMessengerBindingStatus.Revoked, binding.Status);
    }

    [Fact]
    public async Task Revoke_WithNothingToRevoke_IsANoOp()
    {
        await new RevokePlatformMessengerBindingHandler(_repo, _clock)
            .HandleAsync(new RevokePlatformMessengerBindingCommand(PlatformActorId.New(), MessengerSurface.Facebook, "user"), default);

        Assert.Empty(_repo.Rows);
    }

    // ── state (the badges) ───────────────────────────────────────────────────────────────────────────

    private Task<IReadOnlyList<PlatformMessengerSurfaceState>> State(PlatformActorId actor) =>
        new GetPlatformMessengerStateHandler(_repo, _options, _clock)
            .HandleAsync(new GetPlatformMessengerStateQuery(actor), default);

    private static PlatformMessengerConnectionState Of(IReadOnlyList<PlatformMessengerSurfaceState> state, MessengerSurface surface) =>
        state.Single(s => s.Surface == surface).State;

    [Fact]
    public async Task State_NothingIssued_IsNotConnected_OnBothSurfaces()
    {
        var state = await State(PlatformActorId.New());

        Assert.Equal(2, state.Count);
        Assert.All(state, s => Assert.Equal(PlatformMessengerConnectionState.NotConnected, s.State));
    }

    [Fact]
    public async Task State_FacebookAndInstagram_AreIndependent()
    {
        var actor = PlatformActorId.New();
        await Connect(actor, MessengerSurface.Facebook, "psid-1");
        await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Instagram), default);

        var state = await State(actor);

        Assert.Equal(PlatformMessengerConnectionState.Connected, Of(state, MessengerSurface.Facebook));
        Assert.Equal(PlatformMessengerConnectionState.AwaitingMessage, Of(state, MessengerSurface.Instagram));
    }

    // The link of a pending binding is rebuilt from its stored code, so reopening the chat does not mint — and
    // so revoke — another one.
    [Fact]
    public async Task State_AwaitingMessage_CarriesTheLiveCodesDeepLink_AndNoOtherStateDoes()
    {
        var actor = PlatformActorId.New();
        var link = await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Instagram), default);
        await Connect(actor, MessengerSurface.Facebook, "psid-1");

        var state = await State(actor);

        Assert.Equal(link.DeepLink, state.Single(s => s.Surface == MessengerSurface.Instagram).DeepLink);
        Assert.Null(state.Single(s => s.Surface == MessengerSurface.Facebook).DeepLink);
        Assert.Single(_repo.Rows, b => b.Surface == MessengerSurface.Instagram);
    }

    // The operator changed the configured account while a code was pending: that code can never activate anything now,
    // so the row must not keep offering a link to the NEW account carrying it.
    [Fact]
    public async Task State_APendingCodeMadeAgainstAnotherAccount_IsNotAwaitingAndOffersNoLink()
    {
        var actor = PlatformActorId.New();
        await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);
        _options.FacebookPageId = "a-different-page";

        var facebook = (await State(actor)).Single(s => s.Surface == MessengerSurface.Facebook);

        Assert.Equal(PlatformMessengerConnectionState.NotConnected, facebook.State);
        Assert.Null(facebook.DeepLink);
    }

    [Fact]
    public async Task State_AnExpiredCode_FallsBackToNotConnected()
    {
        var actor = PlatformActorId.New();
        await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);
        _clock.Now = _clock.Now.Add(PlatformMessengerBinding.Lifetime).AddMinutes(1);

        Assert.Equal(PlatformMessengerConnectionState.NotConnected, Of(await State(actor), MessengerSurface.Facebook));
    }

    [Fact]
    public async Task State_AfterRevoke_IsRevoked_AndAFailedBindingIsFailed()
    {
        var actor = PlatformActorId.New();
        await Connect(actor, MessengerSurface.Facebook, "psid-1");
        await new RevokePlatformMessengerBindingHandler(_repo, _clock)
            .HandleAsync(new RevokePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook, "user"), default);
        var blocked = await Connect(actor, MessengerSurface.Instagram, "igsid-1");
        blocked.MarkFailed("recipient_blocked", _clock.Now);

        var state = await State(actor);

        Assert.Equal(PlatformMessengerConnectionState.Revoked, Of(state, MessengerSurface.Facebook));
        Assert.Equal(PlatformMessengerConnectionState.Failed, Of(state, MessengerSurface.Instagram));
    }

    [Fact]
    public async Task State_APendingCode_DoesNotHideAnActiveConnection()
    {
        var actor = PlatformActorId.New();
        await Connect(actor, MessengerSurface.Facebook, "psid-1");
        await Issue().HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Facebook), default);

        Assert.Equal(PlatformMessengerConnectionState.Connected, Of(await State(actor), MessengerSurface.Facebook));
    }

    [Fact]
    public async Task State_ReportsWhetherThePlatformAccountIsConfigured()
    {
        _options.InstagramAccountId = null;

        var state = await State(PlatformActorId.New());

        Assert.True(state.Single(s => s.Surface == MessengerSurface.Facebook).Available);
        Assert.False(state.Single(s => s.Surface == MessengerSurface.Instagram).Available);
    }
}
