// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

public interface IPhoneVerificationCodeRepository
{
    Task AddAsync(PhoneVerificationCode code, CancellationToken cancellationToken);

    /// The most recently issued code for this phone, whatever its state — consumed, expired, or
    /// exhausted included. <see cref="PhoneVerificationCode.Verify"/> is what decides whether it is
    /// usable; a resend simply issues a new row, so "latest" is always the one a fresh guess must be
    /// checked against.
    Task<PhoneVerificationCode?> FindLatestAsync(AccountPhoneKey phone, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
