// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.PlatformServices;

/// <summary>
/// The small values a page asks the client to remember across a redirect (net11 task 1.3, #11827). A write happens
/// only while a response can still carry it: <see cref="TrySet"/> answers false when there is no request or the
/// response has started, and the caller carries on without it, as it did with an <c>HttpContext</c> that was null.
/// </summary>
public interface IClientStorage
{
    bool TrySet(string name, string value, ClientCookieOptions options);

    bool TryRemove(string name, string path);
}
