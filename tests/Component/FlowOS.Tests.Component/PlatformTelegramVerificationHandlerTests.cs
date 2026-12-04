// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Account;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #4823 — the platform bot's two-update flow: /start names the person, the contact share proves the
// number. What these tests are really about is that NEITHER HALF MEANS ANYTHING ALONE — a contact from an
// account that never followed a link belongs to nobody this product can name, and that must be refused
// rather than guessed at by phone number, which is the same non-guess the tenant flow already makes.
public sealed class PlatformTelegramVerificationHandlerTests
{
    private const long TgUser = 552210001L;
    private const long ChatId = 552210001L;
    private const string RawPhone = "+380 50 123 45 67";
    private const string NormalizedPhone = "+380501234567";
    private static readonly DateTimeOffset Now = new(2026, 8, 31, 12, 0, 0, TimeSpan.Zero);

    private static (PlatformTelegramVerificationHandler Handler,
                    IPlatformTelegramBindingRepository Bindings,
                    IActorPhoneVerification Phones,
                    IPlatformTelegramBotSender Sender) Build(ITelegramKeyAccounts? keyAccounts = null)
    {
        var bindings = Substitute.For<IPlatformTelegramBindingRepository>();
        var phones = Substitute.For<IActorPhoneVerification>();
        phones.ConfirmAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        var sender = Substitute.For<IPlatformTelegramBotSender>();
        bindings.ListActiveByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>([]));

        // #5136 — a shared contact can also COMPLETE a sign-in registration, and one handler owns that
        // update type because the distinction needs a database read (see the handler). Returning false
        // here is the ordinary case these tests are about: nothing claimed a sign-in code, so the
        // contact is a plain verification and every assertion below means what it always meant.
        var signInRegistration = Substitute.For<ITelegramSignInRegistration>();
        signInRegistration
            .TryCompleteAsync(Arg.Any<long>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(TelegramSignInOutcome.NotARegistration));

        var handler = new PlatformTelegramVerificationHandler(
            bindings, phones, signInRegistration, sender, new FakeTimeProvider(Now),
            NullLogger<PlatformTelegramVerificationHandler>.Instance, keyAccounts);

