// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// #7496 — a refusal of the code of a phone that carries what the caller shows the person: attempts left after a
// wrong code (0 once the code is locked), or the seconds until a resend is allowed. Still an
// InvalidOperationException whose Message is the dot-namespaced key, so every caller that maps the key keeps working.
public sealed class PhoneOtpRefusedException : InvalidOperationException
{
    public const string IncorrectKey = "auth.phone_otp_incorrect";
    public const string ResendTooSoonKey = "auth.phone_otp_resend_too_soon";

    private PhoneOtpRefusedException(string key, int? attemptsLeft, int? retryAfterSeconds)
        : base(key)
    {
        AttemptsLeft = attemptsLeft;
        RetryAfterSeconds = retryAfterSeconds;
    }

    // The three standard constructors exist because the BCL exception convention (RCS1194) requires them; reached only by
    // an accident, so they carry the key of a wrong code and no numbers rather than inventing any.
    public PhoneOtpRefusedException()
        : base(IncorrectKey)
    {
    }

    public PhoneOtpRefusedException(string? message)
        : base(message)
    {
    }

    public PhoneOtpRefusedException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    public int? AttemptsLeft { get; }

    public int? RetryAfterSeconds { get; }

    public static PhoneOtpRefusedException Incorrect(int attemptsLeft) => new(IncorrectKey, attemptsLeft, null);

    public static PhoneOtpRefusedException ResendTooSoon(int retryAfterSeconds) => new(ResendTooSoonKey, null, retryAfterSeconds);
}
