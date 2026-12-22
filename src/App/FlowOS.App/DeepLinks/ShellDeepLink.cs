// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.DeepLinks;

// ADR-0032 picks one way into the app from outside: an https link of the product's own host (an Android app link), no custom scheme. This is the rule for which
// links are the app's: the exact host, https only, and what the router gets is the relative path and query, never the absolute address.
public static class ShellDeepLink
{
    public const string Host = "flowos.in.ua";

    public static string? TryToRelative(string? link)
    {
        if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(link, UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort)
            return null;

        return uri.PathAndQuery;
    }
}