        return (handler, bindings, phones, sender);
    }

    // The repo's own clock double (the shape IssueMessengerLinkCodeHandlerTests uses) rather than the
    // Microsoft.Extensions.TimeProvider.Testing package, which this project does not reference.
    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static TelegramUpdate AStart(string payload, string? chatType = "Private") =>
        new(UpdateId: 1, UpdateType: "Message", MessageText: $"/start {payload}", FromUserId: TgUser,
            ChatId: ChatId, CallbackQueryId: null, CallbackData: null, ContactPhoneNumber: null,
            ContactUserId: null, ChatType: chatType);

    private static TelegramUpdate AMessage(string text) =>
        new(UpdateId: 1, UpdateType: "Message", MessageText: text, FromUserId: TgUser, ChatId: ChatId,
            CallbackQueryId: null, CallbackData: null, ContactPhoneNumber: null, ContactUserId: null,
            ChatType: "Private");

    private static TelegramUpdate AContactShare(long? contactUserId = TgUser, string? phone = RawPhone) =>
        new(UpdateId: 2, UpdateType: "Message", MessageText: null, FromUserId: TgUser, ChatId: ChatId,
            CallbackQueryId: null, CallbackData: null, ContactPhoneNumber: phone, ContactUserId: contactUserId);

    // Found on the FIRST LIVE RUN. A bare /start was claimed by nobody and answered with nothing — and
    // that is not the harmless case it looks like: sending any message hides a one-time keyboard, so the
    // person's own /start took away the button and the bot then said nothing about it. They were left in
    // a chat with no button and no instruction, which is indistinguishable from a broken bot.
    [Fact]
    public async Task BareStart_FromSomeoneAlreadyThroughTheDeepLink_HandsTheButtonBack()
    {
        var (handler, bindings, _, sender) = Build();
        var binding = PlatformTelegramBinding.Issue(new PlatformActorId(Guid.NewGuid()), "code1", Now);
        binding.Activate(TgUser, ChatId, Now);
        bindings.FindActiveByTelegramUserIdAsync(TgUser, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(binding));

        await handler.HandleAsync(AMessage("/start"), CancellationToken.None);

        // The button, not a lecture about opening a link they already opened.
        await sender.Received(1).SendRequestContactAsync(ChatId, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BareStart_FromAStranger_SendsThemToGetALink()
    {
        var (handler, bindings, _, sender) = Build();
        bindings.FindActiveByTelegramUserIdAsync(Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(null));

        await handler.HandleAsync(AMessage("/start"), CancellationToken.None);

        await sender.Received(1).SendAsync(ChatId, PlatformTelegramReplies.StartFirst, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void CanHandle_ForwardedContact_IsRefused()
    {
        var (handler, _, _, _) = Build();
        Assert.False(handler.CanHandle(AContactShare(contactUserId: 999L)));
    }

    // All three found in review. A prefix match with no separator claims words that merely begin with
    // the command, and answers «це посилання більше не діє» to someone who typed something else.
    [Theory]
    [InlineData("/startle me")]
    [InlineData("/starting over")]
    public void CanHandle_AWordBeginningWithTheCommand_IsNotOurs(string text)
    {
        var (handler, _, _, _) = Build();
        Assert.False(handler.CanHandle(AMessage(text)));
    }

    // #5136 — a SIGN-IN code is not this handler's, and the exclusion has to be explicit. The processor
    // dispatches to the first claimant and returns, so two handlers claiming `/start <code>` would be
    // sorted by REGISTRATION ORDER — invisible at the point it breaks, and the loser's codes answered
    // «це посилання більше не діє», which reads as an expired link rather than as a misroute.
    [Fact]
    public void CanHandle_ASignInCode_IsNotOurs()
    {
        var (handler, _, _, _) = Build();
        Assert.False(handler.CanHandle(AStart(TelegramSignInCode.DeepLinkPrefix + "abc123")));
    }

    // Its control, and without it the test above is green for a handler that stopped claiming ANY start
    // code — which would break verification entirely while looking like a tightened boundary.
    [Fact]
    public void CanHandle_AVerificationCode_IsStillOurs()
    {
        var (handler, _, _, _) = Build();
        Assert.True(handler.CanHandle(AStart("abc123")));
    }

    // #4503's rule: a PERSONAL binding may only be made from a chat that belongs to exactly that person.
    // Pasted into a group, this would bind the GROUP's chat id — and the bot would then post the
    // request-contact keyboard, and later «номер підтверджено», in front of everyone in it.
    [Theory]
    [InlineData("Group")]
    [InlineData("Supergroup")]
    [InlineData("Channel")]
    public void CanHandle_StartInAGroup_IsRefused(string chatType)
    {
        var (handler, _, _, _) = Build();
        Assert.False(handler.CanHandle(AStart("code1", chatType)));
    }

    // Telegram addresses a command in a group as "/start@BotName <code>" — the @suffix is not the code.
    [Fact]
    public void CanHandle_TheAtBotNameForm_IsStillRecognisedAsAStart()
    {
        var (handler, _, _, _) = Build();
        Assert.True(handler.CanHandle(AMessage("/start@flowos_bot code1")));
    }

    [Fact]
    public async Task Start_WithAValidCode_ActivatesTheBinding_AndAsksForTheContact()
    {
        var (handler, bindings, _, sender) = Build();
        var binding = PlatformTelegramBinding.Issue(new PlatformActorId(Guid.NewGuid()), "code1", Now);
        bindings.FindByCodeAsync("code1", Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformTelegramBinding?>(binding));

        await handler.HandleAsync(AStart("code1"), CancellationToken.None);

        Assert.True(binding.IsActive);
        Assert.Equal(TgUser, binding.TelegramUserId);
        await bindings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        // Without the request-contact keyboard the person has no way to hand the number over at all.
        await sender.Received(1).SendRequestContactAsync(ChatId, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Start_SupersedesTheSamePersonsOlderTelegramAccounts()
    {
        // THE FINDING THIS TEST EXISTS FOR. Without it, T1 keeps the power to change the account's
        // verified phone forever after the person has moved to T2.
        var (handler, bindings, _, _) = Build();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var old = PlatformTelegramBinding.Issue(actorId, "old", Now.AddDays(-3));
        old.Activate(111L, 111L, Now.AddDays(-3));

        var fresh = PlatformTelegramBinding.Issue(actorId, "code1", Now);
        bindings.FindByCodeAsync("code1", Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformTelegramBinding?>(fresh));
        bindings.ListActiveByActorAsync(actorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>([old, fresh]));

        await handler.HandleAsync(AStart("code1"), CancellationToken.None);

        Assert.False(old.IsActive);
        // And the one just activated is NOT revoked by its own sweep.
        Assert.True(fresh.IsActive);
    }

    // #5876 / flowos-ops#1984 — THE FINDING THIS TEST EXISTS FOR. On prod, one Telegram user held ACTIVE
    // platform bindings for two different actors because activation only superseded the SAME actor's
    // older bindings. Refuse rather than silently revoke actor A's binding: activating here would let
    // whoever holds this Telegram account today sever actor A's already-verified channel with no notice.
    [Fact]
    public async Task Start_WhenThisTelegramAccountAlreadyVerifiesADifferentActor_RefusesAndActivatesNothing()
    {
        var (handler, bindings, _, sender) = Build();
        var actorA = new PlatformActorId(Guid.NewGuid());
        var actorB = new PlatformActorId(Guid.NewGuid());

        var actorAsBinding = PlatformTelegramBinding.Issue(actorA, "old", Now.AddDays(-1));
        actorAsBinding.Activate(TgUser, ChatId, Now.AddDays(-1));
        bindings.FindActiveByTelegramUserIdAsync(TgUser, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(actorAsBinding));

        var actorBsPending = PlatformTelegramBinding.Issue(actorB, "code1", Now);
        bindings.FindByCodeAsync("code1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(actorBsPending));

        await handler.HandleAsync(AStart("code1"), CancellationToken.None);

        Assert.False(actorBsPending.IsActive);
        // Actor A's already-proven channel is untouched, not silently revoked.
        Assert.True(actorAsBinding.IsActive);
        await bindings.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
        await sender.Received(1).SendAsync(
            ChatId, PlatformTelegramReplies.TelegramAccountAlreadyBound, Arg.Any<CancellationToken>());
        await sender.DidNotReceiveWithAnyArgs().SendRequestContactAsync(default, default!, default);
    }

    // Its control: the guard must fire only for a DIFFERENT actor. Reconnecting the SAME actor's own
    // Telegram account (e.g. a stale row that never expired) must still activate normally.
    [Fact]
    public async Task Start_WhenThisTelegramAccountsExistingBindingIsTheSameActor_StillActivates()
    {
        var (handler, bindings, _, sender) = Build();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var stale = PlatformTelegramBinding.Issue(actorId, "old", Now.AddDays(-1));
        stale.Activate(TgUser, ChatId, Now.AddDays(-1));
        bindings.FindActiveByTelegramUserIdAsync(TgUser, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(stale));

        var fresh = PlatformTelegramBinding.Issue(actorId, "code1", Now);
        bindings.FindByCodeAsync("code1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(fresh));
        bindings.ListActiveByActorAsync(actorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>([stale, fresh]));

        await handler.HandleAsync(AStart("code1"), CancellationToken.None);

        Assert.True(fresh.IsActive);
        await bindings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await sender.Received(1).SendRequestContactAsync(ChatId, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // DEC-432 item 9 — one Telegram is the sign-in of one account. An id that is another account's KEY (tg-<id>) is refused even when that
    // account's binding is not active, which is the case the guard above cannot see: nothing moves, the operator merges on request.
    [Fact]
    public async Task Start_WhenThisTelegramIsAnotherAccountsKey_RefusesAndActivatesNothing()
    {
        var keyOwner = Guid.NewGuid();
        var keyAccounts = Substitute.For<ITelegramKeyAccounts>();
        keyAccounts.AccountKeyedByAsync(TgUser, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Guid?>(keyOwner));
        var (handler, bindings, _, sender) = Build(keyAccounts);
        var pending = PlatformTelegramBinding.Issue(new PlatformActorId(Guid.NewGuid()), "code1", Now);
        bindings.FindByCodeAsync("code1", Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformTelegramBinding?>(pending));

        await handler.HandleAsync(AStart("code1"), CancellationToken.None);

        Assert.False(pending.IsActive);
        await bindings.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
        await sender.Received(1).SendAsync(ChatId, PlatformTelegramReplies.TelegramIsAnotherAccountsKey, Arg.Any<CancellationToken>());
        await sender.DidNotReceiveWithAnyArgs().SendRequestContactAsync(default, default!, default);
    }

    // Its control: the account whose key this id IS connects it as before.
    [Fact]
    public async Task Start_WhenThisTelegramIsTheSameAccountsKey_StillActivates()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var keyAccounts = Substitute.For<ITelegramKeyAccounts>();
        keyAccounts.AccountKeyedByAsync(TgUser, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Guid?>(actorId.Value));
        var (handler, bindings, _, sender) = Build(keyAccounts);
        var pending = PlatformTelegramBinding.Issue(actorId, "code1", Now);
        bindings.FindByCodeAsync("code1", Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformTelegramBinding?>(pending));

        await handler.HandleAsync(AStart("code1"), CancellationToken.None);

        Assert.True(pending.IsActive);
        await sender.DidNotReceive().SendAsync(ChatId, PlatformTelegramReplies.TelegramIsAnotherAccountsKey, Arg.Any<CancellationToken>());
    }

    // DEC-432 item 3 — a Telegram-keyed account that connects a second Telegram keeps the binding of its KEY: revoking it would leave the
    // account a key no door reaches. Any other older binding is still superseded, as before.
    [Fact]
    public async Task Start_ATelegramKeyedAccount_KeepsItsKeyBinding_AndSupersedesTheOthers()
    {
        const long keyId = 333L;
        var actorId = new PlatformActorId(Guid.NewGuid());
        var keyAccounts = Substitute.For<ITelegramKeyAccounts>();
        keyAccounts.KeyIdOfAsync(actorId.Value, Arg.Any<CancellationToken>()).Returns(Task.FromResult<long?>(keyId));
        var (handler, bindings, _, _) = Build(keyAccounts);

        var keyBinding = PlatformTelegramBinding.Issue(actorId, "key", Now.AddDays(-3));
        keyBinding.Activate(keyId, keyId, Now.AddDays(-3));
        var other = PlatformTelegramBinding.Issue(actorId, "other", Now.AddDays(-2));
        other.Activate(444L, 444L, Now.AddDays(-2));
        var fresh = PlatformTelegramBinding.Issue(actorId, "code1", Now);
        bindings.FindByCodeAsync("code1", Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformTelegramBinding?>(fresh));
        bindings.ListActiveByActorAsync(actorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>([keyBinding, other, fresh]));

        await handler.HandleAsync(AStart("code1"), CancellationToken.None);

        Assert.True(keyBinding.IsActive);
        Assert.False(other.IsActive);
        Assert.True(fresh.IsActive);
    }

    [Fact]
    public async Task Start_WithAnUnknownCode_SaysSo_AndActivatesNothing()
    {
        var (handler, bindings, _, sender) = Build();
        bindings.FindByCodeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(null));

        await handler.HandleAsync(AStart("nope"), CancellationToken.None);

        await bindings.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
        await sender.Received(1).SendAsync(ChatId, PlatformTelegramReplies.LinkNotUsable, Arg.Any<CancellationToken>());
        await sender.DidNotReceiveWithAnyArgs().SendRequestContactAsync(default, default!, default);
    }

    [Fact]
    public async Task Start_WithASpentCode_IsRefused_WithoutRebinding()
    {
        // The aggregate refuses it; what this asserts is that the refusal reaches the PERSON rather than
        // escaping as an exception into the webhook, which Telegram would retry forever.
        var (handler, bindings, _, sender) = Build();
        var binding = PlatformTelegramBinding.Issue(new PlatformActorId(Guid.NewGuid()), "code1", Now);
        binding.Activate(111L, 111L, Now);
        bindings.FindByCodeAsync("code1", Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformTelegramBinding?>(binding));

        await handler.HandleAsync(AStart("code1"), CancellationToken.None);

        Assert.Equal(111L, binding.TelegramUserId);
        await sender.Received(1).SendAsync(ChatId, PlatformTelegramReplies.LinkNotUsable, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ContactShare_FromABoundAccount_VerifiesThePhone_AndSaysSo()
    {
        var (handler, bindings, phones, sender) = Build();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var binding = PlatformTelegramBinding.Issue(actorId, "code1", Now);
        binding.Activate(TgUser, ChatId, Now);
        bindings.FindActiveByTelegramUserIdAsync(TgUser, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(binding));

        await handler.HandleAsync(AContactShare(), CancellationToken.None);

        await phones.Received(1).ConfirmAsync(actorId.Value, NormalizedPhone, Arg.Any<CancellationToken>());
        await sender.Received(1).SendAsync(ChatId, PlatformTelegramReplies.Verified, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ContactShare_FromAnAccountThatNeverFollowedALink_VerifiesNothing()
    {
        // THE TEST THIS FLOW EXISTS FOR. Without a binding there is no person to attribute the number to,
        // and matching by phone number instead is exactly the guess the tenant flow refuses to make.
        var (handler, bindings, phones, sender) = Build();
        bindings.FindActiveByTelegramUserIdAsync(Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(null));

        await handler.HandleAsync(AContactShare(), CancellationToken.None);

        await phones.DidNotReceiveWithAnyArgs().ConfirmAsync(default, default!, default);
        await sender.Received(1).SendAsync(ChatId, PlatformTelegramReplies.StartFirst, Arg.Any<CancellationToken>());
    }

    // #5149 — Telegram hands contact.phone_number back with a leading '+' and WITHOUT one, on the same
    // stand, and a foreign number arriving without one used to reach AccountPhoneKey as a national
    // number: refused outright, so registration simply did not complete for anyone outside Ukraine. The
    // '+' is now put on at this ingress, where the self-share has already been established, rather than
    // in the key type — which must keep refusing a foreign number a PERSON typed (DEC-117).
    //
    // Asserted on BOTH branches the shared contact can take, because one value now feeds both: the
    // registration attempt below and the verification that follows it.
    [Theory]
    [InlineData("48501234567", "+48501234567")]
    [InlineData("12025550123", "+12025550123")]
    [InlineData("447700900123", "+447700900123")]
    [InlineData("+48501234567", "+48501234567")]  // the form that already carries it — unchanged
    public async Task ContactShare_FromAForeignNumberWithoutAPlus_IsVerifiedAsInternational(
        string vouched, string expected)
    {
        var (handler, bindings, phones, _) = Build();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var binding = PlatformTelegramBinding.Issue(actorId, "code1", Now);
        binding.Activate(TgUser, ChatId, Now);
        bindings.FindActiveByTelegramUserIdAsync(TgUser, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(binding));

        await handler.HandleAsync(AContactShare(phone: vouched), CancellationToken.None);

        await phones.Received(1).ConfirmAsync(actorId.Value, expected, Arg.Any<CancellationToken>());
    }

    // The same value reaches the registration branch, which is where the defect actually cost an
    // account: AccountPhoneKey.TryCreate refused it and the claimed sign-in code stayed unresolved.
    // #5520 — the refusal branch, and the reason it is a branch at all: falling through to
    // VerifyPhoneAsync would CONFIRM the vouched number onto the bound account, so the code that had just
    // declined to choose between two accounts holding it would write it down as proved on a third, and
    // the person would read «Verified» about a sign-in that never resolved. Until this test the branch
    // had only the compiler holding it — the enum made the case reachable, nothing asserted it stops.
    [Fact]
    public async Task ContactShare_WhenTheRegistrationRefuses_SaysSoAndVerifiesNothing()
    {
        var bindings = Substitute.For<IPlatformTelegramBindingRepository>();
        var phones = Substitute.For<IActorPhoneVerification>();
        var sender = Substitute.For<IPlatformTelegramBotSender>();
        var signInRegistration = Substitute.For<ITelegramSignInRegistration>();
        signInRegistration
            .TryCompleteAsync(Arg.Any<long>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(TelegramSignInOutcome.Refused));

        var handler = new PlatformTelegramVerificationHandler(
            bindings, phones, signInRegistration, sender, new FakeTimeProvider(Now),
            NullLogger<PlatformTelegramVerificationHandler>.Instance);

        await handler.HandleAsync(AContactShare(phone: "380671112233"), CancellationToken.None);

        await sender.Received(1)
            .SendAsync(ChatId, PlatformTelegramReplies.SplitAcrossAccounts, Arg.Any<CancellationToken>());

        // The assertion that matters is the negative one, and it is about a call the fall-through WOULD
        // have made: nothing was verified, and nothing was announced as verified.
        await phones.DidNotReceiveWithAnyArgs().ConfirmAsync(default, default!, default);
        await sender.DidNotReceive()
            .SendAsync(ChatId, PlatformTelegramReplies.SignedIn, Arg.Any<CancellationToken>());
        await sender.DidNotReceive()
            .SendAsync(ChatId, PlatformTelegramReplies.Verified, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ContactShare_HandsTheRegistrationBranchTheInternationalForm()
    {
        var bindings = Substitute.For<IPlatformTelegramBindingRepository>();
        var phones = Substitute.For<IActorPhoneVerification>();
        var sender = Substitute.For<IPlatformTelegramBotSender>();
        var signInRegistration = Substitute.For<ITelegramSignInRegistration>();
        signInRegistration
            .TryCompleteAsync(Arg.Any<long>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(TelegramSignInOutcome.Completed));

        var handler = new PlatformTelegramVerificationHandler(
            bindings, phones, signInRegistration, sender, new FakeTimeProvider(Now),
            NullLogger<PlatformTelegramVerificationHandler>.Instance);

        await handler.HandleAsync(AContactShare(phone: "48501234567"), CancellationToken.None);

        await signInRegistration.Received(1)
            .TryCompleteAsync(TgUser, ChatId, "+48501234567", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ContactShare_WhenConfirmationFails_SaysSo_RatherThanNothing()
    {
        var (handler, bindings, phones, sender) = Build();
        var binding = PlatformTelegramBinding.Issue(new PlatformActorId(Guid.NewGuid()), "code1", Now);
        binding.Activate(TgUser, ChatId, Now);
        bindings.FindActiveByTelegramUserIdAsync(TgUser, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<PlatformTelegramBinding?>(binding));
        phones.ConfirmAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(false));

        await handler.HandleAsync(AContactShare(), CancellationToken.None);

        await sender.Received(1).SendAsync(ChatId, PlatformTelegramReplies.VerificationFailed, Arg.Any<CancellationToken>());
    }
}
