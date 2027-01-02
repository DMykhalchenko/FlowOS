// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ContentHub;

/// <summary>Whether an address an author typed may be drawn. The app has no policy of the response behind the page, so the address itself is judged, one saved long ago included (#14059).</summary>
public static class ContentLink
{
    private static readonly string[] s_followed = ["http", "https", "tel", "mailto"];

    /// <summary>An address of the site, a page elsewhere, a phone or a mailbox.</summary>
    public static bool MayFollow(string address)
    {
        // A browser drops control characters and the spaces around an address before it reads the scheme.
        var read = string.Concat(address.Where(c => !char.IsControl(c))).Trim();
        var end = read.IndexOfAny([':', '/', '?', '#']);
        return read.Length > 0 && (end < 0 || read[end] != ':' || s_followed.Contains(read[..end], StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>A page of somebody else's over https: one of the site, or of the app itself, is never framed in itself.</summary>
    public static bool MayFrame(string address) =>
        Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && uri.HostNameType == UriHostNameType.Dns && uri.Host.Contains('.', StringComparison.Ordinal);
}
