// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Identity;

public enum PhoneClaimStanding
{
    Valid,
    Expired,
    Used,
    Invalid,
}

// DEC-365 (#7378) — a number somebody proved by SMS that an email-keyed account holds is claimed by a letter to that account's email. This is the
// pending claim: which number, a one-time nonce, when it was issued, and whether it has been answered. The platform owns it (it lives on the account,
// one at a time — a newer letter replaces the older), which is what lets a link that fails say WHY: expired, already used, or simply not this one (D32-K9).
// The nonce is what the letter's links carry; it is compared in constant time and never logged.
public sealed class PhoneClaim
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private const string Version = "v1";
    private const char Separator = '|';
    private const int NonceBytes = 32;

    public AccountPhoneKey Phone { get; }
    public string Nonce { get; }
    public DateTimeOffset IssuedAtUtc { get; }
    public bool IsUsed { get; }

    private PhoneClaim(AccountPhoneKey phone, string nonce, DateTimeOffset issuedAtUtc, bool isUsed)
    {
        Phone = phone;
        Nonce = nonce;
        IssuedAtUtc = issuedAtUtc;
        IsUsed = isUsed;
    }

    public DateTimeOffset ExpiresAtUtc => IssuedAtUtc + Lifetime;

    public static PhoneClaim Issue(AccountPhoneKey phone, DateTimeOffset nowUtc) =>
        new(phone, Base64Url(RandomNumberGenerator.GetBytes(NonceBytes)), nowUtc, isUsed: false);

    // The answer is recorded rather than the claim deleted: a link opened again says «already used», and only a link that was never this one (or was
    // replaced) says «not valid».
    public PhoneClaim MarkUsed() => new(Phone, Nonce, IssuedAtUtc, isUsed: true);

    public PhoneClaimStanding StandingOf(string? presentedNonce, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrEmpty(presentedNonce) || !NonceMatches(presentedNonce))
            return PhoneClaimStanding.Invalid;

        if (IsUsed)
            return PhoneClaimStanding.Used;

        return nowUtc > ExpiresAtUtc ? PhoneClaimStanding.Expired : PhoneClaimStanding.Valid;
    }

    public string Serialize() =>
        string.Join(
            Separator, Version, IsUsed ? "used" : "pending", Nonce,
            IssuedAtUtc.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), Phone.Value);

    public static bool TryParse(string? stored, out PhoneClaim claim)
    {
        claim = null!;
        var parts = stored?.Split(Separator);
        if (parts is not [Version, var state, var nonce, var issued, var phone]
            || state is not ("pending" or "used")
            || nonce.Length == 0
            || !long.TryParse(issued, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || !AccountPhoneKey.TryCreate(phone, out var key))
            return false;

        claim = new PhoneClaim(key, nonce, DateTimeOffset.FromUnixTimeSeconds(seconds), state == "used");
        return true;
    }

    private bool NonceMatches(string presented) =>
        CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(presented), System.Text.Encoding.UTF8.GetBytes(Nonce));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
