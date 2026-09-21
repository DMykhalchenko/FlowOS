// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Account;

/// #4788 — records that a phone number has been proven to belong to an account.
///
/// <para>There is exactly one caller and one kind of evidence: a contact a person shared with a studio's
/// Telegram bot ABOUT THEMSELVES. Telegram vouches for that number — it is the number the account is
/// registered to, and the webhook already refuses a forwarded card, which would say nothing about who is
/// standing in the chat. A number the person merely TYPED, at registration or in settings, is a claim and
/// never reaches here: <c>UserManager.SetPhoneNumberAsync</c> resets <c>PhoneNumberConfirmed</c>, which is
/// the invariant that keeps the two apart.</para>
///
/// <para>Wrapped behind a narrow class for the same reason as
/// <see cref="FlowOS.Web.Booking.ActorEmailConfirmationLookup"/>: the Telegram module must not reference
/// Platform identity, so the host composes this, and a test can fake one method instead of standing up
/// Identity's <c>UserManager</c>.</para>
/// <summary>The seam the Telegram webhook handler depends on, so a test can assert "this actor's phone was
/// confirmed" without standing up Identity's <c>UserManager</c>.</summary>
public interface IActorPhoneVerification
{
    Task<bool> ConfirmAsync(Guid actorId, string verifiedPhone, CancellationToken cancellationToken);
}

public sealed class ActorPhoneVerification : IActorPhoneVerification
{
    private readonly UserManager<FlowOSUser> _userManager;
    private readonly ILogger<ActorPhoneVerification> _logger;

    public ActorPhoneVerification(UserManager<FlowOSUser> userManager, ILogger<ActorPhoneVerification> logger)
    {
        _userManager = userManager;
        _logger = logger;
    }

    /// <summary>Marks <paramref name="verifiedPhone"/> as this account's confirmed number. Returns false
    /// when there is no such account.</summary>
    /// <remarks>
    /// The verified number REPLACES whatever the account carried, rather than being required to match it.
    /// Telegram only lets a person share their own contact, so the number is the sharer's, and the sharer
    /// controls the Telegram account this actor is bound to — it is better evidence than the typed value
    /// it overwrites. Requiring a match instead would leave anyone who mistyped their number at
    /// registration permanently unable to verify, with no way to tell a typo from an impostor.
    /// </remarks>
    public async Task<bool> ConfirmAsync(Guid actorId, string verifiedPhone, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(actorId.ToString()).ConfigureAwait(false);
        if (user is null)
        {
            _logger.LogWarning("Phone verification for actor {ActorId} found no account", actorId);
            return false;
        }

        if (user.PhoneNumberConfirmed && user.PhoneNumber == verifiedPhone)
            return true;

        // A number that does not canonicalize cannot be asked about — both guards below are keyed, so
        // falling through would write it CONFIRMED with no duplicate check at all, which is the one
        // outcome this method must never produce. Unreachable through either caller today: both put the
        // number into fully-international form first (TelegramVouchedPhone.ToInternational, #5149), and
        // an international number always canonicalizes. That is a property of the callers, though, not
        // of this method, and the guards must not be skippable by a third one.
        if (!AccountPhoneKey.TryCreate(verifiedPhone, out var key))
        {
            _logger.LogWarning(
                "Phone verification for actor {ActorId} vouched for a number that does not canonicalize "
                + "to an account key; refusing to confirm it unchecked (#5552)",
                actorId);
            return false;
        }

        // #5520 — refuse to write a number that is ANOTHER account's key. Without this the remarks above
        // are true and still insufficient: the evidence really is the sharer's, but "this number is mine"
        // and "this number is not already somebody's account key" are two claims, and Telegram vouches
        // only for the first. Writing it anyway manufactures a CONFIRMED split — two accounts, both
        // proving the same identifier — which the sign-in doors then refuse (#5520), and a phone-keyed
        // account has no password to fall back on. So the write would hand any sharer a way to lock the
        // rightful owner out of their only key. Refusing costs the sharer a support conversation;
        // allowing it costs somebody else their account.
        if (await _userManager.FindByNameAsync(key.Value).ConfigureAwait(false) is { } keyed
            && keyed.Id != user.Id)
        {
            _logger.LogWarning(
                "Phone verification for actor {ActorId} vouched for a number that is account "
                + "{KeyedAccountId}'s own key; refusing to confirm it onto a second account (#5520)",
                actorId, keyed.Id);
            return false;
        }

        // #5552 — the lookup above sees only accounts KEYED by the number. An account created before
        // #5135 keeps an email-shaped UserName while holding the number in PhoneNumber, so it is
        // invisible there while holding the very number Telegram has just vouched for — and that is
        // not the rare shape, it is the one prod carried (flowos-ops#1984: two accounts held one
        // number confirmed, and sign-in by it resolved to the wrong one). AccountPhoneConflictLookup
        // answers the question canonically, across every account rather than keyed ones, and every
        // other write-door already asks it; this was the one that did not.
        //
        // Gated on CONFIRMED, unlike the key check above, and for the same reason the sign-in doors
        // are: a key is a fact, but an unconfirmed PhoneNumber is only a claim somebody typed. Were a
        // claim enough to refuse here, anyone could permanently block the rightful owner's Telegram
        // verification by typing their number into an unrelated form first — and Telegram's evidence
        // is precisely what outranks a typed claim.
        var confirmedElsewhere = await AccountPhoneConflictLookup
            .FindAsync(_userManager, key, excluding: user.Id, cancellationToken)
            .ConfigureAwait(false);

        if (confirmedElsewhere is { Confirmed: true })
        {
            _logger.LogWarning(
                "Phone verification for actor {ActorId} vouched for a number account "
                + "{HoldingAccountId} already holds CONFIRMED without being keyed by it; refusing to "
                + "confirm it onto a second account (#5552)",
                actorId, confirmedElsewhere.AccountId);
            return false;
        }

        // Assigned directly rather than through SetPhoneNumberAsync, which resets PhoneNumberConfirmed —
        // correct for a typed number, wrong for this one, and the two writes would race each other.
        user.PhoneNumber = verifiedPhone;
        user.PhoneNumberConfirmed = true;

        IdentityResult result;
        try
        {
            result = await _userManager.UpdateAsync(user).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ConfirmedPhoneUniqueViolation.Is(ex))
        {
            _logger.LogWarning(
                "Phone verification for actor {ActorId} lost the race for a number another account confirmed "
                + "first; refused by ux_aspnetusers_confirmed_phone (#5991)",
                actorId);
            return false;
        }

        if (!result.Succeeded)
        {
            _logger.LogWarning(
                "Phone verification for actor {ActorId} failed to persist: {Errors}",
                actorId, string.Join("; ", result.Errors.Select(e => e.Description)));
            return false;
        }

        return true;
    }
}
