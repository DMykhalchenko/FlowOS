// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Shell;
using Microsoft.AspNetCore.Localization;

namespace FlowOS.Web.Localization;

// The web half of ICultureSource: the language is whatever the request-localization chain resolved, and a choice is kept in the culture cookie
// that chain reads. Remember needs a request to answer on, so it is called from the endpoint behind the switcher, never from a circuit.
internal sealed class WebCultureSource(IHttpContextAccessor accessor, TimeProvider clock) : ICultureSource
{
    public string Language => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    public void Remember(string culture)
    {
        var context = accessor.HttpContext
            ?? throw new InvalidOperationException("A culture is remembered on a request; there is none here.");

        context.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
            new CookieOptions { Expires = clock.GetUtcNow().AddYears(1), IsEssential = true, Secure = context.Request.IsHttps });
    }
}
