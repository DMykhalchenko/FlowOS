// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FlowOS.Web.Account;

/// <summary>
/// #3855 — Meta's <c>signed_request</c>: <c>&lt;base64url signature&gt;.&lt;base64url JSON payload&gt;</c>,
/// signed with the app secret.
///
/// This is the whole security boundary of the data-deletion callback. The payload names a user id and the
/// endpoint deletes that user's account, so an endpoint that trusts the payload without checking the
/// signature is a remote account-deletion vulnerability — anyone who can guess a Facebook user id could
/// erase the matching FlowOS account. Verification is therefore mandatory and fails CLOSED: an absent app
/// secret, a malformed request, or an unexpected algorithm all return null, never a payload.
/// </summary>
internal static class MetaSignedRequest
{
    internal sealed record Payload(string UserId);

    /// <summary>
    /// Returns the payload only when the signature verifies against <paramref name="appSecret"/>.
    /// Null means "do not act on this" — the caller must never distinguish the reasons to a client, or
    /// the endpoint becomes an oracle for which app secret or user id is right.
    /// </summary>
    public static Payload? Verify(string? signedRequest, string? appSecret)
    {
        // An unconfigured secret cannot verify anything. Returning null here — rather than skipping the
        // check — is the difference between "we cannot serve this" and "everyone is authorised" (#3842's
        // lesson: an unconfigured provider must be an honest refusal, never an accident).
        if (string.IsNullOrWhiteSpace(signedRequest) || string.IsNullOrWhiteSpace(appSecret))
            return null;

        var parts = signedRequest.Split('.');
        if (parts.Length != 2)
            return null;

        if (!TryDecodeBase64Url(parts[0], out var signature) || !TryDecodeBase64Url(parts[1], out var payloadBytes))
            return null;

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(appSecret));
        // The signature covers the RAW base64url payload string, not the decoded JSON — re-encoding the
        // parsed object would change the bytes and never match.
        var expected = hmac.ComputeHash(Encoding.ASCII.GetBytes(parts[1]));

        // Fixed-time compare: a byte-by-byte early exit leaks the signature one byte at a time.
        if (!CryptographicOperations.FixedTimeEquals(expected, signature))
            return null;

        try
        {
            using var document = JsonDocument.Parse(payloadBytes);
            var root = document.RootElement;

            // Meta states the algorithm in the payload. Anything else is not something we verified.
            if (!root.TryGetProperty("algorithm", out var algorithm)
                || !string.Equals(algorithm.GetString(), "HMAC-SHA256", StringComparison.OrdinalIgnoreCase))
                return null;

            if (!root.TryGetProperty("user_id", out var userId))
                return null;

            var value = userId.GetString();
            return string.IsNullOrWhiteSpace(value) ? null : new Payload(value);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryDecodeBase64Url(string value, out byte[] bytes)
    {
        bytes = [];

        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            0 => string.Empty,
            // A length of 4n+1 is not valid base64 at any padding.
            _ => null,
        };

        if (padded.Length % 4 != 0)
            return false;

        var buffer = new byte[padded.Length];
        if (!Convert.TryFromBase64String(padded, buffer, out var written))
            return false;

        bytes = buffer[..written];
        return true;
    }
}
