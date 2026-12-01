// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

/// <summary>A take talks to the stand it was given and to nobody else: analytics, fonts, a map tile from another host are not sent. Only the stand's own origin, and the schemes that never leave the page, pass.</summary>
public static class ClipHostGuard
{
    public static bool Allows(string requestUrl, string standUrl)
    {
        if (!Uri.TryCreate(requestUrl, UriKind.Absolute, out var request))
            return false;

        if (request.Scheme is "data" or "blob" or "about")
            return true;

        return Uri.TryCreate(standUrl, UriKind.Absolute, out var stand)
            && request.Scheme == stand.Scheme
            && string.Equals(request.Host, stand.Host, StringComparison.OrdinalIgnoreCase)
            && request.Port == stand.Port;
    }
}
