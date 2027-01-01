// SPDX-License-Identifier: Apache-2.0
using System.Collections.Frozen;

namespace FlowOS.Web.Integrations;

/// <summary>
/// Where nothing is sent to Meta and the link is not shown: the EEA, the United Kingdom, Switzerland, and a country the proxy does not name (DEC-456).
/// Read from the request, never stored.
/// The same test decides whether a «Новини» switch of a booking form starts on (DEC-457 item 6).
/// </summary>
internal static class AdCountry
{
    public const string HeaderName = "CF-IPCountry";

    // With their own codes: Åland (FI), French overseas departments and Saint Martin (FR), and the Crown dependencies and Gibraltar, where the UK's law or a copy of it applies.
    private static readonly FrozenSet<string> NotCounted = new[]
    {
        "AT", "BE", "BG", "HR", "CY", "CZ", "DK", "EE", "FI", "FR", "DE", "GR", "HU", "IE", "IT", "LV", "LT", "LU", "MT", "NL", "PL", "PT", "RO", "SK", "SI", "ES", "SE",
        "IS", "LI", "NO", "GB", "CH", "AX", "GF", "GP", "MQ", "RE", "YT", "MF", "GG", "JE", "IM", "GI",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static string? Read(HttpRequest? request) => request?.Headers[HeaderName].ToString();

    // «XX» is Cloudflare's word for an unknown country and «T1» for Tor.
    public static bool IsCounted(string? country) =>
        country?.Trim() is { Length: 2 } code && code.All(char.IsAsciiLetter) && !code.Equals("XX", StringComparison.OrdinalIgnoreCase) && !NotCounted.Contains(code);
}
