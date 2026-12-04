// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Telegram;

/// #5136 — the door a person walks IN through. Distinct from
/// <see cref="PlatformTelegramVerificationHandler"/>, which confirms a phone for someone who is ALREADY
/// signed in; here nobody is, and the deep-link code names a browser rather than a person.
///
/// <para>It claims only codes carrying <see cref="TelegramSignInCode.DeepLinkPrefix"/>, and the
/// verification handler declines exactly those — the boundary is a property of the codes, not of the
/// order the two are registered in. The processor dispatches to the first claimant and returns, so
/// without that the loser's codes would come back as «це посилання більше не діє»: an answer that reads
/// as an expired link rather than as a misroute.</para>
/// <para><b>The shared contact is NOT handled here, and that is forced rather than chosen.</b>
/// <c>CanHandle</c> is synchronous and the processor dispatches to the FIRST claimant, so telling a
/// registration contact apart from a verification contact — which needs a database read, since the only
/// difference is whether this Telegram account has a claimed sign-in code waiting — cannot happen in the
/// dispatcher at all. Two handlers both claiming self-shared contacts would be sorted by registration
/// order, which is exactly the failure the deep-link prefix exists to avoid. So one claimant owns that
/// update type and branches internally, after the lookup.</para>
public sealed class TelegramSignInHandler : IPlatformTelegramUpdateHandler
{
    private const string StartCommand = "/start";

    /// How many digits the waiting page shows and this handler will claim as a confirmation.
    private const int ConfirmationNumberLength = 2;

    private readonly ITelegramSignInCodeRepository _codes;
    private readonly IPlatformTelegramBindingRepository _bindings;
    private readonly IPlatformTelegramBotSender _sender;
    private readonly TimeProvider _clock;
    private readonly ILogger<TelegramSignInHandler> _logger;
    private readonly ITelegramSignInRegistration? _registration;
    private readonly IReleaseFlagGate? _releaseFlags;

    // The registration and the gate are optional so a host that builds its own handler (a test) keeps today's behaviour: the contact is asked.
    public TelegramSignInHandler(
        ITelegramSignInCodeRepository codes,
        IPlatformTelegramBindingRepository bindings,
        IPlatformTelegramBotSender sender,
        TimeProvider clock,
        ILogger<TelegramSignInHandler> logger,
        ITelegramSignInRegistration? registration = null,
        IReleaseFlagGate? releaseFlags = null)
    {
        _codes = codes;
        _bindings = bindings;
        _sender = sender;
        _clock = clock;
        _logger = logger;
        _registration = registration;
        _releaseFlags = releaseFlags;
    }

    public bool CanHandle(TelegramUpdate update)
        => TryReadSignInCode(update, out _) || TryReadConfirmationNumber(update, out _);

    public async Task HandleAsync(TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.ChatId is not { } chatId || update.FromUserId is not { } telegramUserId)
            return;

        if (TryReadConfirmationNumber(update, out var number))
        {
            await ConfirmAsync(chatId, telegramUserId, number, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!TryReadSignInCode(update, out var code))
            return;

        var row = await _codes.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);

        // Unknown, spent and expired are ONE answer to the bot, and that is the same rule
        // PlatformTelegramReplies.LinkNotUsable already states for the verification codes: anyone can
        // send `/start si_<guess>`, so telling the cases apart would tell an unknown sender whether a
        // code exists. The BROWSER, which holds the session secret, is told which of them it was — that
        // distinction belongs on the side that has already proved something.
        if (row is null || row.ConsumedAtUtc is not null || _clock.GetUtcNow() > row.ExpiresAtUtc)
        {
            await _sender.SendAsync(chatId, PlatformTelegramReplies.LinkNotUsable, cancellationToken).ConfigureAwait(false);
            return;
        }

