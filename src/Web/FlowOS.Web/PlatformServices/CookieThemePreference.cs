// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.PlatformServices;

internal sealed class CookieThemePreference : IThemePreference
{
    private readonly IRequestContext _request;

    public CookieThemePreference(IRequestContext request) => _request = request;

    public string Current => _request.GetCookie(ThemeCookie.Name) is ThemeCookie.Dark ? ThemeCookie.Dark : ThemeCookie.Light;
}
