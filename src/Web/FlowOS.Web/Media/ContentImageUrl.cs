// SPDX-License-Identifier: Apache-2.0
using FlowOS.Media;

namespace FlowOS.Web.Media;

/// <summary>
/// The address a page editor may offer as the share image for what a block holds. A block stores the bare key and the public page adds
/// <c>/media/</c> itself, so a filter on the prefix alone offered nothing (#13784). An external URL is not offered back.
/// </summary>
internal static class ContentImageUrl
{
    private const string MediaRoute = "/media/";

    public static string? Of(string reference) =>
        reference.StartsWith(MediaRoute, StringComparison.Ordinal) ? reference
        : MediaScope.TryFromKey(reference, out _) ? MediaRoute + reference
        : null;
}
