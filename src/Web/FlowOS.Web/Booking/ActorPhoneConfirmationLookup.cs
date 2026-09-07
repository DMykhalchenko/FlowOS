// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;

namespace FlowOS.Web.Booking;

/// #4788 — answers "must this booking be refused for an unverified phone", read fresh via UserManager
/// for the same reason as <see cref="ActorEmailConfirmationLookup"/>: the auth cookie is not reissued
/// when a phone is verified in another tab, so a claim baked in at sign-in would read stale.
///
/// <para><b>The gate ships OFF</b> (<c>Registration:RequireVerifiedPhoneForBooking</c>, default
/// <c>false</c>). Verifying a phone costs nothing only through a STUDIO's Telegram bot — every bot and
/// binding in this product is tenant-owned, so there is no platform-wide bot a person could use at
/// registration — and a studio that has not configured one leaves its clients no way to satisfy the rule.
/// Enforcing it by default would refuse those people a booking with no door to walk through, on a live
/// product. The rule itself is real and tested; this switch decides when it starts applying, and it is one
/// setting rather than a code change so the owner can flip it per stand.</para>
public sealed class ActorPhoneConfirmationLookup
{
    private readonly UserManager<FlowOSUser> _userManager;
    private readonly bool _gateEnabled;

    public ActorPhoneConfirmationLookup(UserManager<FlowOSUser> userManager, IConfiguration configuration)
    {
        _userManager = userManager;
        _gateEnabled = configuration.GetValue("Registration:RequireVerifiedPhoneForBooking", false);
    }

    /// <summary>True only when the gate is switched on AND this account's phone is unverified — the exact
    /// flag <c>Booking.Create</c>/<c>WaitlistEntry.Join</c> refuse on. False whenever the gate is off, so
    /// a caller needs no second condition of its own to remember.</summary>
    public async Task<bool> IsUnverifiedAndGatedAsync(Guid actorId, CancellationToken cancellationToken)
    {
        if (!_gateEnabled)
            return false;

        var user = await _userManager.FindByIdAsync(actorId.ToString()).ConfigureAwait(false);

        // A missing account can never book, and is refused exactly as an unverified one is — the same
        // reading ActorEmailConfirmationLookup takes.
        return !(user?.PhoneNumberConfirmed ?? false);
    }

    /// <summary>True when this account's phone number is verified. Plainly that and nothing else: it does
    /// NOT consult the gate switch, which is what makes it a different question from
    /// <see cref="IsUnverifiedAndGatedAsync"/>.</summary>
    /// <remarks>
    /// #5317 — the two methods read the same column and answer different questions, so folding them into
    /// one would be a bug rather than a tidy-up. <c>IsUnverifiedAndGatedAsync</c> answers "must I refuse
    /// this booking for the phone", and returns false whenever the host has left the phone gate off —
    /// which is the default, and which makes it indistinguishable from a verified number. The email gate's
    /// escape needs the opposite reading: it must know the number is genuinely PROVEN before it lets a
    /// booking past an unconfirmed email, and a switched-off gate proves nothing about anybody.
    /// </remarks>
    public async Task<bool> HasVerifiedPhoneAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(actorId.ToString()).ConfigureAwait(false);
        return user?.PhoneNumberConfirmed ?? false;
    }
}
