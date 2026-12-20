// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Resources;

namespace FlowOS.Web.Localization;

/// <summary>
/// Static access to <c>AdminResource</c> for the state formatters that feed-item records call. A record
/// has no DI and so no <c>IStringLocalizer</c>, which is why those formatters used to return hard-coded
/// Ukrainian to every culture (#5892). Same shape as <see cref="ValidationMessages"/>: resolves against
/// <see cref="CultureInfo.CurrentUICulture"/>, which RequestLocalization sets.
/// </summary>
internal static class AdminText
{
    private static readonly ResourceManager Rm =
        new("FlowOS.Web.Resources.Localization.AdminResource", typeof(AdminResource).Assembly);

    public static string Get(string key) => Rm.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
