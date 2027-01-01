// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Serilog.Core;
using Serilog.Events;

namespace FlowOS.Web.Observability;

/// <summary>
/// Masks the credential a PATH carries, in every logged property: <c>/gift/{Code}</c> (#11551) activates a gift for whoever holds it, <c>/m/{Code}</c> (#13667) joins a shared membership, <c>/invite/{Token}</c> (#14077) ties the person to a teacher or a space, <c>/b/{Token}</c> (#11605) is the guest's personal booking link that cancels the booking
/// (and <c>/b/return/{key}</c> its one-time return key), and ASP.NET Core puts the path on its request lines
/// (<c>Path</c>) and, through the request scope, on every line written while the request runs (<c>RequestPath</c>) — whatever the level. The same shape URL-encoded inside another address
/// (<c>returnUrl=%2Fgift%2F…</c>) is masked too. <see cref="QueryStringRedactionEnricher"/> is its sibling for query values.
/// Only scalar properties are read: a path held inside a structured, sequence or dictionary value is not walked, and neither is an exception's message.
/// </summary>
internal sealed partial class SecretPathRedactionEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        List<LogEventProperty>? masked = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            if (value is ScalarValue { Value: { } raw } && raw.ToString() is { } text && Redact(text) is var redacted && !ReferenceEquals(redacted, text))
                (masked ??= []).Add(new LogEventProperty(name, new ScalarValue(redacted)));
        }

        if (masked is null)
            return;

        foreach (var property in masked)
            logEvent.AddOrUpdateProperty(property);
    }

    /// <summary>The same instance when there is nothing to mask.</summary>
    internal static string Redact(string text)
        => MayCarrySecret(text) ? SecretSegmentInAddress().Replace(text, "$1" + QueryStringRedactionEnricher.Mask) : text;

    private static bool MayCarrySecret(string text)
        => text.Contains("gift", StringComparison.OrdinalIgnoreCase)
            || text.Contains("invite", StringComparison.OrdinalIgnoreCase)
            || text.Contains("/m/", StringComparison.OrdinalIgnoreCase)
            || text.Contains("%2Fm%2F", StringComparison.OrdinalIgnoreCase)
            || text.Contains("%252Fm%252F", StringComparison.OrdinalIgnoreCase)
            || text.Contains("/b/", StringComparison.OrdinalIgnoreCase)
            || text.Contains("%2Fb%2F", StringComparison.OrdinalIgnoreCase)
            || text.Contains("%252Fb%252F", StringComparison.OrdinalIgnoreCase);

    // The segment after «gift», «invite», «m» or «b» (after «b/return» for the one-time return key), the slashes written plainly or percent-encoded (once, or twice inside a nested address).
    [GeneratedRegex(@"((?:/|%2F|%252F)(?:gift|invite|m|b(?:(?:/|%2F|%252F)return)?)(?:/|%2F|%252F))[A-Za-z0-9_\-]+", RegexOptions.IgnoreCase)]
    private static partial Regex SecretSegmentInAddress();
}
