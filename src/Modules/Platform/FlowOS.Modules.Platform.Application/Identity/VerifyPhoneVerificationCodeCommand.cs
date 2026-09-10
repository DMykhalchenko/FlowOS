// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

public sealed record VerifyPhoneVerificationCodeCommand(string PhoneNumber, string Code);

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
            .RedeemAsync(_repository, phone, PhoneOtpPurpose.PhoneOwnership, command.Code, _clock, cancellationToken)
            .ConfigureAwait(false);

        await _confirmation.ConfirmAsync(phone, cancellationToken).ConfigureAwait(false);

        return phone;
    }
}
