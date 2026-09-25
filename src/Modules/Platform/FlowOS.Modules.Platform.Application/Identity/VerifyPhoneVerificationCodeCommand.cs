// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

// #6214 — Purpose trails and defaults to PhoneOwnership, the shape every existing caller (the sign-in
// door, forgot-password-phone, OAuth complete-phone-signup) already relies on: none of them resolve a
// purpose today, and a default keeps that behaviour exactly rather than silently changing which OTP row
// each of them redeems.
public sealed record VerifyPhoneVerificationCodeCommand(
    string PhoneNumber, string Code, PhoneOtpPurpose Purpose = PhoneOtpPurpose.PhoneOwnership);

public sealed class VerifyPhoneVerificationCodeHandler
{
    private readonly IPhoneVerificationCodeRepository _repository;
    private readonly IAccountPhoneConfirmation _confirmation;
    private readonly TimeProvider _clock;

    public VerifyPhoneVerificationCodeHandler(
        IPhoneVerificationCodeRepository repository,
        IAccountPhoneConfirmation confirmation,
        TimeProvider? clock = null)
    {
        _repository = repository;
        _confirmation = confirmation;
        _clock = clock ?? TimeProvider.System;
    }

    /// Returns the confirmed <see cref="AccountPhoneKey"/> — the value the code was ACTUALLY sent to and
    /// verified against, never re-derived from a possibly-changed caller input. A door with no account
    /// for this phone yet (registration) uses the returned key to mint one; a door with an existing,
    /// unconflicted account already had it flipped by <see cref="IAccountPhoneConfirmation"/> before this
    /// returns — but not when another account has already confirmed the same number (#5557), in which
    /// case the flip was refused and the caller's own conflict check is what actually decides the door.
    public async Task<AccountPhoneKey> HandleAsync(
        VerifyPhoneVerificationCodeCommand command, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(command.PhoneNumber, out var phone))
            throw new InvalidOperationException("account.phone_key_invalid");

        await PhoneOtpRedemption
            .RedeemAsync(_repository, phone, command.Purpose, command.Code, _clock, cancellationToken)
            .ConfigureAwait(false);

        // #6214 — harmless, not merely tolerated, for a purpose with no account behind it yet: ConfirmAsync
        // (AccountPhoneConfirmationService) looks up the phone via FindByNameAsync and returns false with no
        // write when nothing is found, which is the common case for UnauthenticatedBooking's still-unlinked
        // visitor. A RETURNING visitor whose number already keys an account gets that account's
        // PhoneNumberConfirmed flipped exactly as any other purpose would — the code just proved the same
        // fact regardless of which door asked for it.
        await _confirmation.ConfirmAsync(phone, cancellationToken).ConfigureAwait(false);

        return phone;
    }
}
