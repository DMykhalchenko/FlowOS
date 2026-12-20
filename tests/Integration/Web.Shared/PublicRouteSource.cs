// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Integration.Web;

// The public routes, READ from the router and not listed by hand, so a new public route is covered without anyone
// remembering it. Shared by the placeholder sweep (PublicRoutesRawKeyTests) and the seeded one
// (RenderedTextHasNoResourceKeysTests): two copies of this enumeration is how one of them would go stale.
internal static class PublicRouteSource
{
    // Public routes that answer an anonymous visitor with a redirect, by design of the page (checked 2026-10-16): the register
    // door sends on to the sign-in sheet, the Telegram waiting page without a pending sign-in has nothing to wait for, and
    // /discover is a redirect to the catalogue for any session (#8449).
    public static readonly IReadOnlySet<string> KnownRedirects = new HashSet<string>(StringComparer.Ordinal)
    {
        "/account/register",
        "/account/telegram-signin/waiting",
        "/discover",
    };

    public static string CultureCookie(string culture) => $".AspNetCore.Culture=c%3D{culture}%7Cuic%3D{culture}";

    // Every routable component of FlowOS.Web and FlowOS.Web.UI marked [AllowAnonymous], as a concrete path.
    public static IReadOnlyList<string> Routes()
    {
        var paths = new SortedSet<string>(StringComparer.Ordinal);

        // The host and the component library: a page moved to the library (#11831) is as public as it was.
        foreach (var type in typeof(Program).Assembly.GetTypes().Concat(FlowOS.Web.UI.UiAssembly.Assembly.GetTypes()))
        {
            // Every page carries [Authorize] (the shared _Imports), and a public one ALSO says [AllowAnonymous]: that second
            // attribute is what makes a route public, so it is the one read here.
            if (type.IsAbstract || !type.GetCustomAttributes<AllowAnonymousAttribute>(inherit: true).Any())
                continue;

            foreach (var route in type.GetCustomAttributes<RouteAttribute>(inherit: false))
                paths.Add(Concrete(route.Template));
        }

        return [.. paths];
    }

    // /s/{slug} → /s/x-test, {id:guid} → a guid, {n:int} → 1, a catch-all {*rest} → x-test.
    private static string Concrete(string template) =>
        Regex.Replace(template, @"\{\*?(?<name>\w+)(?::(?<constraint>\w+))?\??\}", m => m.Groups["constraint"].Value switch
        {
            "guid" => Guid.Empty.ToString(),
            "int" or "long" => "1",
            "bool" => "true",
            _ => "x-test",
        });
}
