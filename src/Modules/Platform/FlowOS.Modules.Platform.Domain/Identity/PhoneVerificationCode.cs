// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Identity;

// #5147 — DEC-117's reserve verification channel: a phone number the person TYPES is confirmed by
// proving receipt of a one-time SMS code, and only then does the typed value become the account key
// (AccountPhoneKey.TryCreate is called on the confirmed value, never on the typed one alone).
//
// WHY IPlatformGlobal, NOT IPlatformOwned. This code exists precisely BECAUSE no account may exist yet
// — the registration door sends one before FlowOSUser is created at all. An actor here would be a
// nullable-actor row waiting to be filled in, which is exactly the shape TelegramSignInCode's own
// comment gives for why IPlatformOwned did not fit it either (same problem, same answer). What this
// row is FOR is a phone number, not a person — Phone is the subject, not ActorId.
//
// WHY A CUSTOM ENTITY, NOT ASP.NET Identity's phone-change token. Every other one-time code in this
// codebase (TelegramLinkCode, TelegramBindingAdoptionCode, TelegramSignInCode) is a stored, CSPRNG,
// single-use, short-lived aggregate rather than a stateless signed token — chosen there because a
// stateless token cannot promise single-use without storage anyway. The same reasoning applies here,
// and gives one additional invariant those tokens do not need: a fixed attempt ceiling, because a
// 6-digit numeric code (1,000,000 possibilities) is brute-forceable across its lifetime without one —
// unlike a long CSPRNG link code, whose keyspace alone makes guessing infeasible.
public sealed class PhoneVerificationCode : IPlatformGlobal
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public const int MaxAttempts = PhoneOtpPolicy.DefaultMaxAttempts;
    private const int CodeLength = 6;

    public Guid Id { get; private set; }

    // The phone this code verifies — CANONICAL, so a caller can never send a code to one shape of a
    // number and accept a match against a differently-formatted one.
    public AccountPhoneKey Phone { get; private set; }

    // #5413 — which door this code was minted for. FindLatestAsync used to be keyed on Phone alone,
    // shared by every caller (sign-in/registration, forgot-password-phone, complete-phone-signup, and
    // the account-key-change confirm), so a code minted for one flow could be superseded — as "latest
    // for this phone" — by an unrelated code a DIFFERENT flow minted for the same number a moment
    // later. The legitimate code was then rejected as auth.phone_otp_incorrect and burned one of five
    // attempts. Purpose scopes the lookup to the flow that actually issued the code, so two flows can
    // hold live, independent codes for the same phone without one clobbering the other.
    public PhoneOtpPurpose Purpose { get; private set; }

    public string Code { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ConsumedAtUtc { get; private set; }
    public int AttemptCount { get; private set; }

    // #7496 — the ceiling is the PURPOSE's (PhoneOtpPolicy), so one code can lock after 3 wrong guesses while another
    // keeps 5. Derived, never stored: a row issued before this change keeps meaning what its purpose now says.
    public int MaxAttemptsAllowed => PhoneOtpPolicy.MaxAttemptsFor(Purpose);

    public int AttemptsLeft => Math.Max(0, MaxAttemptsAllowed - AttemptCount);

    // #7496 — whole seconds before the same number may be sent another code of this purpose; 0 when it may be sent now.
    public int SecondsUntilResend(DateTimeOffset now)
    {
        var wait = CreatedAtUtc.Add(PhoneOtpPolicy.ResendIntervalFor(Purpose)) - now;
        return wait > TimeSpan.Zero ? (int)Math.Ceiling(wait.TotalSeconds) : 0;
    }

    private PhoneVerificationCode() { }

    public static PhoneVerificationCode Issue(
        AccountPhoneKey phone, PhoneOtpPurpose purpose, string code, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return new PhoneVerificationCode
        {
            Id = Guid.NewGuid(),
            Phone = phone,
            Purpose = purpose,
            Code = code,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(Lifetime),
        };
    }

    // CSPRNG, numeric — the shape an SMS OTP is conventionally typed back on a phone keypad. Zero-padded
    // so every code is exactly CodeLength digits, including one that starts with '0'.
    public static string GenerateCode() =>
        RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, CodeLength)).ToString($"D{CodeLength}");

    public bool IsRedeemable(DateTimeOffset now) =>
        ConsumedAtUtc is null && now <= ExpiresAtUtc && AttemptCount < MaxAttemptsAllowed;

    // Refusal on reuse, expiry, and an exhausted attempt ceiling is the AGGREGATE's own invariant, not
    // caller discipline — a caller that forgets to check first must still get a refusal, not a false
    // accept. Every refusal except a wrong code STILL counts against nothing further (the code is
    // already unusable); a WRONG code counts against the ceiling, because that is the one case an
    // attacker controls the volume of.
    public void Verify(string candidateCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateCode);

        if (ConsumedAtUtc is not null)
            throw new InvalidOperationException("auth.phone_otp_already_used");

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("auth.phone_otp_expired");

        if (AttemptCount >= MaxAttemptsAllowed)
            throw new InvalidOperationException("auth.phone_otp_attempts_exceeded");

        AttemptCount++;

        if (!MatchesCode(candidateCode))
            throw PhoneOtpRefusedException.Incorrect(AttemptsLeft);

        ConsumedAtUtc = now;
    }

    // Fixed-time comparison — mirrors TelegramSignInCode.MatchesSession. A numeric OTP is a much smaller
    // keyspace than a session secret, so this closes a smaller gap, but the aggregate already compares a
    // credential and there is no reason for this one comparison to be the exception.
    private bool MatchesCode(string candidate) =>
        candidate.Length == Code.Length
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Code),
            Encoding.UTF8.GetBytes(candidate));
}
