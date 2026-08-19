// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using System.Web;

namespace FlowOS.Modules.Telegram.Application.MiniApp;

public static class TelegramInitDataValidator
{
    private static readonly TimeSpan AuthDateExpiry = TimeSpan.FromSeconds(300);
    private static readonly byte[] WebAppDataLabel = "WebAppData"u8.ToArray();

    public static TelegramInitDataValidationResult Validate(string initData, string botToken)
    {
        var pairs = ParsePairs(initData);

        if (!pairs.TryGetValue("hash", out var receivedHash))
            return Invalid;

        if (!pairs.TryGetValue("auth_date", out var authDateStr)
            || !long.TryParse(authDateStr, out var authDateUnix))
            return Invalid;

        var authDate = DateTimeOffset.FromUnixTimeSeconds(authDateUnix);
        if (DateTimeOffset.UtcNow - authDate > AuthDateExpiry)
            return Invalid;

        var dataCheckString = string.Join("\n",
            pairs
                .Where(p => p.Key != "hash")
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => $"{p.Key}={p.Value}"));

        var secretKey = HMACSHA256.HashData(WebAppDataLabel, Encoding.UTF8.GetBytes(botToken));
        var expectedHash = Convert.ToHexStringLower(HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString)));

        var receivedBytes = Encoding.UTF8.GetBytes(receivedHash);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedHash);
        if (!CryptographicOperations.FixedTimeEquals(receivedBytes, expectedBytes))
            return Invalid;

        if (!pairs.TryGetValue("user", out var userJson))
            return Invalid;

        var user = ParseUser(userJson);
        return user is null ? Invalid : new TelegramInitDataValidationResult(true, user);
    }

    private static Dictionary<string, string> ParsePairs(string initData)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in initData.Split('&'))
        {
            var idx = part.IndexOf('=');
            if (idx <= 0) continue;
            var key = HttpUtility.UrlDecode(part[..idx]);
            var value = HttpUtility.UrlDecode(part[(idx + 1)..]);
            result[key] = value;
        }
        return result;
    }

    private static TelegramUserInfo? ParseUser(string userJson)
    {
        try
        {
            var doc = System.Text.Json.JsonDocument.Parse(userJson);
            var root = doc.RootElement;

            if (!root.TryGetProperty("id", out var idProp) || !idProp.TryGetInt64(out var id))
                return null;

            var firstName = root.TryGetProperty("first_name", out var fn) ? fn.GetString() : null;
            var languageCode = root.TryGetProperty("language_code", out var lc) ? lc.GetString() : null;

            return new TelegramUserInfo(id, firstName, languageCode);
        }
        catch
        {
            return null;
        }
    }

    private static readonly TelegramInitDataValidationResult Invalid = new(false, null);
}
