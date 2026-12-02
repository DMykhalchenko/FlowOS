// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Analytics;

/// <summary>One conversion waiting to be sent to GA4.</summary>
internal sealed record Ga4Conversion(Ga4Visitor Visitor, string Name, IReadOnlyDictionary<string, object> Parameters);
