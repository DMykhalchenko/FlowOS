using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// A navigation manager whose base address is given: `http://localhost/en/` is a page served under the English path base (DEC-412), which bUnit's own fake cannot be put in.
internal sealed class PublicPageNavigation : NavigationManager
{
    public PublicPageNavigation(string baseUri) => Initialize(baseUri, baseUri);

    protected override void NavigateToCore(string uri, NavigationOptions options) => Uri = ToAbsoluteUri(uri).ToString();
}
