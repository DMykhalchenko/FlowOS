// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// #7496/DEC-282 items 3–4 — what a purpose allows: how many wrong guesses a code survives and how soon the
// same number may be sent another. Parameters of the PURPOSE, not of every door: the unauthenticated booking
// form shows the visitor «ще N спроби» and a resend counter, so its ceiling is 3 and its resend interval 60 s;
// sign-in, registration, recovery and the account-key change keep 5 and no server-side interval (DEC-290 makes the
// sign-in attempts its own parameter later, #7525).
public static class PhoneOtpPolicy
{
    public const int DefaultMaxAttempts = 5;
    public const int UnauthenticatedBookingMaxAttempts = 3;

    public static readonly TimeSpan UnauthenticatedBookingResendInterval = TimeSpan.FromSeconds(60);

    public static int MaxAttemptsFor(PhoneOtpPurpose purpose) => purpose switch
    {
        PhoneOtpPurpose.UnauthenticatedBooking => UnauthenticatedBookingMaxAttempts,
        _ => DefaultMaxAttempts,
    };

    public static TimeSpan ResendIntervalFor(PhoneOtpPurpose purpose) => purpose switch
    {
        PhoneOtpPurpose.UnauthenticatedBooking => UnauthenticatedBookingResendInterval,
        _ => TimeSpan.Zero,
    };
}
