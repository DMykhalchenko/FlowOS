// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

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
    /// for this phone yet (registration) uses the returned key to mint one; a door with an existing
    /// account already had it flipped by <see cref="IAccountPhoneConfirmation"/> before this returns.
    public async Task<AccountPhoneKey> HandleAsync(
        VerifyPhoneVerificationCodeCommand command, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(command.PhoneNumber, out var phone))
            throw new InvalidOperationException("account.phone_key_invalid");

        var otp = await _repository.FindLatestAsync(phone, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("auth.phone_otp_not_found");

        // Verify throws SYNCHRONOUSLY on a wrong code, already-used, expired, or exhausted — and a
        // wrong guess must still count against the attempt ceiling, or the ceiling never engages
        // (caught in review, #5147/Zenbook: SaveChangesAsync used to sit only after this call, so the
        // AttemptCount increment Verify makes in memory was discarded the instant it threw — the ONE
        // case that reaches SaveChangesAsync was success, the one case the ceiling no longer matters
        // for). The finally runs on every path, including the guard throws that mutate nothing at all,
        // where it is a harmless no-op save.
        try
        {
            otp.Verify(command.Code, _clock.GetUtcNow());
        }
        finally
        {
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        await _confirmation.ConfirmAsync(phone, cancellationToken).ConfigureAwait(false);

        return phone;
    }
}