        // ONE branch now, where there were two — #5326. Following the link used to mean different things
        // to a bound person (claim and resolve, signed in at once) and to a new one (claim, then ask for
        // a contact), so this asked the binding repository which of them had arrived. Both now do the
        // same thing and stop in the same place: the link CLAIMS, and nothing else. Whether this account
        // is bound decides what happens after the number matches, which is a question ConfirmAsync is
        // already positioned to ask — so asking it here as well would be reading the same row twice to
        // pick between two identical arms.
        try
        {
            row.Claim(telegramUserId, _clock.GetUtcNow());
        }
        catch (InvalidOperationException ex)
        {
            // Telegram redelivers webhooks and a person can tap a link twice. The aggregate refuses, and
            // the refusal is not an error worth alarming anyone with — the browser is already on its way.
            _logger.LogInformation("Sign-in code {Code} was not claimable: {Reason}", code, ex.Message);
            await _sender.SendAsync(chatId, PlatformTelegramReplies.LinkNotUsable, cancellationToken).ConfigureAwait(false);
            return;
        }

        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #5326 — and the number is asked for BEFORE the contact on the registration branch, not after.
        // The contact is the expensive half (it hands us a real phone number), so asking for it before
        // knowing whose screen is waiting would spend a stranger's number on an account they never
        // wanted.
        await _sender.SendAsync(
            chatId, PlatformTelegramReplies.AskForConfirmationNumber, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>#5326 — the second update on both branches: the number from the waiting page, typed here.
    /// Only after it matches does anything become spendable.</summary>
    /// <remarks>
    /// It branches internally on whether this Telegram account is already bound, for the same reason the
    /// class header gives about the shared contact: telling the two cases apart needs a database read,
    /// and <c>CanHandle</c> is synchronous. A bound person is signed in; an unbound one is finally asked
    /// for the contact that will become their account's key.
    /// </remarks>
    private async Task ConfirmAsync(
        long chatId, long telegramUserId, string number, CancellationToken cancellationToken)
    {
        var row = await _codes.FindClaimedUnresolvedAsync(telegramUserId, cancellationToken).ConfigureAwait(false);

        // No claim on this chat at all. Answered rather than ignored: a person who typed the number a
        // moment too late — after the code expired — would otherwise be talking to a silent bot, which
        // is the #4823 lesson about the bare `/start` in the other handler.
        if (row is null)
        {
            await _sender.SendAsync(chatId, PlatformTelegramReplies.NothingToConfirm, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        try
        {
            row.Confirm(telegramUserId, number, _clock.GetUtcNow());
        }
        catch (InvalidOperationException ex)
        {
            // The attempt counter lives on the row, so a wrong number must be SAVED — otherwise the cap
            // is a field that never increments and the throw is the only thing that ever happens.
            await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            _logger.LogInformation("A sign-in confirmation number was refused: {Reason}", ex.Message);
            await _sender.SendAsync(chatId, PlatformTelegramReplies.WrongConfirmationNumber, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var binding = await _bindings.FindActiveByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            // REGISTERING. Still not resolved — there is no account yet, and the number that will become
            // its key arrives in the shared contact, handled where the class header says it must be.
            await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // DEC-432 items 2 and 8 — with the flag on, the confirmed number is enough: the account is keyed by this Telegram id and no contact is
            // asked. A phone is added later in «Профіль → Безпека», or left for the space at booking.
            if (_registration is not null && _releaseFlags?.IsEnabled(ReleaseFlags.AccountKeyWithoutPhone) == true)
            {
                var outcome = await _registration.BirthByIdAsync(telegramUserId, chatId, cancellationToken).ConfigureAwait(false);
                var reply = outcome switch
                {
                    TelegramSignInOutcome.Completed => PlatformTelegramReplies.SignedIn,
                    TelegramSignInOutcome.Refused => PlatformTelegramReplies.TelegramIsAnotherAccountsKey,
                    _ => PlatformTelegramReplies.LinkNotUsable,
                };
                await _sender.SendAsync(chatId, reply, cancellationToken).ConfigureAwait(false);
                return;
            }

            // The number is asked for, never typed: Telegram vouches for what it sends back, and a typed
            // one is a claim (DEC-116 (ruling 3 is DEC-117's)).
            await _sender.SendRequestContactAsync(chatId, PlatformTelegramReplies.AskForContact, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        try
        {
            row.Resolve(_clock.GetUtcNow());
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogInformation("A confirmed sign-in code was not resolvable: {Reason}", ex.Message);
            await _sender.SendAsync(chatId, PlatformTelegramReplies.LinkNotUsable, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _sender.SendAsync(chatId, PlatformTelegramReplies.SignedIn, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A bare two-digit private message — the shape the waiting page shows and this bot asks
    /// for. Claimed WITHOUT a database read, because <c>CanHandle</c> is synchronous; whether there is
    /// actually a sign-in waiting on this chat is decided in <see cref="ConfirmAsync"/>.</summary>
    /// <remarks>
    /// Nothing else claims a plain message on the platform bot today — measured across both registered
    /// handlers, this one and <c>PlatformTelegramVerificationHandler</c>, which claims only `/start`
    /// shapes and self-shared contacts. So this takes an update that was previously answered by nobody
    /// ("claimed by no handler", logged by the processor), rather than taking one from a peer.
    /// </remarks>
    private static bool TryReadConfirmationNumber(TelegramUpdate update, out string number)
    {
        number = string.Empty;

        if (update.MessageText is not { } text
            || update.FromUserId is null
            || update.ChatId is null
            || update.ChatType is not (null or "Private"))
            return false;

        var candidate = text.Trim();
        if (candidate.Length != ConfirmationNumberLength || !candidate.All(char.IsAsciiDigit))
            return false;

        number = candidate;
        return true;
    }

    // Private chats only, the same #4503 rule the verification handler enforces: pasted into a group this
    // would sign someone in from a chat that is not theirs, in front of everyone in it.
    private static bool TryReadSignInCode(TelegramUpdate update, out string code)
    {
        code = string.Empty;

        if (update.MessageText is not { } text
            || update.FromUserId is null
            || update.ChatId is null
            || update.ChatType is not (null or "Private"))
            return false;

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

        var candidate = rest.Trim();
        if (!candidate.StartsWith(TelegramSignInCode.DeepLinkPrefix, StringComparison.Ordinal))
            return false;

        code = candidate;
        return true;
    }
}
