// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

// #5408/DEC-126 — phase two of the authenticated account-key phone change. Deliberately its own
// command rather than reusing VerifyPhoneVerificationCodeCommand: that command is wired to
// IAccountPhoneConfirmation, which resolves the account BY THE PHONE ITSELF and would silently no-op
// for a number that isn't anyone's key yet (the exact case this flow exists for).
public sealed record ChangeAccountKeyPhoneConfirmCommand(Guid ActorId, string PhoneNumber, string Code);

public sealed class ChangeAccountKeyPhoneConfirmHandler
{
    private readonly IPhoneVerificationCodeRepository _repository;
    private readonly IAccountKeyPhoneChange _change;
    private readonly TimeProvider _clock;

    public ChangeAccountKeyPhoneConfirmHandler(
        IPhoneVerificationCodeRepository repository, IAccountKeyPhoneChange change, TimeProvider? clock = null)
    {
        _repository = repository;
        _change = change;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<AccountKeyPhoneChangeResult> HandleAsync(
        ChangeAccountKeyPhoneConfirmCommand command, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(command.PhoneNumber, out var phone))
            throw new InvalidOperationException("account.phone_key_invalid");

        // Throws the same auth.phone_otp_* codes VerifyPhoneVerificationCodeHandler does, including the
        // wrong-code-still-counts-against-the-ceiling behaviour — see PhoneOtpRedemption. Scoped to its
        // own PhoneOtpPurpose (#5413) so a code minted for this flow can never be shadowed by a newer
        // one an unrelated PhoneOwnership door (sign-in, forgot-password-phone) mints for the same
        // number in the meantime.
        await PhoneOtpRedemption
            .RedeemAsync(_repository, phone, PhoneOtpPurpose.AccountKeyPhoneChange, command.Code, _clock, cancellationToken)
            .ConfigureAwait(false);

        return await _change.ChangeAsync(command.ActorId, phone, cancellationToken).ConfigureAwait(false);
    }
}
