// SPDX-License-Identifier: Apache-2.0
using System.Text;
using Serilog.Core;
using Serilog.Events;

namespace FlowOS.Web.Observability;

/// <summary>
/// Replaces every VALUE in a logged <c>QueryString</c> property, keeping the parameter names.
/// <para>
/// #7215 — ASP.NET Core's own <c>Request starting</c> / <c>Request finished</c> lines carry the full query
/// string, so wherever <c>Microsoft.AspNetCore</c> logs at Information (staging does) a credential sent as a
/// query parameter lands in the log in clear: the Messenger webhook verify token did, during Meta's
/// handshake. Values are dropped wholesale rather than by a list of secret names because the list is the
/// part that goes stale — Meta sends the same token as both <c>hub.verify_token</c> and
/// <c>hub_verify_token</c>, and an OAuth <c>code</c> or <c>state</c> is a credential under a name that says
/// nothing. It runs as an enricher, not a level override, so it holds whatever level an environment picks.
/// </para>
/// </summary>
internal sealed class QueryStringRedactionEnricher : ILogEventEnricher
{
    internal const string PropertyName = "QueryString";
    internal const string Mask = "***";

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (logEvent.Properties.TryGetValue(PropertyName, out var value)
            && value is ScalarValue { Value: string query }
            && query.Contains('='))
        {
            logEvent.AddOrUpdateProperty(new LogEventProperty(PropertyName, new ScalarValue(Redact(query))));
        }
    }

    internal static string Redact(string query)
    {
        var redacted = new StringBuilder(query.Length);
        var body = query.AsSpan();
        if (body.StartsWith("?"))
        {
            redacted.Append('?');
            body = body[1..];
        }

        var first = true;
        foreach (var range in body.Split('&'))
        {
            if (!first)
            {
                redacted.Append('&');
            }

            first = false;
            var pair = body[range];
            var separator = pair.IndexOf('=');
            if (separator < 0)
            {
                redacted.Append(pair);
                continue;
            }

            redacted.Append(pair[..separator]).Append('=').Append(Mask);
        }

        return redacted.ToString();
    }
}
