// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Http;

namespace FlowOS.Web.Booking;

/// <summary>
/// #7269 — what the request that landed a visitor on the public booking page's sign-in state looked like,
/// as booleans and tokens from a fixed set only: never a cookie value, an identifier or a query value.
/// </summary>
/// <remarks>
/// Written so the next "I was signed in and it asked for my phone" report is measurable. The page decides
/// <c>SignInRequired</c> from the circuit's authentication state, which says <em>that</em> nobody is signed
/// in but not <em>why</em>: no cookie at all (session ended, another browser context, an in-app browser)
/// and a cookie the server rejected are different causes with different fixes, and the server log carried
/// neither. Read only on the prerender pass — an interactive circuit has no <see cref="HttpContext"/>. It is
/// logged only for a visitor the cookie handler left anonymous, so a present cookie here is one the server
/// refused (expired, wrong stamp), not a healthy session.
/// </remarks>
internal readonly record struct SignInRequiredRequestShape(
    bool IdentityCookiePresent, bool HasFosRef, string FetchSite, string FetchDest)
{
    // Identity's application cookie is ".AspNetCore.Identity.Application", chunked as "...ApplicationC1"…
    private const string IdentityCookiePrefix = ".AspNetCore.Identity.Application";
    private const string FosRefQueryKey = "fos_ref";
    private const string Absent = "absent";
    private const string Other = "other";

    private static readonly HashSet<string> FetchSites = ["same-origin", "same-site", "cross-site", "none"];
    private static readonly HashSet<string> FetchDests = ["document", "iframe", "frame", "empty", "embed", "object"];

    public static SignInRequiredRequestShape From(FlowOS.Web.PlatformServices.IRequestContext request) =>
        new(
            request.HasCookieWithPrefix(IdentityCookiePrefix),
            request.GetQuery(FosRefQueryKey) is not null,
            Token(request.GetHeader("Sec-Fetch-Site"), FetchSites),
            Token(request.GetHeader("Sec-Fetch-Dest"), FetchDests));

    private static string Token(string? value, HashSet<string> known) =>
        string.IsNullOrWhiteSpace(value) ? Absent : known.Contains(value) ? value : Other;

    public static SignInRequiredRequestShape From(HttpRequest request)
    {
        var cookiePresent = request.Cookies.Keys.Any(
            name => name.StartsWith(IdentityCookiePrefix, StringComparison.Ordinal));

        return new SignInRequiredRequestShape(
            cookiePresent,
            request.Query.ContainsKey(FosRefQueryKey),
            Token(request, "Sec-Fetch-Site", FetchSites),
            Token(request, "Sec-Fetch-Dest", FetchDests));
    }

    // The header is client-controlled and this value is logged for every anonymous hit, so anything outside
    // the spec's vocabulary collapses to one token rather than reaching the log verbatim.
    private static string Token(HttpRequest request, string name, HashSet<string> known)
    {
        if (!request.Headers.TryGetValue(name, out var value) || value.Count == 0 || string.IsNullOrWhiteSpace(value[0]))
            return Absent;

        return known.Contains(value[0]!) ? value[0]! : Other;
    }
}
