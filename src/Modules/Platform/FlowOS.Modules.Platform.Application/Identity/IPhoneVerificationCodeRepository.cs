// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

public interface IPhoneVerificationCodeRepository
{
    Task AddAsync(PhoneVerificationCode code, CancellationToken cancellationToken);

    /// The most recently issued code for this phone AND purpose, whatever its state — consumed,
    /// expired, or exhausted included. <see cref="PhoneVerificationCode.Verify"/> is what decides
    /// whether it is usable; a resend simply issues a new row, so "latest" is always the one a fresh
    /// guess must be checked against. Scoped by purpose (#5413) so a code minted for one flow (e.g.
    /// account-key-change) is never shadowed, as "latest for this phone", by an unrelated code a
    /// different flow (e.g. sign-in) mints for the same number afterward.
    Task<PhoneVerificationCode?> FindLatestAsync(
        AccountPhoneKey phone, PhoneOtpPurpose purpose, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
