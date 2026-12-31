// SPDX-License-Identifier: Apache-2.0
using FlowOS.ClientHttp;
using FlowOS.Web.Presentation;

namespace FlowOS.App.PlatformServices;

// The site a link points at that a person sends on (#13905): the web view's own address means nothing outside the app.
public sealed class ShellPublicOrigin(FirstPartyHttpOptions options) : IPublicOrigin
{
    public string Origin(string requestBaseUri) => options.BaseAddress.GetLeftPart(UriPartial.Authority);

    public string BaseUri(string requestBaseUri) => Origin(requestBaseUri) + "/";
}
