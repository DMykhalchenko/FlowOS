// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Web.Account;

/// <summary>
/// #10061 — the check behind the verification stand's sign-in: a token that names ONE seeded account and
/// expires, signed with a secret that lives only in the staging environment and on the host that mints it.
/// No password is typed or stored anywhere; a leaked token opens one stand account for at most
/// <see cref="MaxLifetime"/>.
/// </summary>
internal static class VerificationStandSession
{
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromHours(1);
    public const int MinSecretLength = 32;

    // Only accounts a seed scenario made: the stand's own (@vstand) and the demo stand's (@demo). A real
    // person's address is refused here whatever the signature says, so a leaked secret reaches seed data and
    // nothing else.
    private static readonly string[] AllowedDomains = ["@vstand.flowos.ua", "@demo.flowos.ua"];

    public static bool IsStandAccount(string email) =>
        AllowedDomains.Any(d => email.EndsWith(d, StringComparison.OrdinalIgnoreCase));

    public static string Sign(string secret, string email, long expiresUnix)
    {
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(Payload(email, expiresUnix)));
        return Convert.ToHexStringLower(mac);
    }

    public static bool Verify(string secret, string email, long expiresUnix, string signature, DateTimeOffset now)
    {
        if (secret.Length < MinSecretLength || !IsStandAccount(email))
            return false;

        var expires = DateTimeOffset.FromUnixTimeSeconds(expiresUnix);
        if (expires <= now || expires > now + MaxLifetime)
            return false;

        var expected = Encoding.ASCII.GetBytes(Sign(secret, email, expiresUnix));
        var given = Encoding.ASCII.GetBytes(signature.ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    // The phone-code read is signed over a different payload ("phone:" prefix) so a token minted to sign in as
    // an account can never be replayed to read a code, nor the other way round.
    public static string SignPhone(string secret, string phone, long expiresUnix) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(PhonePayload(phone, expiresUnix))));

    public static bool VerifyPhone(string secret, string phone, long expiresUnix, string signature, DateTimeOffset now)
    {
        if (secret.Length < MinSecretLength || !FlowOS.Web.Seeding.SeedPhones.IsSynthetic(phone))
            return false;

        var expires = DateTimeOffset.FromUnixTimeSeconds(expiresUnix);
        if (expires <= now || expires > now + MaxLifetime)
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(SignPhone(secret, phone, expiresUnix)),
            Encoding.ASCII.GetBytes(signature.ToLowerInvariant()));
    }

    // FlowOS#11048 — the stand-state door (list and reset) is signed over its own payload, «action:subject|exp», so a token minted to sign in as an account or to read a phone code can never be
    // replayed to reset a state, nor the other way round: no payload of the other two starts with an action name and a colon the way this one does.
    public static string SignAction(string secret, string action, string subject, long expiresUnix) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(ActionPayload(action, subject, expiresUnix))));

    public static bool VerifyAction(string secret, string action, string subject, long expiresUnix, string signature, DateTimeOffset now)
    {
        if (secret.Length < MinSecretLength || string.IsNullOrWhiteSpace(signature))
            return false;

        var expires = DateTimeOffset.FromUnixTimeSeconds(expiresUnix);
        if (expires <= now || expires > now + MaxLifetime)
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(SignAction(secret, action, subject, expiresUnix)),
            Encoding.ASCII.GetBytes(signature.ToLowerInvariant()));
    }

    private static string ActionPayload(string action, string subject, long expiresUnix) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"action:{action}:{subject.Trim()}|{expiresUnix}");

    private static string PhonePayload(string phone, long expiresUnix) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"phone:{phone.Trim()}|{expiresUnix}");

    private static string Payload(string email, long expiresUnix) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{email.Trim().ToLowerInvariant()}|{expiresUnix}");
}
