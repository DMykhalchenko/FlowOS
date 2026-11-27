// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using OpenTelemetry;

namespace FlowOS.Web.Observability;

/// <summary>The trace half of <see cref="SecretPathRedactionEnricher"/>: a request span carries the path as an attribute, so it is masked before any exporter sees the span. Only the five address attributes below are masked.</summary>
internal sealed class SecretPathActivityProcessor : BaseProcessor<Activity>
{
    private static readonly string[] AddressTags = ["url.path", "url.query", "url.full", "http.target", "http.url"];

    public override void OnEnd(Activity data)
    {
        foreach (var tag in AddressTags)
        {
            if (data.GetTagItem(tag) is string text && SecretPathRedactionEnricher.Redact(text) is var redacted && !ReferenceEquals(redacted, text))
                data.SetTag(tag, redacted);
        }
    }
}
