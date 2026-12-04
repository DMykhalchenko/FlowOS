// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Account;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Telegram;

// #4823 — the platform bot's only job today: prove that a phone number belongs to the person holding it.
//
// Two updates make one flow. `/start <code>` says WHICH person is on the other end — the code was minted
// on the web while they were signed in, so the actor was known before the Telegram account was. The
// contact share then carries the number Telegram itself vouches for. Neither half means anything alone:
// a code with no contact proves an account, a contact with no code proves a number belonging to nobody
// this product can name.
//
// Lives in the Web layer, not Telegram.Application, for the same composition-root reason
// TelegramContactSharedHandler's header gives: it writes Platform identity (via ActorPhoneVerification),
// and the Telegram module must not reference Platform.
public sealed class PlatformTelegramVerificationHandler : IPlatformTelegramUpdateHandler
{
    private const string StartCommand = "/start";

    private readonly IPlatformTelegramBindingRepository _bindings;
    private readonly IActorPhoneVerification _phoneVerification;
    private readonly ITelegramSignInRegistration _signInRegistration;
    private readonly IPlatformTelegramBotSender _sender;
    private readonly TimeProvider _clock;
    private readonly ILogger<PlatformTelegramVerificationHandler> _logger;
    private readonly ITelegramKeyAccounts? _keyAccounts;

    public PlatformTelegramVerificationHandler(
        IPlatformTelegramBindingRepository bindings,
        IActorPhoneVerification phoneVerification,
        ITelegramSignInRegistration signInRegistration,
        IPlatformTelegramBotSender sender,
        TimeProvider clock,
        ILogger<PlatformTelegramVerificationHandler> logger,
        ITelegramKeyAccounts? keyAccounts = null)
    {
        _keyAccounts = keyAccounts;
        _bindings = bindings;
        _phoneVerification = phoneVerification;
        _signInRegistration = signInRegistration;
        _sender = sender;
        _clock = clock;
        _logger = logger;
    }

    public bool CanHandle(TelegramUpdate update)
        => IsStartWithCode(update) || IsBareStart(update) || IsSelfSharedContact(update);

    // A bare /start is what Telegram sends when someone finds the bot in search and presses START, and
    // what the client re-sends on its own. It was answered with NOTHING, which on the first live run left
    // a person in a chat holding no button and no instruction: their own /start had hidden the keyboard
    // (see the sender's OneTimeKeyboard note) and this handler had nothing to say about it.
    private static bool IsBareStart(TelegramUpdate update)
        => update.MessageText is { } text
            && text.Trim() is StartCommand
            && update.FromUserId is not null
            && update.ChatId is not null
            && IsPrivateChat(update);

    // The separator matters: without it "/startle me" is claimed by this handler and parsed as the code
    // "e me", answering «це посилання більше не діє» to someone who typed something else entirely.
    // #5136 — a sign-in code is NOT this handler's, and the exclusion is explicit rather than positional.
    // The processor dispatches to the first claimant and returns, so without this the two kinds of
    // /start code would be sorted by registration order — invisible where it breaks, and the loser's
    // codes answered «це посилання більше не діє», which reads as an expired link rather than a misroute.
    private static bool IsStartWithCode(TelegramUpdate update)
        => update.MessageText is { } text
            && TryReadStartCode(text, out var startCode)
            && !startCode.StartsWith(TelegramSignInCode.DeepLinkPrefix, StringComparison.Ordinal)
            && update.FromUserId is not null
            && update.ChatId is not null
            && IsPrivateChat(update);

    // Telegram addresses a command in a GROUP as "/start@BotName <code>"; the @suffix is not part of the
    // code. Accepted here even though a group is refused below, so that the refusal is about the chat
    // rather than about a shape we failed to parse.
    private static bool TryReadStartCode(string text, out string code)
    {
        code = string.Empty;

        if (!text.StartsWith(StartCommand, StringComparison.Ordinal))
            return false;

        var rest = text[StartCommand.Length..];
        if (rest.Length == 0 || (rest[0] != ' ' && rest[0] != '@'))
            return false;

        if (rest[0] == '@')
        {
            var space = rest.IndexOf(' ');
            if (space < 0)
                return false;
            rest = rest[space..];
        }

        code = rest.Trim();
        return code.Length > 0;
    }

    // #4503's rule, which the tenant /start handler already enforces: a personal binding may only be made
    // from a chat that belongs to exactly the person being bound. Without this, someone pasting their deep
    // link into a group would bind the GROUP's chat id — and the bot would then post the request-contact
    // keyboard, and later «номер підтверджено», in front of everyone in it.
    private static bool IsPrivateChat(TelegramUpdate update)
        => update.ChatType is null or "Private";

