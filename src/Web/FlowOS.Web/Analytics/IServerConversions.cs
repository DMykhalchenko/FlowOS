// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Analytics;

/// <summary>
/// #11962 — counts a conversion from the server for a visitor who consented, so a closed tab, an ad blocker or a bank redirect no
/// longer loses it. The request only queues it on the shared deferred-work queue (the redirect never waits for Google); <see cref="Ga4ConversionSender"/> sends it.
/// </summary>
internal interface IServerConversions
{
    /// <summary>
    /// True when the conversion was queued: the caller then leaves the browser marker off, so the same conversion is never counted
    /// twice. False (not configured, no consent, no `_ga`): the caller keeps the browser marker, as before this existed.
    /// </summary>
    bool TryCount(HttpContext http, string name, IReadOnlyDictionary<string, string>? parameters = null);
}
