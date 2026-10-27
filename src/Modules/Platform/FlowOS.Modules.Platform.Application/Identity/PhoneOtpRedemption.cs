// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

// #5147/Zenbook, extracted for #5408 — every caller that redeems a PhoneVerificationCode needs the
// SAME "find latest, verify, always save (even on a throw)" sequence. The finally-save is not
// incidental: PhoneVerificationCode.Verify bumps AttemptCount in memory BEFORE it throws on a wrong
// code, and a caller that only saves on the success path silently discards that bump — the ceiling
// then never engages. Shared here so a second caller (#5408's account-key-phone-change confirm step)
// cannot reintroduce that already-fixed bug by hand-rolling its own copy.
internal static class PhoneOtpRedemption
{
    public static Task RedeemAsync(
        IPhoneVerificationCodeRepository repository,
        AccountPhoneKey phone,
        PhoneOtpPurpose purpose,
        string code,
        TimeProvider clock,
        CancellationToken cancellationToken)
        // #8829 — find, verify and save are ONE attempt: a save refused for a concurrent writer reruns all three from a fresh read,
        // so a guess is only reported once its count is committed.
        => PhoneOtpConflict.RunAsync(async () =>
        {
            var otp = await repository.FindLatestAsync(phone, purpose, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("auth.phone_otp_not_found");

            try
            {
                otp.Verify(code, clock.GetUtcNow());
            }
            finally
            {
                await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        });
}
