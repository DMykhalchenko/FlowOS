// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.DeepLinks;

// ADR-0032 picks one way into the app from outside: an https link of the product's own host (an Android app link), no custom scheme. This is the rule for which
// links are the app's: the exact host, https only, and what the router gets is the relative path, query and fragment, never the absolute address.
public static class ShellDeepLink
{
    public const string Host = "flowos.in.ua";
    private const string ClassPath = "/me/event/";

    public static string? TryToRelative(string? link)
    {
        if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(link, UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort)
            return null;

        return Guid.TryParse(ClassOf(uri.AbsolutePath), out var slot) ? $"/me/feed?event={slot}" : uri.PathAndQuery + uri.Fragment;
    }

    // The link of a booked class goes straight to the sheet over the list. The library's page of that address does the same step, but it is drawn in the web's layout, whose services the shell does not have (#13825).
    private static string? ClassOf(string path) =>
        path.StartsWith(ClassPath, StringComparison.OrdinalIgnoreCase) ? path[ClassPath.Length..].TrimEnd('/') : null;
}
