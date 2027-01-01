// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Integrations;

/// <summary>The visitor key of an HTTP door: the cookie the notice sets after «Дозволити» and only then (#13976).</summary>
internal static class AdVisitorCookie
{
    private const string Name = "flowos_ad_visitor";

    public static Guid? Read(HttpRequest request) => Parse(request.Cookies[Name]);

    public static Guid? Parse(string? key) => Guid.TryParse(key, out var visitor) && visitor != Guid.Empty ? visitor : null;
}
