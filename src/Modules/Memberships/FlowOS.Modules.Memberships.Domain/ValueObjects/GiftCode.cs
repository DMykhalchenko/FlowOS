// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;

namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

/// <summary>
/// The code of a gift (D52-X39): what the recipient's link carries, and the only thing that opens a gift — so it must not be guessable. Sixteen random bytes, written URL-safe (base64url, no padding):
/// 22 characters, 128 bits, case-sensitive. It is global — `/gift/{Code}` looks in every seller's gifts (D52-X39a) — and never derived from an id, a plan, a name or a time.
/// </summary>
public readonly record struct GiftCode
{
    public const int Length = 22;

    private const int RandomBytes = 16;

    private GiftCode(string value) => Value = value;

    public string Value { get; }

    public static GiftCode New() => new(Convert.ToBase64String(RandomNumberGenerator.GetBytes(RandomBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_'));

    /// <summary>The same rule without the exception, for a code that arrives in an address or is read from a row — a malformed one is simply not a code.</summary>
    public static bool TryParse(string? raw, out GiftCode code)
    {
        var text = raw?.Trim();
        if (text is { Length: Length } && text.All(IsUrlSafe))
        {
            code = new GiftCode(text);
            return true;
        }

        code = default;
        return false;
    }

    public static GiftCode Parse(string? raw) =>
        TryParse(raw, out var code) ? code : throw new InvalidOperationException("gift.code_invalid");

    public override string ToString() => Value ?? string.Empty;

    private static bool IsUrlSafe(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_';
}
