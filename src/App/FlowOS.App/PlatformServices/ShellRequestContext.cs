// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.PlatformServices;

namespace FlowOS.App.PlatformServices;

// The shell has no HTTP request: a page that asks IRequestContext sees HasRequest false, as it does inside a circuit on the web, and nothing it does with the
// answers is required for the page to work. The one thing the shell does keep is the cookie jar, so a value a page writes through IClientStorage reads back
// through GetCookie. Who is signed in is the ExternalAuthStateProvider's answer, not this one's.
public sealed class ShellRequestContext(ShellCookieJar jar) : IRequestContext, IClientStorage
{
    public bool HasRequest => false;

    public CancellationToken RequestAborted => CancellationToken.None;

    public bool IsAuthenticated => false;

    public string? ClientIp => null;

    public string? GetCookie(string name) => jar.Get(name);

    public bool HasCookieWithPrefix(string prefix) => jar.HasWithPrefix(prefix);

    public string? GetHeader(string name) => null;

    public string? GetQuery(string name) => null;

    public bool TrySet(string name, string value, ClientCookieOptions options)
    {
        jar.Set(name, value, options.MaxAge);
        return true;
    }

    public bool TryRemove(string name, string path)
    {
        jar.Remove(name);
        return true;
    }
}