    // The same self-share rule TelegramContactSharedHandler enforces, and for the same reason: Telegram
    // lets a person forward SOMEONE ELSE's contact card, and ContactUserId names who the card is about.
    // Only a self-share says anything about who is standing in this chat.
    private static bool IsSelfSharedContact(TelegramUpdate update)
        => update.ContactPhoneNumber is not null
            && update.ContactUserId is not null
            && update.FromUserId is not null
            && update.ChatId is not null
            && update.ContactUserId == update.FromUserId;

    public async Task HandleAsync(TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (IsStartWithCode(update))
        {
            await ActivateAsync(update, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (IsBareStart(update))
        {
            await GreetAsync(update, cancellationToken).ConfigureAwait(false);
            return;
        }

        // #5136 — a shared contact is now TWO things, and only a database read tells them apart: it
        // completes a REGISTRATION when this Telegram account claimed a sign-in code at /start, and it
        // verifies a phone for an already-signed-in person otherwise. That distinction cannot live in
        // the dispatcher — CanHandle is synchronous and the processor takes the first claimant — so one
        // handler owns the update type and asks the question here.
        //
        // Registration is checked FIRST because it is the narrower claim: it requires a code that was
        // claimed, unresolved and unspent, so it cannot fire for anyone merely verifying. The reverse
        // order would need verification to know about sign-in codes in order to decline them.
        // #5149 — put the '+' on ONCE, here, and pass the same value down both branches. Telegram hands
        // the number back with a leading '+' and without one, on the same stand, and a foreign number
        // without one is refused by every downstream parser — a registration that never completes and a
        // confirmed number stored in two different shapes. CanHandle has already established the
        // self-share (IsSelfSharedContact), which is what makes this number international by definition.
        var vouchedPhone = TelegramVouchedPhone.ToInternational(update.ContactPhoneNumber)!;

        var outcome = await _signInRegistration
            .TryCompleteAsync(update.FromUserId!.Value, update.ChatId!.Value, vouchedPhone, cancellationToken)
            .ConfigureAwait(false);

        if (outcome == TelegramSignInOutcome.Completed)
        {
            await _sender.SendAsync(update.ChatId!.Value, PlatformTelegramReplies.SignedIn, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // #5520 — a refusal must STOP here. Falling through would run ordinary verification, and that
        // CONFIRMS the vouched number onto the bound account — so the branch that just declined to pick
        // between two accounts holding this number would write it down as proved on a third. The person
        // would be told «Verified» while the sign-in they were actually attempting never resolved.
        if (outcome == TelegramSignInOutcome.Refused)
        {
            await _sender.SendAsync(update.ChatId!.Value, PlatformTelegramReplies.SplitAcrossAccounts, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await VerifyPhoneAsync(update, vouchedPhone, cancellationToken).ConfigureAwait(false);
    }

    private async Task GreetAsync(TelegramUpdate update, CancellationToken cancellationToken)
    {
        var chatId = update.ChatId!.Value;

        var binding = await _bindings
            .FindActiveByTelegramUserIdAsync(update.FromUserId!.Value, cancellationToken)
            .ConfigureAwait(false);

        // Already through the deep link — the only thing missing is the button, so hand it back rather
        // than sending them to the web for a link they do not need.
        if (binding is not null)
        {
            await _sender.SendRequestContactAsync(chatId, PlatformTelegramReplies.AskForContact, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await _sender.SendAsync(chatId, PlatformTelegramReplies.StartFirst, cancellationToken).ConfigureAwait(false);
    }

    private async Task ActivateAsync(TelegramUpdate update, CancellationToken cancellationToken)
    {
        TryReadStartCode(update.MessageText!, out var code);
        var chatId = update.ChatId!.Value;

        var binding = await _bindings.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (binding is null)
        {
            // An unknown code is far likelier to be a stale link than an attack, and either way the reply
            // must not confirm or deny that a code exists — it says what to do, not what was wrong.
            await _sender.SendAsync(chatId, PlatformTelegramReplies.LinkNotUsable, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // #5876 / flowos-ops#1984 — this Telegram account may already be someone ELSE's proven channel.
        // `Activate` only knows about ITS OWN aggregate, so the cross-actor question has to be asked here,
        // against the repository, before any write — the same shape #5520 already uses for a phone number
        // contested by two accounts (ActorPhoneVerification checks via repository before confirming).
        // Refuse rather than silently revoke the other actor: activating here would let whoever holds this
        // Telegram account today sever that other actor's already-verified channel with no notice to them.
        // #2685's "revoke-the-old" does not apply — that rule supersedes ONE actor's own older Telegram
        // accounts, never a DIFFERENT actor's. Left unconsumed, the code can be retried once a human has
        // resolved which account should keep this Telegram account.
        var existingActiveBinding = await _bindings
            .FindActiveByTelegramUserIdAsync(update.FromUserId!.Value, cancellationToken)
            .ConfigureAwait(false);

        if (existingActiveBinding is not null && existingActiveBinding.ActorId != binding.ActorId)
        {
            _logger.LogWarning(
                "Platform Telegram deep link activation refused: telegram user {TelegramUserId} is "
                + "already ACTIVE for a different actor {ExistingActorId} (attempted actor "
                + "{AttemptedActorId}, flowos-ops#1984)",
                update.FromUserId!.Value, existingActiveBinding.ActorId, binding.ActorId);
            await _sender.SendAsync(chatId, PlatformTelegramReplies.TelegramAccountAlreadyBound, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // DEC-432 item 9 — one Telegram is the sign-in of one account: an id that is ANOTHER account's key (tg-<id>) is not connected here,
        // whether or not that account's own binding is still active. Nothing moves; the operator merges on request.
        if (_keyAccounts is not null
            && await _keyAccounts.AccountKeyedByAsync(update.FromUserId!.Value, cancellationToken).ConfigureAwait(false) is { } keyOwner
            && keyOwner != binding.ActorId.Value)
        {
            _logger.LogWarning(
                "Platform Telegram deep link activation refused: telegram user {TelegramUserId} is the key of account {KeyOwnerId} "
                + "(attempted actor {AttemptedActorId}, DEC-432 item 9)",
                update.FromUserId!.Value, keyOwner, binding.ActorId);
            await _sender.SendAsync(chatId, PlatformTelegramReplies.TelegramIsAnotherAccountsKey, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        try
        {
            binding.Activate(update.FromUserId!.Value, chatId, _clock.GetUtcNow());
        }
        catch (InvalidOperationException ex)
        {
            // Spent or stale — the aggregate's own refusal (telegram.platform_binding.already_active /
            // .expired), surfaced as the same one message rather than two that differ only in blame.
            _logger.LogInformation("Platform Telegram deep link refused: {Reason}", ex.Message);
            await _sender.SendAsync(chatId, PlatformTelegramReplies.LinkNotUsable, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // Supersede every Telegram account this person previously verified with. Without it each of them
        // keeps indefinite power over the account: a contact share resolves by Telegram account, and
        // confirming REPLACES the stored number, so an account they stopped using could silently change
        // their verified phone months later (found in review).
        // DEC-432 item 3 — except the binding of a Telegram-keyed account's OWN key: revoking it would leave the account a key no door reaches.
        var keyId = _keyAccounts is null ? null : await _keyAccounts.KeyIdOfAsync(binding.ActorId.Value, cancellationToken).ConfigureAwait(false);
        foreach (var previous in await _bindings.ListActiveByActorAsync(binding.ActorId, cancellationToken).ConfigureAwait(false))
        {
            if (previous.Id != binding.Id && previous.TelegramUserId != keyId)
                previous.Revoke(_clock.GetUtcNow());
        }

        await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Asking for the contact is the whole point of this reply: without the keyboard button, a person
        // has no obvious way to share it, and Telegram will not hand the number over any other way.
        await _sender.SendRequestContactAsync(chatId, PlatformTelegramReplies.AskForContact, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task VerifyPhoneAsync(
        TelegramUpdate update, string vouchedPhone, CancellationToken cancellationToken)
    {
        var chatId = update.ChatId!.Value;

        var binding = await _bindings
            .FindActiveByTelegramUserIdAsync(update.FromUserId!.Value, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            // A contact from an account that never followed a deep link. There is no person to attribute
            // it to — and guessing by phone number is exactly what the tenant flow refuses to do.
            await _sender.SendAsync(chatId, PlatformTelegramReplies.StartFirst, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        if (!PhoneNumber.TryCreate(vouchedPhone, out var phone))
        {
            _logger.LogWarning(
                "Platform contact share from Telegram user {UserId} carried an unparseable phone number",
                update.FromUserId!.Value);
            await _sender.SendAsync(chatId, PlatformTelegramReplies.VerificationFailed, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var verified = await _phoneVerification
            .ConfirmAsync(binding.ActorId.Value, phone.Value, cancellationToken)
            .ConfigureAwait(false);

        await _sender.SendAsync(
            chatId,
            verified ? PlatformTelegramReplies.Verified : PlatformTelegramReplies.VerificationFailed,
            cancellationToken).ConfigureAwait(false);
    }
}
