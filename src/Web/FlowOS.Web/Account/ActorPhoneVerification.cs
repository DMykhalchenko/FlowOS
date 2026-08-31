// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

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

        // Assigned directly rather than through SetPhoneNumberAsync, which resets PhoneNumberConfirmed —
        // correct for a typed number, wrong for this one, and the two writes would race each other.
        user.PhoneNumber = verifiedPhone;
        user.PhoneNumberConfirmed = true;

        var result = await _userManager.UpdateAsync(user).ConfigureAwait(false);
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
