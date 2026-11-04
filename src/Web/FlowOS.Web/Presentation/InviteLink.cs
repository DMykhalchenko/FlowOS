// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Presentation;

/// <summary>
/// The one place an invitation link is built (#9473). It is sent to a person outside the app, so it points at the
/// public origin (<see cref="PublicOrigin"/>), never at the host the process happened to be reached on — a
/// container's internal name made the link and its QR code unopenable.
/// </summary>
public static class InviteLink
{
    private const string Path = "invite/";

    /// <summary>The link without its token, with a trailing slash — for a sender that appends the token itself.</summary>
    public static string Base(IPublicOrigin origin, NavigationManager navigation) =>
        origin.BaseUri(navigation.BaseUri) + Path;

    public static string For(IPublicOrigin origin, NavigationManager navigation, string token) =>
        Base(origin, navigation) + token;
}
