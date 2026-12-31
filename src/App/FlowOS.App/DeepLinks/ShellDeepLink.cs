// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.DeepLinks;

// ADR-0032 picks one way into the app from outside: an https link of the product's own host (an Android app link), no custom scheme. This is the rule for which
// links are the app's: the exact host, https only, and what the router gets is the relative path, query and fragment, never the absolute address.
public static class ShellDeepLink
{
    public const string Host = "flowos.in.ua";

    public static string? TryToRelative(string? link)
    {
        if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(link, UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort)
            return null;

        // A link of something the app shows as a sheet goes straight to it, over the list. The library's page of that address does the same step, but it is drawn in the web's layout, whose services the shell does not have (#13825).
        return ShellTarget.InApp(uri.PathAndQuery) ?? uri.PathAndQuery + uri.Fragment;
    }
}
