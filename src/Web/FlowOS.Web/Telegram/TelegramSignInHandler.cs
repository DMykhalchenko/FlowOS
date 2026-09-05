// SPDX-License-Identifier: Apache-2.0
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

    private readonly ITelegramSignInCodeRepository _codes;
    private readonly IPlatformTelegramBindingRepository _bindings;
    private readonly IPlatformTelegramBotSender _sender;
    private readonly TimeProvider _clock;
    private readonly ILogger<TelegramSignInHandler> _logger;

    public TelegramSignInHandler(
        ITelegramSignInCodeRepository codes,
        IPlatformTelegramBindingRepository bindings,
        IPlatformTelegramBotSender sender,
        TimeProvider clock,
        ILogger<TelegramSignInHandler> logger)
    {
        _codes = codes;
        _bindings = bindings;
        _sender = sender;
        _clock = clock;
        _logger = logger;
    }

    public bool CanHandle(TelegramUpdate update)
        => TryReadSignInCode(update, out _);

    public async Task HandleAsync(TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (!TryReadSignInCode(update, out var code) || update.ChatId is not { } chatId || update.FromUserId is not { } telegramUserId)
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

        var binding = await _bindings.FindActiveByTelegramUserIdAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        if (binding is null)
        {
            // REGISTERING. The code is CLAIMED here and deliberately not resolved: there is no account
            // yet, and the number that will become its key arrives in a separate update — the shared
            // contact. Resolving now would let a waiting browser be sent to sign in to nothing, and the
            // contact may never arrive at all (a person presses Start and shares nothing), which time
            // does not fix.
            try
            {
                row.Claim(telegramUserId, _clock.GetUtcNow());
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogInformation("Sign-in code {Code} was not claimable: {Reason}", code, ex.Message);
                await _sender.SendAsync(chatId, PlatformTelegramReplies.LinkNotUsable, cancellationToken).ConfigureAwait(false);
                return;
            }

            await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // The number is asked for, never typed: Telegram vouches for what it sends back, and a typed
            // one is a claim (DEC-116). Completing the registration belongs to whoever handles that
            // contact — see the note on this class about why that cannot be a second handler.
            await _sender.SendRequestContactAsync(chatId, PlatformTelegramReplies.AskForContact, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // SIGN-IN. Resolving is all the webhook may do: it cannot write this person's auth cookie, being
        // a different request entirely, and neither can the Blazor circuit — its response finished long
        // before it became interactive. Only a real HTTP request from the browser can, which is what the
        // sign-in endpoint is for, and it is the one that spends the code.
        try
        {
            // SIGNING IN: both steps at once. The person is already bound, so the moment we know who
            // followed the link we also know who to sign in — unlike the registration branch above,
            // where the number that becomes the key has not arrived yet.
            row.Claim(telegramUserId, _clock.GetUtcNow());
            row.Resolve(_clock.GetUtcNow());
        }
        catch (InvalidOperationException ex)
        {
            // Telegram redelivers webhooks and a person can tap a link twice. The aggregate refuses, and
            // the refusal is not an error worth alarming anyone with — the browser is already on its way.
            _logger.LogInformation("Sign-in code {Code} was not resolvable: {Reason}", code, ex.Message);
            await _sender.SendAsync(chatId, PlatformTelegramReplies.LinkNotUsable, cancellationToken).ConfigureAwait(false);
            return;
        }

        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _sender.SendAsync(chatId, PlatformTelegramReplies.SignedIn, cancellationToken).ConfigureAwait(false);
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
