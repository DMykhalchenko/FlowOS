// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Analytics;

/// <summary>
/// #11962 — the GA4 property the server sends conversions to through the Measurement Protocol. Both values are per stand: the
/// measurement id is public (it is in every page's tag), the API secret is a secret and lives only in the stand's secret store.
/// Without either the server sends nothing and the browser tag keeps counting as before.
/// </summary>
internal sealed class Ga4Options
{
    internal const string SectionName = "Analytics:Ga4";

    public string MeasurementId { get; set; } = string.Empty;

    public string ApiSecret { get; set; } = string.Empty;

    /// <summary>Overridable so a test can point it at a stub.</summary>
    public string Endpoint { get; set; } = "https://www.google-analytics.com/mp/collect";

    internal bool IsConfigured =>
        MeasurementId.StartsWith("G-", StringComparison.Ordinal) && MeasurementId.Length > 2 && !string.IsNullOrWhiteSpace(ApiSecret);
}
