// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Concurrency;

namespace FlowOS.Modules.Platform.Application.Identity;

// #8829 / ADR-0029 — what IPhoneVerificationCodeRepository.SaveChangesAsync throws (as an InvalidOperationException message, the
// domain's own error idiom) when another request saved the same code first. Redemption runs again from a fresh read, so the attempt
// ceiling counts every guess that is evaluated instead of the last write of a burst.
public static class PhoneOtpConflict
{
    public const string Code = "auth.phone_otp_conflict";

    internal static Task RunAsync(Func<Task> attempt)
        => OptimisticConflict.RunAsync(Code, async () =>
        {
            await attempt().ConfigureAwait(false);
            return true;
        });
}
