// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Modules.Integrations.Application.Zoom;

// Zoom's webhook authenticity, exactly as its webhook guide states it (read 2026-11-14): the signature is «v0=» + HMAC-SHA256 hex over «v0:{x-zm-request-timestamp}:{raw body}» with the app's Secret Token;
// the endpoint validation challenge is answered with HMAC-SHA256 hex of the plain token, also keyed with the Secret Token. Pure functions, no I/O.
public static class ZoomWebhookVerifier
{
    // A request whose timestamp is further from now than this is refused, so a captured delivery cannot be replayed later.
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);

    public static string Sign(string secretToken, string timestamp, string rawBody)
        => "v0=" + HmacHex(secretToken, $"v0:{timestamp}:{rawBody}");

    public static bool IsAuthentic(string secretToken, string? timestamp, string? signatureHeader, string rawBody, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(secretToken) || string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(signatureHeader))
            return false;
        if (!long.TryParse(timestamp, out var seconds))
            return false;

        var sent = DateTimeOffset.FromUnixTimeSeconds(seconds);
        if ((now - sent).Duration() > MaxClockSkew)
            return false;

        var expected = Encoding.UTF8.GetBytes(Sign(secretToken, timestamp, rawBody));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(signatureHeader));
    }

    public static string EncryptChallenge(string secretToken, string plainToken) => HmacHex(secretToken, plainToken);

    private static string HmacHex(string secret, string message)
        => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message))).ToLowerInvariant();
}
