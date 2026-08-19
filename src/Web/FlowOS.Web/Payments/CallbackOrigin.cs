// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

// #3967 — staging and prod publish web on 127.0.0.1:8080, reachable only through the cloudflared
// tunnel container (#3347), so Connection.RemoteIpAddress is the tunnel's own address on every
// request and says nothing about who pushed a provider callback. cloudflared supplies the real
// client address in CF-Connecting-IP. Both that header and the caller-supplied X-Forwarded-For are
// recorded here as EVIDENCE only — nothing authorises on them (the callback is authenticated by its
// signature, and the rate limiter deliberately ignores X-Forwarded-For, SecurityExtensions #3345).
//
// Every field resolves to Unknown instead of null or an empty string: an absent header must be READ
// as absent in the log rather than vanish from it, because a line with the field missing is
// indistinguishable from a line written before this existed — and #3386's whole thesis is that a
// silence must not pass for a clean result.
internal readonly record struct CallbackOrigin(string ConnectingIp, string ForwardedFor, string RemoteIp)
{
    internal const string Unknown = "unknown";

    // The callback is anonymous and carries no rate-limit policy (a 429 at a provider's retry would
    // cost a settlement), so anything read off it is caller-controlled and unbounded: a padded header
    // repeated to Kestrel's ~32KB budget would otherwise be copied verbatim into the console sink AND
    // the OTLP exporter on every request, once per POST, for free. The first value is taken and capped
    // at a length that still holds a real proxy chain — this is a fingerprint to compare against
    // LiqPay's published ranges, not a field anything parses.
    private const int MaxFieldLength = 96;

    internal static CallbackOrigin From(HttpRequest request) => new(
        HeaderOrUnknown(request, "CF-Connecting-IP"),
        HeaderOrUnknown(request, "X-Forwarded-For"),
        request.HttpContext.Connection.RemoteIpAddress?.ToString() is { Length: > 0 } remote
            ? Truncate(remote)
            : Unknown);

    // A header sent three times arrives as three values, and joining them yields one string that reads
    // exactly like a legitimate one-header proxy chain — so the count is reported instead of hidden.
    private static string HeaderOrUnknown(HttpRequest request, string name)
    {
        var values = request.Headers[name];
        if (values.Count == 0)
            return Unknown;

        var first = values[0];
        if (string.IsNullOrWhiteSpace(first))
            return Unknown;

        return values.Count == 1
            ? Truncate(first)
            : $"{Truncate(first)} (+{values.Count - 1} more {name} headers)";
    }

    private static string Truncate(string value) =>
        value.Length <= MaxFieldLength ? value : string.Concat(value.AsSpan(0, MaxFieldLength), "…[truncated]");
}
