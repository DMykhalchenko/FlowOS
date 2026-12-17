// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Security;

/// <summary>
/// The brake's verdict on opening one bearer link (an invitation, a gift). A page is initialised twice and only the first
/// pass has the request, so the verdict is kept across the circuit start (#11604) — together with the link it was given
/// for, because kept state is not tied to the address the circuit is then opened on.
/// </summary>
public sealed record LinkVerdict(string Link, bool Refused)
{
    /// <summary>
    /// A request is always counted. Without one, the verdict kept for this same link stands; anything else is counted
    /// against the address the circuit was opened from.
    /// </summary>
    public static LinkVerdict Judge(LinkVerdict? kept, string link, FlowOS.Web.PlatformServices.IRequestContext request, string? circuitIp, Func<string, bool> tryAcquire)
    {
        if (!request.HasRequest && kept?.Link == link)
            return kept;

        var address = request.ClientIp ?? circuitIp ?? "unknown";
        return new LinkVerdict(link, !tryAcquire(address));
    }

    public static LinkVerdict Judge(LinkVerdict? kept, string link, HttpContext? http, string? circuitIp, Func<string, bool> tryAcquire)
    {
        if (http is null && kept?.Link == link)
            return kept;

        var address = http is null ? circuitIp ?? "unknown" : SecurityExtensions.ResolveClientIp(http);
        return new LinkVerdict(link, !tryAcquire(address));
    }
}
