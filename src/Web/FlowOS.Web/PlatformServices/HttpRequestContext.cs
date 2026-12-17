// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Http;

namespace FlowOS.Web.PlatformServices;

/// <summary>
/// The web implementation of <see cref="IRequestContext"/> and <see cref="IClientStorage"/>. One scoped instance per DI
/// scope: <c>App.razor</c>, which is rendered only for a request, attaches that request to the scope the request owns,
/// and a circuit gets a scope of its own that nothing attaches to — so a page asks the same question in both and gets
/// the answers the cascading <c>HttpContext</c> gave it, without reaching for <c>IHttpContextAccessor</c> inside a circuit.
/// </summary>
internal sealed class HttpRequestContext : IRequestContext, IClientStorage
{
    private HttpContext? _http;

    public static HttpRequestContext For(HttpContext http)
    {
        var context = new HttpRequestContext();
        context.Attach(http);
        return context;
    }

    public bool HasRequest => _http is not null;

    public CancellationToken RequestAborted => _http?.RequestAborted ?? CancellationToken.None;

    public bool IsAuthenticated => _http?.User.Identity?.IsAuthenticated == true;

    public void Attach(HttpContext http) => _http = http;

    public string? ClientIp => _http is null ? null : Security.SecurityExtensions.ResolveClientIp(_http);

    public bool HasCookieWithPrefix(string prefix) =>
        _http is not null && _http.Request.Cookies.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));

    public string? GetCookie(string name) => _http?.Request.Cookies[name];

    public string? GetHeader(string name) => _http is { } http && http.Request.Headers.TryGetValue(name, out var values) ? values.ToString() : null;

    public string? GetQuery(string name) => _http is { } http && http.Request.Query.TryGetValue(name, out var values) ? values.ToString() : null;

    public bool TrySet(string name, string value, ClientCookieOptions options)
    {
        if (_http is not { Response.HasStarted: false } http)
            return false;

        http.Response.Cookies.Append(name, value, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = options.Lax ? SameSiteMode.Lax : SameSiteMode.Strict,
            IsEssential = true,
            MaxAge = options.MaxAge,
            Path = options.Path,
        });
        return true;
    }

    public bool TryRemove(string name, string path)
    {
        if (_http is not { Response.HasStarted: false } http)
            return false;

        http.Response.Cookies.Delete(name, new CookieOptions { Path = path });
        return true;
    }
}
