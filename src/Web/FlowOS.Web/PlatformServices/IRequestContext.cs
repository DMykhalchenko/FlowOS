// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.PlatformServices;

/// <summary>
/// What a page may ask of the HTTP request it is being rendered for (net11 task 1.3, #11827). A page that is drawn for
/// a request — the static pass and the prerender — sees it; a page inside a connected circuit has none and sees
/// <see cref="HasRequest"/> false, exactly as the cascading <c>HttpContext</c> it replaces was null there. The shell
/// (MAUI) has no request at all and answers false; nothing a page does with it is required for the page to work.
/// </summary>
public interface IRequestContext
{
    /// <summary>True while the page is rendered for an HTTP request; false in a circuit and in the shell.</summary>
    bool HasRequest { get; }

    /// <summary>Cancelled when the client drops the request; <see cref="CancellationToken.None"/> without one.</summary>
    CancellationToken RequestAborted { get; }

    /// <summary>The request carries a signed-in person.</summary>
    bool IsAuthenticated { get; }

    /// <summary>The address the request came from (the proxy's own header first); null without a request.</summary>
    string? ClientIp { get; }

    string? GetCookie(string name);

    /// <summary>A cookie whose name starts with <paramref name="prefix"/> is present (a chunked cookie has several).</summary>
    bool HasCookieWithPrefix(string prefix);

    string? GetHeader(string name);

    string? GetQuery(string name);
}
