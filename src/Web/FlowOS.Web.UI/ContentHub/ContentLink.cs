// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Web.ContentHub;

/// <summary>Whether an address an author typed may be drawn. The app has no policy of the response behind the page, so the address itself is judged, one saved long ago included (#14059).</summary>
public static class ContentLink
{
    /// <summary>An address of the site, a page elsewhere, a phone or a mailbox.</summary>
    public static bool MayFollow(string address) => FollowedAddress.IsFollowed(address);

    /// <summary>The player of a video that may be framed, or null: the address is then a link (#14085).</summary>
    public static string? PlayerOf(string address) => VideoAddress.PlayerOf(address);

    /// <summary>A page elsewhere, whole: what an old block that cannot be framed links to.</summary>
    public static bool IsPageElsewhere(string address) =>
        Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && uri.HostNameType == UriHostNameType.Dns && uri.Host.Contains('.', StringComparison.Ordinal);
}
