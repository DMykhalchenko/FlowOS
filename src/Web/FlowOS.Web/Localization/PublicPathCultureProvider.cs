// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Localization;

namespace FlowOS.Web.Localization;

/// <summary>
/// DEC-412 item 3: on a public page that has both versions the URL decides the language — above the user setting and the cookie. A person who opened a Ukrainian URL sees Ukrainian; there
/// is no redirect by cookie or <c>Accept-Language</c>. Silent everywhere else (<see cref="PublicLanguageMiddleware"/> sets nothing there), so the application keeps its own order.
/// </summary>
internal sealed class PublicPathCultureProvider : RequestCultureProvider
{
    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext) =>
        Task.FromResult(httpContext.Items[PublicLanguage.ItemKey] is string language
            ? new ProviderCultureResult(language)
            : null);
}
