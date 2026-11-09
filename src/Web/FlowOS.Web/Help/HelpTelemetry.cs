// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.Metrics;

namespace FlowOS.Web.Help;

/// <summary>The answer to «Чи допомогла стаття?» (board HelpArticle) as a counter by article — an anonymous reader leaves no record, only a number the owner can read to see which article fails people.</summary>
public static class HelpTelemetry
{
    public const string MeterName = "FlowOS.Help";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Votes = Meter.CreateCounter<long>("flowos_help_article_votes", description: "Answers to «Чи допомогла стаття?», by article and answer");

    public static void RecordVote(string slug, bool helpful) =>
        Votes.Add(1, new KeyValuePair<string, object?>("slug", slug), new KeyValuePair<string, object?>("helpful", helpful));
}
