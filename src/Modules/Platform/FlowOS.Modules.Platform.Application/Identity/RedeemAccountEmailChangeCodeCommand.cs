// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

// #8379/DEC-378 — phase two of an e-mail change by an account with no password: the code that went by SMS to the account's own
// confirmed number. Redeems only; the address is written by the caller, which owns the Identity stamp and the sign-in cookie.
// Scoped to its own PhoneOtpPurpose so a sign-in or recovery code for the same number can neither redeem this nor be shadowed by it (#5413).
public sealed record RedeemAccountEmailChangeCodeCommand(string PhoneNumber, string Code);

public sealed class RedeemAccountEmailChangeCodeHandler
{
    private readonly IPhoneVerificationCodeRepository _repository;
    private readonly TimeProvider _clock;

    public RedeemAccountEmailChangeCodeHandler(IPhoneVerificationCodeRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(RedeemAccountEmailChangeCodeCommand command, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(command.PhoneNumber, out var phone))
            throw new InvalidOperationException("account.phone_key_invalid");

        await PhoneOtpRedemption
            .RedeemAsync(_repository, phone, PhoneOtpPurpose.AccountEmailChange, command.Code, _clock, cancellationToken)
            .ConfigureAwait(false);
    }
}
